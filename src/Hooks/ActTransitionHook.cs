using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Rngs;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using StitchtheSpire2.UI;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.Hooks;

/// <summary>
/// Compute the target act before switching the root and RNG streams. Install
/// the rooms as the last rollback-sensitive step, then update the optional
/// relic queue.
/// Act 1 keeps its original rooms even when a mod sends the run back there.
///
/// Rooms are not generated from a per-act stream the way the map is: vanilla
/// generates all three acts at run start from one shared up_front stream, after
/// consuming it for the relic grab bags. <see cref="ActRoomReplay"/> replays
/// that exact consumption for the act's seed, so events, encounters, boss and
/// Ancient match a real run of that seed instead of an unrelated fresh roll.
///
/// The relic grab bag is the same problem one layer down: shops and relic rewards
/// pull from one run-long queue, so an act that only reseeds the Shops stream
/// keeps selling the previous act's leftovers. <see cref="RelicBagStitch"/>
/// installs the queue the replay captured for the act's seed.
///
/// This stays a prefix on SetActInternal because the root seed must be switched
/// before GenerateMap runs; the official BeforeActEntered hook fires after it.
/// </summary>
internal sealed class ActTransitionHook : ModHook
{
    public override string Component => "act transition";

    protected override IEnumerable<HookBinding> CreateBindings()
    {
        yield return new HookBinding
        {
            Id = "RunManager.SetActInternal",
            PatchType = typeof(ActTransitionHook),
            Critical = true,
            ResolveTarget = () => HookPatch.Find(
                typeof(RunManager),
                "SetActInternal",
                typeof(int)),
            Apply = HookPatch.Prefix(typeof(ActTransitionHook), nameof(BeforeSetAct))
        };
    }

    private static void BeforeSetAct(RunManager __instance, int __0)
    {
        int actIndex = __0;
        if (actIndex < 0)
        {
            return;
        }

        RunState? run = __instance.DebugOnlyGetState();
        if (run == null || !StitchState.IsStitchedRun(run) || actIndex >= run.Acts.Count ||
            actIndex >= StitchState.ActCount)
        {
            return;
        }

        // SetActInternal writes CurrentActIndex after this prefix. On load
        // the index already points at the saved act.
        int current = run.CurrentActIndex;
        bool backward = actIndex < current && current < StitchState.ActCount &&
            StitchState.ResultFor(current) != ActOutcome.Unplayed;
        if (backward)
        {
            StitchState.RememberBeforeBacktrack(current);
            if (StitchState.ResultFor(actIndex) != ActOutcome.Unplayed)
            {
                Backtrack(run, current, actIndex);
                SeedDisplay.ShowActSeed(run, actIndex);
                return;
            }
        }

        // A reload or duplicate callback must not rewind a played act.
        if (StitchState.ResultFor(actIndex) != ActOutcome.Unplayed)
        {
            return;
        }
        if (current == 1 && actIndex == 2)
        {
            StitchState.RememberSecondDeparture(run);
        }

        // After 1 -> 3, the first visit to Act 2 starts from Act 3's live streams.
        int previous = backward ? current : actIndex - 1;
        bool configured = StitchState.TryGetActSeedText(run, actIndex, out string seed);
        string opening = run.Rng.StringSeed;
        bool keepOpeningRooms = !configured || (seed == opening && StitchState.ActivePolicy != StreamPolicy.Reset);
        bool installed = false;
        bool relicFallback = false;
        bool restoreFailed = false;
        if (ActRoomReplay.Trusted && !keepOpeningRooms)
        {
            ModLog.Info($"[StitchtheSpire2] stitching act {actIndex + 1} from {seed}");
            ActRoomReplayResult? replay = ActRoomReplay.TryCompute(run, actIndex, seed);
            if (replay != null && TryUseTarget(run, previous, actIndex, seed, replay, out relicFallback))
            {
                installed = true;
                ModLog.Info($"[StitchtheSpire2] act {actIndex + 1} rooms ready " +
                    $"(boss {replay.Rooms.Boss.Id}, ancient " +
                    $"{(replay.Rooms.HasAncient ? replay.Rooms.Ancient.Id.ToString() : "none")})");
            }
            else
            {
                ModLog.Warn($"[StitchtheSpire2] act {actIndex + 1}: room replay failed (map-only stitching)");
            }
        }

        if (ModHealth.Usable && backward)
        {
            if (installed)
            {
                FinishBacktrack(run, actIndex, null);
            }
            else
            {
                relicFallback = Backtrack(run, current, actIndex);
            }
        }
        else if (ModHealth.Usable && !installed && StitchState.ShouldRestoreRunStreams(actIndex))
        {
            RunSeedSnapshot? snapshot = StitchState.OpeningSnapshot;
            restoreFailed = !TrySwitch(run, actIndex, opening, null, snapshot);
            if (!restoreFailed)
            {
                relicFallback = !InstallRelicQueue(run, actIndex, opening, snapshot: snapshot);
            }
        }

        if (ModHealth.Usable)
        {
            if (keepOpeningRooms && ActRoomReplay.Trusted && !restoreFailed)
            {
                // An explicit repeat of the opening seed and a blank act use
                // the same rooms, but retain distinct inputs and outcomes.
                installed = configured;
                if (StitchState.AvoidRepeatAncients)
                {
                    AncientSelection.AvoidRepeat(run, actIndex, opening, null);
                }
            }
            StitchState.RecordTransition(actIndex, installed, relicFallback, restoreFailed);
        }
        SeedDisplay.ShowActSeed(run, actIndex);
    }

    private static bool Backtrack(RunState run, int current, int target)
    {
        // The previous visit's rooms are still installed. A map-only act
        // uses the opening streams even if the map has its own seed.
        string previous = StitchState.StreamSeedFor(current);
        string seed = StitchState.StreamSeedFor(target);
        bool reset = StitchState.ActivePolicy == StreamPolicy.Reset &&
            (StitchState.UsesActSeed(current) || StitchState.UsesActSeed(target));
        if (previous == seed && !reset)
        {
            FinishBacktrack(run, target, null);
            return false;
        }

        // A/B/A may already have advanced past the original A snapshot.
        // Save its latest position for the next trip from B to A.
        if (target == 1 && previous == run.Rng.StringSeed && StitchState.OpeningSnapshot != null)
        {
            try
            {
                StitchState.OpeningSnapshot = RunSeedSnapshot.Capture(run);
            }
            catch (Exception e)
            {
                ModLog.Warn($"[StitchtheSpire2] keeping the previous opening snapshot: {e.Message}");
            }
        }

        var snapshot = seed == run.Rng.StringSeed ? StitchState.OpeningSnapshot : null;
        if (!TrySwitch(run, target, seed, null, snapshot, previous))
        {
            // There is no outcome for retaining a later act's streams in
            // Act 1 or 2. Retry a failed snapshot with fresh target streams.
            if (!ModHealth.Usable) return false;
            if (snapshot == null || !TrySwitch(run, target, seed, null, null, previous))
            {
                StitchState.FailStitching($"could not restore act {target + 1} streams");
                return false;
            }
            snapshot = null;
        }
        bool fallback = !InstallRelicQueue(run, target, seed, snapshot: snapshot);
        FinishBacktrack(run, target, fallback);
        return fallback;
    }

    private static void FinishBacktrack(RunState run, int target, bool? relicFallback)
    {
        // Saves include the rooms of every act. Put the opening rooms back
        // before marking later acts unplayed, so a failed replay on the next
        // visit can safely fall back to the opening seed.
        // Work backwards while the earlier Ancients are still installed.
        for (int i = Math.Min(StitchState.ActCount, run.Acts.Count) - 1; i > target; i--)
        {
            if (StitchState.UsesActSeed(i) && StitchState.StreamSeedFor(i) != run.Rng.StringSeed)
            {
                if (!ActRoomReplay.TryInstall(run, i, run.Rng.StringSeed, out string reason))
                {
                    ModLog.Warn($"[StitchtheSpire2] keeping existing act {i + 1} rooms after backtrack: {reason}");
                }
            }
            else if (StitchState.AvoidRepeatAncients && StitchState.ResultFor(i) != ActOutcome.Unplayed)
            {
                AncientSelection.RestoreOpening(run, i);
            }
        }
        StitchState.RecordBacktrack(target, relicFallback);
    }

    private static bool TryUseTarget(RunState run, int previous, int actIndex, string seed,
        ActRoomReplayResult replay, out bool relicFallback)
    {
        relicFallback = false;
        if (StitchState.AvoidRepeatAncients)
        {
            AncientSelection.AvoidRepeat(run, actIndex, seed, replay);
        }

        // In A/B/B the live Act 3 rooms are still A's. Install B's rooms,
        // leaving all counters, odds and remaining relic queues untouched.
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
        if (StitchState.ActivePolicy == StreamPolicy.Resume && previousSeed == run.Rng.StringSeed)
        {
            try
            {
                opening = RunSeedSnapshot.Capture(run);
            }
            catch (Exception e)
            {
                ModLog.Warn($"[StitchtheSpire2] cannot snapshot the opening streams: {e.Message}");
                return false;
            }
        }
        if (!TrySwitch(run, actIndex, seed, replay, previousSeed: previousSeed))
        {
            return false;
        }
        if (opening != null)
        {
            StitchState.OpeningSnapshot = opening;
        }
        relicFallback = !InstallRelicQueue(run, actIndex, seed, replay);
        return true;
    }

    private static bool TrySwitch(RunState run, int actIndex, string seed, ActRoomReplayResult? replay,
        RunSeedSnapshot? snapshot = null, string? previousSeed = null)
    {
        ulong previousRoot = run.Rng.Seed;
        previousSeed ??= StitchState.StreamSeedFor(actIndex - 1);
        var streams = run.Rng.ToSerializable();
        var players = run.Players.Select(p => (Player: p, Rng: p.PlayerRng.ToSerializable(),
            Odds: p.PlayerOdds.ToSerializable())).ToArray();

        ulong root = StitchState.RootSeedFor(seed);
        if (root != previousRoot && !StitchState.SetRootSeed(run.Rng, root))
        {
            return false;
        }

        try
        {
            if (snapshot == null)
            {
                ReseedStreams(run, root, seed);
            }
            else
            {
                snapshot.Restore(run);
            }
            if (replay != null && !ActRoomReplay.InstallComputed(run, actIndex, replay, out string reason))
            {
                throw new InvalidOperationException(reason);
            }
            ModLog.Info($"[StitchtheSpire2] act {actIndex + 1} root seed -> {seed}");
            return true;
        }
        catch (Exception e)
        {
            StitchState.SetRootSeed(run.Rng, previousRoot);
            run.Rng.LoadFromSerializable(streams);
            foreach (var saved in players)
            {
                saved.Player.InitializeSeed(previousSeed);
                saved.Player.PlayerRng.LoadFromSerializable(saved.Rng);
                saved.Player.PlayerOdds.LoadFromSerializable(saved.Odds);
            }
            ModLog.Warn($"[StitchtheSpire2] act {actIndex + 1} switch rolled back: {e.Message}");
            return false;
        }
    }

    /// <summary>
    /// Points the players' relic queues at the act's seed. <paramref name="replay"/>
    /// is the one the room install already computed; the blank-act path computes
    /// it for the run seed instead.
    /// </summary>
    private static bool InstallRelicQueue(
        RunState run,
        int actIndex,
        string seedText,
        ActRoomReplayResult? replay = null,
        RunSeedSnapshot? snapshot = null)
    {
        int installed;
        string reason;
        if (snapshot != null)
        {
            installed = snapshot.RestoreRelicOrder(run, out reason);
        }
        else
        {
            replay ??= ActRoomReplay.TryCompute(run, actIndex, seedText);
            if (replay == null)
            {
                ModLog.Warn(
                    $"[StitchtheSpire2] act {actIndex + 1}: no relic queue replay for {seedText}; " +
                    "shops and relic rewards keep the previous queue");
                return false;
            }
            installed = RelicBagStitch.TryInstall(run, replay, out reason);
        }
        if (installed < 0)
        {
            ModLog.Warn(
                $"[StitchtheSpire2] act {actIndex + 1}: keeping previous relic queue ({reason})");
            return false;
        }

        ModLog.Info($"[StitchtheSpire2] act {actIndex + 1} relic queue -> {seedText} ({installed} relics)");
        return true;
    }

    private static void ReseedStreams(RunState run, ulong rootSeed, string seedText)
    {
        // Reseed run streams in place so anything holding a reference keeps working.
        foreach (RunRngType type in Enum.GetValues<RunRngType>())
        {
            string name = StringHelper.SnakeCase(type.ToString());
            Rng fresh = new Rng(rootSeed, name);
            run.Rng.GetRng(type).LoadFromSerializable(fresh.ToSerializable());
        }

        // Player-level streams: rewards, shops, transformations.
        foreach (Player player in run.Players)
        {
            // InitializeSeed also constructs new odds bound to the new RNGs.
            // Carry forward the accumulated rarity and potion adjustments.
            var odds = player.PlayerOdds.ToSerializable();
            player.InitializeSeed(seedText);
            player.PlayerOdds.LoadFromSerializable(odds);
        }
    }
}
