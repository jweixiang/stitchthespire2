using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace StitchtheSpire2.Core;

// These JSON names and their order also participate in the v1.1.1 checksum.
// An entry records what the game had already played when the act began.
internal sealed record VisitBoundary(
    [property: JsonPropertyName("number")] long Number,
    [property: JsonPropertyName("first_points")] int FirstPoints,
    [property: JsonPropertyName("second_points")] int SecondPoints,
    [property: JsonPropertyName("third_points")] int ThirdPoints,
    [property: JsonPropertyName("time")] long Time,
    [property: JsonPropertyName("remaining_relics"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string[]? RemainingRelics = null,
    [property: JsonPropertyName("second_rooms"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? SecondRooms = null,
    [property: JsonPropertyName("required_relics"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string[]? RequiredRelics = null)
{
    internal bool Valid => Number is > 0 and < long.MaxValue && Time >= 0 &&
        FirstPoints >= 0 && SecondPoints >= 0 && ThirdPoints >= 0 &&
        (RemainingRelics == null || !RemainingRelics.Any(string.IsNullOrWhiteSpace));
}

// Forward transitions only need the previous act's bounds and fingerprint.
// Keep the old snapshot member for reading and verifying existing records.
internal sealed record ActCheckpoint(
    [property: JsonPropertyName("act")] int Act,
    [property: JsonPropertyName("results")] ActOutcome[] Results,
    [property: JsonPropertyName("reseeded_acts")] int Mask,
    [property: JsonPropertyName("snapshot")] RunSeedSnapshot? Snapshot,
    [property: JsonPropertyName("entered"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    VisitBoundary? Entered,
    [property: JsonPropertyName("progress_checksum"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? ProgressChecksum);

internal static partial class StitchState
{
    // Take a single immutable copy on the game thread. A deferred menu
    // deletion can use the same evidence as Continue after the run is gone.
    private readonly record struct SavedProgress(int Act, int First, int Second, int Third,
        SavedRelics Bag, ulong PlayerSeed, string? SecondRooms)
    {
        internal static SavedProgress From(SerializableRun save)
        {
            var player = save.Players[0];
            int Count(int index) => save.MapPointHistory.ElementAtOrDefault(index)?.Count ?? 0;
            return new(save.CurrentActIndex, Count(0), Count(1), Count(2), new SavedRelics(player.RelicGrabBag),
                player.Rng.Seed, save.CurrentActIndex is 1 or 2 ? RoomIdentity(save.Acts?.ElementAtOrDefault(1)?.SerializableRooms) : null);
        }

        internal bool Fits(VisitBoundary? start, VisitBoundary? end)
        {
            if ((Act < 2 && Third != 0) || (Act == 0 && Second != 0)) return false;
            if (end != null && (First > end.FirstPoints || Second > end.SecondPoints ||
                end.SecondRooms != null && end.SecondRooms != SecondRooms ||
                end.RemainingRelics != null && !Bag.ContainsAll(end.RemainingRelics))) return false;
            return start == null ||
                (Act == 0 ? First >= start.FirstPoints : First == start.FirstPoints) &&
                (Act == 1 ? Second >= start.SecondPoints : Second == start.SecondPoints) &&
                Third >= start.ThirdPoints &&
                (start.RemainingRelics == null || Bag.Fits(start.RemainingRelics)) &&
                (start.SecondRooms == null || start.SecondRooms == SecondRooms);
        }
    }

    private static VisitBoundary? _visit;
    private static ActCheckpoint? _previousAct;
    private static ActCheckpoint? _firstAct;
    private static string? _lastProgress;
    private static string[]? _supersededProgress;

    private static void ClearVisits()
    {
        _visit = null;
        _previousAct = _firstAct = null;
        _lastProgress = null;
        _supersededProgress = null;
    }

    private static readonly JsonSerializerOptions ChecksumOptions = new() { IncludeFields = true };

    private static string Checksum<T>(T value) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value, ChecksumOptions)));

    // The Act 2 departure identifies both a rolled-back Act 2 save and its Act 3 successor.
    private static string? RoomIdentity(SerializableRoomSet? rooms) => rooms == null ? null :
        Checksum(new
        {
            events = rooms.EventIds?.Select(id => id?.ToString()),
            normal = rooms.NormalEncounterIds?.Select(id => id?.ToString()),
            elites = rooms.EliteEncounterIds?.Select(id => id?.ToString()),
            boss = rooms.BossId?.ToString(), second = rooms.SecondBossId?.ToString(),
            ancient = rooms.AncientId?.ToString()
        });

    private static string ProgressChecksum(StitchActiveRunFile file, string? verifiedPlan = null)
    {
        var progress = new
        {
            file.Act2, file.Act3, file.Inputs, file.Results, file.ReseededActs, file.ReplayTrusted, file.Snapshot,
            file.Visit, file.BeforeBacktrack, file.EarlierVisits, file.SupersededProgress, file.OlderProgress
        };
        // Keep a complete progress block tied to the run that produced it.
        return file.RunId == null ? Checksum(progress) :
            Checksum(new { Plan = verifiedPlan ?? PlanChecksum(file), Progress = progress });
    }

    private static string PlanChecksum(StitchActiveRunFile file) => file.RunId == null
        ? Checksum(new { file.RunSeed, file.StartTime, file.Mode, file.Policy, file.AvoidRepeatAncients, file.FixedFirstAct })
        : Checksum(new { file.RunSeed, file.StartTime, file.Mode, file.Policy, file.AvoidRepeatAncients, file.FixedFirstAct, file.RunId });

    internal static void RememberDeparture(RunState run, int target)
    {
        var history = run.MapPointHistory;
        int Count(int index) => history?.ElementAtOrDefault(index)?.Count ?? 0;
        string[]? remaining = null;
        string? rooms = null;
        if (run.Players is [{ RelicGrabBag: { } bag }])
        {
            try { remaining = new SavedRelics(bag.ToSerializable()).Ids(); }
            catch (Exception e) { Warn($"[StitchtheSpire2] cannot inspect the departing relic bag: {e.Message}"); }
        }
        if (target == 2)
        {
            try { rooms = RoomIdentity(run.Acts[1].ToSave().SerializableRooms); }
            catch (Exception e) { Warn($"[StitchtheSpire2] cannot inspect the Act 2 rooms: {e.Message}"); }
        }
        // Results accumulate in order. A -> B -> A resumes the same
        // opening snapshot, so no previous act needs its own RNG copy.
        _firstAct = _previousAct;
        _previousAct = new ActCheckpoint(target - 1, (ActOutcome[])_results.Clone(),
            UsesActSeed(1) ? 2 : 0, null, _visit, _lastProgress);
        _visit = new VisitBoundary((_visit?.Number ?? 0) + 1, Count(0), Count(1), Count(2),
            DateTimeOffset.UtcNow.ToUnixTimeSeconds(), remaining, rooms);
    }

    private static bool HasOriginal110Checksum(StitchActiveRunFile file) =>
        file is { ModVersion: "1.1.0", RunId: null, PlanChecksum: null, ProgressChecksum: not null } &&
        file.ProgressChecksum == Checksum(new { file.Act2, file.Act3, file.Inputs, file.Snapshot,
            file.BeforeBacktrack, file.SecondDeparture });

    private static bool CheckProgress(StitchActiveRunFile file)
    {
        if (file.PlanChecksum != null && file.PlanChecksum != PlanChecksum(file)) return false;
        if (file.ProgressChecksum == null)
            return file.PlanChecksum == null && file.Visit == null && file.BeforeBacktrack == null &&
                file.SecondDeparture == null && file.EarlierVisits == null &&
                file.SupersededProgress == null && file.OlderProgress == null;

        if (HasOriginal110Checksum(file))
            return file.Visit == null && file.EarlierVisits == null &&
                file.SupersededProgress == null && file.OlderProgress == null;

        return file.SecondDeparture == null && file.ProgressChecksum == ProgressChecksum(file, file.PlanChecksum) &&
            file.Visit is not { Valid: false } && file.SupersededProgress is not { Length: > 2 } &&
            file.SupersededProgress?.Any(hash => hash is not { Length: 64 }) != true;
    }

    // A valid record from a build that supported jumps must not be treated
    // as a damaged copy and overwritten from its sibling. Imported records
    // can start partway through a run, without the earlier entries.
    private static bool Sequential(StitchActiveRunFile file, int last)
    {
        if (file.SecondDeparture != null || file.OlderProgress != null || file.Visit?.RequiredRelics != null ||
            file.EarlierVisits is { Length: not 1 } || file.Results?[1] == ActOutcome.Unplayed && last == 2)
            return false;
        var previous = file.BeforeBacktrack;
        if (previous == null) return file.EarlierVisits == null;
        if (file.Visit == null || !Precedes(previous, last, file.Visit)) return false;
        return file.EarlierVisits == null || previous.Entered != null &&
            Precedes(file.EarlierVisits[0], last - 1, previous.Entered);

        bool Precedes(ActCheckpoint? prior, int act, VisitBoundary next) =>
            act > 0 && prior != null && prior.Act == act - 1 &&
            prior.Entered is not { Valid: false } && prior.Entered?.RequiredRelics == null &&
            (prior.Entered?.Number ?? 0) < next.Number &&
            prior.Results is { Length: ActCount } && prior.Results.Take(act).SequenceEqual(file.Results!.Take(act)) &&
            prior.Results.Skip(act).All(result => result == ActOutcome.Unplayed) &&
            prior.Mask == (file.ReseededActs & ((1 << act) - 1)) &&
            (prior.Snapshot == null || act == 2 && Checksum(prior.Snapshot) == Checksum(file.Snapshot));
    }

    private static bool SelectSavedProgress(StitchActiveRunFile file, SavedProgress save)
    {
        if (!CheckProgress(file)) return false;
        if (save.Act is < 0 or >= ActCount) return true;
        file.Results ??= LegacyResults(file, save.Act);
        int last = Array.FindLastIndex(file.Results, r => r != ActOutcome.Unplayed);
        if (!Sequential(file, last))
        {
            file.UnsupportedRoute = true;
            return true;
        }
        if (save.Act > last) return true;

        // The game can still be on an earlier act after a crash. Mask off
        // later outcomes before comparing the two copies. Keep the original
        // checksums until the winning copy has been selected.
        var previous = file.BeforeBacktrack;
        var first = file.EarlierVisits?.FirstOrDefault();
        file.RewindCount = last - save.Act;
        var start = file.RewindCount switch { 0 => file.Visit, 1 => previous?.Entered, _ => first?.Entered };
        var end = file.RewindCount switch { 1 => file.Visit, 2 => previous?.Entered, _ => null };
        if (file.RewindCount > 0)
        {
            // A live menu check shares its source array with the running game.
            file.Results = (ActOutcome[])file.Results.Clone();
            Array.Clear(file.Results, save.Act + 1, last - save.Act);
            file.ReseededActs &= (1 << (save.Act + 1)) - 1;
            file.Snapshot = file.SuspendedOpening;
        }
        file.SaveConflict = !save.Fits(start, end) ||
            !ValidSnapshot(file, file.ReseededActs ?? 0, file.Snapshot, save);
        return true;
    }

    private static bool CoversSave(StitchActiveRunFile file, SavedProgress save)
    {
        if (file.UnsupportedRoute || file.SaveConflict || save.Act is < 0 or >= ActCount) return false;
        return file.Results is { } results && results[save.Act] != ActOutcome.Unplayed &&
            MatchesPlayerSeed(file, results, save.Act, save.PlayerSeed);
    }

    private enum ProgressUse { Continue, MenuHistory, MenuDeletion }

    // The menu can label a verified sequence of visits without granting
    // permission to delete the files that supplied it.
    private static StitchActiveRunFile? ResolveProgress(StitchActiveRunFile? primary,
        StitchActiveRunFile? backup, SavedProgress save, ProgressUse use = ProgressUse.Continue)
    {
        primary ??= backup;
        if (primary == null || primary.UnsupportedRoute || backup?.UnsupportedRoute == true) return null;

        bool first = CoversSave(primary, save);
        if (backup == null || ReferenceEquals(primary, backup)) return first ? primary : null;
        // Upgrades preserve a missing run ID. A mixed pair cannot be a
        // partial upgrade, even if the seed and start time match.
        if (primary.RunId != backup.RunId || !SamePlan(primary, backup)) return null;

        bool requirePair = use != ProgressUse.Continue;
        if (requirePair && primary.PlanChecksum != backup.PlanChecksum) return null;
        bool second = CoversSave(backup, save);
        if (!first && !second) return null;

        if (primary.ReplayTrusted != backup.ReplayTrusted)
        {
            // Older builds could leave one opening copy without the failed replay verdict.
            var (initial, checkedRun, covered) = primary.ReplayTrusted
                ? (primary, backup, second) : (backup, primary, first);
            if (initial.RunId is { } id && id != Guid.Empty && initial is
                { StoredRevision: 0, BeforeBacktrack: null, Snapshot: null, ReseededActs: 0,
                  Results: [ActOutcome.RunSeed, ActOutcome.Unplayed, ActOutcome.Unplayed] } &&
                initial.PlanChecksum != null && initial.PlanChecksum == checkedRun.PlanChecksum)
                return covered ? checkedRun : null;
            if (requirePair) return null;
        }

        // A rollback may have reached only one file. Exclude the exact
        // abandoned version even if a later draw now makes its bag fit.
        if (Supersedes(primary, backup)) return first ? primary : null;
        if (Supersedes(backup, primary)) return second ? backup : null;

        var (older, newer) = primary.StoredRevision < backup.StoredRevision
            ? (primary, backup) : (backup, primary);
        if ((older.RunId != null || use == ProgressUse.MenuHistory) &&
            older.StoredRevision < newer.StoredRevision &&
            older.ProgressChecksum is { } hash &&
            (hash == newer.BeforeBacktrack?.ProgressChecksum || hash == newer.EarlierVisits?.FirstOrDefault()?.ProgressChecksum))
        {
            // An upgrade preserves the absence of an ID. A checked link to
            // either earlier act still proves which copy recorded the transition.
            if (older.RunId == null && older.SaveConflict) return null;
            return CoversSave(newer, save) ? newer : null;
        }
        if (first != second)
        {
            // A later departure can rule out a stale copy even when the
            // original run predates run IDs. Either file may be ahead.
            if (requirePair || (first ? backup : primary).SaveConflict) return null;
            return first ? primary : backup;
        }
        if (primary.ReplayTrusted != backup.ReplayTrusted) return primary.ReplayTrusted ? backup : primary;
        // Pre-1.0.4 records can only infer an outcome. If both copies
        // fit, keep the actual result recorded after the upgrade.
        if (primary.Inputs == null && backup.Inputs != null) return backup;
        if (backup.Inputs == null && primary.Inputs != null) return primary;
        // The 1.1.0 checksum omitted the outcomes. Compare them even when
        // both copies carry the same hash or neither has one.
        if (!primary.Results!.SequenceEqual(backup.Results!)) return null;
        if (primary.ProgressChecksum == backup.ProgressChecksum) return primary;
        if (Checksum(primary.SuspendedOpening) != Checksum(backup.SuspendedOpening)) return null;
        return newer;
    }

    private static bool Supersedes(StitchActiveRunFile current, StitchActiveRunFile other) =>
        current.StoredRevision > other.StoredRevision &&
        other.ProgressChecksum is { } hash && current.SupersededProgress?.Contains(hash) == true;

    private static void AdoptVisit(StitchActiveRunFile selected, StitchActiveRunFile? other, SavedProgress save)
    {
        long newest = Math.Max(selected.StoredRevision, other?.StoredRevision ?? 0);
        _visit = selected.Visit;
        _previousAct = selected.BeforeBacktrack is { Snapshot: not null } old
            ? old with { Snapshot = null } : selected.BeforeBacktrack;
        _firstAct = selected.EarlierVisits?.FirstOrDefault();
        _supersededProgress = selected.SupersededProgress;
        // An interrupted 1.1.0 transition can leave two unnumbered copies.
        // Even if the selected one already matches, retire its sibling's abandoned snapshot.
        bool siblingRewinds = other is { RewindCount: > 0 } && other.StoredRevision == newest;
        if (!siblingRewinds && selected.RewindCount == 0 && selected.StoredRevision == newest) return;

        for (int i = 0; i < selected.RewindCount; i++)
        {
            _visit = _previousAct?.Entered;
            _previousAct = _firstAct;
            _firstAct = null;
        }
        // For older records without entry counts, the game save tells
        // us how many rooms the player finished in each earlier act.
        var entry = _visit ?? new VisitBoundary(0, save.Act > 0 ? save.First : 0, save.Act > 1 ? save.Second : 0, 0, 0);
        _visit = entry with { Number = newest + 1 };
        _supersededProgress = new[] { selected.ProgressChecksum, other?.ProgressChecksum }
            .OfType<string>().Distinct().ToArray();
    }
}
