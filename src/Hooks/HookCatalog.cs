using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.Hooks;

// Installation and the startup check share the same binding instances.
internal static class HookCatalog
{
    internal static readonly HookBinding[] All =
    [
        .. MapSeedHook.Bindings(),
        .. ActTransitionHook.Bindings(),
        .. RunSetupHook.Bindings(),
        .. SavedRunHook.Bindings(),
        .. RunEndHook.Bindings(),
        .. RunHistoryHook.Bindings(),
        .. ProfileHook.Bindings(),
        .. CustomRunScreenHook.Bindings(),
        .. SeedReadoutHook.Bindings(),
    ];
}

internal sealed class HookBinding(
    string id,
    bool critical,
    Func<MethodBase?> resolveTarget,
    Func<Delegate>? prefix = null,
    Func<Delegate>? postfix = null,
    Func<Delegate>? transpiler = null)
{
    private Func<bool> _isApplied = static () => false;

    public PatchRequirement Requirement => new(id, critical, IsApplied);

    private bool IsApplied()
    {
        try { return _isApplied(); }
        catch { return false; }
    }

    public void Install(Harmony harmony)
    {
        _isApplied = static () => false;
        try
        {
            MethodBase? target = resolveTarget();
            if (target == null)
            {
                ModLog.Warn($"[StitchtheSpire2] {id}: target not found; hook skipped");
                return;
            }

            MethodInfo? before = prefix?.Invoke().Method;
            MethodInfo? after = postfix?.Invoke().Method;
            MethodInfo? transform = transpiler?.Invoke().Method;
            if (before == null && after == null && transform == null)
                throw new InvalidOperationException("No patch callback was specified.");

            // A retry can find only half of a binding. Register each callback
            // once for this owner, even if another mod uses the same method.
            string owner = harmony.Id;
            bool Has(IEnumerable<Patch>? patches, MethodInfo? method) =>
                method == null || patches?.Any(p => p.owner == owner && p.PatchMethod == method) == true;

            var existing = Harmony.GetPatchInfo(target);
            HarmonyMethod? Missing(IEnumerable<Patch>? patches, MethodInfo? method) =>
                Has(patches, method) ? null : new HarmonyMethod(method!);

            var pre = Missing(existing?.Prefixes, before);
            var post = Missing(existing?.Postfixes, after);
            var rewrite = Missing(existing?.Transpilers, transform);
            if (pre != null || post != null || rewrite != null)
                harmony.Patch(target, prefix: pre, postfix: post, transpiler: rewrite);

            _isApplied = () =>
            {
                var info = Harmony.GetPatchInfo(target);
                return info != null && Has(info.Prefixes, before) && Has(info.Postfixes, after) &&
                    Has(info.Transpilers, transform);
            };
        }
        catch (Exception e)
        {
            ModLog.Warn($"[StitchtheSpire2] {id}: could not apply hook: {e.Message}");
        }
    }
}
