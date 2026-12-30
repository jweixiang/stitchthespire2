using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Rngs;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using StitchtheSpire2.UI;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.Hooks;

// The prefix runs before GenerateMap. Switch the root, streams and rooms
// together. Relic installation can fail independently after that switch.
internal static class ActTransitionHook
{
    private static readonly PropertyInfo? PlayerRng = typeof(Player).GetProperty(nameof(Player.PlayerRng));
    private static readonly PropertyInfo? PlayerOdds = typeof(Player).GetProperty(nameof(Player.PlayerOdds));

    internal static IEnumerable<HookBinding> Bindings()
    {
        yield return new("RunManager.SetActInternal", critical: true,
            static () => AccessTools.Method(typeof(RunManager), "SetActInternal", [typeof(int)]),
            prefix: static () => BeforeSetAct);
    }

    private static void BeforeSetAct(RunManager __instance, int __0)
    {
        int actIndex = __0;
        var run = __instance.DebugOnlyGetState();
        if (run?.Players is not { Count: 1 } || !StitchState.IsStitchedRun(run) ||
            actIndex == run.CurrentActIndex) return;

        if (actIndex is <= 0 or >= StitchState.ActCount || actIndex >= run.Acts.Count ||
            actIndex != run.CurrentActIndex + 1 || StitchState.ResultFor(actIndex - 1) == ActOutcome.Unplayed)
        {
            StitchState.StopForUnexpectedAct(run, actIndex);
            SeedDisplay.ShowActSeed(run, actIndex);
            return;
        }

        // A second prefix can run before the game updates CurrentActIndex.
        if (StitchState.ResultFor(actIndex) != ActOutcome.Unplayed) return;
        StitchState.RememberDeparture(run, actIndex);
        EnterNextAct(run, actIndex);
        SeedDisplay.ShowActSeed(run, actIndex);
    }

    private static void EnterNextAct(RunState run, int actIndex)
    {
        bool configured = StitchState.TryGetActSeedText(run, actIndex, out string seed);
        string opening = run.Rng.StringSeed;
        bool reuseRooms = !configured || (seed == opening && StitchState.ActivePolicy != StreamPolicy.Reset);
        bool relicFallback = false;
        bool restoreFailed = false;
        bool installed = ActRoomReplay.Trusted && !reuseRooms &&
            TryUseTarget(run, actIndex, seed, out relicFallback);
        if (!ModHealth.Usable) return;

        if (!installed && StitchState.ShouldRestoreRunStreams(actIndex))
        {
            restoreFailed = !TrySwitch(run, actIndex, opening,
                out relicFallback, snapshot: StitchState.OpeningSnapshot);
        }

        if (!ModHealth.Usable) return;
        if (!installed && ActRoomReplay.Trusted && !restoreFailed)
        {
            // A failed replay also leaves the opening rooms in play.
            // Only an intentional repeat counts as a successful switch.
            installed = reuseRooms && configured;
            if (StitchState.AvoidRepeatAncients) AncientSelection.AvoidRepeat(run, actIndex, opening, null);
        }
        StitchState.RecordTransition(actIndex, installed, relicFallback, restoreFailed);
    }

    private static RunSeedSnapshot? TryCapture(RunState run)
    {
        try { return RunSeedSnapshot.Capture(run); }
        catch (Exception e)
        {
            ModLog.Warn($"[StitchtheSpire2] cannot snapshot the opening streams: {e.Message}");
            return null;
        }
    }

    private static bool TryUseTarget(RunState run, int actIndex, string seed, out bool relicFallback)
    {
        relicFallback = false;
        var replay = ActRoomReplay.TryCompute(run, actIndex, seed);
        if (replay == null) return false;
        if (StitchState.AvoidRepeatAncients) AncientSelection.AvoidRepeat(run, actIndex, seed, replay);

        // In A/B/B the live Act 3 rooms are still A's. Install B's rooms,
        // leaving all counters, odds and remaining relic queues untouched.
        int previous = actIndex - 1;
        string previousSeed = StitchState.StreamSeedFor(previous);
        if (StitchState.ActivePolicy != StreamPolicy.Reset && seed == previousSeed)
        {
            if (!ActRoomReplay.InstallComputed(run, actIndex, replay, out string reason))
            {
                ModLog.Warn($"[StitchtheSpire2] could not install act {actIndex + 1}: {reason}");
                return false;
            }
            relicFallback = StitchState.ResultFor(previous) == ActOutcome.RelicFallback;
            ModLog.Info($"[StitchtheSpire2] act {actIndex + 1} continues streams from {seed}");
            return true;
        }

        RunSeedSnapshot? opening = null;
        // Only a switch in Act 2 can be followed by a return to the opening seed.
        if (actIndex == 1 && StitchState.ActivePolicy == StreamPolicy.Resume)
        {
            opening = TryCapture(run);
            if (opening == null) return false;
        }
        if (!TrySwitch(run, actIndex, seed, out relicFallback, replay)) return false;
        if (opening != null) StitchState.OpeningSnapshot = opening;
        return true;
    }

    private static bool TrySwitch(RunState run, int actIndex, string seed, out bool relicFallback,
        ActRoomReplayResult? replay = null, RunSeedSnapshot? snapshot = null)
    {
        relicFallback = false;
        // InitializeSeed replaces both objects. Keep the original pair so a
        // failed initializer never has to run again during rollback.
        if (PlayerRng?.CanWrite != true || PlayerOdds?.CanWrite != true)
        {
            ModLog.Warn("[StitchtheSpire2] cannot safely roll back player streams and odds");
            return false;
        }
        var player = run.Players[0];
        var playerStreams = player.PlayerRng;
        var odds = player.PlayerOdds;
        var streams = run.Rng.ToSerializable();
        ulong previousRoot = run.Rng.Seed;
        ulong root = StitchState.RootSeedFor(seed);
        if (root != previousRoot && !StitchState.SetRootSeed(run.Rng, root)) return false;

        try
        {
            if (snapshot != null) snapshot.Restore(run);
            else
            {
                // Preserve references to named streams and accumulated player odds.
                foreach (RunRngType type in Enum.GetValues<RunRngType>())
                {
                    var fresh = new Rng(root, StringHelper.SnakeCase(type.ToString()));
                    run.Rng.GetRng(type).LoadFromSerializable(fresh.ToSerializable());
                }
                player.InitializeSeed(seed);
            }
            // A prefix can skip InitializeSeed even on a same-seed reset.
            // The player hashes the full text, including any "old" prefix.
            if (ReferenceEquals(player.PlayerRng, playerStreams) || ReferenceEquals(player.PlayerOdds, odds) ||
                player.PlayerRng.Seed != StringHelper.GetDeterministicHashCode(seed))
                throw new InvalidOperationException("InitializeSeed did not install the requested player streams and odds");
            if (snapshot == null) player.PlayerOdds.LoadFromSerializable(odds.ToSerializable());
            if (replay != null && !ActRoomReplay.InstallComputed(run, actIndex, replay, out string reason))
                throw new InvalidOperationException(reason);
        }
        catch (Exception e)
        {
            StitchState.SetRootSeed(run.Rng, previousRoot);
            try
            {
                PlayerRng.SetValue(player, playerStreams);
                PlayerOdds.SetValue(player, odds);
                run.Rng.LoadFromSerializable(streams);
                ModLog.Warn($"[StitchtheSpire2] act {actIndex + 1} switch rolled back: {e.Message}");
            }
            catch (Exception rollback)
            {
                StitchState.FailStitching($"act {actIndex + 1} rollback failed: {rollback.Message}");
            }
            return false;
        }

        ModLog.Info($"[StitchtheSpire2] act {actIndex + 1} root seed -> {seed}");
        relicFallback = !InstallRelicQueue(run, actIndex, seed, replay, snapshot);
        return true;
    }

    private static bool InstallRelicQueue(RunState run, int actIndex, string seedText,
        ActRoomReplayResult? replay, RunSeedSnapshot? snapshot)
    {
        string reason = $"no relic queue replay for {seedText}";
        int installed;
        if (snapshot != null) installed = snapshot.RestoreRelicOrder(run, out reason);
        else if ((replay ?? ActRoomReplay.TryCompute(run, actIndex, seedText)) is { } target)
            installed = RelicBagStitch.TryInstall(run, target, out reason);
        else installed = -1;

        if (installed < 0)
        {
            ModLog.Warn(
                $"[StitchtheSpire2] act {actIndex + 1}: keeping previous relic queue ({reason})");
            return false;
        }

        ModLog.Info($"[StitchtheSpire2] act {actIndex + 1} relic queue -> {seedText} ({installed} relics)");
        return true;
    }
}
