using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace StitchtheSpire2.Core;

internal static class AncientSelection
{
    internal static void AvoidRepeat(RunState run, int actIndex, string targetSeed, ActRoomReplayResult? replay)
    {
        try
        {
            if (actIndex <= 0 || actIndex >= run.Acts.Count || run.Acts.Count != ModelDb.ActsByIndex.Count ||
                !ActRoomReplay.Trusted || RunManager.Instance.ShouldApplyTutorialModifications())
            {
                return;
            }

            ActModel act = run.Acts[actIndex];
            RoomSet rooms = replay?.Rooms ?? act.GetRoomsDebug();
            if (!rooms.HasAncient || act.GetType().Assembly != typeof(ActModel).Assembly ||
                !ModelDb.ActsByIndex[actIndex].Any(a => a.Id == act.Id))
            {
                return;
            }

            // Only the rooms actually used in this run count. A target seed's
            // replay has its own unrelated history of earlier acts.
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < actIndex; i++)
            {
                RoomSet previous = run.Acts[i].GetRoomsDebug();
                if (previous.HasAncient)
                {
                    seen.Add(previous.Ancient.Id.ToString());
                }
            }
            var original = rooms.Ancient;
            if (!seen.Contains(original.Id.ToString()))
            {
                return;
            }

            // Only use the opening subset if the live rooms still match it.
            if (replay == null)
            {
                if (targetSeed != run.Rng.StringSeed)
                {
                    return;
                }
                replay = ActRoomReplay.TryCompute(run, actIndex, targetSeed);
                if (replay == null || !ActRoomReplay.SameRooms(rooms, replay.Rooms))
                {
                    return;
                }
            }

            var subset = replay.SharedAncientSubset;
            if (subset == null || !subset.Any(a => a.Id == original.Id) ||
                !run.UnlockState.SharedAncients.Any(a => a.Id == original.Id))
            {
                return;
            }

            var replacement = Pick(act.GetUnlockedAncients(run.UnlockState).Concat(subset), seen, targetSeed, actIndex);
            if (replacement == null)
            {
                return;
            }

            rooms.Ancient = replacement;
            ModLog.Info($"[StitchtheSpire2] act {actIndex + 1} repeated Ancient {original.Id} -> {replacement.Id}");
        }
        catch (Exception e)
        {
            ModLog.Warn($"[StitchtheSpire2] act {actIndex + 1} skipped Ancient selection: {e.Message}");
        }
    }

    private static AncientEventModel? Pick(IEnumerable<AncientEventModel> pool, HashSet<string> seen,
        string seed, int actIndex)
    {
        var candidates = pool.Where(a => !seen.Contains(a.Id.ToString()))
            .DistinctBy(a => a.Id)
            .OrderBy(a => a.Id.ToString(), StringComparer.Ordinal)
            .ToList();
        if (candidates.Count == 0)
        {
            return null;
        }

        var rng = new Rng(StringHelper.GetDeterministicHashCode(seed), $"stitch_ancient_{actIndex}");
        return candidates[rng.NextInt(candidates.Count)];
    }
}
