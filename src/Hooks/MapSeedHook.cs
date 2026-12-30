using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.Hooks;

/// <summary>
/// Replaces the per-act map seed at the only point that cannot be inlined away:
/// the StandardActMap constructor. Vanilla's CreateFor computes
///   new Rng(runState.Rng.Seed, $"act_{CurrentActIndex + 1}_map")
/// but the small CreateFor method may be inlined, which would bypass a Harmony
/// patch on it. The constructor still receives the Rng object, so swapping it
/// here gives exactly the act's own map regardless of inlining.
/// </summary>
internal static class MapSeedHook
{
    internal static IEnumerable<HookBinding> Bindings()
    {
        yield return new("StandardActMap ctor", critical: true,
            static () => AccessTools.Constructor(typeof(StandardActMap),
                [typeof(Rng), typeof(ActModel), typeof(bool), typeof(bool), typeof(bool),
                typeof(MapPointTypeCounts), typeof(bool)]),
            prefix: static () => BeforeConstructor);

        yield return new("SpoilsActMap ctor", critical: false,
            static () => AccessTools.TypeByName("MegaCrit.Sts2.Core.Map.SpoilsActMap") is Type map
                ? AccessTools.Constructor(map, [typeof(IRunState), typeof(MapPointTypeCounts)])
                : null,
            transpiler: static () => InjectSpoilsSeed);
    }

    // Spoils Map replaces the standard map after creation. Change only the seed
    // passed to its local RNG, leaving the live run's root and streams intact.
    private static IEnumerable<CodeInstruction> InjectSpoilsSeed(IEnumerable<CodeInstruction> instructions)
    {
        var pattern = new[]
        {
            CodeMatch.Calls(AccessTools.PropertyGetter(typeof(RunRngSet), nameof(RunRngSet.Seed))),
            CodeMatch.LoadsConstant("spoils_map"),
            new CodeMatch(OpCodes.Newobj, AccessTools.Constructor(typeof(Rng), new[] { typeof(ulong), typeof(string) }))
        };
        var match = new CodeMatcher(instructions).MatchStartForward(pattern);
        if (match.IsInvalid || match.Clone().Advance(1).MatchStartForward(pattern).IsValid)
        {
            throw new InvalidOperationException("Expected one spoils_map RNG initialization");
        }
        return match.InsertAfter(new CodeInstruction(OpCodes.Ldarg_1),
            CodeInstruction.Call(typeof(MapSeedHook), nameof(SpoilsSeed))).InstructionEnumeration();
    }

    private static ulong SpoilsSeed(ulong original, IRunState state) =>
        state is RunState { CurrentActIndex: 1 } run &&
        ReferenceEquals(run, RunManager.Instance?.DebugOnlyGetState()) &&
        StitchState.TryGetActSeedText(run, 1, out string seed) ? StitchState.RootSeedFor(seed) : original;

    private static void BeforeConstructor(ref Rng mapRng, ActModel actModel)
    {
        var run = RunManager.Instance?.DebugOnlyGetState();
        if (run is not { CurrentActIndex: > 0 and < StitchState.ActCount } ||
            run.CurrentActIndex >= run.Acts.Count || !ReferenceEquals(actModel, run.Acts[run.CurrentActIndex])) return;

        int act = run.CurrentActIndex;
        if (!StitchState.TryGetActSeedText(run, act, out string seed))
        {
            // A failed restore leaves Act 2's streams live. Blank Act 3 still uses the opening map.
            if (act != 2 || StitchState.ResultFor(act) != ActOutcome.RestoreFailed ||
                !StitchState.TryGetActSeedText(run, 0, out seed)) return;
        }
        mapRng = new Rng(StitchState.RootSeedFor(seed), $"act_{act + 1}_map");
    }
}
