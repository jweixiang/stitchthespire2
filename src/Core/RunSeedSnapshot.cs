using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Entities.Rngs;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace StitchtheSpire2.Core;

internal sealed class RunSeedSnapshot
{
    // SerializableRng exposes fields, which the sidecar serializer skips.
    internal sealed class StreamState
    {
        [JsonPropertyName("counter")] public required int Counter { get; init; }
        [JsonPropertyName("state0")] public required ulong State0 { get; init; }
        [JsonPropertyName("state1")] public required ulong State1 { get; init; }
        [JsonPropertyName("state2")] public required ulong State2 { get; init; }
        [JsonPropertyName("state3")] public required ulong State3 { get; init; }

        internal static StreamState From(SerializableRng rng) => new()
        {
            Counter = rng.counter,
            State0 = rng.state0,
            State1 = rng.state1,
            State2 = rng.state2,
            State3 = rng.state3
        };

        internal SerializableRng ToSerializable() => new()
        {
            counter = Counter,
            state0 = State0,
            state1 = State1,
            state2 = State2,
            state3 = State3
        };

        internal bool IsValid() => Counter >= 0 && (State0 | State1 | State2 | State3) != 0;
    }

    [JsonPropertyName("seed")]
    public required string Seed { get; init; }

    [JsonPropertyName("root_seed")]
    public required ulong RootSeed { get; init; }

    [JsonPropertyName("player_seed")]
    public required ulong PlayerSeed { get; init; }

    [JsonPropertyName("run_rngs")]
    public required Dictionary<RunRngType, StreamState> RunRngs { get; init; }

    [JsonPropertyName("player_rngs")]
    public required Dictionary<PlayerRngType, StreamState> PlayerRngs { get; init; }

    [JsonPropertyName("relic_order")]
    public required Dictionary<RelicRarity, string[]> RelicOrder { get; init; }

    internal static RunSeedSnapshot Capture(RunState run)
    {
        var player = run.Players.Single();
        var snapshot = new RunSeedSnapshot
        {
            Seed = run.Rng.StringSeed,
            RootSeed = run.Rng.Seed,
            PlayerSeed = player.PlayerRng.Seed,
            RunRngs = Enum.GetValues<RunRngType>().ToDictionary(type => type,
                type => StreamState.From(run.Rng.GetRng(type).ToSerializable())),
            PlayerRngs = Enum.GetValues<PlayerRngType>().ToDictionary(type => type,
                type => StreamState.From(player.PlayerRng.GetRng(type).ToSerializable())),
            RelicOrder = RelicBagStitch.CaptureOrder(player.RelicGrabBag)
        };
        if (!snapshot.IsValidFor(snapshot.Seed))
        {
            throw new InvalidOperationException("cannot capture the run seed's random streams");
        }
        return snapshot;
    }

    private static bool Complete<T>(Dictionary<T, StreamState>? streams) where T : struct, Enum
    {
        T[] types = Enum.GetValues<T>();
        return streams != null && streams.Count == types.Length &&
            types.All(type => streams.TryGetValue(type, out var stream) && stream != null && stream.IsValid());
    }

    private static readonly RelicRarity[] BagRarities =
        [RelicRarity.Common, RelicRarity.Uncommon, RelicRarity.Rare, RelicRarity.Shop];

    private bool ValidRelicOrder(SerializableRelicGrabBag? savedBag)
    {
        if (RelicOrder == null || RelicOrder.Any(pair => !Enum.IsDefined(pair.Key) ||
            pair.Value == null || pair.Value.Any(string.IsNullOrWhiteSpace)))
        {
            return false;
        }

        foreach (var rarity in BagRarities)
        {
            // The game keeps a key even after the last draw of that rarity.
            if (!RelicOrder.TryGetValue(rarity, out var queue))
            {
                return false;
            }
            if (savedBag?.RelicIdLists == null || !savedBag.RelicIdLists.TryGetValue(rarity, out var remaining))
            {
                continue;
            }

            // The singleplayer bag only shrinks. Check the surviving vanilla IDs
            // without reconstructing unlocks, modifier exclusions or earlier draws.
            var captured = queue.ToHashSet(StringComparer.Ordinal);
            foreach (var id in remaining)
            {
                if (captured.Contains(id.ToString()))
                {
                    continue;
                }
                var relic = ModelDb.GetByIdOrNull<RelicModel>(id);
                if (relic?.Rarity == rarity && relic.GetType().Assembly == typeof(RelicModel).Assembly)
                {
                    return false;
                }
            }
        }
        return true;
    }

    internal bool IsValidFor(string runSeed, SerializableRelicGrabBag? savedBag = null) =>
        !string.IsNullOrWhiteSpace(runSeed) && Seed == runSeed && RootSeed == StitchState.RootSeedFor(runSeed) &&
        PlayerSeed == StringHelper.GetDeterministicHashCode(runSeed) &&
        Complete(RunRngs) && Complete(PlayerRngs) && ValidRelicOrder(savedBag);

    internal void Restore(RunState run)
    {
        if (!IsValidFor(run.Rng.StringSeed) || run.Rng.Seed != RootSeed)
        {
            throw new InvalidOperationException("the random stream snapshot does not match the run seed");
        }

        var player = run.Players.Single();
        var odds = player.PlayerOdds.ToSerializable();
        foreach (var (type, stream) in RunRngs)
        {
            run.Rng.GetRng(type).LoadFromSerializable(stream.ToSerializable());
        }

        // InitializeSeed binds new odds to the player's restored streams.
        player.InitializeSeed(Seed);
        if (player.PlayerRng.Seed != PlayerSeed)
        {
            throw new InvalidOperationException("the restored player seed does not match the snapshot");
        }
        foreach (var (type, stream) in PlayerRngs)
        {
            player.PlayerRng.GetRng(type).LoadFromSerializable(stream.ToSerializable());
        }
        player.PlayerOdds.LoadFromSerializable(odds);
    }

    internal int RestoreRelicOrder(RunState run, out string reason) =>
        RelicBagStitch.TryInstallOrder(run, RelicOrder, out reason);
}
