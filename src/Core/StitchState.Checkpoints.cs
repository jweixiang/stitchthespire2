using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace StitchtheSpire2.Core;

// A backward transition updates the mod's files before the game replaces
// its save. Keep one bounded copy of the progress that may still be on disk.
internal sealed record BacktrackCheckpoint(
    [property: JsonPropertyName("act")] int Act,
    [property: JsonPropertyName("results")] ActOutcome[] Results,
    [property: JsonPropertyName("reseeded_acts")] int Mask,
    [property: JsonPropertyName("snapshot")] RunSeedSnapshot? Snapshot);

internal static partial class StitchState
{
    private static BacktrackCheckpoint? _beforeBacktrack;
    private static string? _secondDeparture;

    private static readonly JsonSerializerOptions ChecksumOptions = new() { IncludeFields = true };

    private static string Checksum<T>(T value) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value, ChecksumOptions)));

    // Re-serialize the typed data so whitespace in the file doesn't matter.
    // A checksum detects accidental changes to otherwise valid RNG states,
    // queue order and literal inputs. Earlier builds did not write one.
    private static string ProgressChecksum(StitchActiveRunFile file) =>
        Checksum(new { file.Act2, file.Act3, file.Inputs, file.Snapshot, file.BeforeBacktrack, file.SecondDeparture });

    private static string DepartureSignature(SerializableRunRngSet rng, SerializableRelicGrabBag bag,
        object playerRng, object odds) =>
        Checksum(new
        {
            rng, playerRng, odds,
            relics = bag.RelicIdLists.OrderBy(pair => pair.Key)
                .Select(pair => new { pair.Key, ids = pair.Value.Select(id => id.ToString()) })
        });

    internal static void RememberSecondDeparture(RunState run)
    {
        _beforeBacktrack = null;
        // In A/B/A, going back from A to B refreshes the suspended A
        // streams. Identify an older B save by its exact RNG state.
        _secondDeparture = null;
        if (OpeningSnapshot == null) return;
        var player = run.Players[0];
        _secondDeparture = DepartureSignature(run.Rng.ToSerializable(), player.RelicGrabBag.ToSerializable(),
            player.PlayerRng.ToSerializable(), player.PlayerOdds.ToSerializable());
    }

    internal static void RememberBeforeBacktrack(int current)
    {
        _beforeBacktrack = new BacktrackCheckpoint(current, (ActOutcome[])_results.Clone(),
            (UsesActSeed(1) ? 2 : 0) | (UsesActSeed(2) ? 4 : 0), OpeningSnapshot);
    }

    private static bool SelectSavedProgress(StitchActiveRunFile file, SerializableRun save, int act)
    {
        if (!ModHealth.TryParseVersion(file.ModVersion, out int major, out int minor, out _) ||
            major != 1 || minor == 0)
        {
            return true;
        }
        if (file.ProgressChecksum == null)
        {
            return file.BeforeBacktrack == null && file.SecondDeparture == null;
        }
        if (file.ProgressChecksum != ProgressChecksum(file)) return false;
        if (file.BeforeBacktrack is not { } previous) return true;
        if (previous.Act is not (1 or 2) || previous.Results is not { Length: ActCount } ||
            previous.Results[previous.Act] == ActOutcome.Unplayed || file.Results is not { Length: ActCount })
        {
            return false;
        }

        bool oldAct = act == previous.Act && file.Results[act] == ActOutcome.Unplayed;
        bool oldSecond = act == 1 && previous.Act == 2 && file.SecondDeparture != null &&
            save.Players is { Count: 1 } && save.Players[0].RelicGrabBag?.RelicIdLists != null &&
            file.SecondDeparture == DepartureSignature(save.SerializableRng, save.Players[0].RelicGrabBag,
                save.Players[0].Rng, save.Players[0].Odds);
        if (oldAct || oldSecond)
        {
            file.Results = previous.Results;
            file.ReseededActs = previous.Mask;
            file.Snapshot = previous.Snapshot;
        }
        return true;
    }
}
