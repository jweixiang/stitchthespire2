using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.Hooks;

/// <summary>
/// One method the mod attaches to. A binding owns the target lookup, the
/// Harmony application and the criticality used by the startup guard.
///
/// The target is resolved lazily and cached, so the same object serves both
/// "install it" and "prove to ModHealth that it is attached".
/// </summary>
internal sealed class HookBinding
{
    private MethodBase? _target;
    private bool _resolved;

    public required string Id { get; init; }

    /// <summary>The type whose Harmony method(s) implement this binding.</summary>
    public required Type PatchType { get; init; }

    /// <summary>True when the mod cannot stitch without this binding.</summary>
    public bool Critical { get; init; }

    public required Func<MethodBase?> ResolveTarget { get; init; }

    public required Action<Harmony, MethodBase> Apply { get; init; }

    public MethodBase? Target
    {
        get
        {
            if (!_resolved)
            {
                _resolved = true;
                try
                {
                    _target = ResolveTarget();
                }
                catch
                {
                    _target = null;
                }
            }

            return _target;
        }
    }

    public bool Install(Harmony harmony)
    {
        MethodBase? target = Target;
        if (target == null)
        {
            ModLog.Warn($"[StitchtheSpire2] {Id}: target not found; hook skipped");
            return false;
        }

        try
        {
            Apply(harmony, target);
            return true;
        }
        catch (Exception e)
        {
            ModLog.Warn($"[StitchtheSpire2] {Id}: could not apply hook: {e.Message}");
            return false;
        }
    }
}

/// <summary>
/// A feature-sized group of bindings. One component is one file (for example
/// act transitions or the Custom Run screen), which is what keeps a hook's
/// target, patch method, criticality and documentation together.
///
/// Design decision: the component is the unit of ownership, Harmony is only
/// the transport. Do not replace a binding with an official API unless that API
/// fires before the work the binding has to change.
/// </summary>
internal abstract class ModHook
{
    private IReadOnlyList<HookBinding>? _bindings;

    /// <summary>Human-readable component name, used in logs.</summary>
    public abstract string Component { get; }

    public IReadOnlyList<HookBinding> Bindings => _bindings ??= CreateBindings().ToArray();

    protected abstract IEnumerable<HookBinding> CreateBindings();

    public bool Install(Harmony harmony)
    {
        bool ok = true;
        foreach (HookBinding binding in Bindings)
        {
            ok &= binding.Install(harmony);
        }

        return ok;
    }
}

/// <summary>Small helpers so a binding stays a declaration, not plumbing.</summary>
internal static class HookPatch
{
    private const BindingFlags StaticMethods =
        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    public static Action<Harmony, MethodBase> Prefix(Type patchType, string methodName) =>
        (harmony, target) => harmony.Patch(target, prefix: Method(patchType, methodName));

    public static Action<Harmony, MethodBase> Postfix(Type patchType, string methodName) =>
        (harmony, target) => harmony.Patch(target, postfix: Method(patchType, methodName));

    public static MethodBase? Find(Type type, string name, params Type[] parameters)
    {
        try
        {
            return AccessTools.Method(type, name, parameters);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Name-only lookup, for a target whose parameter types the hook does not
    /// need to name (the screen's multiplayer initializers take lobby types).
    /// </summary>
    public static MethodBase? FindAny(Type type, string name)
    {
        try
        {
            return AccessTools.Method(type, name);
        }
        catch
        {
            return null;
        }
    }

    public static MethodBase? FindConstructor(Type type, params Type[] parameters)
    {
        try
        {
            return AccessTools.Constructor(type, parameters);
        }
        catch
        {
            return null;
        }
    }

    private static HarmonyMethod Method(Type type, string name)
    {
        MethodInfo? method = type.GetMethod(name, StaticMethods);
        if (method == null)
        {
            throw new MissingMethodException($"{type.FullName}.{name}");
        }

        return new HarmonyMethod(method);
    }
}
