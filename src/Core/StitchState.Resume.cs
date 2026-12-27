using System;
using System.Text.Json;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace StitchtheSpire2.Core;

internal enum RecordNotice
{
    None,
    Missing,
    Corrupt,
    Mismatch,
    Incompatible,
    RestoreFailed,
    WriteFailed,
    Busy,
    RecoveredMissing,
    RecoveredCorrupt
}

internal static partial class StitchState
{
    // Old records carry only the verdict and (since 1.0.3) a switch mask.
    // They cannot prove whether an optional relic install succeeded.
    private static bool ValidResults(StitchActiveRunFile file, JsonElement root, int savedAct,
        SerializableRelicGrabBag? savedBag)
    {
        bool versionOne = ModHealth.TryParseVersion(file.ModVersion ?? "", out int major,
            out int minor, out int patch) && major == 1;
        // An empty seed and a false flag are valid choices. A missing field
        // must not silently take its initializer and replace the backup.
        bool requiresInputs = versionOne && (minor > 0 || patch >= 4);
        if (versionOne && (file.Act1 != file.RunSeed ||
            !root.TryGetProperty("act2", out var act2) || act2.ValueKind != JsonValueKind.String ||
            !root.TryGetProperty("act3", out var act3) || act3.ValueKind != JsonValueKind.String))
        {
            return false;
        }
        if (requiresInputs &&
            (!root.TryGetProperty("fixed_first_act", out _) || !root.TryGetProperty("replay_trusted", out _)))
        {
            return false;
        }
        if (versionOne && minor > 0 && (file.Policy == null || file.AvoidRepeatAncients == null))
        {
            return false;
        }

        int mask = file.ReseededActs ?? 0;
        if ((mask & ~6) != 0 || (!file.ReplayTrusted && mask != 0))
        {
            return false;
        }
        if (file.Policy is { } policy && !Enum.IsDefined(policy))
        {
            return false;
        }
        bool switchedSecond = (mask & 2) != 0 && file.Act2 != file.RunSeed;
        bool switchedThird = (mask & 4) != 0 && file.Act3 != file.RunSeed;
        // Early 1.1 builds only captured a departure in Act 2. After
        // loading a direct jump to Act 3, there may be no snapshot to
        // carry back into Act 2. New writes checksum even an absent one.
        bool needsSnapshot = file.Policy == StreamPolicy.Resume && (switchedSecond || switchedThird);
        if ((file.Snapshot == null && needsSnapshot && switchedSecond && file.ProgressChecksum == null) ||
            (file.Snapshot != null && !needsSnapshot) ||
            file.Snapshot?.IsValidFor(file.RunSeed, switchedSecond || savedAct == 2 ? savedBag : null) == false)
        {
            return false;
        }
        if (file.Inputs != null && file.Inputs.Length != ActCount)
        {
            return false;
        }
        if (file.Results == null)
        {
            return file.Inputs == null && !requiresInputs &&
                ((mask & 2) == 0 || !string.IsNullOrWhiteSpace(file.Act2)) &&
                ((mask & 4) == 0 || !string.IsNullOrWhiteSpace(file.Act3));
        }
        if (file.Inputs == null || file.Results.Length != ActCount || file.Results[0] != ActOutcome.RunSeed ||
            file.ReseededActs == null)
        {
            return false;
        }

        for (int i = 1; i < ActCount; i++)
        {
            ActOutcome result = file.Results[i];
            string seed = i == 1 ? file.Act2 : file.Act3;
            bool configured = !string.IsNullOrWhiteSpace(seed);
            if (file.Inputs[i] is not string input || SeedHelper.CanonicalizeSeed(input) != seed)
            {
                return false;
            }
            if (!Enum.IsDefined(result) ||
                (configured && result == ActOutcome.RunSeed) ||
                (!configured && result is ActOutcome.Full or ActOutcome.MapOnly or
                    ActOutcome.MapOnlyRelicFallback or ActOutcome.LegacyStitched) ||
                (result == ActOutcome.RestoreFailed && (i != 2 || (mask & 2) == 0)) ||
                (configured && FollowsActSeed(result)) != ((mask & (1 << i)) != 0))
            {
                return false;
            }
        }
        return true;
    }

    private static ActOutcome[] ResultsThrough(StitchActiveRunFile file, int lastAct)
    {
        var results = new ActOutcome[ActCount];
        results[0] = ActOutcome.RunSeed;
        for (int i = 1; i < ActCount && i <= lastAct; i++)
        {
            if (file.Results != null)
            {
                results[i] = file.Results[i];
            }
            else if (string.IsNullOrWhiteSpace(i == 1 ? file.Act2 : file.Act3))
            {
                results[i] = ActOutcome.RunSeed;
            }
            else
            {
                bool switched = file.ReplayTrusted &&
                    (file.ReseededActs == null || (file.ReseededActs & (1 << i)) != 0);
                results[i] = switched ? ActOutcome.LegacyStitched : ActOutcome.MapOnly;
            }
        }
        return results;
    }

    // Singleplayer has slot zero. Player.InitializeSeed hashes the text
    // directly, even for old-format seeds. Only use this as a consistency
    // check, never to guess a seed or rewind a saved stream.
    private static bool MatchesPlayerSeed(StitchActiveRunFile file, ActOutcome[] results, int act, ulong? savedSeed)
    {
        if (act <= 0 || !savedSeed.HasValue)
        {
            return true;
        }
        int source = results[act] == ActOutcome.RestoreFailed ? act - 1 : act;
        string? target = source == 1 ? file.Act2 : file.Act3;
        string expected = FollowsActSeed(results[source]) && !string.IsNullOrWhiteSpace(target) ? target : file.RunSeed;
        return savedSeed == StringHelper.GetDeterministicHashCode(expected);
    }

    private static void RefuseRecord(RunState? run, RecordNotice notice, string reason)
    {
        SetNotice(notice, run);
        Warn($"[StitchtheSpire2] active run record refused: {reason}");
    }

    private static bool SupportsSave(SerializableRun save, bool menuHistory = false) =>
        save.IsCustomGame && SupportsMode(save.GameMode) && (menuHistory || !IsMultiplayerRun()) &&
        save.Players is not { Count: > 1 };

    // The sidecar may already contain a snapshot when the game still has
    // an Act 1 save. That snapshot will be discarded on adoption.
    private static SerializableRelicGrabBag? SavedRelicBag(SerializableRun save) =>
        save.CurrentActIndex > 0 && save.Players is { Count: 1 } ? save.Players[0].RelicGrabBag : null;

    public static void AdoptFromSave(SerializableRun save)
    {
        var run = RunManager.Instance?.DebugOnlyGetState();
        string key = save.SerializableRng?.Seed ?? "";
        long startTime = save.StartTime;
        bool knownRun = _runStitches && _mode == save.GameMode && _key == key && _startTime == startTime;
        ClearActiveMemory();
        SetNotice(RecordNotice.None);
        if (!_enabled || !SupportsSave(save) || string.IsNullOrEmpty(key) ||
            (run != null && (!Supports(run) || run.GameMode != save.GameMode)))
        {
            return;
        }

        int act = run?.CurrentActIndex ?? save.CurrentActIndex;
        ulong? playerSeed = run is { Players.Count: 1 } && act > 0
            ? run.Players[0].PlayerRng.Seed
            : act > 0 && save.Players is { Count: 1 } ? save.Players[0].Rng?.Seed : null;
        var file = FindMatchingActiveRun(key, save, act, playerSeed, out var notice);
        if (file == null)
        {
            // A regular Custom Run has no sidecar, and an unrelated record
            // may still exist after a death. Neither alone indicates loss.
            if (knownRun || notice is RecordNotice.Corrupt or RecordNotice.Busy ||
                (playerSeed.HasValue && playerSeed != StringHelper.GetDeterministicHashCode(key)))
            {
                RefuseRecord(run, notice, notice.ToString());
            }
            return;
        }
        if (!TryValidateRecord(file, out string reason))
        {
            RefuseRecord(run, RecordNotice.Incompatible, reason);
            return;
        }

        var results = ResultsThrough(file, act);
        if (act < 0 || act >= ActCount || results[act] == ActOutcome.Unplayed)
        {
            RefuseRecord(run, RecordNotice.Mismatch, "the record does not cover the current act");
            return;
        }

        if (!MatchesPlayerSeed(file, results, act, playerSeed))
        {
            RefuseRecord(run, RecordNotice.Mismatch, "saved player RNG differs from the recorded act");
            return;
        }

        ActiveSeeds[0] = key;
        ActiveSeeds[1] = file.Act2 ?? "";
        ActiveSeeds[2] = file.Act3 ?? "";
        _inputs = file.OriginalInputs();
        _key = key;
        _mode = save.GameMode;
        _startTime = startTime;
        _runStitches = true;
        CurrentRun = run;
        FixedFirstAct = file.FixedFirstAct;
        ActivePolicy = file.Policy ?? StreamPolicy.Reset;
        AvoidRepeatAncients = file.AvoidRepeatAncients ?? false;
        // The mod may have persisted a transition before the game saved it.
        // A return to Act 1 must take a fresh snapshot on the next departure.
        _results = results;
        OpeningSnapshot = (act >= 1 && UsesActSeed(1) && file.Act2 != key) ||
            (act >= 2 && UsesActSeed(2) && file.Act3 != key) ? file.Snapshot : null;
        ActRoomReplay.Restore(file.ReplayTrusted, file.ReplayTrusted
            ? "" : "the saved run failed its room replay check");
        if (notice != RecordNotice.None)
        {
            SetNotice(notice, run);
            Warn($"[StitchtheSpire2] active run record recovered from backup ({notice})");
        }
        PersistActiveRun();
    }

    // Main-menu abandon after a restart has no live run. Read the same
    // validated snapshot and cap it at the game's actual saved act.
    internal static void RecordHistorySeeds(SerializableRun run)
    {
        // CleanUp leaves the previous network service attached at the main
        // menu. Only a live session can supply a network type for this save.
        bool menu = RunManager.Instance?.DebugOnlyGetState() == null;
        if (!_enabled || run == null || !SupportsSave(run, menu) || run.StartTime == 0)
        {
            return;
        }

        string seed = run.SerializableRng?.Seed ?? "";
        if (string.IsNullOrEmpty(seed))
        {
            return;
        }

        int act = run.CurrentActIndex;
        ulong? playerSeed = run.Players is { Count: 1 } ? run.Players[0].Rng?.Seed : null;
        var file = _runStitches && _mode == run.GameMode && _key == seed &&
            (_startTime == 0 || _startTime == run.StartTime)
            ? SnapshotActiveRun() : FindMatchingActiveRun(seed, run, act, playerSeed, out _, historyOnly: true);
        if (file == null || !TryValidateRecord(file, out _) ||
            (string.IsNullOrWhiteSpace(file.Act2) && string.IsNullOrWhiteSpace(file.Act3)))
        {
            return;
        }

        var results = ResultsThrough(file, act);
        if (act < 0 || act >= ActCount || results[act] == ActOutcome.Unplayed ||
            !MatchesPlayerSeed(file, results, act, playerSeed))
        {
            return;
        }

        if (PersistHistorySeedsEntry(new StitchHistorySeedsEntry
        {
            Mode = run.GameMode,
            StartTime = run.StartTime,
            RunSeed = seed,
            Act1 = seed,
            Act2 = string.IsNullOrWhiteSpace(file.Act2) ? seed : file.Act2,
            Act3 = string.IsNullOrWhiteSpace(file.Act3) ? seed : file.Act3,
            Inputs = file.HistoryInputs(),
            Results = results,
            RecordedAt = DateTimeOffset.Now.ToString("O")
        }))
        {
            ModLog.Info($"[StitchtheSpire2] recorded run-history seeds for start time {run.StartTime}");
        }
    }
}
