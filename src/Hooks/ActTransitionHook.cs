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
/// Act 0 is skipped so Act 1 keeps the vanilla (seed 1) generation.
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
        if (actIndex <= 0)
        {
            return;
        }

        RunState? run = __instance.DebugOnlyGetState();
        if (run == null || !StitchState.IsStitchedRun(run) || actIndex >= run.Acts.Count ||
            actIndex >= StitchState.ActCount)
        {
            return;
        }

        bool stitched = StitchState.TryGetActSeedText(run, actIndex, out string seed);
        bool restore = StitchState.ShouldRestoreRunStreams(actIndex);
        bool installed = false;
        bool relicFallback = false;
        bool restoreFailed = false;
        if (stitched && ActRoomReplay.Trusted)
        {
            ModLog.Info($"[StitchtheSpire2] stitching act {actIndex + 1} from {seed}");
            // Compute on clones before changing any live seed, stream or room.
            ActRoomReplayResult? replay = ActRoomReplay.TryCompute(run, actIndex, seed);
            if (replay != null && TrySwitch(run, actIndex, seed, replay))
            {
                installed = true;
                relicFallback = !InstallRelicQueue(run, actIndex, seed, replay);
                ModLog.Info($"[StitchtheSpire2] act {actIndex + 1} rooms ready " +
                    $"(boss {replay.Rooms.Boss.Id}, ancient " +
                    $"{(replay.Rooms.HasAncient ? replay.Rooms.Ancient.Id.ToString() : "none")})");
            }
            else
            {
                ModLog.Warn($"[StitchtheSpire2] act {actIndex + 1}: room replay failed (map-only stitching)");
            }
        }

        // An unsuccessful Act 3 following a successful Act 2 needs the same
        // return to the run seed as a blank Act 3. Never rewind untouched RNGs.
        if (ModHealth.Usable && !installed && restore)
        {
            restoreFailed = !TrySwitch(run, actIndex, run.Rng.StringSeed, null);
            if (!restoreFailed)
            {
                relicFallback = !InstallRelicQueue(run, actIndex, run.Rng.StringSeed);
            }
        }

        if (ModHealth.Usable)
        {
            StitchState.RecordTransition(actIndex, installed, relicFallback, restoreFailed);
        }
        SeedDisplay.ShowActSeed(run, actIndex);
    }

    private static bool TrySwitch(RunState run, int actIndex, string seed, ActRoomReplayResult? replay)
    {
        ulong previousRoot = run.Rng.Seed;
        string previousSeed = StitchState.ShouldRestoreRunStreams(actIndex)
            ? StitchState.ActiveSeeds[actIndex - 1]
            : run.Rng.StringSeed;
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
            ReseedStreams(run, root, seed);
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
        ActRoomReplayResult? replay = null)
    {
        replay ??= ActRoomReplay.TryCompute(run, actIndex, seedText);
        if (replay == null)
        {
            ModLog.Warn(
                $"[StitchtheSpire2] act {actIndex + 1}: no relic queue replay for {seedText}; " +
                "shops and relic rewards keep the previous queue");
            return false;
        }

        int installed = RelicBagStitch.TryInstall(run, replay, out string reason);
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
