using System;
using System.Collections.Generic;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Rngs;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using StitchtheSpire2.UI;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.Hooks;

/// <summary>
/// Act transition: install the target act's rooms as a real run of that act's
/// seed would have generated them, install that seed's relic queue, then reseed
/// the 12 run-level streams plus every player's stream set.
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
        if (run == null || !run.IsCustomGame)
        {
            return;
        }

        bool stitched = StitchState.TryGetActSeedText(run, actIndex, out string actSeedText);

        // Refresh the readout for every custom run, not just stitched acts: an act
        // without its own seed uses the run seed, so Act 3 must not keep showing
        // the seed that Act 2 was stitched from.
        SeedDisplay.ShowActSeed(run, actIndex);

        // The root seed is read directly by encounter monster generation, event
        // outcomes and monster AI. Point it at this act's seed (or back at the
        // run seed for an act that is not stitched), so those follow the act too.
        if (StitchState.ApplyRootSeed(run, actIndex))
        {
            ModLog.Info(
                $"[StitchtheSpire2] act {actIndex + 1} root seed -> " +
                (stitched ? actSeedText : run.Rng.StringSeed));
        }

        // A root-seed failure disables stitching for the session (see
        // StitchState.FailStitching); do not install rooms for an act whose root
        // seed could not be switched, or the act ends up half-stitched.
        if (!ModHealth.Usable)
        {
            return;
        }

        if (!stitched)
        {
            // A blank act after a stitched one must not keep that act's stream
            // seeds: put the run/player streams back on the run seed. The flag is
            // only set when an earlier act really reseeded them, so a failed
            // replay (which left them alone) does not get rewound.
            if (StitchState.ShouldRestoreRunStreams(actIndex))
            {
                ReseedStreams(run, StitchState.RootSeedFor(run.Rng.StringSeed), run.Rng.StringSeed);

                // The relic queue belongs to the same switch: a vanilla act that
                // kept the previous act's seed leftovers would keep selling them.
                InstallRelicQueue(run, actIndex, run.Rng.StringSeed);
            }
            return;
        }

        ModLog.Info($"[StitchtheSpire2] stitching act {actIndex + 1} from {actSeedText}");
        ActModel act = run.Acts[actIndex];

        bool roomsInstalled = ActRoomReplay.TryInstall(
            run, actIndex, actSeedText, out string replayReason, out ActRoomReplayResult? replay);
        if (!roomsInstalled || replay == null)
        {
            // A failed replay must not leave a half-stitched act behind: the map
            // still follows the act's seed, but rooms, run streams and the root
            // seed all stay on the run seed. The player sees this on the panel.
            ModLog.Warn(
                $"[StitchtheSpire2] act {actIndex + 1}: exact room replay unavailable " +
                $"({replayReason}); this act keeps the run's own rooms (map-only stitching)");
            return;
        }

        RoomSet rooms = act.GetRoomsDebug();
        ModLog.Info(
            $"[StitchtheSpire2] act {actIndex + 1} rooms ready " +
            $"(boss {rooms.Boss.Id}, ancient {(rooms.HasAncient ? rooms.Ancient.Id.ToString() : "none")})");

        ReseedStreams(run, StitchState.SeedHash(actIndex), StitchState.ActiveSeeds[actIndex]);
        StitchState.NoteStreamsReseeded();

        InstallRelicQueue(run, actIndex, actSeedText, replay);
    }

    /// <summary>
    /// Points the players' relic queues at the act's seed. <paramref name="replay"/>
    /// is the one the room install already computed; the blank-act path computes
    /// it for the run seed instead.
    /// </summary>
    private static void InstallRelicQueue(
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
                "shops and relic rewards keep the run's own history");
            return;
        }

        int installed = RelicBagStitch.TryInstall(run, replay, out string reason);
        if (installed < 0)
        {
            ModLog.Warn(
                $"[StitchtheSpire2] act {actIndex + 1}: the relic queue stays on the run's " +
                $"own history ({reason})");
            return;
        }

        ModLog.Info($"[StitchtheSpire2] act {actIndex + 1} relic queue -> {seedText} ({installed} relics)");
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
            player.InitializeSeed(seedText);
        }
    }
}
