using System;
using System.Linq;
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
    UnexpectedAct,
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
    private static bool ValidResults(StitchActiveRunFile file, JsonElement root)
    {
        var version = ModHealth.ParseVersion(file.ModVersion);
        bool versionOne = version is { Major: 1 };
        bool Since(int minor, int patch) => version is { Major: 1 } &&
            (version.Minor > minor || version.Minor == minor && version.Build >= patch);
        bool requiresInputs = Since(0, 4);
        bool requiresChecksums = file.RunId != null || Since(1, 1);

        // Missing fields must not silently replace a backup with default values.
        if (versionOne && (file.Act1 != file.RunSeed ||
            !root.TryGetProperty("act2", out var act2) || act2.ValueKind != JsonValueKind.String ||
            !root.TryGetProperty("act3", out var act3) || act3.ValueKind != JsonValueKind.String)) return false;
        if (requiresInputs &&
            (!root.TryGetProperty("fixed_first_act", out _) || !root.TryGetProperty("replay_trusted", out _))) return false;
        if (Since(1, 0) && (file.Policy == null || file.AvoidRepeatAncients == null)) return false;
        if (file.RunId == Guid.Empty || requiresChecksums &&
            (file.PlanChecksum == null || file.ProgressChecksum == null)) return false;

        int mask = file.ReseededActs ?? 0;
        if ((mask & ~6) != 0 || (!file.ReplayTrusted && mask != 0) ||
            file.Policy is { } policy && !Enum.IsDefined(policy) || !ValidSnapshot(file, mask, file.Snapshot)) return false;
        if (file.Results == null)
        {
            return file.Inputs == null && !requiresInputs &&
                ((mask & 2) == 0 || !string.IsNullOrWhiteSpace(file.Act2)) &&
                ((mask & 4) == 0 || !string.IsNullOrWhiteSpace(file.Act3));
        }
        if (file.Inputs is not { Length: ActCount } || file.Results.Length != ActCount ||
            file.Results[0] != ActOutcome.RunSeed || file.ReseededActs == null)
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

    private static bool ValidSnapshot(StitchActiveRunFile file, int mask, RunSeedSnapshot? snapshot,
        SavedProgress? save = null)
    {
        bool switchedSecond = (mask & 2) != 0 && file.Act2 != file.RunSeed;
        bool switchedThird = (mask & 4) != 0 && file.Act3 != file.RunSeed;
        bool needsSnapshot = file.Policy == StreamPolicy.Resume && (switchedSecond || switchedThird);
        return snapshot == null
            ? !needsSnapshot || !switchedSecond || (save == null && file.ProgressChecksum != null)
            : needsSnapshot && snapshot.IsValidFor(file.RunSeed, switchedSecond || save?.Act == 2 ? save?.Bag : null);
    }

    // Before 1.0.4 the record had only the replay verdict and, from
    // 1.0.3, a switch mask. Compare it with upgraded copies in the same form.
    private static ActOutcome[] LegacyResults(StitchActiveRunFile file, int act)
    {
        var results = new ActOutcome[ActCount];
        results[0] = ActOutcome.RunSeed;
        for (int i = 1; i <= act; i++)
        {
            bool switched = file.ReplayTrusted &&
                (file.ReseededActs == null || (file.ReseededActs & (1 << i)) != 0);
            results[i] = string.IsNullOrWhiteSpace(i == 1 ? file.Act2 : file.Act3)
                ? ActOutcome.RunSeed : switched ? ActOutcome.LegacyStitched : ActOutcome.MapOnly;
        }
        return results;
    }

    // Singleplayer has slot zero. Player.InitializeSeed hashes the text
    // directly, even for old-format seeds. Only use this as a consistency
    // check, never to guess a seed or rewind a saved stream.
    private static bool MatchesPlayerSeed(StitchActiveRunFile file, ActOutcome[] results, int act, ulong savedSeed)
    {
        if (act == 0) return savedSeed == StringHelper.GetDeterministicHashCode(file.RunSeed);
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

    private static bool SupportsSave(SerializableRun save, bool menuHistory = false)
    {
        if (!save.IsCustomGame || !SupportsMode(save.GameMode) || (!menuHistory && IsMultiplayerRun()) ||
            save.Players is not [{ Rng: not null, RelicGrabBag.RelicIdLists: { } lists }]) return false;
        // The menu can supply a partially decoded save. Never treat a broken
        // list as an empty one when deciding which run it can remove.
        return save.MapPointHistory != null &&
            save.MapPointHistory.All(rooms => rooms != null && rooms.All(room => room != null)) &&
            lists.Values.All(ids => ids != null && ids.All(id => id != null));
    }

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

        int act = save.CurrentActIndex;
        ulong playerSeed = save.Players[0].Rng.Seed;
        if (run != null)
        {
            long loadedStart = ReadStartTime();
            if (run.Rng.StringSeed != key || run.CurrentActIndex != act ||
                (loadedStart > 0 && startTime > 0 && loadedStart != startTime) ||
                (run.Players is [var player] && player.PlayerRng.Seed != playerSeed))
            {
                RefuseRecord(run, RecordNotice.Mismatch, "the loaded run differs from the selected save");
                return;
            }
        }
        var file = FindMatchingActiveRun(key, save, out var notice, out bool progressConflict);
        if (file == null)
        {
            // A regular Custom Run has no sidecar, and an unrelated record
            // may still exist after a death. Neither alone indicates loss.
            if (knownRun || progressConflict || notice is RecordNotice.Corrupt or RecordNotice.Busy ||
                playerSeed != StringHelper.GetDeterministicHashCode(key))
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

        if (file.Results is not { } results || act is < 0 or >= ActCount)
        {
            RefuseRecord(run, RecordNotice.Mismatch, "the record does not match the saved act and player RNG");
            return;
        }

        ActiveSeeds[0] = key;
        ActiveSeeds[1] = file.Act2 ?? "";
        ActiveSeeds[2] = file.Act3 ?? "";
        _inputs = file.OriginalInputs();
        _key = key;
        _mode = save.GameMode;
        _startTime = startTime;
        _runId = file.RunId;
        _runStitches = true;
        CurrentRun = run;
        FixedFirstAct = file.FixedFirstAct;
        ActivePolicy = file.Policy ?? StreamPolicy.Reset;
        AvoidRepeatAncients = file.AvoidRepeatAncients ?? false;
        // The mod may have persisted a transition before the game saved it.
        // A return to Act 1 must take a fresh snapshot on the next departure.
        _results = results;
        OpeningSnapshot = file.SuspendedOpening;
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
        if (!_enabled || run == null || IsStoppedRun(run) || !SupportsSave(run, menu) || run.StartTime == 0)
        {
            return;
        }

        string seed = run.SerializableRng?.Seed ?? "";
        if (string.IsNullOrEmpty(seed)) return;

        int act = run.CurrentActIndex;
        StitchActiveRunFile? file;
        if (MenuSelections.TryGetValue(run, out var selection))
        {
            if (!selection.Files.IsProfile(ActiveRunPath) || selection.Owner.Seed != seed ||
                selection.Owner.StartTime != run.StartTime || selection.Owner.Mode != run.GameMode ||
                selection.Progress.Act != act) return;
            file = selection.History;
        }
        else file = _runStitches && _mode == run.GameMode && _key == seed &&
            (_startTime == 0 || _startTime == run.StartTime)
            ? MatchingLiveProgress(SavedProgress.From(run))
            : FindMatchingActiveRun(seed, run, out _, out _, historyOnly: true);
        if (file == null || !TryValidateRecord(file, out _) ||
            (string.IsNullOrWhiteSpace(file.Act2) && string.IsNullOrWhiteSpace(file.Act3)) ||
            file.Results is not { } results || act is < 0 or >= ActCount ||
            !MatchesPlayerSeed(file, results, act, run.Players[0].Rng.Seed)) return;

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
