using System.Collections.Generic;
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

/// <summary>
/// The live mirror of the Custom Run panel's three seed fields.
/// Rewritten on every edit and emptied whenever the game exits, so the file
/// never describes a previous session.
/// </summary>
internal sealed class StitchDraftFile
{
    public const string NoteText =
        "Live mirror of the in-game ACT1/ACT2/ACT3 seed fields. The mod rewrites this " +
        "file on every edit and empties it when the game exits; edit the seeds in game.";

    [JsonPropertyName("version")]
    public int Version { get; set; } = 1;

    [JsonPropertyName("act1")]
    public string Act1 { get; set; } = "";

    [JsonPropertyName("act2")]
    public string Act2 { get; set; } = "";

    [JsonPropertyName("act3")]
    public string Act3 { get; set; } = "";

    [JsonPropertyName("updated_at")]
    public string UpdatedAt { get; set; } = "";

    [JsonPropertyName("note")]
    public string Note { get; set; } = NoteText;
}

/// <summary>
/// The seeds of the run that is currently in progress. Kept apart from the
/// draft so closing the game can empty the panel without losing the ability to
/// continue a stitched run after a restart.
/// </summary>
internal sealed class StitchActiveRunFile
{
    public const string NoteText =
        "Seeds of the run in progress, used only so Continue keeps Act 2/3 stitched. " +
        "This is not the Custom Run input; run_seeds.json mirrors the input fields.";

    /// <summary>
    /// The record format this build writes. A record with any other value is
    /// refused rather than guessed at.
    /// </summary>
    [JsonPropertyName("schema")]
    public int Schema { get; set; }

    [JsonPropertyName("mod_version")]
    public string ModVersion { get; set; } = "";

    [JsonPropertyName("game_version")]
    public string GameVersion { get; set; } = "";

    // Records before 1.0.5 can only be adopted by Standard runs.
    [JsonPropertyName("game_mode")]
    public GameMode? Mode { get; set; }

    // Records written before 1.1 have no options and retain the old rules.
    [JsonPropertyName("stream_policy")]
    public StreamPolicy? Policy { get; set; }

    [JsonPropertyName("avoid_repeat_ancients")]
    public bool? AvoidRepeatAncients { get; set; }

    [JsonPropertyName("run_seed_snapshot")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RunSeedSnapshot? Snapshot { get; set; }

    [JsonPropertyName("before_backtrack")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BacktrackCheckpoint? BeforeBacktrack { get; set; }

    [JsonPropertyName("second_departure")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SecondDeparture { get; set; }

    [JsonPropertyName("progress_checksum")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ProgressChecksum { get; set; }

    /// <summary>
    /// False when the run-start room replay self-check failed before this record
    /// was written. Continue then keeps Act 2/3 map-only instead of trusting a
    /// replay this build already proved wrong.
    /// </summary>
    [JsonPropertyName("replay_trusted")]
    public bool ReplayTrusted { get; set; } = true;

    [JsonPropertyName("fixed_first_act")]
    public bool FixedFirstAct { get; set; }

    // Null only on legacy records. Each bit corresponds to a zero-based act.
    [JsonPropertyName("reseeded_acts")]
    public int? ReseededActs { get; set; }

    // Keep typed spelling and blanks separate from the canonical seeds.
    [JsonPropertyName("inputs")]
    public string?[]? Inputs { get; set; }

    // Before 1.0.4, records kept only canonical seeds. Upgrades use them
    // for validation and leave slot one null when all three inputs are unknown.
    internal string?[] OriginalInputs() => Inputs ?? new string?[] { null, Act2, Act3 };

    internal string?[]? HistoryInputs() => Inputs is [not null, _, _] ? Inputs : null;

    [JsonPropertyName("results")]
    public ActOutcome[]? Results { get; set; }

    [JsonPropertyName("run_seed")]
    public string RunSeed { get; set; } = "";

    [JsonPropertyName("start_time")]
    public long StartTime { get; set; }

    [JsonPropertyName("act1")]
    public string Act1 { get; set; } = "";

    [JsonPropertyName("act2")]
    public string Act2 { get; set; } = "";

    [JsonPropertyName("act3")]
    public string Act3 { get; set; } = "";

    [JsonPropertyName("note")]
    public string Note { get; set; } = NoteText;
}

/// <summary>
/// Per-act seeds of runs that have already ended, so the Run History screen can
/// show them. The game's own history record only keeps the run seed, and the
/// active-run record is deleted on victory/abandon, so this file is the durable
/// copy. It is account-scoped and keyed by the history entry's start time.
/// </summary>
internal sealed class StitchHistorySeedsFile
{
    public const int SchemaVersion = 1;

    [JsonPropertyName("schema")]
    public int Schema { get; set; }

    [JsonPropertyName("entries")]
    public Dictionary<string, StitchHistorySeedsEntry> Entries { get; set; } = new();

    [JsonPropertyName("note")]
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

    [JsonPropertyName("inputs")]
    public string?[]? Inputs { get; set; }

    [JsonPropertyName("results")]
    public ActOutcome[]? Results { get; set; }

    [JsonPropertyName("start_time")]
    public long StartTime { get; set; }

    [JsonPropertyName("run_seed")]
    public string RunSeed { get; set; } = "";

    [JsonPropertyName("act1")]
    public string Act1 { get; set; } = "";

    [JsonPropertyName("act2")]
    public string Act2 { get; set; } = "";

    [JsonPropertyName("act3")]
    public string Act3 { get; set; } = "";

    [JsonPropertyName("recorded_at")]
    public string RecordedAt { get; set; } = "";
}

internal sealed class StitchSettingsFile
{
    [JsonPropertyName("panel_expanded")]
    public bool PanelExpanded { get; set; } = true;

    [JsonPropertyName("stream_policy")]
    public StreamPolicy Policy { get; set; } = StreamPolicy.Resume;

    [JsonPropertyName("avoid_repeat_ancients")]
    public bool AvoidRepeatAncients { get; set; }
}
