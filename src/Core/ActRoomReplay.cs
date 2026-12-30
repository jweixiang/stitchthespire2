using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Extensions;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.RelicPools;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace StitchtheSpire2.Core;

internal sealed record ActRoomReplayResult(RoomSet Rooms, List<AncientEventModel>? SharedAncientSubset,
    RelicGrabBag? PlayerBag = null);

internal static class ActRoomReplay
{
    public static bool Trusted { get; private set; } = true;
    public static string Reason { get; private set; } = "";

    internal static readonly FieldInfo? RoomsField = typeof(ActModel)
        .GetField("_rooms", BindingFlags.Instance | BindingFlags.NonPublic);
    internal static readonly FieldInfo? SharedAncientSubsetField = typeof(ActModel)
        .GetField("_sharedAncientSubset", BindingFlags.Instance | BindingFlags.NonPublic);

    internal static void Reset() => Restore(true);

    internal static void Restore(bool trusted, string reason = "")
    {
        Trusted = trusted;
        Reason = trusted ? "" : reason;
    }

    public static bool VerifyAgainstLiveRun(RunState run)
    {
        Restore(false);
        try
        {
            if (run.Acts.Count < 2 || !StitchState.Supports(run))
                return MarkUntrusted("no supported room set to compare");

            // Replay through the last act to include the second boss at Ascension 10.
            Compute(run, run.Acts.Count - 1, run.Rng.StringSeed, out var acts);
            for (int i = 0; i < acts.Count; i++)
            {
                if (!SameRooms(run.Acts[i].GetRoomsDebug(), acts[i].GetRoomsDebug()))
                    return MarkUntrusted($"act {i + 1}: room ids differ");
            }
            Restore(true);
            ModLog.Info("[StitchtheSpire2] opening room replay verified");
            return true;
        }
        catch (Exception e)
        {
            return MarkUntrusted("replay threw: " + e.Message);
        }
    }

    private static bool MarkUntrusted(string reason)
    {
        Restore(false, reason);
        ModLog.Warn($"[StitchtheSpire2] room replay failed ({reason}), only maps will follow the act seeds");
        return false;
    }

    internal static bool InstallComputed(
        RunState run,
        int actIndex,
        ActRoomReplayResult replay,
        out string reason)
    {
        reason = "";
        try
        {
            ActModel act = run.Acts[actIndex];
            FieldInfo rooms = RoomsField
                ?? throw new MissingFieldException(nameof(ActModel), "_rooms");
            FieldInfo subset = SharedAncientSubsetField
                ?? throw new MissingFieldException(nameof(ActModel), "_sharedAncientSubset");
            var originalRooms = rooms.GetValue(act);
            var originalSubset = subset.GetValue(act);
            try
            {
                act.SetRooms(replay.Rooms);
                if (replay.SharedAncientSubset != null)
                {
                    act.SetSharedAncientSubset(replay.SharedAncientSubset);
                }

                // A Harmony prefix can skip either setter. Vanilla stores the
                // RoomSet directly and copies the candidates into a fresh list.
                if (!ReferenceEquals(rooms.GetValue(act), replay.Rooms))
                    throw new InvalidOperationException("SetRooms did not install the replayed rooms");
                if (replay.SharedAncientSubset is { } expected &&
                    (subset.GetValue(act) is not List<AncientEventModel> installed ||
                     ReferenceEquals(installed, originalSubset) || !installed.SequenceEqual(expected)))
                    throw new InvalidOperationException("SetSharedAncientSubset did not install the replayed candidates");
            }
            catch
            {
                // A patched setter can also throw after writing. Bypass it on rollback.
                subset.SetValue(act, originalSubset);
                rooms.SetValue(act, originalRooms);
                throw;
            }
        }
        catch (Exception e)
        {
            reason = e.Message;
            return false;
        }

        ModLog.Info($"[StitchtheSpire2] act {actIndex + 1} rooms ready");
        return true;
    }

    public static ActRoomReplayResult? TryCompute(RunState run, int actIndex, string seedText)
    {
        try
        {
            return Compute(run, actIndex, seedText, out _);
        }
        catch (Exception e)
        {
            ModLog.Warn($"[StitchtheSpire2] could not replay rooms for seed {seedText}: {e}");
            return null;
        }
    }

    private static ActRoomReplayResult Compute(RunState run, int actIndex, string seedText, out List<ActModel> acts)
    {
        // Work on clones: GenerateRooms appends to the act's room set, so the
        // live acts must not be touched until the target act is installed.
        acts = run.Acts.Select(act => act.CanonicalInstance.ToMutable()).ToList();

        // StartRunLobby rolls the first region before UpFront runs. Replaying
        // the wrong region can change the number of encounter draws. Keep
        // forced discoveries, explicit choices and nonstandard layouts intact.
        bool fixedFirst = ReferenceEquals(run, StitchState.CurrentRun) && StitchState.FixedFirstAct;
        if (!fixedFirst && seedText != run.Rng.StringSeed &&
            acts.Count == ModelDb.ActsByIndex.Count)
        {
            var choices = ModelDb.ActsByIndex[0].Where(a => a.IsUnlocked(run.UnlockState)).ToList();
            ActModel RollFirst(string seed) =>
                new Rng(StringHelper.GetDeterministicHashCode(seed), "act_selection").NextItem(choices)
                ?? throw new InvalidOperationException("no unlocked first act");

            // A different live act implies an override, including on old saves.
            if (RollFirst(run.Rng.StringSeed).Id == acts[0].Id)
            {
                acts[0] = RollFirst(seedText).ToMutable();
            }
        }

        // Vanilla draws from one stream for the shared bag, player bag,
        // Ancient subsets and all rooms, in that order.
        var rng = new RunRngSet(seedText).UpFront;
        var sharedBag = new RelicGrabBag();
        sharedBag.Populate(ModelDb.RelicPool<SharedRelicPool>().GetUnlockedRelics(run.UnlockState), rng);
        var playerBag = new RelicGrabBag();
        playerBag.Populate(run.Players.Single(), rng);

        List<AncientEventModel> pool = run.UnlockState.SharedAncients.ToList().UnstableShuffle(rng);
        List<AncientEventModel>? targetSubset = null;
        for (int i = 1; i < acts.Count; i++)
        {
            int count = rng.NextInt(pool.Count + 1);
            List<AncientEventModel> subset = pool.Take(count).ToList();
            pool = pool.Except(subset).ToList();
            acts[i].SetSharedAncientSubset(subset);
            if (i == actIndex) targetSubset = subset;
        }

        bool tutorial = RunManager.Instance?.ShouldApplyTutorialModifications() ?? false;
        // Later rooms cannot affect the target. The opening self-check
        // requests the last act and still compares every room.
        for (int i = 0; i <= actIndex; i++)
        {
            acts[i].GenerateRooms(rng, run.UnlockState, isMultiplayer: false, isBlitz: false);
            if (tutorial)
            {
                acts[i].ApplyDiscoveryOrderModifications(run.UnlockState);
            }
        }

        if (actIndex == acts.Count - 1 &&
            RunManager.Instance?.AscensionManager.HasLevel(AscensionLevel.DoubleBoss) == true)
        {
            ActModel last = acts[actIndex];
            List<EncounterModel> otherBosses = last.AllBossEncounters
                .Where(e => e.Id != last.BossEncounter.Id)
                .ToList();
            if (otherBosses.Count > 0)
            {
                last.SetSecondBossEncounter(rng.NextItem(otherBosses));
            }
        }

        return new(acts[actIndex].GetRoomsDebug(), targetSubset, playerBag);
    }

    internal static bool SameRooms(RoomSet live, RoomSet replayed) =>
        SameIds(live.events, replayed.events) &&
        SameIds(live.normalEncounters, replayed.normalEncounters) &&
        SameIds(live.eliteEncounters, replayed.eliteEncounters) &&
        live.Boss.Id.ToString() == replayed.Boss.Id.ToString() &&
        live.SecondBoss?.Id.ToString() == replayed.SecondBoss?.Id.ToString() &&
        live.HasAncient == replayed.HasAncient &&
        (!live.HasAncient || live.Ancient.Id.ToString() == replayed.Ancient.Id.ToString());

    private static bool SameIds<T>(IEnumerable<T> first, IEnumerable<T> second) where T : AbstractModel =>
        first.Select(model => model.Id.ToString()).SequenceEqual(second.Select(model => model.Id.ToString()));
}
