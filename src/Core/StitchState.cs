using System;
using System.Reflection;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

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

    private static string _key = "";
    private static long _startTime;
    private static bool _runStitches;

    /// <summary>
    /// True once a stitched act has actually reseeded the run/player streams away
    /// from the run seed. A blank act after that must put them back; a run whose
    /// stitched act never got that far must not, or the restore would rewind a
    /// stream that was still on the run seed.
    /// </summary>
    private static bool _streamsReseeded;
    private static bool _shuttingDown;

    /// <summary>False when the 1.0 startup guard disabled the mod for this session.</summary>
    private static bool _enabled = true;

    /// <summary>
    /// Why the saved per-act record was refused (schema/version mismatch). Shown
    /// on the Custom Run panel next time, so a failed Continue is visible in
    /// game instead of only in the log.
    /// </summary>
    public static string RecordIssue { get; private set; } = "";

    /// <summary>True when ACT2 or ACT3 has a draft seed, i.e. this run needs stitching.</summary>
    public static bool HasStitchSeeds =>
        !string.IsNullOrWhiteSpace(DraftSeeds[1]) ||
        !string.IsNullOrWhiteSpace(DraftSeeds[2]);

    public static void SetPanelExpanded(bool expanded)
    {
        PanelExpanded = expanded;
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

        string value = SeedHelper.CanonicalizeSeed(text ?? "");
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

        if (!_runStitches || !run.IsCustomGame || IsMultiplayerRun() || !IsOwnedBy(run))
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
        if (run == null)
        {
            return false;
        }
        return ApplyRootSeed(run, run.CurrentActIndex);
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

    private static bool SetRootSeed(RunRngSet rng, ulong seed)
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
    private static void FailStitching(string reason)
    {
        ModHealth.Disable(reason);
        SetEnabled(false);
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
        ClearActiveMemory();
    }

    /// <summary>
    /// Called once the run exists. Snapshots the current draft into the active
    /// run, records its start time, and returns true when the run should be
    /// stitched. The active-run file is written only for a stitched run.
    /// </summary>
    public static bool BeginRun(RunState run)
    {
        if (!_enabled)
        {
            ClearActiveMemory();
            return false;
        }

        if (IsMultiplayerRun())
        {
            OnMultiplayerRunStarted();
            return false;
        }

        if (!run.IsCustomGame)
        {
            CurrentRun = null;
            _runStitches = false;
            ActRoomReplay.Reset();
            return false;
        }

        // A new singleplayer Custom Run supersedes any earlier refused record.
        RecordIssue = "";
        _streamsReseeded = false;

        CurrentRun = run;
        _key = run.Rng.StringSeed;
        _startTime = ReadStartTime();

        // The ACT1 field is the run seed. If the two ever disagree, the box is
        // showing a seed the run is not using: say so instead of failing
        // silently (reopening the screen used to do exactly that).
        if (NGame.Instance?.DebugSeedOverride == null &&
            !string.IsNullOrEmpty(DraftSeeds[0]) &&
            !string.Equals(SeedHelper.CanonicalizeSeed(DraftSeeds[0]), _key, StringComparison.Ordinal))
        {
            ModLog.Warn(
                $"[StitchtheSpire2] the ACT1 field showed '{DraftSeeds[0]}' " +
                $"but the run started with seed '{_key}'");
        }

        // Act 1 is the run's own seed; ACT2/ACT3 are what the player typed.
        ActiveSeeds[0] = string.IsNullOrEmpty(_key) ? DraftSeeds[0] : _key;
        ActiveSeeds[1] = DraftSeeds[1];
        ActiveSeeds[2] = DraftSeeds[2];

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
    /// Restores the active-run seeds when a saved run is loaded. The draft
    /// fields are intentionally untouched: continuing a run must not put seeds
    /// back into the Custom Run screen.
    /// </summary>
    public static void AdoptFromSave(string key, long startTime, bool isCustomGame)
    {
        if (!_enabled)
        {
            return;
        }

        if (IsMultiplayerRun())
        {
            OnMultiplayerRunStarted();
            return;
        }

        if (!isCustomGame || string.IsNullOrEmpty(key))
        {
            ClearActiveMemory();
            return;
        }

        StitchActiveRunFile? file = FindMatchingActiveRun(key, startTime);
        if (file == null)
        {
            RecordIssue = "";
            ClearActiveMemory();
            return;
        }

        // 1.0 refuses a record written by a different game/mod line instead of
        // installing rooms it cannot vouch for. The save stays fully vanilla.
        if (!TryValidateRecord(file, out string reason))
        {
            RecordIssue = reason;

            // Drop any stale ownership from an earlier run so the loaded save
            // cannot stitch with the refused record's neighbours either.
            ClearActiveMemory();
            Warn($"[StitchtheSpire2] active run record refused: {reason}");
            return;
        }

        RecordIssue = "";

        // Carry the verdict saved with the run: a record written after a failed
        // self-check must stay map-only on Continue instead of becoming trusted
        // again just because the game restarted.
        ActRoomReplay.Restore(
            file.ReplayTrusted,
            file.ReplayTrusted
                ? ""
                : "the run-start room replay did not match the live run when this save was written");

        ActiveSeeds[0] = string.IsNullOrEmpty(file.Act1) ? key : file.Act1;
        ActiveSeeds[1] = file.Act2 ?? "";
        ActiveSeeds[2] = file.Act3 ?? "";

        _key = key;
        _startTime = startTime;
        _runStitches = !string.IsNullOrWhiteSpace(ActiveSeeds[1]) ||
                       !string.IsNullOrWhiteSpace(ActiveSeeds[2]);
        CurrentRun = RunManager.Instance?.DebugOnlyGetState();

        // The saved streams already carry whatever the previous session reseeded
        // up through the loaded act. Treat any stitched act up to and including
        // CurrentActIndex as "reseeded", so a blank later act (e.g. continuing
        // in a stitched Act 2 before entering a blank Act 3) restores the run seed.
        RunState? loaded = CurrentRun;
        _streamsReseeded = loaded != null &&
                           HasStitchedActBefore(loaded, loaded.CurrentActIndex + 1);

        // If the record came from the old global active_run.json, make it this
        // profile's own file so future ends/deletes target the right save.
        if (_runStitches)
        {
            PersistActiveRun();
        }
    }

    /// <summary>
    /// Called just after the game has written a run-history entry. The game's
    /// history record keeps only the run seed, so copy this run's effective
    /// per-act seeds into the mod's own history store while the active record
    /// (or the player's memory of this run) is still available.
    ///
    /// A run with no per-act seed at all is not recorded: its history screen
    /// stays vanilla instead of repeating the same run seed on every act.
    /// </summary>
    internal static void RecordHistorySeeds(SerializableRun run)
    {
        if (!_enabled || run == null || !run.IsCustomGame || run.StartTime == 0)
        {
            return;
        }

        string runSeed = run.SerializableRng?.Seed ?? "";
        if (string.IsNullOrEmpty(runSeed))
        {
            return;
        }

        string[] seeds = new string[ActCount];
        bool found = false;

        // Normal run end: this session still owns the run, so the in-memory
        // snapshot is authoritative. Main-menu abandon after a restart has no
        // in-memory run; the per-profile active record still has the seeds.
        if (_runStitches &&
            string.Equals(_key, runSeed, StringComparison.Ordinal) &&
            (_startTime == 0 || run.StartTime == 0 || _startTime == run.StartTime))
        {
            Array.Copy(ActiveSeeds, seeds, ActCount);
            found = true;
        }
        else
        {
            StitchActiveRunFile? file = FindMatchingActiveRun(runSeed, run.StartTime);
            if (file != null && TryValidateRecord(file, out _))
            {
                seeds[0] = file.Act1 ?? "";
                seeds[1] = file.Act2 ?? "";
                seeds[2] = file.Act3 ?? "";
                found = true;
            }
        }

        if (!found ||
            (string.IsNullOrWhiteSpace(seeds[1]) && string.IsNullOrWhiteSpace(seeds[2])))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(seeds[0]))
        {
            seeds[0] = runSeed;
        }

        // An act without its own seed runs on the run seed (the mod restores the
        // root seed for it), so record that effective seed for every act.
        string act2 = string.IsNullOrWhiteSpace(seeds[1]) ? runSeed : seeds[1];
        string act3 = string.IsNullOrWhiteSpace(seeds[2]) ? runSeed : seeds[2];

        PersistHistorySeedsEntry(new StitchHistorySeedsEntry
        {
            StartTime = run.StartTime,
            RunSeed = runSeed,
            Act1 = seeds[0],
            Act2 = act2,
            Act3 = act3,
            RecordedAt = DateTimeOffset.Now.ToString("O")
        });

        ModLog.Info($"[StitchtheSpire2] recorded run-history seeds for start time {run.StartTime}");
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

        string runSeed = entry.RunSeed ?? "";
        seeds[0] = string.IsNullOrEmpty(entry.Act1) ? runSeed : entry.Act1;
        seeds[1] = string.IsNullOrEmpty(entry.Act2) ? runSeed : entry.Act2;
        seeds[2] = string.IsNullOrEmpty(entry.Act3) ? runSeed : entry.Act3;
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
        if (!_runStitches || !run.IsCustomGame || !IsOwnedBy(run))
        {
            ClearActiveMemory();
            return;
        }

        ClearActiveMemory();

        if (isVictory || isAbandoned)
        {
            TryDelete(ActiveRunPath);
        }
    }

    /// <summary>
    /// The main menu's Abandon Run button deletes a saved run without loading it,
    /// so RunManager.OnEnded never runs. Remove this profile's active record
    /// directly.
    /// </summary>
    public static void OnSavedRunAbandoned()
    {
        RecordIssue = "";
        ClearActiveMemory();
        TryDelete(ActiveRunPath);
    }

    /// <summary>
    /// Switching the save profile ends in-memory ownership of the old profile's
    /// run without touching either profile's file. The next save load restores
    /// from the matching active_runN.json.
    /// </summary>
    public static void OnProfileChanged(int profileId)
    {
        _profileId = Math.Max(1, profileId);
        RecordIssue = "";
        ClearActiveMemory();
    }

    private static void ClearActiveMemory()
    {
        for (int i = 0; i < ActiveSeeds.Length; i++)
        {
            ActiveSeeds[i] = "";
        }
        _key = "";
        _startTime = 0;
        _runStitches = false;
        _streamsReseeded = false;
        CurrentRun = null;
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

    /// <summary>True when any stitched act earlier than <paramref name="actIndex"/> switched the run/player streams.</summary>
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

    /// <summary>
    /// True when an earlier stitched act already moved the run/player streams off
    /// the run seed and the act about to start has no seed of its own. That act
    /// must put the streams back rather than inherit the previous act's seed.
    /// </summary>
    public static bool ShouldRestoreRunStreams(int actIndex) => actIndex > 0 && _streamsReseeded;

    /// <summary>Called by the act patch once a stitched act really reseeded the streams.</summary>
    internal static void NoteStreamsReseeded() => _streamsReseeded = true;

    /// <summary>The seed text Act N was generated from, if this run belongs to the mod.</summary>
    public static bool TryGetActSeedText(RunState run, int actIndex, out string seedText)
    {
        seedText = "";
        if (!_enabled)
        {
            return false;
        }
        if (actIndex < 0 || actIndex >= ActiveSeeds.Length)
        {
            return false;
        }
        if (!run.IsCustomGame)
        {
            return false;
        }
        if (IsMultiplayerRun())
        {
            return false;
        }
        if (!IsOwnedBy(run))
        {
            return false;
        }
        if (!_runStitches)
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

    private static bool IsOwnedBy(RunState run)
    {
        if (!run.IsCustomGame)
        {
            return false;
        }
        if (ReferenceEquals(CurrentRun, run))
        {
            return true;
        }
        // A missing start-time field leaves both sides at 0 and this falls back to
        // the seed text alone. Narrowing that out broke saves and records that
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
