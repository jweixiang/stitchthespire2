using System.Collections.Generic;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;
using StitchtheSpire2.UI;

namespace StitchtheSpire2.Hooks;

/// <summary>
/// Keeps the run screen's top-right seed readout in step with the act that is
/// actually being played. Vanilla writes that label exactly once, in
/// NRun._Ready, from RunState.Rng.StringSeed. A missing hook only leaves the
/// readout on the run seed, so this is cosmetic.
/// </summary>
internal static class SeedReadoutHook
{
    internal static IEnumerable<HookBinding> Bindings()
    {
        yield return new("NRun._Ready", critical: false,
            static () => AccessTools.Method(typeof(NRun), "_Ready", []),
            postfix: static () => SeedDisplay.OnRunReady);
    }
}
