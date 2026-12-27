using System;
using System.Reflection;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;

namespace StitchtheSpire2.Core;

/// <summary>
/// Owns the three per-act seeds in two separate stores:
///
/// * <see cref="DraftSeeds"/> is whatever the Custom Run screen currently shows
///   (ACT1/ACT2/ACT3). It is mirrored to run_seeds.json after every edit and is
///   cleared at game exit and at the next startup, so a restart always opens
///   with empty fields.
/// * <see cref="ActiveSeeds"/> is the seed set a run was actually started with
///   (or loaded from a save). It is mirrored to active_runN.json while that run
///   is alive, which is what keeps Act 2/3 stitched when the player quits and
///   later continues the save. It never repopulates the Custom Run fields.
///
/// A run is only armed for stitching when it is started in singleplayer with
/// the panel expanded and at least one of ACT2/ACT3 filled in; a collapsed or
/// multiplayer run stays a completely normal Custom Run even if ACT2/ACT3 text
/// is still in the fields.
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

    /// <summary>True when the Custom Run panel is showing the per-act rows.</summary>
    public static bool PanelExpanded { get; private set; } = true;

    internal static StreamPolicy PreferredPolicy { get; private set; } = StreamPolicy.Resume;
    internal static bool PreferUniqueAncients { get; private set; }

    // Preferences can change in the lobby while a saved run is in progress.
    internal static StreamPolicy ActivePolicy { get; private set; }
    internal static bool AvoidRepeatAncients { get; private set; }
    internal static RunSeedSnapshot? OpeningSnapshot { get; set; }

    internal static void SetOptions(StreamPolicy policy, bool avoidRepeatAncients)
    {
        SetPreferredPolicy(policy);
        SetUniqueAncients(avoidRepeatAncients);
    }

    internal static void SetPreferredPolicy(StreamPolicy policy)
    {
        PreferredPolicy = Enum.IsDefined(policy) ? policy : StreamPolicy.Resume;
        RememberSetting("stream_policy", PreferredPolicy);
    }

    internal static void SetUniqueAncients(bool avoidRepeatAncients)
    {
        PreferUniqueAncients = avoidRepeatAncients;
        RememberSetting("avoid_repeat_ancients", PreferUniqueAncients);
    }

    private static string _key = "";
    private static GameMode _mode;
    private static long _startTime;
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

    private static bool _shuttingDown;

    /// <summary>False when the 1.0 startup guard disabled the mod for this session.</summary>
    private static bool _enabled = true;

    internal static RecordNotice Notice { get; private set; }
    public static string RecordIssue => L10n.RecordMessage(Notice);
    private static RunState? _noticeRun;

    internal static RecordNotice NoticeFor(RunState run) =>
        ReferenceEquals(run, _noticeRun) ? Notice : RecordNotice.None;

    private static void SetNotice(RecordNotice notice, RunState? run = null)
    {
        Notice = notice;
        _noticeRun = run;
    }

    /// <summary>True when ACT2 or ACT3 has a draft seed, i.e. this run needs stitching.</summary>
    public static bool HasStitchSeeds =>
        !string.IsNullOrWhiteSpace(DraftSeeds[1]) ||
        !string.IsNullOrWhiteSpace(DraftSeeds[2]);

    public static void SetPanelExpanded(bool expanded)
    {
        PanelExpanded = expanded;
        RememberSetting("panel_expanded", expanded);
    }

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

    /// <summary>
    /// Updates one Custom Run field and mirrors the three fields to
    /// run_seeds.json immediately. Called from TextChanged, so deleting the
    /// text is persisted just like typing it.
    /// </summary>
    public static void SetDraftSeed(int act, string? text)
    {
        if (_shuttingDown || act < 0 || act >= DraftSeeds.Length)
        {
            return;
        }

        string value = text ?? "";
        if (DraftSeeds[act] == value)
        {
            return;
        }

        DraftSeeds[act] = value;
        PersistDraft();
    }

    /// <summary>
    /// Empties the three Custom Run fields and the mirror file. Used at game
    /// exit (and at startup, so a crash cannot resurrect old text either).
    /// The active-run record is deliberately left alone; a run still in
    /// progress must be able to continue with its Act 2/3 seeds.
    /// </summary>
    public static void ClearDraft()
    {
        for (int i = 0; i < DraftSeeds.Length; i++)
        {
            DraftSeeds[i] = "";
        }

        PersistDraft();
    }

    /// <summary>
    /// Game-exit variant of <see cref="ClearDraft"/>. Once shutdown starts, a
    /// late TextChanged callback from a field being torn down must not write the
    /// old seeds back into the file.
    /// </summary>
    public static void ClearDraftForExit()
    {
        _shuttingDown = true;
        ClearDraft();
    }

    /// <summary>
    /// Act N's run seed, already hashed the same way RunRngSet does it.
    /// </summary>
    public static ulong SeedHash(int act) => RootSeedFor(ActiveSeeds[act]);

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

    /// <summary>
    /// Makes the run's root seed follow the act that is about to start: the act's
    /// own seed for a stitched act, the run seed for a vanilla act. The root seed
    /// is what the game uses directly for encounter monster line-ups, event
    /// outcomes and monster AI, so leaving it on SEED1 would keep those on Act 1.
    /// Returns true when the value actually changed.
    /// </summary>
    public static bool ApplyRootSeed(RunState run, int actIndex)
    {
        // A failed room replay means the act is only map-stitched, so the root
        // seed must stay on the run seed too: switching it would leave event
        // outcomes and monster line-ups on seed N while the rooms are vanilla.
        if (!_enabled || !ActRoomReplay.Trusted)
        {
            return false;
        }

        if (!IsStitchedRun(run))
        {
            return false;
        }

        bool stitched = actIndex > 0 && TryGetActSeedText(run, actIndex, out _);
        ulong seed = stitched ? SeedHash(actIndex) : RootSeedFor(run.Rng.StringSeed);
        return SetRootSeed(run.Rng, seed);
    }

    /// <summary>Re-applies the root seed after a save is loaded (RunRngSet.FromSave recomputes it from the run seed).</summary>
    public static bool ApplyRootSeedForCurrentRun()
    {
        RunState? run = RunManager.Instance?.DebugOnlyGetState();
        if (run == null || !IsStitchedRun(run))
        {
            return false;
        }
        int act = run.CurrentActIndex;
        if (act <= 0 || act >= ActCount)
        {
            return false;
        }
        // If returning to the run seed failed, the previous streams survived.
        int source = StreamSource(act);
        return UsesActSeed(source) && ApplyRootSeed(run, source);
    }

    private static FieldInfo? _rootSeedField;
    private static bool _rootSeedUnavailable;
    private static FieldInfo? _startTimeField;
    private static bool _startTimeUnavailable;

    internal static FieldInfo? ResolveRootSeedField() =>
        typeof(RunRngSet).GetField(
            "<Seed>k__BackingField",
            BindingFlags.Instance | BindingFlags.NonPublic);

    internal static FieldInfo? ResolveStartTimeField() =>
        typeof(RunManager).GetField(
            "_startTime",
            BindingFlags.Instance | BindingFlags.NonPublic);

    internal static bool SetRootSeed(RunRngSet rng, ulong seed)
    {
        if (rng.Seed == seed)
        {
            return false;
        }

        if (_rootSeedField == null && !_rootSeedUnavailable)
        {
            _rootSeedField = ResolveRootSeedField();
            if (_rootSeedField == null)
            {
                _rootSeedUnavailable = true;
                Warn("[StitchtheSpire2] RunRngSet.Seed backing field not found; the root seed cannot follow acts");
                FailStitching("the RunRngSet.Seed backing field is missing; the root seed cannot follow acts");
                return false;
            }
        }

        if (_rootSeedField == null)
        {
            return false;
        }

        try
        {
            _rootSeedField.SetValue(rng, seed);
            return true;
        }
        catch (Exception e)
        {
            _rootSeedUnavailable = true;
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

    /// <summary>
    /// Called once the run exists. Snapshots the current draft into the active
    /// run, records its start time, and returns true when the run should be
    /// stitched. The active-run file is written only for a stitched run.
    /// </summary>
    public static bool BeginRun(RunState run) => BeginRunWithSelection(run, false);

    internal static bool BeginRunWithSelection(RunState run, bool fixedFirstAct)
    {
        SetNotice(RecordNotice.None);
        if (!_enabled || !Supports(run))
        {
            ClearActiveMemory();
            return false;
        }

        FixedFirstAct = fixedFirstAct;
        ActivePolicy = PreferredPolicy;
        AvoidRepeatAncients = PreferUniqueAncients;
        OpeningSnapshot = null;
        _beforeBacktrack = null;
        _secondDeparture = null;
        _inputs = (string[])DraftSeeds.Clone();
        _results = new ActOutcome[ActCount];
        _results[0] = ActOutcome.RunSeed;

        CurrentRun = run;
        _key = run.Rng.StringSeed;
        _mode = run.GameMode;
        _startTime = ReadStartTime();

        // The ACT1 field is the run seed. If the two ever disagree, the box is
        // showing a seed the run is not using: say so instead of failing
        // silently (reopening the screen used to do exactly that).
        if (NGame.Instance?.DebugSeedOverride == null &&
            !string.IsNullOrWhiteSpace(DraftSeeds[0]) &&
            !string.Equals(SeedHelper.CanonicalizeSeed(DraftSeeds[0]), _key, StringComparison.Ordinal))
        {
            ModLog.Warn(
                $"[StitchtheSpire2] the ACT1 field showed '{DraftSeeds[0]}' " +
                $"but the run started with seed '{_key}'");
        }

        // Act 1 is the run's own seed; ACT2/ACT3 are what the player typed.
        ActiveSeeds[0] = string.IsNullOrEmpty(_key) ? SeedHelper.CanonicalizeSeed(DraftSeeds[0]) : _key;
        ActiveSeeds[1] = SeedHelper.CanonicalizeSeed(DraftSeeds[1]);
        ActiveSeeds[2] = SeedHelper.CanonicalizeSeed(DraftSeeds[2]);

        _runStitches = PanelExpanded && HasStitchSeeds;
        if (_runStitches)
        {
            // A new run gets its own verdict: never persist the previous run's
            // untrusted replay state before this run's self-check has run.
            ActRoomReplay.Reset();
            PersistActiveRun();
        }
        else
        {
            ActRoomReplay.Reset();
        }

        return _runStitches;
    }

    /// <summary>
    /// Rewrites the active-run record after the run-start self-check has run.
    /// <see cref="BeginRun"/> writes the record before the replay is verified, so
    /// without this second write a failed self-check would be forgotten at the
    /// next launch and Continue would trust a replay this build proved wrong.
    /// </summary>
    internal static void RefreshActiveRecord()
    {
        if (_runStitches)
        {
            PersistActiveRun();
        }
    }

    /// <summary>
    /// The per-act seeds of a finished run, looked up by the start time that the
    /// game uses as its run-history file name. False when this run was never
    /// stitched, so the history screen can leave vanilla runs untouched.
    /// </summary>
    public static bool TryGetHistorySeeds(long startTime, out string[] seeds)
    {
        seeds = new string[ActCount];
        if (!TryReadHistorySeedsEntry(startTime, out StitchHistorySeedsEntry entry))
        {
            return false;
        }

        seeds = entry.Seeds();
        return !string.IsNullOrEmpty(seeds[0]);
    }

    /// <summary>
    /// Called when the run ends. The active-run record is removed only when the
    /// run was won or voluntarily abandoned; a quit, a restart, or an ordinary
    /// death leaves the file alone. In-memory ownership always ends here so a
    /// dead run cannot stitch anything else.
    /// </summary>
    public static void OnRunEnded(bool isVictory, bool isAbandoned, RunState? run)
    {
        if (run == null)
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

        ClearActiveMemory();

        if (isVictory || isAbandoned)
        {
            DeleteActiveRecord();
        }
    }

    /// <summary>
    /// The main menu's Abandon Run button deletes a saved run without loading it,
    /// so RunManager.OnEnded never runs. Remove this profile's active record
    /// directly.
    /// </summary>
    public static void OnSavedRunAbandoned()
    {
        SetNotice(RecordNotice.None);
        ClearActiveMemory();
        DeleteActiveRecord();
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
        for (int i = 0; i < ActiveSeeds.Length; i++)
        {
            ActiveSeeds[i] = "";
        }
        _key = "";
        _mode = GameMode.None;
        _startTime = 0;
        _runStitches = false;
        _noticeRun = null;
        Array.Clear(_inputs);
        Array.Clear(_results);
        CurrentRun = null;
        FixedFirstAct = false;
        ActivePolicy = StreamPolicy.Reset;
        AvoidRepeatAncients = false;
        OpeningSnapshot = null;
        _beforeBacktrack = null;
        _secondDeparture = null;
        ActRoomReplay.Reset();
    }

    /// <summary>
    /// Called once the game has initialized the save profile. Ends in-memory
    /// ownership of whatever run was loaded before, so the next save load
    /// restores from that profile's own active_runN.json.
    /// </summary>
    public static void OnProfileInitialized(int profileId)
    {
        OnProfileChanged(profileId);
    }

    public static bool TryGetActSeed(RunState run, int actIndex, out ulong seedHash)
    {
        seedHash = 0UL;
        if (!TryGetActSeedText(run, actIndex, out _))
        {
            return false;
        }
        seedHash = SeedHash(actIndex);
        return true;
    }

    /// <summary>True if an earlier act has a configured seed, including map-only acts.</summary>
    public static bool HasStitchedActBefore(RunState run, int actIndex)
    {
        for (int i = 1; i < actIndex; i++)
        {
            if (TryGetActSeedText(run, i, out _))
            {
                return true;
            }
        }
        return false;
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

    internal static void RecordBacktrack(int index, bool? relicFallback)
    {
        Array.Clear(_results, index + 1, ActCount - index - 1);
        if (index == 0)
        {
            OpeningSnapshot = null;
        }
        else if (_results[index] == ActOutcome.Unplayed)
        {
            // A jump from Act 1 to Act 3 skipped Act 2. Its first entry
            // will record the transition once its rooms are installed.
            return;
        }
        else if (relicFallback.HasValue)
        {
            RecordTransition(index, UsesActSeed(index), relicFallback.Value, false);
            return;
        }
        RefreshActiveRecord();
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
        if (actIndex == 1 && StreamSeedFor(actIndex) == _key)
        {
            OpeningSnapshot = null;
        }
        RefreshActiveRecord();
    }

    /// <summary>The seed text Act N was generated from, if this run belongs to the mod.</summary>
    public static bool TryGetActSeedText(RunState run, int actIndex, out string seedText)
    {
        seedText = "";
        if (actIndex < 0 || actIndex >= ActiveSeeds.Length)
        {
            return false;
        }
        if (!IsStitchedRun(run))
        {
            return false;
        }
        if (string.IsNullOrWhiteSpace(ActiveSeeds[actIndex]))
        {
            return false;
        }
        seedText = ActiveSeeds[actIndex];
        return true;
    }

    internal static bool IsStitchedRun(RunState run) => _enabled && _runStitches && IsOwnedBy(run);

    private static bool IsOwnedBy(RunState run)
    {
        if (!Supports(run) || run.GameMode != _mode)
        {
            return false;
        }
        if (ReferenceEquals(CurrentRun, run))
        {
            return true;
        }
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
            if (_startTimeField == null && !_startTimeUnavailable)
            {
                _startTimeField = ResolveStartTimeField();
                if (_startTimeField == null)
                {
                    _startTimeUnavailable = true;
                    return 0L;
                }
            }

            return _startTimeField?.GetValue(RunManager.Instance) is long value ? value : 0L;
        }
        catch
        {
            return 0L;
        }
    }

}
