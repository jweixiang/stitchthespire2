using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Runs.History;

namespace StitchtheSpire2.Core;

/// <summary>
/// Installs the relic queue a run of the target seed started with, so a stitched
/// act's shops and relic rewards follow that seed instead of continuing the
/// queue the previous act left behind.
///
/// Vanilla fills each player's <see cref="RelicGrabBag"/> once, at run start,
/// from the shared <c>up_front</c> stream, and then consumes that one queue for
/// the whole run: relic rewards pull from the front, shops pull from the back,
/// and both removals are permanent. The queue is therefore the run's relic
/// history, not the act's. Reseeding <c>PlayerRng.Shops</c> at an act transition
/// only changes which rarities a shop rolls; the relics it sells still come from
/// the previous act's leftover queue. So a stitched act replaces the queue with
/// the one <see cref="ActRoomReplay"/> already replays for that seed.
///
/// Relics the player already owns, has already been offered, or has lost are
/// dropped from the installed queue. That keeps vanilla's rule that a relic is
/// never offered twice in one run, so the act sells what a fresh run of that seed
/// would sell minus what this run has already consumed.
///
/// The bag is edited in place: the dictionary the game holds on to is reused and
/// only its buckets are replaced, because replacing the <see cref="RelicGrabBag"/>
/// instance would leave the old one wired into the run.
/// </summary>
internal static class RelicBagStitch
{
    private const BindingFlags FieldFlags = BindingFlags.Instance | BindingFlags.NonPublic;

    /// <summary><see cref="RelicGrabBag"/>'s rarity buckets, in queue order.</summary>
    internal static readonly FieldInfo? DequesField =
        typeof(RelicGrabBag).GetField("_deques", FieldFlags);

    /// <summary>
    /// The unfiltered pool a bag refills an emptied rarity from. Only reachable
    /// when the bag allows refreshes (multiplayer), but keeping it on the
    /// installed seed means a refill can never mix two runs' pools.
    /// </summary>
    internal static readonly FieldInfo? OriginalRelicsField =
        typeof(RelicGrabBag).GetField("_originalRelics", FieldFlags);

    /// <summary>
    /// Replaces every player's relic queue with the one <paramref name="replay"/>
    /// captured for this act's seed, minus relics that player already has or has
    /// already seen. Returns the number of relics installed, or -1 with a reason
    /// when the game build does not expose the bag's fields.
    /// </summary>
    public static int TryInstall(RunState run, ActRoomReplayResult replay, out string reason)
    {
        reason = "";
        if (DequesField == null || OriginalRelicsField == null)
        {
            reason = "the relic grab bag no longer exposes its queue fields in this game build";
            return -1;
        }

        if (replay.PlayerBags.Count != run.Players.Count)
        {
            reason = "the replay has no relic queue for every player";
            return -1;
        }

        try
        {
            int installed = 0;
            for (int i = 0; i < run.Players.Count; i++)
            {
                Player player = run.Players[i];
                List<RelicModel> keepOut = RelicsToKeepOut(run, player);
                installed += InstallInto(player.RelicGrabBag, replay.PlayerBags[i], keepOut);
            }

            return installed;
        }
        catch (Exception e)
        {
            reason = e.Message;
            return -1;
        }
    }

    /// <summary>
    /// The relics a fresh queue of the act's seed must not offer again: what the
    /// player owns (unless the game keeps duplicates of it in the bag), what this
    /// run already offered them, and what they have lost.
    /// </summary>
    private static List<RelicModel> RelicsToKeepOut(RunState run, Player player)
    {
        var keepOut = new List<RelicModel>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        void Add(RelicModel? relic)
        {
            if (relic != null && seen.Add(relic.Id.ToString()))
            {
                keepOut.Add(relic);
            }
        }

        // RelicCmd.Obtain removes owned relics from the bag except the stackable
        // ones, so mirror that instead of dropping every owned relic.
        foreach (RelicModel relic in player.Relics)
        {
            if (!relic.IsStackable)
            {
                Add(relic);
            }
        }

        foreach (IReadOnlyList<MapPointHistoryEntry> act in run.MapPointHistory)
        {
            foreach (MapPointHistoryEntry entry in act)
            {
                PlayerMapPointHistoryEntry? own =
                    entry.PlayerStats.FirstOrDefault(e => e.PlayerId == player.NetId);
                if (own == null)
                {
                    continue;
                }

                // RelicChoices records every relic reward, shop slot and event
                // offer, picked or not; the queue dropped each of them for good.
                foreach (ModelChoiceHistoryEntry choice in own.RelicChoices)
                {
                    Add(ModelDb.GetByIdOrNull<RelicModel>(choice.choice));
                }

                foreach (ModelId removed in own.RelicsRemoved)
                {
                    Add(ModelDb.GetByIdOrNull<RelicModel>(removed));
                }
            }
        }

        return keepOut;
    }

    private static int InstallInto(
        RelicGrabBag live,
        RelicGrabBag seeded,
        IReadOnlyList<RelicModel> keepOut)
    {
        Dictionary<RelicRarity, List<RelicModel>>? liveDeques =
            DequesField?.GetValue(live) as Dictionary<RelicRarity, List<RelicModel>>;
        Dictionary<RelicRarity, List<RelicModel>>? seededDeques =
            DequesField?.GetValue(seeded) as Dictionary<RelicRarity, List<RelicModel>>;
        if (liveDeques == null || seededDeques == null)
        {
            throw new InvalidOperationException("the relic grab bag holds no rarity queues");
        }

        // Reuse the dictionary the game holds and copy the buckets in seeded
        // order: shops pull from the end of a bucket, so the order is the queue.
        liveDeques.Clear();
        foreach (KeyValuePair<RelicRarity, List<RelicModel>> bucket in seededDeques)
        {
            liveDeques[bucket.Key] = new List<RelicModel>(bucket.Value);
        }

        foreach (RelicModel relic in keepOut)
        {
            foreach (List<RelicModel> deque in liveDeques.Values)
            {
                deque.RemoveAll(r => r.Id == relic.Id);
            }
        }

        if (OriginalRelicsField?.GetValue(seeded) is List<RelicModel> original)
        {
            OriginalRelicsField.SetValue(live, new List<RelicModel>(original));
        }

        return liveDeques.Values.Sum(deque => deque.Count);
    }
}
