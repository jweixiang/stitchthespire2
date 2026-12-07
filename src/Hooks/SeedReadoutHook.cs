using System.Collections.Generic;
using MegaCrit.Sts2.Core.Nodes;
using StitchtheSpire2.UI;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.Hooks;

/// <summary>
/// Keeps the run screen's top-right seed readout in step with the act that is
/// actually being played. Vanilla writes that label exactly once, in
/// NRun._Ready, from RunState.Rng.StringSeed. A missing hook only leaves the
/// readout on the run seed, so this is cosmetic.
/// </summary>
internal sealed class SeedReadoutHook : ModHook
{
    public override string Component => "seed readout";

    protected override IEnumerable<HookBinding> CreateBindings()
    {
        yield return new HookBinding
        {
            Id = "NRun._Ready",
            PatchType = typeof(SeedDisplay),
            Critical = false,
            ResolveTarget = () => HookPatch.Find(typeof(NRun), "_Ready"),
            Apply = HookPatch.Postfix(typeof(SeedDisplay), nameof(SeedDisplay.OnRunReady))
        };
    }
}
