using System;
using System.Collections.Generic;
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
internal sealed class MapSeedHook : ModHook
{
    public override string Component => "map seed";

    protected override IEnumerable<HookBinding> CreateBindings()
    {
        yield return new HookBinding
        {
            Id = "StandardActMap ctor",
            PatchType = typeof(MapSeedHook),
            Critical = true,
            ResolveTarget = () => HookPatch.FindConstructor(
                typeof(StandardActMap),
                typeof(Rng),
                typeof(ActModel),
                typeof(bool),
                typeof(bool),
                typeof(bool),
                typeof(MapPointTypeCounts),
                typeof(bool)),
            Apply = HookPatch.Prefix(typeof(MapSeedHook), nameof(BeforeConstructor))
        };
    }

    private static void BeforeConstructor(ref Rng mapRng, ActModel actModel)
    {
        RunManager? manager = RunManager.Instance;
        RunState? run = manager?.DebugOnlyGetState();
        if (run == null)
        {
            return;
        }

        if (!StitchState.Supports(run))
        {
            return;
        }

        int actIndex = run.CurrentActIndex;
        if (actIndex <= 0 || actIndex >= run.Acts.Count)
        {
            return;
        }
        if (!ReferenceEquals(actModel, run.Acts[actIndex]))
        {
            return;
        }
        if (!StitchState.TryGetActSeed(run, actIndex, out ulong actSeed))
        {
            // A failed restore leaves Act 2's streams live. Blank Act 3 still uses the opening map.
            if (actIndex != 2 || StitchState.ResultFor(actIndex) != ActOutcome.RestoreFailed ||
                !StitchState.TryGetActSeed(run, 0, out actSeed))
            {
                return;
            }
        }

        mapRng = new Rng(actSeed, $"act_{actIndex + 1}_map");
    }
}
