using System;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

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
    RecoveredMissing,
    RecoveredCorrupt
}

internal static partial class StitchState
{
    // Old records carry only the verdict and (since 1.0.3) a switch mask.
    // They cannot prove whether an optional relic install succeeded.
    private static bool ValidResults(StitchActiveRunFile file)
    {
        bool currentLine = ModHealth.TryParseVersion(file.ModVersion ?? "", out int major,
            out int minor, out int patch) && major == 1 && minor == 0;
        if (currentLine && patch >= 5 && file.Mode == null)
        {
            return false;
        }

        int mask = file.ReseededActs ?? 0;
        if ((mask & ~6) != 0 || (!file.ReplayTrusted && mask != 0))
        {
            return false;
        }
        if (file.Inputs != null && file.Inputs.Length != ActCount)
        {
            return false;
        }
        if (file.Results == null)
        {
            bool requiresResults = currentLine && patch >= 4;
            return file.Inputs == null && !requiresResults &&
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
            bool configured = !string.IsNullOrWhiteSpace(i == 1 ? file.Act2 : file.Act3);
            if (!Enum.IsDefined(result) ||
                (configured && result == ActOutcome.RunSeed) ||
                (!configured && result is ActOutcome.Full or ActOutcome.MapOnly or
                    ActOutcome.MapOnlyRelicFallback or ActOutcome.LegacyStitched) ||
                (result == ActOutcome.RestoreFailed && (i != 2 || (mask & 2) == 0)) ||
                (configured && Switched(result)) != ((mask & (1 << i)) != 0))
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
        string expected = Switched(results[source]) && !string.IsNullOrWhiteSpace(target) ? target : file.RunSeed;
        return savedSeed == StringHelper.GetDeterministicHashCode(expected);
    }

    private static void RefuseRecord(RunState? run, RecordNotice notice, string reason)
    {
        SetNotice(notice, run);
        Warn($"[StitchtheSpire2] active run record refused: {reason}");
    }

    private static bool SupportsSave(SerializableRun save) =>
        save.IsCustomGame && SupportsMode(save.GameMode) && !IsMultiplayerRun() &&
        save.Players is not { Count: > 1 };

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

        ulong? playerSeed = run is { CurrentActIndex: > 0, Players.Count: 1 }
            ? run.Players[0].PlayerRng.Seed : null;
        var file = FindMatchingActiveRun(key, startTime, save.GameMode, out var notice);
        if (file == null)
        {
            // A regular Custom Run has no sidecar, and an unrelated record
            // may still exist after a death. Neither alone indicates loss.
            if (knownRun || notice == RecordNotice.Corrupt ||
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

        int act = run?.CurrentActIndex ?? 0;
        var results = ResultsThrough(file, run == null ? ActCount - 1 : act);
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
        _results = results;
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
        if (!_enabled || run == null || !SupportsSave(run) || run.StartTime == 0)
        {
            return;
        }

        string seed = run.SerializableRng?.Seed ?? "";
        if (string.IsNullOrEmpty(seed))
        {
            return;
        }

        var file = _runStitches && _mode == run.GameMode && _key == seed &&
            (_startTime == 0 || _startTime == run.StartTime)
            ? SnapshotActiveRun() : FindMatchingActiveRun(seed, run.StartTime, run.GameMode, out _);
        if (file == null || !TryValidateRecord(file, out _) ||
            (string.IsNullOrWhiteSpace(file.Act2) && string.IsNullOrWhiteSpace(file.Act3)))
        {
            return;
        }

        int act = run.CurrentActIndex;
        var results = ResultsThrough(file, act);
        ulong? playerSeed = run.Players is { Count: 1 } ? run.Players[0].Rng?.Seed : null;
        if (act < 0 || act >= ActCount || results[act] == ActOutcome.Unplayed ||
            !MatchesPlayerSeed(file, results, act, playerSeed))
        {
            return;
        }

        PersistHistorySeedsEntry(new StitchHistorySeedsEntry
        {
            Mode = run.GameMode,
            StartTime = run.StartTime,
            RunSeed = seed,
            Act1 = seed,
            Act2 = string.IsNullOrWhiteSpace(file.Act2) ? seed : file.Act2,
            Act3 = string.IsNullOrWhiteSpace(file.Act3) ? seed : file.Act3,
            Inputs = file.OriginalInputs(),
            Results = results,
            RecordedAt = DateTimeOffset.Now.ToString("O")
        });
        ModLog.Info($"[StitchtheSpire2] recorded run-history seeds for start time {run.StartTime}");
    }
}
