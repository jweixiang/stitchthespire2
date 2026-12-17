using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Runs.History;

namespace StitchtheSpire2.Core;

/// <summary>
/// In singleplayer the live bag determines eligibility. Only the order comes
/// from replay. This preserves modifier exclusions and draws that never appear
/// in RelicChoices without running modifier initialization a second time.
/// </summary>
internal static class RelicBagStitch
{
    public static int TryInstall(RunState run, ActRoomReplayResult replay, out string reason)
    {
        reason = "";
        if (run.Players.Count != 1 || replay.PlayerBags.Count != 1)
        {
            reason = "expected one live and one replayed player queue";
            return -1;
        }

        try
        {
            Player player = run.Players[0];
            RelicGrabBag live = player.RelicGrabBag;
            var original = live.ToSerializable();
            var ordered = live.ToSerializable();
            var target = replay.PlayerBags[0].ToSerializable().RelicIdLists;
            var excluded = RelicsToKeepOut(run, player);
            if (ordered.RelicIdLists.Count == 0 || target.Count == 0)
            {
                reason = "a relic bag was not populated";
                return -1;
            }

            int installed = 0;
            foreach (var (rarity, ids) in ordered.RelicIdLists)
            {
                // Preserve multiplicity and any mod-added relics that the
                // replay cannot rank. OrderBy is stable for equal ranks.
                var ranks = new Dictionary<ModelId, int>();
                if (target.TryGetValue(rarity, out var queue))
                {
                    for (int i = 0; i < queue.Count; i++)
                    {
                        ranks.TryAdd(queue[i], i);
                    }
                }
                ids.RemoveAll(excluded.Contains);
                var sorted = ids.OrderBy(id => ranks.GetValueOrDefault(id, int.MaxValue)).ToArray();
                ids.Clear();
                ids.AddRange(sorted);
                installed += ids.Count;
            }

            // Use the game's own in-place loader. Never replace the bag or
            // overwrite the original pool used by refreshable bags.
            try
            {
                live.LoadFromSerializable(ordered);
            }
            catch
            {
                live.LoadFromSerializable(original);
                throw;
            }
            return installed;
        }
        catch (Exception e)
        {
            reason = e.Message;
            return -1;
        }
    }

    private static HashSet<ModelId> RelicsToKeepOut(RunState run, Player player)
    {
        var excluded = player.Relics.Where(r => !r.IsStackable).Select(r => r.Id).ToHashSet();
        foreach (var act in run.MapPointHistory)
        {
            foreach (MapPointHistoryEntry entry in act)
            {
                var own = entry.PlayerStats.FirstOrDefault(e => e.PlayerId == player.NetId);
                if (own != null)
                {
                    excluded.UnionWith(own.RelicChoices.Select(c => c.choice));
                    excluded.UnionWith(own.RelicsRemoved);
                }
            }
        }
        return excluded;
    }
}
