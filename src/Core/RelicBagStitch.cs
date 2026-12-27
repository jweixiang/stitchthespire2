using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Runs.History;

namespace StitchtheSpire2.Core;

/// <summary>
/// The live bag determines eligibility. A replay or snapshot supplies the
/// order, preserving modifier exclusions and draws missing from RelicChoices.
/// </summary>
internal static class RelicBagStitch
{
    public static int TryInstall(RunState run, ActRoomReplayResult replay, out string reason)
    {
        if (replay.PlayerBags.Count != 1)
        {
            reason = "expected one replayed player queue";
            return -1;
        }

        try
        {
            return TryInstallOrder(run, CaptureOrder(replay.PlayerBags[0]), out reason);
        }
        catch (Exception e)
        {
            reason = e.Message;
            return -1;
        }
    }

    internal static Dictionary<RelicRarity, string[]> CaptureOrder(RelicGrabBag bag) =>
        bag.ToSerializable().RelicIdLists.ToDictionary(pair => pair.Key,
            pair => pair.Value.Select(id => id.ToString()).ToArray());

    internal static int TryInstallOrder(RunState run, Dictionary<RelicRarity, string[]> target, out string reason)
    {
        reason = "";
        try
        {
            Player player = run.Players.Single();
            RelicGrabBag live = player.RelicGrabBag;
            var original = live.ToSerializable();
            var ordered = live.ToSerializable();
            var excluded = RelicsToKeepOut(run, player);
            if (ordered.RelicIdLists.Count == 0 || target.Count == 0)
            {
                reason = "a relic bag was not populated";
                return -1;
            }

            int installed = 0;
            foreach (var (rarity, ids) in ordered.RelicIdLists)
            {
                ids.RemoveAll(excluded.Contains);
                if (target.TryGetValue(rarity, out var queue))
                {
                    // Each occurrence takes its own position. Extra or unknown
                    // relics keep their relative order at the end of the bag.
                    var ranks = new Dictionary<string, Queue<int>>();
                    for (int i = 0; i < queue.Length; i++)
                    {
                        if (!ranks.TryGetValue(queue[i], out var positions))
                        {
                            ranks[queue[i]] = positions = new Queue<int>();
                        }
                        positions.Enqueue(i);
                    }
                    var sorted = ids.OrderBy(id => ranks.TryGetValue(id.ToString(), out var positions) &&
                        positions.TryDequeue(out int rank) ? rank : int.MaxValue).ToArray();
                    ids.Clear();
                    ids.AddRange(sorted);
                }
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
