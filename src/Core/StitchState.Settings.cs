using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace StitchtheSpire2.Core;

internal static partial class StitchState
{
    private static string SettingsPath => Path.Combine(Dir, "settings.json");

    private const string PanelKey = "panel_expanded";
    private const string LegacyPanelKey = "PanelExpanded";
    private const string PolicyKey = "stream_policy";
    private const string AncientsKey = "avoid_repeat_ancients";

    // A startup lock can hide the other controls. Save explicit choices only.
    private static readonly Dictionary<string, object> SettingsEdits = new();
    private static bool _retrySettings;
    private static bool _optionsShown;

    public static bool PanelExpanded { get; private set; } = true;
    internal static StreamPolicy PreferredPolicy { get; private set; } = StreamPolicy.Resume;
    internal static bool PreferUniqueAncients { get; private set; }

    public static void SetPanelExpanded(bool expanded) =>
        SettingsEdits[PanelKey] = PanelExpanded = expanded;

    internal static void SetPreferredPolicy(StreamPolicy policy)
    {
        PreferredPolicy = Enum.IsDefined(policy) ? policy : StreamPolicy.Resume;
        SettingsEdits[PolicyKey] = PreferredPolicy;
    }

    internal static void SetUniqueAncients(bool avoidRepeatAncients) =>
        SettingsEdits[AncientsKey] = PreferUniqueAncients = avoidRepeatAncients;

    private static void LoadSettings()
    {
        SettingsEdits.Clear();
        _optionsShown = false;
        PanelExpanded = true;
        PreferredPolicy = StreamPolicy.Resume;
        PreferUniqueAncients = false;
        _retrySettings = !TryLoadSettings();
    }

    internal static void OpenSettings()
    {
        RetrySettings(keepLayout: true);
        _optionsShown = true;
    }

    internal static void RetrySettings(bool keepLayout)
    {
        if (!keepLayout) _optionsShown = false;
        if (_retrySettings) SyncSettings(keepLayout);
    }

    public static void PersistSettings() => SyncSettings(keepLayout: true);

    private static void SyncSettings(bool keepLayout)
    {
        if (SettingsEdits.Count != 0)
        {
            try
            {
                if (SeedFileStore.WriteEdit(SettingsPath, JsonSerializer.Serialize(SettingsEdits, JsonOptions)))
                    SettingsEdits.Clear();
                else _retrySettings = true;
            }
            catch (Exception e)
            {
                _retrySettings = true;
                Warn($"[StitchtheSpire2] could not persist settings: {e.Message}");
            }
        }

        // A late read may fill unseen options. Keep the rows and choices the
        // player has already seen until they enter a new lobby.
        if (!_retrySettings || _optionsShown) return;
        bool expanded = PanelExpanded;
        _retrySettings = !TryLoadSettings() || SettingsEdits.Count != 0 || (keepLayout && PanelExpanded != expanded);
        if (keepLayout) PanelExpanded = expanded;
    }

    private static bool TryLoadSettings()
    {
        try
        {
            var settings = ParseSettings(SeedFileStore.ReadCurrent(SettingsPath, out bool deferred));
            if (!SettingsEdits.ContainsKey(PanelKey))
                PanelExpanded = ReadBool(settings.GetValueOrDefault(PanelKey)) ?? PanelExpanded;
            if (!SettingsEdits.ContainsKey(PolicyKey))
                PreferredPolicy = ReadPolicy(settings.GetValueOrDefault(PolicyKey)) ?? PreferredPolicy;
            if (!SettingsEdits.ContainsKey(AncientsKey))
                PreferUniqueAncients = ReadBool(settings.GetValueOrDefault(AncientsKey)) ?? PreferUniqueAncients;
            return !deferred;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException or JsonException)
        {
            return true; // Keep defaults until the player makes an edit.
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool? ReadBool(JsonElement field) =>
        field.ValueKind is JsonValueKind.True or JsonValueKind.False ? field.GetBoolean() : null;

    private static StreamPolicy? ReadPolicy(JsonElement field)
    {
        if (field.ValueKind != JsonValueKind.String) return null;
        string? name = field.GetString()?.Trim();
        return Enum.TryParse<StreamPolicy>(name, out var policy) && Enum.GetName(policy) == name ? policy : null;
    }

    internal static bool ValidSettingsEdit(string json)
    {
        bool known = false;
        foreach (var (name, value) in SettingsFields(json))
        {
            if (name is not (PolicyKey or PanelKey or LegacyPanelKey or AncientsKey)) continue;
            if (name == PolicyKey ? ReadPolicy(value) == null : ReadBool(value) == null) return false;
            known = true;
        }
        return known;
    }

    // JsonElement decodes escaped surrogates lazily, even in nested fields.
    private static void CheckText(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.String) _ = value.GetString();
        else if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray()) CheckText(item);
        }
        else if (value.ValueKind == JsonValueKind.Object)
        {
            foreach (var field in value.EnumerateObject())
            {
                _ = field.Name;
                CheckText(field.Value);
            }
        }
    }

    private static IEnumerable<(string, JsonElement)> SettingsFields(string json)
    {
        var root = JsonSerializer.Deserialize<JsonElement>(json);
        if (root.ValueKind != JsonValueKind.Object) throw new JsonException("expected a settings object");

        bool escaped = json.Contains("\\u", StringComparison.Ordinal);
        foreach (var field in root.EnumerateObject())
        {
            string name;
            try
            {
                name = field.Name;
                if (escaped) CheckText(field.Value);
            }
            catch (InvalidOperationException) { continue; } // Ignore only the damaged field.
            yield return (name, field.Value);
        }
    }

    private static Dictionary<string, JsonElement> ParseSettings(string json)
    {
        var settings = new Dictionary<string, JsonElement>();
        foreach (var (name, value) in SettingsFields(json)) settings[name] = value;
        if (settings.Remove(LegacyPanelKey, out var legacy) && ReadBool(legacy) != null &&
            ReadBool(settings.GetValueOrDefault(PanelKey)) == null)
            settings[PanelKey] = legacy;
        return settings;
    }

    // Each edit can change a single option. Only fill defaults once the
    // original file is readable and all explicit choices have been applied.
    internal static string ResolveSettings(string? previous, string edits, bool includeDefaults)
    {
        var merged = new Dictionary<string, JsonElement>();
        if (previous != null)
        {
            try { merged = ParseSettings(previous); }
            catch (JsonException) { } // An explicit edit can replace malformed settings.
        }
        foreach (var (key, value) in ParseSettings(edits)) merged[key] = value;
        if (includeDefaults)
        {
            merged.TryAdd(PanelKey, JsonSerializer.SerializeToElement(true));
            merged.TryAdd(PolicyKey, JsonSerializer.SerializeToElement(StreamPolicy.Resume, JsonOptions));
            merged.TryAdd(AncientsKey, JsonSerializer.SerializeToElement(false));
        }
        return JsonSerializer.Serialize(merged, JsonOptions);
    }
}
