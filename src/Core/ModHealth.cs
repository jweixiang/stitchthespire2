using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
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

/// <summary>One Harmony patch the mod cannot work correctly without.</summary>
internal readonly record struct PatchRequirement(
    string Name,
    MethodBase? Method,
    Type PatchType,
    bool Critical);

/// <summary>One private/compiler-generated field the mod reflects on at runtime.</summary>
internal readonly record struct FieldRequirement(
    string Name,
    FieldInfo? Field,
    Type ExpectedType,
    bool Critical);

/// <summary>
/// 1.0 startup guard. The mod is only allowed to stitch when every patch it
/// needs is actually attached and the game build is inside the supported range
/// (v0.115.0 or newer; the verified build is only the reference point).
///
/// Without this guard a failed patch only produced a log line while the rest of the mod
/// kept running, so a game update could leave a half-applied mod (for example
/// the map stitched but the act transition not). The guard turns that into one
/// deliberate state:
///
/// * <see cref="ModHealthState.Ok"/> — everything attached, supported build;
/// * <see cref="ModHealthState.Degraded"/> — only cosmetic/optional hooks are
///   missing (seed readout, quit hook, focus wiring); stitching still works;
/// * <see cref="ModHealthState.Disabled"/> — a required hook or the game
///   version gate failed; the mod refuses to stitch at all and the Custom Run
///   screen shows a banner explaining why.
/// </summary>
internal static class ModHealth
{
    /// <summary>
    /// The release version, read from the assembly (the csproj's &lt;Version&gt;) so the
    /// reported version, the manifest and the record metadata cannot drift apart.
    /// </summary>
    public static readonly string ModVersion = ReadModVersion();

    /// <summary>
    /// The oldest game build this release supports. Everything at or above it is
    /// allowed to stitch: the startup guard treats newer builds as unverified
    /// (a warning) rather than unsupported, so a game update does not need a mod
    /// update by itself. The required hook/field checks remain the real gate.
    /// </summary>
    public const string MinimumGameVersion = "0.115.0";

    /// <summary>The game build this release was compiled and verified against.</summary>
    public const string TestedGameVersion = "0.115.0";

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
        if (fieldRequirements != null)
        {
            EvaluateFields(fieldRequirements);
        }
        LogSummary();
    }

    public static void CheckGameVersion(string gameVersion)
    {
        GameVersionVerdict verdict = CompareGameVersion(gameVersion, out string detail);
        switch (verdict)
        {
            case GameVersionVerdict.Unsupported:
                Disable(detail);
                return;
            case GameVersionVerdict.Unverified:
            case GameVersionVerdict.Unknown:
                ModLog.Warn("[StitchtheSpire2] " + detail);
                return;
        }
    }

    /// <summary>
    /// Compares the live game version with the supported range. Version text at
    /// or above <see cref="MinimumGameVersion"/> is accepted: the verified build
    /// only produces <see cref="GameVersionVerdict.Ok"/>, a newer one produces
    /// <see cref="GameVersionVerdict.Unverified"/> (still enabled, one warning),
    /// and only a build older than the minimum disables the mod.
    /// </summary>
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

        if (!TryParseVersion(gameVersion, out int gMajor, out int gMinor, out int gPatch) ||
            !TryParseVersion(MinimumGameVersion, out int minMajor, out int minMinor, out int minPatch) ||
            !TryParseVersion(TestedGameVersion, out int tMajor, out int tMinor, out int tPatch))
        {
            detail = $"the game version '{gameVersion}' could not be parsed; the version gate is skipped";
            return GameVersionVerdict.Unknown;
        }

        if (CompareVersionParts(gMajor, gMinor, gPatch, minMajor, minMinor, minPatch) < 0)
        {
            detail = $"game v{gameVersion} is older than the minimum supported v{MinimumGameVersion}; " +
                     "stitching is disabled until the game is updated";
            return GameVersionVerdict.Unsupported;
        }

        if (CompareVersionParts(gMajor, gMinor, gPatch, tMajor, tMinor, tPatch) == 0)
        {
            return GameVersionVerdict.Ok;
        }

        detail = $"game v{gameVersion} is newer than the verified v{TestedGameVersion}; " +
                 "stitching stays enabled, but room generation on this build is unverified " +
                 "(required hooks and fields are still checked)";
        return GameVersionVerdict.Unverified;
    }

    /// <summary>True when the text is unreadable or parses to a version at or above the minimum.</summary>
    public static bool IsSupportedVersion(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            // A record without a game version (or a game whose version could not
            // be read) is accepted: the version gate was skipped when it was made.
            return true;
        }

        if (!TryParseVersion(version, out int major, out int minor, out int patch) ||
            !TryParseVersion(MinimumGameVersion, out int minMajor, out int minMinor, out int minPatch))
        {
            return true;
        }

        return CompareVersionParts(major, minor, patch, minMajor, minMinor, minPatch) >= 0;
    }

    private static int CompareVersionParts(int major, int minor, int patch, int otherMajor, int otherMinor, int otherPatch)
    {
        int compare = major.CompareTo(otherMajor);
        if (compare != 0)
        {
            return compare;
        }

        compare = minor.CompareTo(otherMinor);
        return compare != 0 ? compare : patch.CompareTo(otherPatch);
    }

    /// <summary>Checks that every required hook binding is actually present on its target.</summary>
    public static void EvaluatePatches(IReadOnlyList<PatchRequirement> requirements)
    {
        var missingCritical = new List<string>();
        var missingOptional = new List<string>();

        foreach (PatchRequirement requirement in requirements)
        {
            if (IsPatched(requirement.Method, requirement.PatchType))
            {
                continue;
            }

            (requirement.Critical ? missingCritical : missingOptional).Add(requirement.Name);
        }

        if (missingCritical.Count > 0)
        {
            Disable("required hook(s) not applied: " + string.Join(", ", missingCritical));
            return;
        }

        if (missingOptional.Count > 0)
        {
            Degrade("optional hook(s) not applied: " + string.Join(", ", missingOptional));
        }
    }

    /// <summary>Checks that every reflected field exists with its expected type.</summary>
    public static void EvaluateFields(IReadOnlyList<FieldRequirement> requirements)
    {
        var missingCritical = new List<string>();
        var missingOptional = new List<string>();

        foreach (FieldRequirement requirement in requirements)
        {
            if (requirement.Field != null && requirement.Field.FieldType == requirement.ExpectedType)
            {
                continue;
            }

            (requirement.Critical ? missingCritical : missingOptional).Add(requirement.Name);
        }

        if (missingCritical.Count > 0)
        {
            Disable("required field(s) not found or of an unexpected type: " + string.Join(", ", missingCritical));
            return;
        }

        if (missingOptional.Count > 0)
        {
            Degrade("optional field(s) not found or of an unexpected type: " + string.Join(", ", missingOptional));
        }
    }

    private static bool IsPatched(MethodBase? method, Type patchType)
    {
        if (method == null)
        {
            return false;
        }

        HarmonyLib.Patches? info;
        try
        {
            info = Harmony.GetPatchInfo(method);
        }
        catch
        {
            return false;
        }

        if (info == null)
        {
            return false;
        }

        return info.Prefixes
            .Concat(info.Postfixes)
            .Concat(info.Transpilers)
            .Concat(info.Finalizers)
            .Any(patch => patch.PatchMethod?.DeclaringType == patchType);
    }

    public static void Disable(string reason)
    {
        if (State == ModHealthState.Disabled && !string.IsNullOrEmpty(Reason))
        {
            Reason = $"{Reason}; {reason}";
        }
        else
        {
            State = ModHealthState.Disabled;
            Reason = reason;
        }
        ModLog.Error("[StitchtheSpire2] disabled: " + reason);
        NotifyChanged();
    }

    public static void Degrade(string reason)
    {
        if (State == ModHealthState.Disabled)
        {
            return;
        }

        // Keep earlier causes: more than one optional patch/field can be missing,
        // and the panel only shows this one string.
        Reason = State == ModHealthState.Degraded && !string.IsNullOrEmpty(Reason)
            ? $"{Reason}; {reason}"
            : reason;
        State = ModHealthState.Degraded;
        NotifyChanged();
    }

    /// <summary>
    /// Tells listeners that <see cref="State"/> changed. A listener is UI code, so
    /// it must never be able to take the mod down.
    /// </summary>
    private static void NotifyChanged()
    {
        try
        {
            Changed?.Invoke();
        }
        catch
        {
            // Ignore: health reporting must not throw.
        }
    }

    private static void LogSummary()
    {
        string version = string.IsNullOrEmpty(GameVersion) ? "unknown" : "v" + GameVersion;
        switch (State)
        {
            case ModHealthState.Disabled:
                ModLog.Error($"[StitchtheSpire2] health: disabled (game {version}, mod {ModVersion})");
                break;
            case ModHealthState.Degraded:
                ModLog.Warn($"[StitchtheSpire2] health: degraded (game {version}, mod {ModVersion})");
                break;
            default:
                ModLog.Info($"[StitchtheSpire2] health: ok (game {version}, mod {ModVersion})");
                break;
        }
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
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "";
        }

        string text = raw.Trim();
        return text.StartsWith("v", StringComparison.OrdinalIgnoreCase)
            ? text.Substring(1)
            : text;
    }

    /// <summary>
    /// Reads the mod version from the assembly's informational version (what the
    /// csproj's &lt;Version&gt; generates), falling back to the numeric assembly
    /// version. This keeps the version in one place.
    /// </summary>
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

    internal static bool TryParseVersion(
        string text,
        out int major,
        out int minor,
        out int patch)
    {
        major = 0;
        minor = 0;
        patch = 0;

        string core = NormalizeVersion(text);
        int cut = core.IndexOfAny(new[] { '-', '+' });
        if (cut >= 0)
        {
            core = core.Substring(0, cut);
        }

        string[] parts = core.Split('.');
        if (parts.Length < 2)
        {
            return false;
        }

        if (!int.TryParse(parts[0], out major) || !int.TryParse(parts[1], out minor))
        {
            return false;
        }

        if (parts.Length >= 3 && !int.TryParse(parts[2], out patch))
        {
            return false;
        }

        return true;
    }
}
