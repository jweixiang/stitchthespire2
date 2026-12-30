using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace StitchtheSpire2.Core;

/// <summary>
/// The singleplayer Custom Run panel keeps its draft in memory for this session.
/// Confirming a run with the panel expanded and ACT2 or ACT3 filled in copies
/// the draft into the run. Continue restores that run's seeds from the profile
/// record and leaves the draft alone.
/// </summary>
internal static partial class StitchState
{
    public const int ActCount = 3;

    /// <summary>Version of <see cref="StitchActiveRunFile"/> this build writes.</summary>
    public const int RecordSchema = 1;

    /// <summary>The three Custom Run fields as they are being edited (session only).</summary>
    public static readonly string[] DraftSeeds = { "", "", "" };

    /// <summary>The seeds the active run was built from.</summary>
    public static readonly string[] ActiveSeeds = { "", "", "" };

    public static RunState? CurrentRun { get; private set; }

    // Preferences can change in the lobby while a saved run is in progress.
    internal static StreamPolicy ActivePolicy { get; private set; }
    internal static bool AvoidRepeatAncients { get; private set; }
    internal static RunSeedSnapshot? OpeningSnapshot { get; set; }

    private static string _key = "";
    private static GameMode _mode;
    private static long _startTime;
    private static Guid? _runId;
    private static bool _runStitches;

    // The sidecar may be ahead of the game save during a transition.
    // Store each act's outcome separately so Continue can use the loaded index.
    private static ActOutcome[] _results = new ActOutcome[ActCount];
    private static string?[] _inputs = new string?[ActCount];
    internal static bool FixedFirstAct { get; private set; }

    internal static bool SupportsMode(GameMode mode) => mode is GameMode.Standard or GameMode.Dread;

    internal static bool SupportsLobby(StartRunLobby? lobby) =>
        lobby is { IsCustom: true, NetService.Type: NetGameType.Singleplayer } && SupportsMode(lobby.GameMode);

    internal static bool Supports(RunState run) =>
        run.IsCustomGame && SupportsMode(run.GameMode) && !IsMultiplayerRun() && run.Players is not { Count: > 1 };

    /// <summary>False when the 1.0 startup guard disabled the mod for this session.</summary>
    private static bool _enabled = true;

    private static RecordNotice _notice;
    internal static RecordNotice Notice => _notice;
    public static string RecordIssue => L10n.RecordMessage(Notice);
    private static RunState? _noticeRun;

    internal static RecordNotice NoticeFor(RunState run) =>
        ReferenceEquals(run, _noticeRun) ? _notice : RecordNotice.None;

    private static void SetNotice(RecordNotice notice, RunState? run = null)
    {
        _notice = notice;
        _noticeRun = run;
    }

    /// <summary>True when ACT2 or ACT3 has a draft seed, i.e. this run needs stitching.</summary>
    public static bool HasStitchSeeds =>
        !string.IsNullOrWhiteSpace(DraftSeeds[1]) ||
        !string.IsNullOrWhiteSpace(DraftSeeds[2]);

    /// <summary>
    /// Turns the whole mod on or off for this session. Called once by the
    /// startup guard when a required hook is missing or the game build is not
    /// one this release supports.
    /// </summary>
    public static void SetEnabled(bool enabled)
    {
        _enabled = enabled;
        if (!enabled)
        {
            ClearActiveMemory();
        }
    }

    public static void SetDraftSeed(int act, string? text)
    {
        if ((uint)act < DraftSeeds.Length) DraftSeeds[act] = text ?? "";
    }

    public static void ClearDraft() => Array.Fill(DraftSeeds, "");

    /// <summary>
    /// The base hash RunRngSet derives from a seed string. Some game saves can
    /// carry seeds that start with "old"; RunRngSet hashes those with the old
    /// function, so mirroring it keeps maps, named streams and replayed rooms on
    /// the same base value.
    /// </summary>
    public static ulong RootSeedFor(string seed)
    {
        if (!string.IsNullOrEmpty(seed) && seed.StartsWith("old", StringComparison.Ordinal))
        {
            return (uint)StringHelper.GetDeterministicHashCodeOld(seed.Substring("old".Length));
        }
        return StringHelper.GetDeterministicHashCode(seed ?? "");
    }

    // FromSave rebuilds the root from the opening seed. Restore only a
    // switch recorded by the mod, including Act 2 after a failed restore.
    public static bool ApplyRootSeedForCurrentRun()
    {
        var run = RunManager.Instance?.DebugOnlyGetState();
        if (run is not { CurrentActIndex: > 0 and < ActCount } ||
            !IsStitchedRun(run) || !ActRoomReplay.Trusted) return false;

        int source = StreamSource(run.CurrentActIndex);
        return UsesActSeed(source) && SetRootSeed(run.Rng, RootSeedFor(ActiveSeeds[source]));
    }

    internal static readonly FieldInfo? RootSeedField =
        typeof(RunRngSet).GetField(
            "<Seed>k__BackingField",
            BindingFlags.Instance | BindingFlags.NonPublic);

    internal static readonly FieldInfo? StartTimeField =
        typeof(RunManager).GetField(
            "_startTime",
            BindingFlags.Instance | BindingFlags.NonPublic);

    internal static bool SetRootSeed(RunRngSet rng, ulong seed)
    {
        if (rng.Seed == seed)
        {
            return false;
        }

        if (RootSeedField == null)
        {
            Warn("[StitchtheSpire2] RunRngSet.Seed backing field not found; the root seed cannot follow acts");
            FailStitching("the RunRngSet.Seed backing field is missing; the root seed cannot follow acts");
            return false;
        }

        try
        {
            RootSeedField.SetValue(rng, seed);
            return true;
        }
        catch (Exception e)
        {
            Warn($"[StitchtheSpire2] could not change the root seed: {e.Message}");
            FailStitching("the root seed could not be written: " + e.Message);
            return false;
        }
    }

    /// <summary>
    /// A root-seed failure leaves maps and rooms on the act's seed while events,
    /// encounter line-ups and monster AI stay on the run seed — the half-stitched
    /// state the 1.0 guard exists to prevent. Stop stitching for the session
    /// instead of only logging it.
    /// </summary>
    internal static void FailStitching(string reason)
    {
        var run = CurrentRun;
        ModHealth.Disable(reason);
        SetEnabled(false);
        SetNotice(RecordNotice.RestoreFailed, run);
    }

    internal static void StopForUnexpectedAct(RunState run, int target)
    {
        ClearActiveMemory();
        SetNotice(RecordNotice.UnexpectedAct, run);
        Warn($"[StitchtheSpire2] unexpected act change {run.CurrentActIndex + 1} -> {target + 1}, stopped stitching this run");
    }

    // A live run that lost ownership must not recover seeds from disk for its history.
    private static bool IsStoppedRun(SerializableRun save) =>
        _notice == RecordNotice.UnexpectedAct && _noticeRun is { } run &&
        ReferenceEquals(run, RunManager.Instance?.DebugOnlyGetState()) &&
        save.GameMode == run.GameMode && save.SerializableRng?.Seed == run.Rng.StringSeed;

    /// <summary>
    /// True when the active run is a networked session. Stitching is singleplayer
    /// only, so a multiplayer (or replay) run keeps the vanilla single seed.
    /// </summary>
    public static bool IsMultiplayerRun()
    {
        INetGameService? net = RunManager.Instance?.NetService;
        return net != null && net.Type != NetGameType.Singleplayer;
    }

    /// <summary>
    /// Called when a multiplayer run starts or is loaded. The mod owns no
    /// multiplayer run: it drops any in-memory singleplayer ownership so the
    /// multiplayer run can neither stitch nor delete that record. Files stay put.
    /// </summary>
    public static void OnMultiplayerRunStarted()
    {
        SetNotice(RecordNotice.None);
        ClearActiveMemory();
    }

    internal sealed record RunSelection(string Seed, GameMode Mode, int Profile, string[] Inputs,
        StreamPolicy Policy, bool AvoidRepeats, bool FixedFirstAct);

    internal static RunSelection? CaptureSelection(string seed, GameMode mode, bool fixedFirstAct)
    {
        RetrySettings(keepLayout: true);
        return PanelExpanded && HasStitchSeeds
            ? new(seed, mode, CurrentProfileId(), (string[])DraftSeeds.Clone(),
                PreferredPolicy, PreferUniqueAncients, fixedFirstAct)
            : null;
    }

    internal static bool BeginConfirmedRun(RunState run, RunSelection? selection)
    {
        ClearActiveMemory();
        SetNotice(RecordNotice.None);
        if (!_enabled || !Supports(run)) return false;

        CurrentRun = run;
        _key = run.Rng.StringSeed;
        _mode = run.GameMode;
        _startTime = ReadStartTime();
        if (selection == null || selection.Seed != _key || selection.Mode != _mode ||
            selection.Profile != CurrentProfileId()) return false;

        FixedFirstAct = selection.FixedFirstAct;
        ActivePolicy = selection.Policy;
        AvoidRepeatAncients = selection.AvoidRepeats;
        _inputs = selection.Inputs;
        _results[0] = ActOutcome.RunSeed;

        string first = selection.Inputs[0];
        if (NGame.Instance?.DebugSeedOverride == null && !string.IsNullOrWhiteSpace(first) &&
            SeedHelper.CanonicalizeSeed(first) != _key)
        {
            ModLog.Warn($"[StitchtheSpire2] the ACT1 field showed '{first}' but the run started with seed '{_key}'");
        }

        ActiveSeeds[0] = string.IsNullOrEmpty(_key) ? SeedHelper.CanonicalizeSeed(first) : _key;
        ActiveSeeds[1] = SeedHelper.CanonicalizeSeed(selection.Inputs[1]);
        ActiveSeeds[2] = SeedHelper.CanonicalizeSeed(selection.Inputs[2]);

        // No transition or refresh may publish a provisional replay verdict.
        ActRoomReplay.VerifyAgainstLiveRun(run);
        _runId = Guid.NewGuid();
        _runStitches = true;
        PersistActiveRun(newRun: true);
        return true;
    }

    internal static void RefreshActiveRecord()
    {
        if (_runStitches)
        {
            PersistActiveRun();
        }
    }

    /// <summary>
    /// Called when the run ends. The active-run record is removed only when the
    /// run was won or voluntarily abandoned; a quit, a restart, or an ordinary
    /// death leaves the file alone. In-memory ownership always ends here so a
    /// dead run cannot stitch anything else.
    /// </summary>
    public static void OnRunEnded(bool isVictory, bool isAbandoned, RunState? run)
    {
        // A late callback belongs to its original object, even when the new
        // run has exactly the same seed, mode and start time.
        if (run == null || (CurrentRun != null && !ReferenceEquals(CurrentRun, run)))
        {
            return;
        }

        // A run this mod did not arm must never delete the armed run's record,
        // even if a stale flag survived a multiplayer transition. Drop the stale
        // ownership instead.
        if (!IsStitchedRun(run))
        {
            ClearActiveMemory();
            return;
        }

        if (isVictory || isAbandoned)
        {
            SetNotice(RecordNotice.None);
            DeleteActiveRecord(_activeFiles, new RunIdentity(_key, _startTime, _mode, _runId));
        }
        ClearActiveMemory();
    }

    // History is written inside the game's AbandonRun method. Share the
    // clicked save's immutable evidence with that hook and the postfix.
    private sealed record MenuSelection(SeedFileStore.ActivePair Files, SeedFileStore.ActivePair.MenuBaseline Baseline,
        RunIdentity Owner, SavedProgress Progress, StitchActiveRunFile? History, bool PreserveRecords);

    private static readonly ConditionalWeakTable<SerializableRun, MenuSelection> MenuSelections = new();

    internal static bool CaptureMenuSelection(SerializableRun save)
    {
        MenuSelections.Remove(save);
        if (!_enabled || IsStoppedRun(save) || !SupportsSave(save, menuHistory: true) || string.IsNullOrWhiteSpace(save.SerializableRng?.Seed) ||
            save.StartTime < 0 || save.CurrentActIndex is < 0 or >= ActCount) return false;
        try
        {
            var owner = new RunIdentity(save.SerializableRng.Seed, save.StartTime, save.GameMode);
            var progress = SavedProgress.From(save);
            var live = _runStitches && _activeFiles?.IsProfile(ActiveRunPath) == true &&
                owner == new RunIdentity(_key, _startTime, _mode) ? _activeFiles : null;
            if (live != null) owner = owner with { Id = _runId };
            var files = live ?? RunFiles(save.StartTime);
            var baseline = files.CaptureMenu();
            var history = MatchingMenuProgress(baseline, owner, progress, out bool preserveRecords, historyOnly: true);
            if (live != null && MatchingLiveProgress(progress) == null) history = null;
            MenuSelections.AddOrUpdate(save, new MenuSelection(files, baseline, owner, progress, history, preserveRecords));
            return true;
        }
        catch (Exception e)
        {
            Warn($"[StitchtheSpire2] could not identify the selected save: {e.Message}");
            SetNotice(RecordNotice.WriteFailed);
            return false;
        }
    }

    internal static void AbandonSavedRun(SerializableRun save, bool ranOriginal)
    {
        if (!MenuSelections.TryGetValue(save, out var selected)) return;
        MenuSelections.Remove(save);
        if (!_enabled || !ranOriginal || !selected.Files.IsProfile(ActiveRunPath)) return;
        SetNotice(RecordNotice.None);
        // A defeat leaves its record behind. A later ordinary Custom Run
        // has no record to delete, even when it uses the same seed.
        if (!_runStitches && selected.History == null && selected.Owner.Id == null &&
            selected.Progress.PlayerSeed == StringHelper.GetDeterministicHashCode(selected.Owner.Seed) &&
            IsEarlierRun(selected.Baseline, selected.Owner.StartTime)) return;
        if (ReferenceEquals(selected.Files, _activeFiles) && MatchingLiveProgress(selected.Progress) == null)
        {
            SetNotice(RecordNotice.WriteFailed);
            return;
        }
        if (ReferenceEquals(_activeFiles, selected.Files)) ClearActiveMemory();
        // Abandon releases the live run even when only history was authorized.
        if (selected.PreserveRecords && selected.History != null) return;
        DeleteActiveRecord(selected.Files, selected.Owner, selected.Progress, selected.Baseline);
    }

    /// <summary>
    /// Switching the save profile ends in-memory ownership of the old profile's
    /// run without touching either profile's file. The next save load restores
    /// from the matching active_runN.json.
    /// </summary>
    public static void OnProfileChanged(int profileId)
    {
        _profileId = Math.Max(1, profileId);
        SetNotice(RecordNotice.None);
        ClearActiveMemory();
    }

    private static void ClearActiveMemory()
    {
        Array.Fill(ActiveSeeds, "");
        _key = "";
        _mode = GameMode.None;
        _startTime = 0;
        _runId = null;
        _runStitches = false;
        _activeFiles = null;
        _noticeRun = null;
        Array.Clear(_inputs);
        Array.Clear(_results);
        CurrentRun = null;
        FixedFirstAct = false;
        ActivePolicy = StreamPolicy.Reset;
        AvoidRepeatAncients = false;
        OpeningSnapshot = null;
        ClearVisits();
        ActRoomReplay.Reset();
    }

    // The mask identifies which seed owns the streams, including a continued
    // stream. Map-only acts still use the run seed.
    internal static bool UsesActSeed(int index) =>
        index > 0 && index < ActCount && !string.IsNullOrWhiteSpace(ActiveSeeds[index]) && FollowsActSeed(_results[index]);

    private static bool FollowsActSeed(ActOutcome result) =>
        result is ActOutcome.Full or ActOutcome.RelicFallback or ActOutcome.LegacyStitched;

    internal static ActOutcome ResultFor(int actIndex) => _results[actIndex];

    private static int StreamSource(int index) => _results[index] == ActOutcome.RestoreFailed ? index - 1 : index;

    internal static string StreamSeedFor(int index)
    {
        int source = StreamSource(index);
        return UsesActSeed(source) ? ActiveSeeds[source] : _key;
    }

    public static bool ShouldRestoreRunStreams(int actIndex) => UsesActSeed(actIndex - 1) &&
        (ActivePolicy == StreamPolicy.Reset || ActiveSeeds[actIndex - 1] != _key);

    internal static void RecordTransition(int actIndex, bool usedActSeed, bool relicFallback, bool restoreFailed)
    {
        _results[actIndex] = (restoreFailed, usedActSeed, relicFallback) switch
        {
            (true, _, _) => ActOutcome.RestoreFailed,
            (_, true, true) => ActOutcome.RelicFallback,
            (_, true, false) => ActOutcome.Full,
            _ when !string.IsNullOrWhiteSpace(ActiveSeeds[actIndex]) =>
                relicFallback ? ActOutcome.MapOnlyRelicFallback : ActOutcome.MapOnly,
            _ => relicFallback ? ActOutcome.RelicFallback : ActOutcome.RunSeed
        };
        RefreshActiveRecord();
    }

    /// <summary>The seed text Act N was generated from, if this run belongs to the mod.</summary>
    public static bool TryGetActSeedText(RunState run, int actIndex, out string seedText)
    {
        seedText = "";
        if ((uint)actIndex >= ActCount || !IsStitchedRun(run) ||
            string.IsNullOrWhiteSpace(ActiveSeeds[actIndex])) return false;
        seedText = ActiveSeeds[actIndex];
        return true;
    }

    internal static bool IsStitchedRun(RunState run)
    {
        if (!_enabled || !_runStitches || !Supports(run) || run.GameMode != _mode) return false;
        if (CurrentRun != null) return ReferenceEquals(CurrentRun, run);
        // A missing start-time field leaves both sides at 0 and this falls back to
        // the mode and seed. Narrowing that out broke saves and records that
        // legitimately carry no timestamp, so the leniency stays on purpose.
        if (!string.IsNullOrEmpty(_key) && _key == run.Rng.StringSeed && _startTime == ReadStartTime())
        {
            CurrentRun = run;
            return true;
        }
        return false;
    }

    private static long ReadStartTime()
    {
        try
        {
            return StartTimeField?.GetValue(RunManager.Instance) is long value ? value : 0L;
        }
        catch
        {
            return 0L;
        }
    }

}
