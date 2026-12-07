using System.Text.Json.Serialization;

namespace StitchtheSpire2.Core;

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

    /// <summary>
    /// False when the run-start room replay self-check failed before this record
    /// was written. Continue then keeps Act 2/3 map-only instead of trusting a
    /// replay this build already proved wrong.
    /// </summary>
    [JsonPropertyName("replay_trusted")]
    public bool ReplayTrusted { get; set; } = true;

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

internal sealed class StitchSettingsFile
{
    [JsonPropertyName("panel_expanded")]
    public bool PanelExpanded { get; set; } = true;
}
