using System.Collections.Generic;
using MegaCrit.Sts2.Core.Runs;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.Hooks;

/// <summary>
/// The run is over. Only a victory or a voluntary abandon removes the
/// active-run record; an ordinary death, quitting, or restarting leaves it
/// alone. The game's own current-run save has already been deleted for a
/// victory/abandon, so there is nothing left to continue.
///
/// RunManager has no RunEnded event in this build, so this stays a postfix.
/// </summary>
internal sealed class RunEndHook : ModHook
{
    public override string Component => "run end";

    protected override IEnumerable<HookBinding> CreateBindings()
    {
        yield return new HookBinding
        {
            Id = "RunManager.OnEnded",
            PatchType = typeof(RunEndHook),
            Critical = true,
            ResolveTarget = () => HookPatch.Find(
                typeof(RunManager),
                nameof(RunManager.OnEnded),
                typeof(bool)),
            Apply = HookPatch.Postfix(typeof(RunEndHook), nameof(AfterEnded))
        };
    }

    private static void AfterEnded(RunManager __instance, bool __0)
    {
        StitchState.OnRunEnded(__0, __instance.IsAbandoned, __instance.DebugOnlyGetState());
    }
}
