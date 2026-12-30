using System.Collections.Generic;
using HarmonyLib;
using MegaCrit.Sts2.Core.Runs;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.Hooks;

/// <summary>
/// The run is over. Only a victory or a voluntary abandon removes the
/// active-run record; an ordinary death, quitting, or restarting leaves it
/// alone. Keep both records if the game couldn't delete its save.
///
/// Remember which run entered OnEnded. A skipped or duplicate call cannot
/// authorize removal of a later run's files.
/// </summary>
internal static class RunEndHook
{
    internal static IEnumerable<HookBinding> Bindings()
    {
        yield return new("RunManager.OnEnded", critical: true,
            static () => AccessTools.Method(typeof(RunManager), nameof(RunManager.OnEnded), [typeof(bool)]),
            prefix: static () => BeforeEnded,
            postfix: static () => AfterEnded);
    }

    private static void BeforeEnded(RunManager __instance, out RunState? __state) =>
        __state = __instance.HasRunEnded ? null : __instance.DebugOnlyGetState();

    private static void AfterEnded(RunManager __instance, bool __0, RunState? __state, bool __runOriginal)
    {
        if (!__runOriginal || __state == null || !__instance.HasRunEnded ||
            !ReferenceEquals(__instance.DebugOnlyGetState(), __state)) return;
        StitchState.OnRunEnded(__0, __instance.IsAbandoned, __state);
    }
}
