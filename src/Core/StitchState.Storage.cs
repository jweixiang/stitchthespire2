using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace StitchtheSpire2.Core;

/// <summary>
/// The file side of <see cref="StitchState"/>: account-scoped paths, the
/// session mirror, the per-profile active-run record and the settings file.
///
/// Split out so the run/act logic stays readable; both halves are the same
/// class.
/// </summary>
internal static partial class StitchState
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter<GameMode>() }
    };

    /// <summary>Save profile number, updated when the game initializes/switches profiles.</summary>
    private static int _profileId = 1;

    /// <summary>Test hook: lets the offline harness avoid Godot's user-data directory.</summary>
    internal static string? DataDirectoryOverride { get; set; }

    /// <summary>Test hook: chooses the save/profile number without touching SaveManager.</summary>
    internal static int? ProfileIdOverride { get; set; }

    private static string? _resolvedDir;

    /// <summary>
    /// Files live per Steam account and inside the game's own "modded"
    /// namespace:
    ///
    ///   user://&lt;platform&gt;/&lt;account&gt;/modded/StitchtheSpire2/
    ///
    /// This keeps two accounts on the same PC from sharing seed files.
    /// </summary>
    private static string Dir
    {
        get
        {
            if (DataDirectoryOverride != null)
            {
                return DataDirectoryOverride;
            }

            return _resolvedDir ??= ResolveDirectory();
        }
    }

    private static string ResolveDirectory()
    {
        try
        {
            string scoped = UserDataPathProvider.GetAccountScopedBasePath("modded/StitchtheSpire2");
            string global = ProjectSettings.GlobalizePath(scoped);
            if (!string.IsNullOrEmpty(global))
            {
                return global;
            }
        }
        catch (Exception e)
        {
            Warn($"[StitchtheSpire2] could not resolve the account-scoped data directory: {e.Message}");
        }

        return Path.Combine(OS.GetUserDataDir(), "StitchtheSpire2");
    }

    private static string DraftPath => Path.Combine(Dir, "run_seeds.json");
    private static string SettingsPath => Path.Combine(Dir, "settings.json");

    /// <summary>
    /// The active-run record follows the save profile: save/profile 1 uses
    /// active_run1.json, profile 2 active_run2.json, and so on. Starting a run
    /// in another profile can therefore never overwrite this profile's record.
    /// </summary>
    private static string ActiveRunPath => Path.Combine(Dir, $"active_run{CurrentProfileId()}.json");
    private static string BackupPath => Path.Combine(Dir, $"active_run{CurrentProfileId()}.backup.json");

    private static void DeleteActiveRecord()
    {
        TryDelete(BackupPath);
        TryDelete(ActiveRunPath);
    }

    /// <summary>
    /// Per-act seeds for finished runs, keyed by the run-history entry's start
    /// time. Kept per profile because the game's history directory is per
    /// profile too. Unlike the active-run record this file is never deleted at
    /// run end: the history screen needs it afterwards.
    /// </summary>
    private static string HistorySeedsPath => Path.Combine(Dir, $"history_seeds{CurrentProfileId()}.json");

    /// <summary>How many finished-run records to keep; older entries are pruned first.</summary>
    private const int HistorySeedLimit = 300;

    private static int CurrentProfileId() => ProfileIdOverride ?? _profileId;

    /// <summary>
    /// Startup: load the panel setting, then blank both the draft fields and
    /// their mirror.
    /// </summary>
    public static void LoadPersisted()
    {
        _shuttingDown = false;
        try { SeedFileStore.CleanOrphanedStages(Dir); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Warn($"[StitchtheSpire2] could not check pending seed files: {e.Message}");
        }
        LoadSettings();
        ClearDraft();
    }

    // Until the first successful read, only the controls the player used
    // have known values. The other controls still show startup defaults.
    private static Dictionary<string, object>? _settingsEdits;

    private static void RememberSetting(string key, object value)
    {
        if (_settingsEdits != null) _settingsEdits[key] = value;
    }

    private static void LoadSettings()
    {
        _settingsEdits = null;
        PanelExpanded = true;
        SetOptions(StreamPolicy.Resume, false);
        if (!TryLoadSettings()) _settingsEdits = new();
    }

    private static JsonElement ParseSettings(string json)
    {
        var settings = JsonSerializer.Deserialize<JsonElement>(json);
        return settings.ValueKind == JsonValueKind.Object
            ? settings : throw new JsonException("expected a settings object");
    }

    // Both arguments may be partial edits from successive locked saves.
    // Leave missing keys out until the original settings can be read.
    private static string MergeSettings(string previous, string edits)
    {
        var merged = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(previous)
            ?? throw new JsonException("expected a settings object");
        foreach (var field in ParseSettings(edits).EnumerateObject())
        {
            merged[field.Name] = field.Value;
        }
        return JsonSerializer.Serialize(merged, JsonOptions);
    }

    private static bool TryLoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath))
            {
                return true;
            }

            JsonElement root = SeedFileStore.ReadAndRetry(SettingsPath, ParseSettings, MergeSettings);

            // "panel_expanded" is the current key; "PanelExpanded" is what builds
            // before the rename wrote, so an existing preference survives it.
            if (TryReadBool(root, "panel_expanded", out bool expanded) ||
                TryReadBool(root, "PanelExpanded", out expanded))
            {
                PanelExpanded = expanded;
            }
            if (root.TryGetProperty("stream_policy", out JsonElement policy) &&
                policy.ValueKind == JsonValueKind.String &&
                Enum.TryParse(policy.GetString(), out StreamPolicy parsed) && Enum.IsDefined(parsed))
            {
                PreferredPolicy = parsed;
            }
            if (TryReadBool(root, "avoid_repeat_ancients", out bool avoidRepeat))
            {
                PreferUniqueAncients = avoidRepeat;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        catch (JsonException)
        {
            // An invalid settings file can be replaced on the next edit.
        }
        return true;
    }

    private static bool TryReadBool(JsonElement root, string name, out bool value)
    {
        value = false;
        if (!root.TryGetProperty(name, out JsonElement element))
        {
            return false;
        }

        if (element.ValueKind != JsonValueKind.True && element.ValueKind != JsonValueKind.False)
        {
            return false;
        }

        value = element.GetBoolean();
        return true;
    }

    public static void PersistSettings()
    {
        try
        {
            if (_settingsEdits is { } edits)
            {
                if (edits.Count != 0)
                {
                    SeedFileStore.Write(SettingsPath, JsonSerializer.Serialize(edits, JsonOptions), MergeSettings);
                    edits.Clear();
                }
                if (TryLoadSettings()) _settingsEdits = null;
                return;
            }
            WriteJson(SettingsPath, new StitchSettingsFile
            {
                PanelExpanded = PanelExpanded,
                Policy = PreferredPolicy,
                AvoidRepeatAncients = PreferUniqueAncients
            });
        }
        catch (Exception e)
        {
            Warn($"[StitchtheSpire2] could not persist settings: {e.Message}");
        }
    }

    private static void PersistDraft()
    {
        try
        {
            WriteJson(DraftPath, new StitchDraftFile
            {
                Act1 = DraftSeeds[0],
                Act2 = DraftSeeds[1],
                Act3 = DraftSeeds[2],
                UpdatedAt = DateTimeOffset.Now.ToString("O")
            });
        }
        catch (Exception e)
        {
            Warn($"[StitchtheSpire2] could not persist the seed mirror: {e.Message}");
        }
    }

    private static StitchActiveRunFile SnapshotActiveRun() => new()
    {
        Schema = RecordSchema,
        ModVersion = ModHealth.ModVersion,
        GameVersion = ModHealth.GameVersion,
        Mode = _mode,
        Policy = ActivePolicy,
        AvoidRepeatAncients = AvoidRepeatAncients,
        Snapshot = OpeningSnapshot,
        BeforeBacktrack = _beforeBacktrack,
        // A successful Act 3 reload proves the old Act 2 save was
        // replaced. Carry its signature only across a live backtrack.
        SecondDeparture = _beforeBacktrack?.Act == 2 ? _secondDeparture : null,
        RunSeed = _key,
        StartTime = _startTime,
        ReplayTrusted = ActRoomReplay.Trusted,
        FixedFirstAct = FixedFirstAct,
        ReseededActs = (UsesActSeed(1) ? 2 : 0) | (UsesActSeed(2) ? 4 : 0),
        Inputs = _inputs,
        Results = _results,
        Act1 = ActiveSeeds[0],
        Act2 = ActiveSeeds[1],
        Act3 = ActiveSeeds[2]
    };

    private static void PersistActiveRun()
    {
        try
        {
            var record = SnapshotActiveRun();
            record.ProgressChecksum = ProgressChecksum(record);
            string json = JsonSerializer.Serialize(record, JsonOptions);
            // An unavailable primary must not prevent a healthy backup from
            // receiving the same transition. Both copies use immutable text.
            bool saved = SaveCopy(ActiveRunPath, json);
            if (record.StartTime > 0)
            {
                saved &= SaveCopy(BackupPath, json);
            }
            if (!saved)
            {
                SetNotice(RecordNotice.WriteFailed, CurrentRun);
            }
            else if (Notice == RecordNotice.WriteFailed)
            {
                SetNotice(RecordNotice.None);
            }
        }
        catch (Exception e)
        {
            SetNotice(RecordNotice.WriteFailed, CurrentRun);
            Warn($"[StitchtheSpire2] could not persist the active run seeds: {e.Message}");
        }
    }

    private static bool SaveCopy(string path, string json)
    {
        try
        {
            SeedFileStore.Write(path, json);
            return true;
        }
        catch (Exception e)
        {
            Warn($"[StitchtheSpire2] could not persist {Path.GetFileName(path)}: {e.Message}");
            return false;
        }
    }

    // Both files have already passed the save's seed, mode and start-time checks.
    private static bool SamePlan(StitchActiveRunFile a, StitchActiveRunFile b) =>
        a.Act2 == b.Act2 && a.Act3 == b.Act3 && a.FixedFirstAct == b.FixedFirstAct &&
        (a.Policy ?? StreamPolicy.Reset) == (b.Policy ?? StreamPolicy.Reset) &&
        (a.AvoidRepeatAncients ?? false) == (b.AvoidRepeatAncients ?? false) &&
        a.OriginalInputs().SequenceEqual(b.OriginalInputs());

    private static StitchActiveRunFile? FindMatchingActiveRun(
        string key, SerializableRun save, int act, ulong? playerSeed, out RecordNotice notice,
        bool historyOnly = false)
    {
        var bag = SavedRelicBag(save);
        StitchActiveRunFile? Read(string path, out RecordNotice status) =>
            ReadActiveRunFile(path, key, save, act, bag, playerSeed, out status);

        var file = Read(ActiveRunPath, out notice);
        if (save.StartTime <= 0 || act < 0 || act >= ActCount ||
            notice == RecordNotice.Mismatch || (notice == RecordNotice.Busy && !historyOnly) ||
            (file != null && !TryValidateRecord(file, out _)))
        {
            return file;
        }

        // A lost staged write can leave a readable primary one transition
        // behind, or leave the provisional verdict from before self-check.
        bool behind = file?.Results?[act] == ActOutcome.Unplayed;
        bool provisional = file is { ReplayTrusted: true, ReseededActs: 0 };
        bool unsigned = file is { ProgressChecksum: null, Policy: not null };
        if (file != null && !behind && !provisional && !unsigned)
        {
            return file;
        }
        var backup = Read(BackupPath, out _);
        if (backup == null || !TryValidateRecord(backup, out _))
        {
            return file;
        }
        if (file != null)
        {
            // Early 1.1 records have no checksum. When two copies claim
            // the same progress but disagree, preserve the evidence.
            if (unsigned && file.Results != null && backup.Results != null &&
                file.Results.SequenceEqual(backup.Results) && file.Policy == backup.Policy &&
                (!SamePlan(file, backup) || ProgressChecksum(file) != ProgressChecksum(backup)))
            {
                notice = RecordNotice.Corrupt;
                return null;
            }
            // Never resolve an explicit conflict by guessing which file is
            // newer. A failed self-check is final for the same run.
            if ((backup.ReplayTrusted && (!behind || !file.ReplayTrusted)) ||
                !SamePlan(file, backup) || backup.Results == null || backup.Results[act] == ActOutcome.Unplayed ||
                (act > 0 && !playerSeed.HasValue) || !MatchesPlayerSeed(backup, backup.Results, act, playerSeed))
            {
                return file;
            }
        }
        notice = notice == RecordNotice.Missing
            ? RecordNotice.RecoveredMissing : RecordNotice.RecoveredCorrupt;
        return backup;
    }

    /// <summary>
    /// Checks the record's schema, game version and mod version before adoption.
    /// </summary>
    internal static bool TryValidateRecord(StitchActiveRunFile file, out string reason)
    {
        reason = "";
        if (file.Schema != RecordSchema)
        {
            reason =
                $"the record uses schema {file.Schema}, and this build requires {RecordSchema}";
            return false;
        }

        if (!ModHealth.IsSupportedVersion(file.GameVersion))
        {
            reason =
                $"the record was made on game v{file.GameVersion}, which is older than the supported v{ModHealth.MinimumGameVersion}";
            return false;
        }

        if (!ModVersionsMatch(file.ModVersion, ModHealth.ModVersion))
        {
            reason =
                $"the record was made by mod {file.ModVersion}, and this is {ModHealth.ModVersion}";
            return false;
        }

        return true;
    }

    /// <summary>
    /// Patch releases share records. Mod 1.1.x can also read 1.0.x records.
    /// A missing or unparsable version is accepted.
    /// </summary>
    private static bool ModVersionsMatch(string? stored, string? current)
    {
        if (string.IsNullOrWhiteSpace(stored) || string.IsNullOrWhiteSpace(current))
        {
            return true;
        }

        if (!ModHealth.TryParseVersion(stored, out int storedMajor, out int storedMinor, out _) ||
            !ModHealth.TryParseVersion(current, out int currentMajor, out int currentMinor, out _))
        {
            return true;
        }

        return storedMajor == currentMajor &&
            (storedMinor == currentMinor || (currentMajor == 1 && currentMinor == 1 && storedMinor == 0));
    }

    /// <summary>
    /// Adds or replaces the per-act seed record of one finished run. The record
    /// is keyed by start time because that is the name of the game's history
    /// file (`&lt;start_time&gt;.run`), so the history screen can find it later
    /// without parsing or modifying that file.
    /// </summary>
    private static bool PersistHistorySeedsEntry(StitchHistorySeedsEntry entry)
    {
        try
        {
            var update = new StitchHistorySeedsFile
            {
                Schema = StitchHistorySeedsFile.SchemaVersion,
                Entries = { [HistoryKey(entry.StartTime)] = entry }
            };
            SeedFileStore.Write(HistorySeedsPath, JsonSerializer.Serialize(update, JsonOptions), MergeHistory);
            return true;
        }
        catch (Exception e)
        {
            Warn($"[StitchtheSpire2] could not persist the run-history seeds: {e.Message}");
            return false;
        }
    }

    // Also runs on a retry worker. Only the two immutable JSON strings are
    // inputs, so a profile switch cannot redirect or change an older update.
    private static string MergeHistory(string existing, string updates)
    {
        static StitchHistorySeedsFile Parse(string json)
        {
            var file = JsonSerializer.Deserialize<StitchHistorySeedsFile>(json, JsonOptions);
            if (file?.Schema != StitchHistorySeedsFile.SchemaVersion || file.Entries == null ||
                file.Entries.Values.Any(entry => entry == null))
            {
                throw new JsonException("preserving unreadable or incompatible run-history seeds");
            }
            return file;
        }

        var history = Parse(existing);
        foreach (var (key, entry) in Parse(updates).Entries)
        {
            history.Entries[key] = entry;
        }
        if (history.Entries.Count > HistorySeedLimit)
        {
            history.Entries = history.Entries.OrderByDescending(pair => pair.Value.StartTime)
                .Take(HistorySeedLimit).ToDictionary();
        }
        return JsonSerializer.Serialize(history, JsonOptions);
    }

    /// <summary>The per-act seed record of the history entry that started at <paramref name="startTime"/>.</summary>
    internal static bool TryReadHistorySeedsEntry(long startTime, out StitchHistorySeedsEntry entry)
    {
        entry = null!;
        if (startTime == 0)
        {
            return false;
        }

        StitchHistorySeedsFile? file = ReadHistorySeedsFile();
        if (file == null ||
            file.Schema != StitchHistorySeedsFile.SchemaVersion ||
            file.Entries == null)
        {
            return false;
        }

        if (file.Entries.TryGetValue(HistoryKey(startTime), out StitchHistorySeedsEntry? found) &&
            found != null)
        {
            entry = found;
            return true;
        }

        return false;
    }

    private static StitchHistorySeedsFile? ReadHistorySeedsFile()
    {
        try
        {
            string path = HistorySeedsPath;
            if (!File.Exists(path))
            {
                return null;
            }
            return JsonSerializer.Deserialize<StitchHistorySeedsFile>(SeedFileStore.Read(path, MergeHistory), JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    private static string HistoryKey(long startTime) =>
        startTime.ToString(CultureInfo.InvariantCulture);

    private static StitchActiveRunFile ReadActiveRunHeader(JsonElement root)
    {
        string Text(string name) => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()! : "";

        bool hasSchema = root.TryGetProperty("schema", out var schema);
        var header = new StitchActiveRunFile
        {
            Schema = schema.ValueKind == JsonValueKind.Number && schema.TryGetInt32(out int version) ? version : 0,
            ModVersion = Text("mod_version"),
            GameVersion = Text("game_version"),
            RunSeed = Text("run_seed"),
            StartTime = root.TryGetProperty("start_time", out var start) && start.ValueKind == JsonValueKind.Number &&
                start.TryGetInt64(out long time) ? time : 0
        };
        if (!hasSchema && header.ModVersion == "" && header.GameVersion == "" && header.RunSeed == "" &&
            header.StartTime == 0 && !root.TryGetProperty("game_mode", out _))
        {
            throw new JsonException("missing record header");
        }
        return header;
    }

    internal static bool CanReplaceActiveRun(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                TryValidateRecord(ReadActiveRunHeader(document.RootElement), out _);
        }
        catch (JsonException) { return false; }
    }

    private static StitchActiveRunFile? ReadActiveRunFile(string path, string key, SerializableRun save,
        int act, SerializableRelicGrabBag? savedBag, ulong? playerSeed, out RecordNotice notice)
    {
        long startTime = save.StartTime;
        notice = RecordNotice.None;
        try
        {
            using var document = JsonDocument.Parse(SeedFileStore.Read(path));
            var root = document.RootElement;
            var header = ReadActiveRunHeader(root);
            if ((!string.IsNullOrWhiteSpace(header.RunSeed) && header.RunSeed != key) ||
                (header.StartTime > 0 && header.StartTime != startTime))
            {
                notice = RecordNotice.Mismatch;
                return null;
            }
            // Return the version evidence even if we cannot decode the writer's modes or snapshot.
            if (!TryValidateRecord(header, out _))
            {
                return header;
            }

            GameMode? storedMode = root.TryGetProperty("game_mode", out var field)
                ? field.Deserialize<GameMode?>(JsonOptions) : null;
            if (storedMode is { } value && !Enum.IsDefined(value))
            {
                throw new JsonException("unknown game mode");
            }
            if (storedMode == null && ModHealth.TryParseVersion(header.ModVersion, out int major,
                out int minor, out int patch) && major == 1 && (minor > 0 || patch >= 5))
            {
                throw new JsonException("missing game mode");
            }
            if ((storedMode ?? GameMode.Standard) != save.GameMode)
            {
                notice = RecordNotice.Mismatch;
                return null;
            }

            // Zero is usable only when both sides lack a timestamp.
            var file = root.Deserialize<StitchActiveRunFile>(JsonOptions);
            // A current full stitch whose declared seed contradicts the
            // game's RNG must still be refused, even with a readable backup.
            if (file?.Results is { Length: ActCount } outcomes && act is 1 or 2 &&
                FollowsActSeed(outcomes[act]) && file.Inputs is { Length: ActCount } inputs &&
                !string.IsNullOrWhiteSpace(act == 1 ? file.Act2 : file.Act3) &&
                inputs[act] is string input && SeedHelper.CanonicalizeSeed(input) != (act == 1 ? file.Act2 : file.Act3) &&
                !MatchesPlayerSeed(file, outcomes, act, playerSeed))
            {
                notice = RecordNotice.Mismatch;
                return null;
            }
            if (file == null || string.IsNullOrWhiteSpace(file.RunSeed) ||
                (string.IsNullOrWhiteSpace(file.Act2) && string.IsNullOrWhiteSpace(file.Act3)) ||
                (!string.IsNullOrEmpty(file.Act1) && file.Act1 != file.RunSeed) ||
                file.StartTime < 0 || file.StartTime != startTime ||
                !SelectSavedProgress(file, save, act) || !ValidResults(file, root, act, savedBag))
            {
                throw new JsonException("missing or inconsistent act data");
            }
            return file;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            notice = RecordNotice.Missing;
        }
        catch (Exception e) when (SeedFileStore.IsBusy(path, e))
        {
            // The unreadable primary might belong to another run or version.
            // Do not treat an exclusive lock as evidence of corruption.
            notice = RecordNotice.Busy;
            Warn($"[StitchtheSpire2] seed record is in use: {e.Message}");
        }
        catch (Exception e)
        {
            notice = RecordNotice.Corrupt;
            Warn($"[StitchtheSpire2] cannot read {Path.GetFileName(path)}: {e.Message}");
        }
        return null;
    }

    private static void WriteJson<T>(string path, T payload) =>
        SeedFileStore.Write(path, JsonSerializer.Serialize(payload, JsonOptions));

    private static void TryDelete(string path)
    {
        try
        {
            SeedFileStore.Write(path, null);
        }
        catch (Exception e)
        {
            SetNotice(RecordNotice.WriteFailed, CurrentRun);
            Warn($"[StitchtheSpire2] could not delete {Path.GetFileName(path)}: {e.Message}");
        }
    }

    private static void Warn(string message)
    {
        ModLog.Warn(message);
    }
}
