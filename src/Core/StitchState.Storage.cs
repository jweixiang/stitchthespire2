using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace StitchtheSpire2.Core;

internal static partial class StitchState
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter<GameMode>() }
    };

    /// <summary>Save profile number, updated when the game initializes/switches profiles.</summary>
    private static int _profileId = 1;

    /// <summary>Test hook: lets the offline harness avoid Godot's user-data directory.</summary>
    internal static string? DataDirectoryOverride { get; set; }

    /// <summary>Test hook: chooses the save/profile number without touching SaveManager.</summary>
    internal static int? ProfileIdOverride { get; set; }

    private static string? _resolvedDir;

    // user://<platform>/<account>/modded/StitchtheSpire2/
    private static string Dir => DataDirectoryOverride ?? (_resolvedDir ??= ResolveDirectory());

    private static string ResolveDirectory()
    {
        string scoped = UserDataPathProvider.GetAccountScopedBasePath("modded/StitchtheSpire2");
        if (string.IsNullOrWhiteSpace(scoped))
            throw new InvalidOperationException("The game did not provide an account directory.");
        string global = ProjectSettings.GlobalizePath(scoped);
        if (string.IsNullOrWhiteSpace(global) || !Path.IsPathFullyQualified(global))
            throw new InvalidOperationException("The account directory did not resolve to an absolute path.");
        return global;
    }

    private static string ActiveRunPath => Path.Combine(Dir, $"active_run{CurrentProfileId()}.json");
    private static string BackupPath => Path.Combine(Dir, $"active_run{CurrentProfileId()}.backup.json");

    private static SeedFileStore.ActivePair? _activeFiles;

    private static SeedFileStore.ActivePair RunFiles(long time) =>
        new(ActiveRunPath, time > 0 ? BackupPath : null);

    private static void DeleteActiveRecord(SeedFileStore.ActivePair? files, RunIdentity owner,
        SavedProgress? progress = null, SeedFileStore.ActivePair.MenuBaseline? baseline = null)
    {
        try
        {
            // The game can log a failed deletion and still return normally.
            // A pending save can also rename its temporary file after we return.
            var saves = SaveManager.Instance;
            if (saves.CurrentRunSaveTask is { IsCompleted: false } || saves.HasRunSave) return;
            bool authorized = progress == null || baseline is { AllKnown: true } &&
                (baseline.Primary == null && baseline.Backup == null ||
                  MatchingMenuProgress(baseline, owner, progress.Value, out _) != null);
            bool removed = authorized && files != null && files.IsProfile(ActiveRunPath) && files.Remove(baseline);
            if (!removed) SetNotice(RecordNotice.WriteFailed, CurrentRun);
        }
        catch (Exception e)
        {
            SetNotice(RecordNotice.WriteFailed, CurrentRun);
            Warn($"[StitchtheSpire2] could not delete the active run: {e.Message}");
        }
    }

    // History outlives the active record and follows the game's save profile.
    private static string HistorySeedsPath => Path.Combine(Dir, $"history_seeds{CurrentProfileId()}.json");

    /// <summary>How many finished-run records to keep; older entries are pruned first.</summary>
    private const int HistorySeedLimit = 300;

    private static int CurrentProfileId() => ProfileIdOverride ?? _profileId;

    public static void LoadPersisted()
    {
        ClearActiveMemory();
        // A missing account must stop startup before any file is read or written.
        _ = Dir;
        LoadSettings();
        ClearDraft();
    }

    private static StitchActiveRunFile SnapshotActiveRun()
    {
        var record = new StitchActiveRunFile
        {
            Schema = RecordSchema,
            ModVersion = ModHealth.ModVersion,
            GameVersion = ModHealth.GameVersion,
            Mode = _mode,
            Policy = ActivePolicy,
            AvoidRepeatAncients = AvoidRepeatAncients,
            Snapshot = OpeningSnapshot,
            BeforeBacktrack = _previousAct,
            Visit = _visit,
            EarlierVisits = _firstAct == null ? null : [_firstAct],
            SupersededProgress = _supersededProgress,
            RunSeed = _key,
            StartTime = _startTime,
            RunId = _runId,
            ReplayTrusted = ActRoomReplay.Trusted,
            FixedFirstAct = FixedFirstAct,
            ReseededActs = (UsesActSeed(1) ? 2 : 0) | (UsesActSeed(2) ? 4 : 0),
            Inputs = _inputs,
            Results = _results,
            Act1 = ActiveSeeds[0],
            Act2 = ActiveSeeds[1],
            Act3 = ActiveSeeds[2]
        };
        record.PlanChecksum = PlanChecksum(record);
        record.ProgressChecksum = ProgressChecksum(record, record.PlanChecksum);
        return record;
    }

    private static void PersistActiveRun(bool newRun = false)
    {
        try
        {
            var record = SnapshotActiveRun();
            _lastProgress = record.ProgressChecksum;
            string json = JsonSerializer.Serialize(record, JsonOptions);
            var files = _activeFiles ??= RunFiles(record.StartTime);
            bool saved = files.IsProfile(ActiveRunPath) && files.Save(json, newRun);
            if (!saved) SetNotice(RecordNotice.WriteFailed, CurrentRun);
            else if (Notice == RecordNotice.WriteFailed) SetNotice(RecordNotice.None);
        }
        catch (Exception e)
        {
            SetNotice(RecordNotice.WriteFailed, CurrentRun);
            Warn($"[StitchtheSpire2] could not persist the active run seeds: {e.Message}");
        }
    }

    // Both files have already passed the save's seed, mode and start-time checks.
    private static bool SamePlan(StitchActiveRunFile a, StitchActiveRunFile b) =>
        a.Act2 == b.Act2 && a.Act3 == b.Act3 && a.FixedFirstAct == b.FixedFirstAct &&
        (a.Policy ?? StreamPolicy.Reset) == (b.Policy ?? StreamPolicy.Reset) &&
        (a.AvoidRepeatAncients ?? false) == (b.AvoidRepeatAncients ?? false) &&
        a.OriginalInputs().SequenceEqual(b.OriginalInputs());

    private static StitchActiveRunFile? FindMatchingActiveRun(string key, SerializableRun save,
        out RecordNotice notice, out bool progressConflict, bool historyOnly = false)
    {
        progressConflict = false;
        var progress = SavedProgress.From(save);
        var owner = new RunIdentity(key, save.StartTime, save.GameMode);
        if (!historyOnly) _activeFiles = RunFiles(save.StartTime);
        var file = ReadActiveRunFile(ActiveRunPath, owner, progress, out notice, out var primaryText);
        if (progress.Act is < 0 or >= ActCount || notice == RecordNotice.Incompatible ||
            (notice == RecordNotice.Busy && !historyOnly))
        {
            return file;
        }

        // An interrupted write can leave the primary one transition behind.
        bool legacyPlan = file is { PlanChecksum: null, Policy: not null };
        RecordNotice backupNotice = RecordNotice.Missing;
        string? backupText = null;
        var backup = save.StartTime > 0 ? ReadActiveRunFile(BackupPath, owner, progress, out backupNotice,
            out backupText, file == null ? null : primaryText) : null;
        if (notice == RecordNotice.Mismatch && !EarlierCopy(primaryText, backupText, owner.StartTime, ActiveRunPath))
        {
            // A matching backup is evidence of a stitched run even in Act 1.
            progressConflict = backup != null && backupNotice == RecordNotice.None;
            return null;
        }
        // Even a complete primary needs a baseline for repairing its sibling.
        // A locked backup may contain a different run or a later visit.
        if (backupNotice == RecordNotice.Busy && (!historyOnly || legacyPlan))
        {
            notice = RecordNotice.Busy;
            return null;
        }
        if (backupNotice == RecordNotice.Incompatible) backup = null;
        if (backup != null && notice == RecordNotice.Corrupt && RejectsRepair(primaryText, owner, backup)) return null;
        // Keep damaged foreign copies out of repair. Two valid records with
        // different IDs must reach ResolveProgress so neither wins by position.
        if (file != null && backupNotice == RecordNotice.Corrupt && RejectsRepair(backupText, owner, file))
        {
            // A checked run ID lets the primary advance on its own. Without
            // one, keep both originals until the conflicting copy is gone.
            if (file.RunId != null) backupNotice = RecordNotice.Mismatch;
            backupText = null;
            backup = null;
        }
        if (file != null && backup != null && legacyPlan && file.Results != null && backup.Results != null &&
            file.Results.SequenceEqual(backup.Results) && backup.Policy != null &&
            (!SamePlan(file, backup) || (file.ProgressChecksum == null && ProgressChecksum(file) != ProgressChecksum(backup))))
        {
            notice = RecordNotice.Corrupt;
            return null;
        }

        var selected = ResolveProgress(file, backup, progress);
        if (selected == null)
        {
            // An identified run with no matching visit must warn even when
            // the player still uses the opening seed. Neither copy can repair it.
            progressConflict = file != null || backup != null;
            if (progressConflict) notice = RecordNotice.Mismatch;
            return null;
        }
        bool fromBackup = ReferenceEquals(selected, backup);
        if (!historyOnly)
        {
            if (notice != RecordNotice.Mismatch) _activeFiles!.Observe(ActiveRunPath, primaryText);
            if (save.StartTime > 0 && backupNotice is RecordNotice.None or RecordNotice.Corrupt or RecordNotice.Missing)
                _activeFiles!.Observe(BackupPath, backupText);
            AdoptVisit(selected, fromBackup ? file : backup, progress);
        }
        if (notice == RecordNotice.Mismatch) notice = RecordNotice.None; // The earlier file stays untouched.
        else if (fromBackup)
            notice = notice == RecordNotice.Missing ? RecordNotice.RecoveredMissing : RecordNotice.RecoveredCorrupt;
        return selected;
    }

    internal static bool TryValidateRecord(StitchActiveRunFile file, out string reason)
    {
        if (file.Schema != RecordSchema)
            reason = $"the record uses schema {file.Schema}, and this build requires {RecordSchema}";
        else if (!ModHealth.IsSupportedVersion(file.GameVersion))
            reason = $"the record was made on game v{file.GameVersion}, which is older than the supported v{ModHealth.MinimumGameVersion}";
        else if (!ModVersionsMatch(file.ModVersion, ModHealth.ModVersion))
            reason = $"the record was made by mod {file.ModVersion}, and this is {ModHealth.ModVersion}";
        else
        {
            reason = "";
            return true;
        }
        return false;
    }

    /// <summary>
    /// Patch releases share records. Mod 1.1.x can also read 1.0.x records.
    /// A missing or unparsable version is accepted.
    /// </summary>
    private static bool ModVersionsMatch(string? stored, string? current)
    {
        if (ModHealth.ParseVersion(stored) is not { } saved || ModHealth.ParseVersion(current) is not { } running)
            return true;
        return saved.Major == running.Major && (saved.Minor == running.Minor ||
            running is { Major: 1, Minor: 1 } && saved.Minor == 0);
    }

    // StartTime is also the name of the game's <start_time>.run file.
    private static bool PersistHistorySeedsEntry(StitchHistorySeedsEntry entry)
    {
        try
        {
            var update = new StitchHistorySeedsFile
            {
                Schema = StitchHistorySeedsFile.SchemaVersion,
                Entries = { [HistoryKey(entry.StartTime)] = JsonSerializer.SerializeToElement(entry, JsonOptions) }
            };
            SeedFileStore.WriteEdit(HistorySeedsPath, JsonSerializer.Serialize(update, JsonOptions));
            return true;
        }
        catch (Exception e)
        {
            Warn($"[StitchtheSpire2] could not persist the run-history seeds: {e.Message}");
            return false;
        }
    }

    internal static void CheckUniqueFields(JsonElement value)
    {
        var fields = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in value.EnumerateObject())
            if (!fields.Add(field.Name)) throw new JsonException("duplicate record field");
    }

    private static JsonElement HistoryRows(JsonElement root)
    {
        CheckUniqueFields(root);
        if (!root.TryGetProperty("schema", out var schema) || !schema.TryGetInt32(out int version) ||
            version != StitchHistorySeedsFile.SchemaVersion ||
            !root.TryGetProperty("entries", out var entries) || entries.ValueKind != JsonValueKind.Object)
            throw new JsonException("preserving unreadable or incompatible run-history seeds");
        return entries;
    }

    private static StitchHistorySeedsFile ParseHistory(string json)
    {
        var root = JsonSerializer.Deserialize<JsonElement>(json);
        try
        {
            var rows = HistoryRows(root);
            if (json.Contains("\\u", StringComparison.Ordinal)) CheckText(root);
            CheckUniqueFields(rows);
            foreach (var row in rows.EnumerateObject()) CheckUniqueFields(row.Value);
            return root.Deserialize<StitchHistorySeedsFile>(JsonOptions)!;
        }
        catch (InvalidOperationException e) { throw new JsonException("invalid history data", e); }
    }

    private static StitchHistorySeedsEntry? HistoryEntry(string key, JsonElement row) =>
        row.Deserialize<StitchHistorySeedsEntry>(JsonOptions) is { StartTime: > 0 } entry &&
        key == HistoryKey(entry.StartTime) && SupportsMode(entry.Mode) ? entry : null;

    internal static bool ValidHistoryEdit(string json)
    {
        var entries = ParseHistory(json).Entries;
        // A staged row replaces the whole entry. Older histories can still be
        // displayed with fallback labels, but an edit must supply all seeds.
        if (entries.Count == 0) return false;
        foreach (var (key, row) in entries)
        {
            var entry = HistoryEntry(key, row);
            if (entry == null || string.IsNullOrWhiteSpace(entry.RunSeed) || entry.Act1 != entry.RunSeed ||
                string.IsNullOrWhiteSpace(entry.Act2) || string.IsNullOrWhiteSpace(entry.Act3)) return false;
            if (entry.Results is { } results && (results.Length != ActCount || results[0] != ActOutcome.RunSeed ||
                results.Any(result => !Enum.IsDefined(result)))) return false;
            if (entry.Inputs is { } inputs && (inputs.Length != ActCount ||
                !MatchesInput(inputs[1], entry.Act2, entry.RunSeed) || !MatchesInput(inputs[2], entry.Act3, entry.RunSeed)))
                return false;
        }
        return true;

        static bool MatchesInput(string? input, string actSeed, string runSeed)
        {
            if (input == null) return false;
            string seed = SeedHelper.CanonicalizeSeed(input);
            return (string.IsNullOrWhiteSpace(seed) ? runSeed : seed) == actSeed;
        }
    }

    private static long HistoryStart(string key, JsonElement row) =>
        row.TryGetProperty("start_time", out var start) && start.ValueKind == JsonValueKind.Number &&
        start.TryGetInt64(out long time) && time > 0 && key == HistoryKey(time) ? time : 0;

    internal static string MergeHistory(string existing, string updates)
    {
        var history = ParseHistory(existing);
        foreach (var (key, entry) in ParseHistory(updates).Entries)
            history.Entries[key] = entry;
        if (history.Entries.Count > HistorySeedLimit)
        {
            history.Entries = history.Entries.OrderByDescending(pair => HistoryStart(pair.Key, pair.Value))
                .Take(HistorySeedLimit).ToDictionary();
        }
        return JsonSerializer.Serialize(history, JsonOptions);
    }

    /// <summary>The per-act seed record of the history entry that started at <paramref name="startTime"/>.</summary>
    internal static bool TryReadHistorySeedsEntry(long startTime, out StitchHistorySeedsEntry entry)
    {
        entry = null!;
        if (startTime <= 0) return false;
        try
        {
            // Merge pending writes first. Only the selected row needs to
            // deserialize for display, even if another row has a bad field.
            string path = HistorySeedsPath;
            string json;
            try { json = SeedFileStore.Read(path); }
            catch (JsonException) { json = File.ReadAllText(path); }
            using var file = JsonDocument.Parse(json);
            string key = HistoryKey(startTime);
            JsonElement row = default;
            foreach (var field in HistoryRows(file.RootElement).EnumerateObject())
            {
                try { if (!field.NameEquals(key)) continue; }
                catch (InvalidOperationException) { continue; }
                if (row.ValueKind != JsonValueKind.Undefined) return false;
                row = field.Value;
            }
            if (row.ValueKind != JsonValueKind.Object) return false;
            CheckUniqueFields(row);
            if (HistoryEntry(key, row) is not { } found) return false;
            entry = found;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string HistoryKey(long startTime) =>
        startTime.ToString(CultureInfo.InvariantCulture);

    private static StitchActiveRunFile ReadActiveRunHeader(JsonElement root)
    {
        CheckUniqueFields(root);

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

    private readonly record struct RunIdentity(string Seed, long StartTime, GameMode Mode, Guid? Id = null);

    // Complete top-level fields can rule out a repair even if the rest of
    // the file was lost. Only ReadIdentity can establish ownership.
    private static (Guid? Id, string? Plan, bool Conflict) InspectIdentity(string? json, RunIdentity run)
    {
        if (json == null) return default;
        Guid? id = null;
        string? plan = null;
        var fields = new HashSet<string>(StringComparer.Ordinal);
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        var reader = new Utf8JsonReader(bytes, isFinalBlock: false, state: default);
        try
        {
            while (reader.Read())
            {
                if (reader.CurrentDepth != 1 || reader.TokenType != JsonTokenType.PropertyName) continue;
                try
                {
                    string? name = reader.GetString();
                    if (name is not ("run_id" or "plan_checksum" or "run_seed" or "start_time" or "game_mode" or
                        "schema" or "mod_version" or "game_version")) continue;
                    if (!fields.Add(name)) return (id, plan, true);
                    int start = (int)reader.BytesConsumed;
                    if (!reader.Read())
                    {
                        // An interrupted write can contain every GUID digit
                        // and still lack the closing quote. Such a prefix
                        // can veto a repair, never authorize one.
                        if (name == "run_id")
                        {
                            var tail = Encoding.UTF8.GetString(bytes.AsSpan(start)).AsSpan().TrimStart();
                            if (tail.Length == 37 && tail[0] == '"' && Guid.TryParseExact(tail[1..], "D", out var complete))
                                id = complete;
                        }
                        break;
                    }
                    string? value = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
                    bool number = reader.TokenType == JsonTokenType.Number;
                    if (name == "run_id" && value != null && reader.TryGetGuid(out var guid)) id = guid;
                    if (name == "plan_checksum" && value is { Length: 64 } && value.All(char.IsAsciiHexDigit)) plan = value;
                    bool conflict = name switch
                    {
                        "schema" => !number || !reader.TryGetInt32(out int schema) || schema != RecordSchema,
                        "mod_version" => value == null || !ModVersionsMatch(value, ModHealth.ModVersion),
                        "game_version" => value == null || !ModHealth.IsSupportedVersion(value),
                        "run_seed" => !string.IsNullOrWhiteSpace(value) && value != run.Seed,
                        "start_time" => number && reader.TryGetInt64(out long time) &&
                            time > 0 && time != run.StartTime,
                        "game_mode" when number => reader.TryGetInt32(out int index) &&
                            Enum.IsDefined((GameMode)index) && (GameMode)index != run.Mode,
                        "game_mode" => Enum.TryParse<GameMode>(value, true, out var mode) &&
                            Enum.IsDefined(mode) && mode != run.Mode,
                        _ => false
                    };
                    if (conflict) return (id, plan, true);
                }
                // A lone surrogate can fail to decode even in syntactically valid JSON.
                catch (InvalidOperationException) { }
            }
        }
        catch (JsonException) { } // Keep fields read before a syntax error.
        return (id, plan, false);
    }

    private static bool RejectsRepair(string? text, RunIdentity owner, StitchActiveRunFile intact, bool history = false)
    {
        var evidence = InspectIdentity(text, owner);
        return evidence.Conflict || evidence.Id != null && evidence.Id != intact.RunId ||
            (history || evidence.Id == null) && evidence.Plan != null && evidence.Plan != intact.PlanChecksum;
    }

    private static RunIdentity? ReadIdentity(string text, out JsonElement root, bool requireProgress = false)
    {
        root = default;
        try
        {
            root = JsonSerializer.Deserialize<JsonElement>(text);
            var header = ReadActiveRunHeader(root);
            if (string.IsNullOrWhiteSpace(header.RunSeed) || header.StartTime < 0 ||
                !TryValidateRecord(header, out _)) return null;
            Guid? id = root.TryGetProperty("run_id", out var field) ? field.Deserialize<Guid?>() : null;
            if (id == Guid.Empty) return null;
            if (requireProgress && (root.Deserialize<StitchActiveRunFile>(JsonOptions) is not { } file ||
                !ValidResults(file, root) || !CheckProgress(file))) return null;
            return new RunIdentity(header.RunSeed, header.StartTime, ReadMode(root, header.ModVersion), id);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    internal static bool ValidActiveEdit(string json, string? legacyTarget)
    {
        if (ReadIdentity(json, out var root, requireProgress: true) is not { } run)
            // Keep an incompatible format visible so Continue reports it instead of overwriting it.
            return legacyTarget == null && root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("schema", out _) && !TryValidateRecord(ReadActiveRunHeader(root), out _);
        return legacyTarget == null || ReadIdentity(legacyTarget, out _) != null ||
            run.Id != null && InspectIdentity(legacyTarget, run) is (null, null, false);
    }

    // A death can leave an older pair. An interrupted start may replace just one file.
    private static bool EarlierCopy(string? text, string? other, long startTime, string path)
    {
        if (text == null || other == null || text == other ||
            ReadIdentity(text, out _, requireProgress: true) is not { StartTime: > 0 } prior ||
            prior.StartTime >= startTime || ReadIdentity(other, out var root, requireProgress: true) is not { } current ||
            current.StartTime != startTime) return false;
        if (prior.Id != null || current.Id != null)
            return prior.Id != null && current.Id != null && prior.Id != current.Id;

        // Neither old file has a run ID. Trust only the independently saved
        // copy. The older file and its unverified stage stay outside our writes.
        string? staged = SeedFileStore.UnverifiedOpening(path);
        if (staged == null || ReadIdentity(staged, out var pending, requireProgress: true) != current) return false;
        var original = pending.Deserialize<StitchActiveRunFile>(JsonOptions)!;
        if (!HasOriginal110Checksum(original) || original.BeforeBacktrack != null || original.SecondDeparture != null)
            return false;
        if (staged == other) return true;

        // Continue upgrades the backup in place. Its progress can advance,
        // but the starting options and literal inputs must still agree.
        var upgraded = root.Deserialize<StitchActiveRunFile>(JsonOptions)!;
        return upgraded.PlanChecksum != null && upgraded.ReplayTrusted == original.ReplayTrusted &&
            SamePlan(original, upgraded);
    }

    private static bool IsLegacyMenuRecord(StitchActiveRunFile file) =>
        file is { RunId: null, PlanChecksum: null, Visit: null } &&
        (HasOriginal110Checksum(file) ||
         ModHealth.ParseVersion(file.ModVersion) is { Major: 1, Minor: 0, Build: <= 5 } &&
         file.ProgressChecksum == null && file.Policy == null && file.AvoidRepeatAncients == null);

    // This only suppresses a warning for a later ordinary run. It cannot
    // authorize adopting, repairing or removing a file from the earlier run.
    private static bool IsEarlierRun(SeedFileStore.ActivePair.MenuBaseline baseline, long startTime)
    {
        if (!baseline.AllKnown || (baseline.Primary ?? baseline.Backup) is not { } first ||
            ReadIdentity(first, out var firstRoot, requireProgress: true) is not { StartTime: > 0 } prior ||
            prior.StartTime >= startTime) return false;

        var original = firstRoot.Deserialize<StitchActiveRunFile>(JsonOptions)!;
        if (original.PlanChecksum == null && !IsLegacyMenuRecord(original)) return false;
        if (baseline.Backup is not { } second || first == second) return true;
        if (ReadIdentity(second, out var secondRoot, requireProgress: true) != prior) return false;
        var other = secondRoot.Deserialize<StitchActiveRunFile>(JsonOptions)!;
        return (other.PlanChecksum != null || IsLegacyMenuRecord(other)) &&
            original.ReplayTrusted == other.ReplayTrusted && SamePlan(original, other);
    }

    private static StitchActiveRunFile? MatchingLiveProgress(SavedProgress save)
    {
        var file = SnapshotActiveRun();
        return SelectSavedProgress(file, save) && CoversSave(file, save) ? file : null;
    }

    private static StitchActiveRunFile? MatchingMenuProgress(SeedFileStore.ActivePair.MenuBaseline baseline,
        RunIdentity owner, SavedProgress save, out bool preserveRecords, bool historyOnly = false)
    {
        preserveRecords = false;
        string? primary = baseline.Primary, backup = baseline.Backup;
        string? torn = null;
        bool correctedTime = false;
        bool Read(string? text, out StitchActiveRunFile? file)
        {
            file = null;
            if (text == null) return true;
            if (ReadIdentity(text, out var root) is not { } identity)
            {
                // Only a syntax error can leave the root undefined. History
                // can use its sibling, but deletion needs both copies.
                if (!historyOnly || root.ValueKind != JsonValueKind.Undefined) return false;
                torn = text;
                return true;
            }
            if (identity.Seed != owner.Seed || identity.Mode != owner.Mode ||
                owner.Id != null && owner.Id != identity.Id) return false;
            file = root.Deserialize<StitchActiveRunFile>(JsonOptions);
            if (file == null) return false;
            if (file.PlanChecksum == null && (!historyOnly || !baseline.AllKnown || file.StartTime <= 0 ||
                file.StartTime != owner.StartTime || !IsLegacyMenuRecord(file))) return false;
            // A damaged timestamp must still agree with the original plan checksum.
            correctedTime |= file.StartTime != owner.StartTime;
            file.StartTime = owner.StartTime;
            return ValidResults(file, root) && SelectSavedProgress(file, save);
        }
        try
        {
            if (historyOnly && EarlierCopy(primary, backup, owner.StartTime, ActiveRunPath)) primary = null;
            else if (historyOnly && EarlierCopy(backup, primary, owner.StartTime, BackupPath)) backup = null;
            if (!Read(primary, out var first) || !Read(primary == backup ? null : backup, out var second)) return null;
            if (torn != null && (first ?? second) is { } intact && RejectsRepair(torn, owner, intact, history: true))
                return null;
            var (legacy, other) = first is { PlanChecksum: null } ? (first, second) : (second, first);
            if (legacy is not { PlanChecksum: null })
            {
                // Both copies can be upgraded before a later write fails.
                // Compare their verified checkpoints for history only.
                preserveRecords = first is { RunId: null } && second is { RunId: null } &&
                    first.ProgressChecksum != second.ProgressChecksum;
                if (preserveRecords && (!historyOnly || correctedTime || owner.StartTime <= 0)) return null;
                return ResolveProgress(first, second, save,
                    historyOnly ? ProgressUse.MenuHistory : ProgressUse.MenuDeletion);
            }

            preserveRecords = true;
            if (torn != null || correctedTime || other != null && legacy.ReplayTrusted != other.ReplayTrusted) return null;
            if (other is { PlanChecksum: not null })
            {
                // A read-only sibling can lag behind after Continue. Use the
                // upgraded outcomes only if both plans agree and the upgraded
                // record itself covers this save. Neither file can be removed.
                if (other.ModVersion != ModHealth.ModVersion || !CoversSave(other, save)) return null;
                return ResolveProgress(legacy, other, save) != null ? other : null;
            }
            // Unconverted 1.1.0 copies must be identical. For 1.0.3 the
            // saved player stream can disambiguate two different switch masks.
            if (legacy.ModVersion == "1.1.0" && primary != backup ||
                other != null && legacy.ModVersion != other.ModVersion) return null;
            return ResolveProgress(legacy, other, save);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    private static GameMode ReadMode(JsonElement root, string version)
    {
        GameMode? mode = root.TryGetProperty("game_mode", out var field)
            ? field.Deserialize<GameMode?>(JsonOptions) : null;
        if (mode is { } value) return Enum.IsDefined(value) ? value : throw new JsonException("unknown game mode");
        if (ModHealth.ParseVersion(version) is { Major: 1 } mod && (mod.Minor > 0 || mod.Build >= 5))
            throw new JsonException("missing game mode");
        return GameMode.Standard;
    }

    private static StitchActiveRunFile? ReadActiveRunFile(string path, RunIdentity owner,
        SavedProgress progress, out RecordNotice notice, out string? text, string? validated = null)
    {
        text = null;
        int act = progress.Act;
        notice = RecordNotice.None;
        try
        {
            text = SeedFileStore.Read(path);
            // Keep both write baselines, but validate identical progress only once.
            if (text == validated) return null;
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            var header = ReadActiveRunHeader(root);
            if ((!string.IsNullOrWhiteSpace(header.RunSeed) && header.RunSeed != owner.Seed) ||
                (header.StartTime > 0 && header.StartTime != owner.StartTime))
            {
                notice = RecordNotice.Mismatch;
                return null;
            }
            // Return the version evidence even if we cannot decode the writer's modes or snapshot.
            if (!TryValidateRecord(header, out _))
            {
                notice = RecordNotice.Incompatible;
                return header;
            }

            if (ReadMode(root, header.ModVersion) != owner.Mode)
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
                !MatchesPlayerSeed(file, outcomes, act, progress.PlayerSeed))
            {
                notice = RecordNotice.Mismatch;
                return null;
            }
            if (file == null || string.IsNullOrWhiteSpace(file.RunSeed) ||
                (string.IsNullOrWhiteSpace(file.Act2) && string.IsNullOrWhiteSpace(file.Act3)) ||
                (!string.IsNullOrEmpty(file.Act1) && file.Act1 != file.RunSeed) ||
                file.StartTime < 0 || file.StartTime != owner.StartTime ||
                !ValidResults(file, root) || !SelectSavedProgress(file, progress))
            {
                throw new JsonException("missing or inconsistent act data");
            }
            return file;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            notice = RecordNotice.Missing;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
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

    private static void Warn(string message) => ModLog.Warn(message);
}
