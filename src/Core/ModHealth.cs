using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MegaCrit.Sts2.Core.Debug;

namespace StitchtheSpire2.Core;

internal enum ModHealthState
{
    Ok,
    Degraded,
    Disabled
}

internal enum GameVersionVerdict
{
    /// <summary>The build is the one this release was verified against.</summary>
    Ok,

    /// <summary>The build is newer than the verified one; the mod stays enabled.</summary>
    Unverified,

    /// <summary>The build is older than the minimum this release supports.</summary>
    Unsupported,

    /// <summary>The version text could not be read or parsed; the gate is skipped.</summary>
    Unknown
}

internal readonly record struct PatchRequirement(string Name, bool Critical, Func<bool> IsApplied);

/// <summary>One private/compiler-generated field the mod reflects on at runtime.</summary>
internal readonly record struct FieldRequirement(
    string Name,
    FieldInfo? Field,
    Type ExpectedType,
    bool Critical);

// Missing optional bindings leave stitching available. A missing required
// binding or an unsupported game version disables it for the whole session.
internal static class ModHealth
{
    public static readonly string ModVersion = ReadModVersion();
    public const string MinimumGameVersion = "0.115.0";
    public const string TestedGameVersion = "0.115.0";
    private static readonly Version Minimum = new(MinimumGameVersion);
    private static readonly Version Tested = new(TestedGameVersion);

    public static ModHealthState State { get; private set; } = ModHealthState.Ok;

    /// <summary>Human-readable reason for a non-Ok state (English, log-level detail).</summary>
    public static string Reason { get; private set; } = "";

    /// <summary>The live game version, normalized (no leading "v"); empty when unreadable.</summary>
    public static string GameVersion { get; private set; } = "";

    public static bool Usable => State != ModHealthState.Disabled;

    /// <summary>
    /// Raised when the health state is changed at runtime (a late root-seed
    /// failure, for example). The Custom Run panel listens so a mod that disables
    /// itself mid-session is visible immediately instead of only in the log.
    /// </summary>
    public static event Action? Changed;

    public static void ResetForTest()
    {
        State = ModHealthState.Ok;
        Reason = "";
        GameVersion = "";
    }

    /// <summary>Called once from the mod initializer, after every patch is applied.</summary>
    public static void Evaluate(
        IReadOnlyList<PatchRequirement> requirements,
        IReadOnlyList<FieldRequirement>? fieldRequirements = null)
    {
        GameVersion = ReadGameVersion();
        CheckGameVersion(GameVersion);
        EvaluatePatches(requirements);
        if (fieldRequirements != null) EvaluateFields(fieldRequirements);
        LogSummary();
    }

    public static void CheckGameVersion(string gameVersion)
    {
        var verdict = CompareGameVersion(gameVersion, out string detail);
        if (verdict == GameVersionVerdict.Unsupported) Disable(detail);
        else if (verdict != GameVersionVerdict.Ok) ModLog.Warn("[StitchtheSpire2] " + detail);
    }

    public static GameVersionVerdict CompareGameVersion(
        string? gameVersion,
        out string detail)
    {
        detail = "";
        if (string.IsNullOrWhiteSpace(gameVersion) ||
            gameVersion.Equals("UNKNOWN", StringComparison.OrdinalIgnoreCase))
        {
            detail = "the game version could not be read; the version gate is skipped";
            return GameVersionVerdict.Unknown;
        }

        if (ParseVersion(gameVersion) is not { } game)
        {
            detail = $"the game version '{gameVersion}' could not be parsed; the version gate is skipped";
            return GameVersionVerdict.Unknown;
        }

        if (game < Minimum)
        {
            detail = $"game v{gameVersion} is older than the minimum supported v{MinimumGameVersion}; " +
                     "stitching is disabled until the game is updated";
            return GameVersionVerdict.Unsupported;
        }

        if (game == Tested)
        {
            return GameVersionVerdict.Ok;
        }

        detail = $"game v{gameVersion} is newer than the verified v{TestedGameVersion}; " +
                 "stitching stays enabled, but room generation on this build is unverified " +
                 "(required hooks and fields are still checked)";
        return GameVersionVerdict.Unverified;
    }

    /// <summary>True when the text is unreadable or parses to a version at or above the minimum.</summary>
    public static bool IsSupportedVersion(string? version) =>
        ParseVersion(version) is not { } parsed || parsed >= Minimum;

    public static void EvaluatePatches(IReadOnlyList<PatchRequirement> requirements) =>
        ReportMissing(requirements.Where(p => !p.IsApplied()).Select(p => (p.Name, p.Critical)),
            "hook(s) not applied");

    public static void EvaluateFields(IReadOnlyList<FieldRequirement> requirements) =>
        ReportMissing(requirements.Where(f => f.Field?.FieldType != f.ExpectedType).Select(f => (f.Name, f.Critical)),
            "field(s) not found or of an unexpected type");

    private static void ReportMissing(IEnumerable<(string Name, bool Critical)> missing, string problem)
    {
        var names = missing.ToLookup(item => item.Critical, item => item.Name);
        if (names.Contains(true)) Disable($"required {problem}: {string.Join(", ", names[true])}");
        else if (names.Contains(false)) SetState(ModHealthState.Degraded,
            $"optional {problem}: {string.Join(", ", names[false])}");
    }

    public static void Disable(string reason)
    {
        ModLog.Error("[StitchtheSpire2] disabled: " + reason);
        SetState(ModHealthState.Disabled, reason);
    }

    private static void SetState(ModHealthState state, string reason)
    {
        if (State == ModHealthState.Disabled && state != State) return;
        Reason = State == state && Reason.Length > 0 ? $"{Reason}; {reason}" : reason;
        State = state;
        try { Changed?.Invoke(); }
        catch { /* The UI cannot veto a safety check. */ }
    }

    private static void LogSummary()
    {
        string version = string.IsNullOrEmpty(GameVersion) ? "unknown" : "v" + GameVersion;
        string message = $"[StitchtheSpire2] health: {State.ToString().ToLowerInvariant()} (game {version}, mod {ModVersion})";
        if (State == ModHealthState.Disabled) ModLog.Error(message);
        else if (State == ModHealthState.Degraded) ModLog.Warn(message);
        else ModLog.Info(message);
    }

    private static string ReadGameVersion()
    {
        try
        {
            string? raw = ReleaseInfoManager.Instance.ReleaseInfo?.Version;
            return NormalizeVersion(raw);
        }
        catch (Exception e)
        {
            ModLog.Warn("[StitchtheSpire2] could not read the game version: " + e.Message);
            return "";
        }
    }

    private static string NormalizeVersion(string? raw)
    {
        string text = raw?.Trim() ?? "";
        return text.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? text[1..] : text;
    }

    private static string ReadModVersion()
    {
        Assembly assembly = typeof(ModHealth).Assembly;

        string? informational =
            assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            // SourceLink-style builds append "+<commit>"; the release version is
            // the part before it.
            int build = informational.IndexOf('+');
            return (build >= 0 ? informational.Substring(0, build) : informational).Trim();
        }

        Version? version = assembly.GetName().Version;
        return version == null
            ? "0.0.0"
            : $"{version.Major}.{version.Minor}.{version.Build}";
    }

    // Old records may omit the patch number. Build metadata and revision
    // numbers do not affect save compatibility.
    internal static Version? ParseVersion(string? text)
    {
        string core = NormalizeVersion(text);
        int cut = core.IndexOfAny(['-', '+']);
        string[] parts = (cut < 0 ? core : core[..cut]).Split('.', 4);
        int patch = 0;
        if (parts.Length < 2 || !int.TryParse(parts[0], out int major) ||
            !int.TryParse(parts[1], out int minor) || (parts.Length > 2 && !int.TryParse(parts[2], out patch)))
            return null;
        return major < 0 || minor < 0 || patch < 0 ? null : new Version(major, minor, patch);
    }
}
