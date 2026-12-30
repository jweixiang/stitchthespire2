using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Saves;

partial class Program
{
    static (string Root, string Account, string Global, bool Shared) _accountPaths;

    static string OfflineAccountPath(string suffix, PlatformType? platform, ulong? user) =>
        _accountPaths.Account == null ? throw new InvalidOperationException("Account unavailable") :
        _accountPaths.Account == "" ? "" : $"user://{_accountPaths.Account}/{suffix}";

    static string OfflineGlobalPath(string path)
    {
        if (path != $"user://{_accountPaths.Account}/modded/StitchtheSpire2")
            throw new ArgumentException("Unexpected account path");
        return _accountPaths.Global ?? throw new IOException("Path service unavailable");
    }

    static string OfflineSharedPath()
    {
        _accountPaths.Shared = true;
        return Path.Combine(_accountPaths.Root, "shared");
    }

    static bool _failFirstLookup;
    static void FailStartupDirectory()
    {
        if (!_failFirstLookup) return;
        _failFirstLookup = false;
        throw new IOException("Account lookup failed");
    }

    static IEnumerable<CodeInstruction> StubAccountPaths(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var (type, method, stub) in new[]
        {
            (typeof(UserDataPathProvider), nameof(UserDataPathProvider.GetAccountScopedBasePath), nameof(OfflineAccountPath)),
            (typeof(Godot.ProjectSettings), nameof(Godot.ProjectSettings.GlobalizePath), nameof(OfflineGlobalPath)),
            (typeof(Godot.OS), nameof(Godot.OS.GetUserDataDir), nameof(OfflineSharedPath))
        })
            instructions = Transpilers.MethodReplacer(instructions,
                AccessTools.Method(type, method), AccessTools.Method(typeof(Program), stub));
        var body = instructions.ToArray();
        if (body.Any(i => i.operand is MemberInfo { DeclaringType: { } type } &&
            (type.Assembly == typeof(Godot.OS).Assembly || type.Assembly == typeof(UserDataPathProvider).Assembly)))
            throw new InvalidOperationException("Directory resolver still calls Godot or the game");
        return body;
    }

    static void AccountDirectoryChecks(Assembly mod, string root)
    {
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var resolve = AccessTools.Method(state, "ResolveDirectory");
        var load = AccessTools.Method(state, "LoadPersisted");
        var dir = AccessTools.Property(state, "Dir");
        var data = AccessTools.Property(state, "DataDirectoryOverride");
        var cache = AccessTools.Field(state, "_resolvedDir");
        var oldData = data.GetValue(null);
        var oldCache = cache.GetValue(null);
        var patch = new Harmony("stitch.verify.account");
        try
        {
            var offline = patch.Patch(resolve, transpiler: new HarmonyMethod(typeof(Program), nameof(StubAccountPaths)));
            var isolated = Path.Combine(root, "override");
            cache.SetValue(null, Path.Combine(root, "cached"));
            data.SetValue(null, isolated);
            Check("The test directory overrides a cached account path", (string)dir.GetValue(null) == isolated);
            cache.SetValue(null, null);
            _failFirstLookup = true;
            patch.Patch(dir.GetMethod, prefix: new HarmonyMethod(typeof(Program), nameof(FailStartupDirectory)));
            bool stopped = false;
            try { load.Invoke(null, null); }
            catch (TargetInvocationException e) when (e.InnerException is IOException) { stopped = true; }
            Check("An unavailable account stops startup before settings or the draft can be written",
                stopped && !Directory.Exists(isolated));

            foreach (var (label, account, global) in new[]
            {
                ("account unavailable", null, root),
                ("missing account folder", "", root),
                ("path service unavailable", "steam/101", null),
                ("empty path", "steam/101", ""),
                ("relative path", "steam/101", "modded/StitchtheSpire2"),
                ("unexpanded path", "steam/101", "user://steam/101/modded/StitchtheSpire2")
            })
            {
                _accountPaths = (root, account, global, false);
                bool refused = false;
                try { offline.Invoke(null, null); }
                catch (TargetInvocationException e) when (e.InnerException is IOException or InvalidOperationException)
                {
                    refused = true;
                }
                Check($"Directory resolution rejects {label} without a shared fallback", refused && !_accountPaths.Shared);
            }

            foreach (string account in new[] { "steam/101", "steam/202", "default/1", "editor/1" })
            {
                string expected = Path.GetFullPath(Path.Combine(root, account, "modded", "StitchtheSpire2"));
                _accountPaths = (root, account, expected, false);
                Check($"Account {account} resolves to its own data directory after a failure",
                    (string)offline.Invoke(null, null) == expected && !_accountPaths.Shared);
            }
        }
        finally
        {
            data.SetValue(null, oldData);
            cache.SetValue(null, oldCache);
            _accountPaths = default;
            _failFirstLookup = false;
            patch.Unpatch(dir.GetMethod, HarmonyPatchType.Prefix, patch.Id);
            patch.Unpatch(resolve, HarmonyPatchType.Transpiler, patch.Id);
        }
    }
}
