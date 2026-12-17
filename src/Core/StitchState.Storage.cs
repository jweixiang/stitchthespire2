using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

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
        LoadSettings();
        ClearDraft();
    }

    private static void LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath))
            {
                return;
            }

            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(SettingsPath));
            JsonElement root = document.RootElement;

            // "panel_expanded" is the current key; "PanelExpanded" is what builds
            // before the rename wrote, so an existing preference survives it.
            if (TryReadBool(root, "panel_expanded", out bool expanded) ||
                TryReadBool(root, "PanelExpanded", out expanded))
            {
                PanelExpanded = expanded;
            }
        }
        catch
        {
            // A missing or unreadable settings file just keeps the default.
        }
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
            WriteJson(SettingsPath, new StitchSettingsFile { PanelExpanded = PanelExpanded });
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
        RunSeed = _key,
        StartTime = _startTime,
        ReplayTrusted = ActRoomReplay.Trusted,
        FixedFirstAct = FixedFirstAct,
        ReseededActs = (WasReseeded(1) ? 2 : 0) | (WasReseeded(2) ? 4 : 0),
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
            WriteJson(ActiveRunPath, record);
            // Recovery requires a positive, exact start time on both sides.
            if (record.StartTime > 0)
            {
                WriteJson(BackupPath, record);
            }
            if (Notice == RecordNotice.WriteFailed)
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

    // A mismatched or unsupported primary is never bypassed with an older copy.
    private static StitchActiveRunFile? FindMatchingActiveRun(
        string key, long startTime, GameMode mode, out RecordNotice notice)
    {
        var file = ReadActiveRunFile(ActiveRunPath, out notice);
        if (file != null)
        {
            if (!Matches(file, key, startTime, mode))
            {
                notice = RecordNotice.Mismatch;
                return null;
            }
            return file;
        }

        if (startTime > 0)
        {
            var backup = ReadActiveRunFile(BackupPath, out _);
            if (backup != null && backup.StartTime == startTime && Matches(backup, key, startTime, mode))
            {
                notice = notice == RecordNotice.Missing
                    ? RecordNotice.RecoveredMissing : RecordNotice.RecoveredCorrupt;
                return backup;
            }
        }
        return null;
    }

    private static bool Matches(StitchActiveRunFile file, string key, long startTime, GameMode mode)
    {
        if (file.RunSeed != key || (file.Mode ?? GameMode.Standard) != mode)
        {
            return false;
        }
        return file.StartTime == 0 || startTime == 0 || file.StartTime == startTime;
    }

    /// <summary>
    /// A record is only adopted when it has this build's schema, was written by
    /// this mod line and on a game build this release still supports (v0.115.0 or
    /// newer). A record from an older, unsupported build is refused rather than
    /// guessed at.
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
    /// Compares the major/minor part of two mod version strings, so a patch
    /// release can still read records written by the previous patch. A missing
    /// or unparsable value is accepted.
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

        return storedMajor == currentMajor && storedMinor == currentMinor;
    }

    /// <summary>
    /// Adds or replaces the per-act seed record of one finished run. The record
    /// is keyed by start time because that is the name of the game's history
    /// file (`&lt;start_time&gt;.run`), so the history screen can find it later
    /// without parsing or modifying that file.
    /// </summary>
    private static void PersistHistorySeedsEntry(StitchHistorySeedsEntry entry)
    {
        try
        {
            StitchHistorySeedsFile? existing = ReadHistorySeedsFile();
            if ((existing == null && File.Exists(HistorySeedsPath)) ||
                (existing != null && existing.Schema != StitchHistorySeedsFile.SchemaVersion))
            {
                Warn("[StitchtheSpire2] preserving unreadable or incompatible run-history seeds");
                return;
            }
            var file = existing ?? new StitchHistorySeedsFile();
            file.Schema = StitchHistorySeedsFile.SchemaVersion;
            file.Entries ??= new Dictionary<string, StitchHistorySeedsEntry>();

            string key = HistoryKey(entry.StartTime);
            file.Entries[key] = entry;

            if (file.Entries.Count > HistorySeedLimit)
            {
                // Keep the newest entries. The run history itself is capped by
                // the game's cloud-save rules, so a much larger map only hides
                // records that can never be opened again.
                string[] stale = file.Entries.Values
                    .OrderByDescending(e => e.StartTime)
                    .Skip(HistorySeedLimit)
                    .Select(e => HistoryKey(e.StartTime))
                    .ToArray();
                foreach (string staleKey in stale)
                {
                    file.Entries.Remove(staleKey);
                }
            }

            WriteJson(HistorySeedsPath, file);
        }
        catch (Exception e)
        {
            Warn($"[StitchtheSpire2] could not persist the run-history seeds: {e.Message}");
        }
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
            return JsonSerializer.Deserialize<StitchHistorySeedsFile>(File.ReadAllText(path), JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    private static string HistoryKey(long startTime) =>
        startTime.ToString(CultureInfo.InvariantCulture);

    private static StitchActiveRunFile? ReadActiveRunFile(string path, out RecordNotice notice)
    {
        notice = RecordNotice.None;
        try
        {
            var file = JsonSerializer.Deserialize<StitchActiveRunFile>(File.ReadAllText(path), JsonOptions);
            // Let the version gate report incompatibility even when a future
            // format has different fields. Never restore a backup over it.
            if (file != null && !string.IsNullOrWhiteSpace(file.RunSeed) && !TryValidateRecord(file, out _))
            {
                return file;
            }
            if (file == null || string.IsNullOrWhiteSpace(file.RunSeed) ||
                (string.IsNullOrWhiteSpace(file.Act2) && string.IsNullOrWhiteSpace(file.Act3)) ||
                (!string.IsNullOrEmpty(file.Act1) && file.Act1 != file.RunSeed) ||
                file.StartTime < 0 || !ValidResults(file))
            {
                throw new JsonException("missing or inconsistent act data");
            }
            return file;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            notice = RecordNotice.Missing;
        }
        catch (Exception e)
        {
            notice = RecordNotice.Corrupt;
            Warn($"[StitchtheSpire2] cannot read {Path.GetFileName(path)}: {e.Message}");
        }
        return null;
    }

    private static void WriteJson<T>(string path, T payload)
    {
        Directory.CreateDirectory(Dir);
        string json = JsonSerializer.Serialize(payload, JsonOptions);

        // Write next to the target first so a killed process cannot leave a
        // half-written seed file behind.
        string temp = path + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, path, overwrite: true);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception e)
        {
            Warn($"[StitchtheSpire2] could not delete {Path.GetFileName(path)}: {e.Message}");
        }
    }

    private static void Warn(string message)
    {
        ModLog.Warn(message);
    }
}
