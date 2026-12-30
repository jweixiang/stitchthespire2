using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using MegaCrit.Sts2.Core.Runs;

namespace StitchtheSpire2.Core;

[JsonConverter(typeof(JsonStringEnumConverter<StreamPolicy>))]
internal enum StreamPolicy
{
    Reset,
    Continue,
    Resume
}

// Kept as names in both files so a future reordering cannot change a save.
[JsonConverter(typeof(JsonStringEnumConverter<ActOutcome>))]
internal enum ActOutcome
{
    Unplayed,
    RunSeed,
    Full,
    MapOnly,
    RelicFallback,
    MapOnlyRelicFallback,
    RestoreFailed,
    LegacyStitched
}

/// <summary>Seeds and progress for the profile's current run.</summary>
internal sealed class StitchActiveRunFile
{
    // Only the storage serializer uses snake_case. Checksums and pending
    // files have their own formats, including field names and order.
    public int Schema { get; set; }

    public string ModVersion { get; set; } = "";
    public string GameVersion { get; set; } = "";

    // Records before 1.0.5 can only be adopted by Standard runs.
    [JsonPropertyName("game_mode")]
    public GameMode? Mode { get; set; }

    // Records written before 1.1 have no options and retain the old rules.
    [JsonPropertyName("stream_policy")]
    public StreamPolicy? Policy { get; set; }

    public bool? AvoidRepeatAncients { get; set; }

    [JsonPropertyName("run_seed_snapshot"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RunSeedSnapshot? Snapshot { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ActCheckpoint? BeforeBacktrack { get; set; }

    // Only v1.1.0 used this field in its progress checksum.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SecondDeparture { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public VisitBoundary? Visit { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ActCheckpoint[]? EarlierVisits { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? SupersededProgress { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? OlderProgress { get; set; }

    // Older builds also saved the opening streams on a first switch in
    // Act 3. Verify those bytes, but only an Act 2 switch needs them again.
    internal RunSeedSnapshot? SuspendedOpening => (ReseededActs & 2) == 2 && Act2 != RunSeed ? Snapshot : null;
    internal long StoredRevision => Visit?.Number ?? 0;
    internal bool SaveConflict { get; set; }
    internal bool UnsupportedRoute { get; set; }
    internal int RewindCount { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ProgressChecksum { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PlanChecksum { get; set; }

    // Replaying a plan can reuse the seed and start time. Keep the ID
    // first so a truncated file can still identify a different run.
    [JsonPropertyOrder(-1), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? RunId { get; set; }

    // A failed opening check keeps the run map-only after Continue.
    public bool ReplayTrusted { get; set; } = true;
    public bool FixedFirstAct { get; set; }

    // Null only on legacy records. Each bit corresponds to a zero-based act.
    public int? ReseededActs { get; set; }

    // Keep typed spelling and blanks separate from the canonical seeds.
    public string?[]? Inputs { get; set; }
    public ActOutcome[]? Results { get; set; }

    // Before 1.0.4, records kept only canonical seeds. Upgrades use them
    // for validation and leave slot one null when all three inputs are unknown.
    internal string?[] OriginalInputs() => Inputs ?? new string?[] { null, Act2, Act3 };

    internal string?[]? HistoryInputs() => Inputs is [not null, _, _] ? Inputs : null;

    public string RunSeed { get; set; } = "";
    public long StartTime { get; set; }

    public string Act1 { get; set; } = "";
    public string Act2 { get; set; } = "";
    public string Act3 { get; set; } = "";
    public string Note { get; set; } = "Continue uses this record to restore the current run's seeds and progress.";
}

// The game keeps only the opening seed in history. Key the other seeds
// by the same start time as the game's history entry.
internal sealed class StitchHistorySeedsFile
{
    public const int SchemaVersion = 1;
    public int Schema { get; set; }

    [JsonRequired]
    public Dictionary<string, JsonElement> Entries { get; set; } = new();

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }

    public string Note { get; set; } =
        "Per-act seeds of ended runs, keyed by run start time, used by the mod to label the " +
        "Run History screen. The game's history file keeps only the run seed.";
}

internal sealed class StitchHistorySeedsEntry
{
    [JsonPropertyName("game_mode")]
    public GameMode Mode { get; set; } = GameMode.Standard;

    internal bool Matches(RunHistory history) =>
        history.IsCustomGame && history.Players is not { Count: > 1 } &&
        StitchState.SupportsMode(history.GameMode) && history.GameMode == Mode &&
        history.Seed == RunSeed && history.StartTime == StartTime;

    internal string[] Seeds() => new[]
    {
        string.IsNullOrEmpty(Act1) ? RunSeed : Act1,
        string.IsNullOrEmpty(Act2) ? RunSeed : Act2,
        string.IsNullOrEmpty(Act3) ? RunSeed : Act3
    };

    public string?[]? Inputs { get; set; }
    public ActOutcome[]? Results { get; set; }
    public long StartTime { get; set; }
    public string RunSeed { get; set; } = "";
    public string Act1 { get; set; } = "";
    public string Act2 { get; set; } = "";
    public string Act3 { get; set; } = "";
    public string RecordedAt { get; set; } = "";
}
