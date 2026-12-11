using System.Collections.Generic;
using MegaCrit.Sts2.Core.Nodes.Screens.RunHistoryScreen;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using StitchtheSpire2.Core;
using StitchtheSpire2.UI;

namespace StitchtheSpire2.Hooks;

/// <summary>
/// Run History integration: the mod's per-act seeds next to each act row.
///
/// Two seams are needed. The game writes a history entry when a run ends,
/// including an abandon from the main menu; that is the only moment the run's
/// per-act seeds are still available, so the postfix copies them into the mod's
/// history store. The history screen then rebuilds its act rows in
/// NMapPointHistory.LoadHistory, where the labels are attached.
///
/// Both bindings are decorative: losing either leaves the mod's stitching
/// intact and only costs the history labels.
/// </summary>
internal sealed class RunHistoryHook : ModHook
{
    public override string Component => "run history";

    protected override IEnumerable<HookBinding> CreateBindings()
    {
        yield return new HookBinding
        {
            Id = "RunHistoryUtilities.CreateRunHistoryEntry",
            PatchType = typeof(RunHistoryHook),
            Critical = false,
            // The parameter list includes PlatformType and other save types the
            // hook itself never names; the method has one overload.
            ResolveTarget = () => HookPatch.FindAny(
                typeof(RunHistoryUtilities),
                nameof(RunHistoryUtilities.CreateRunHistoryEntry)),
            Apply = HookPatch.Postfix(typeof(RunHistoryHook), nameof(AfterRunHistoryCreated))
        };

        yield return new HookBinding
        {
            Id = "NMapPointHistory.LoadHistory",
            PatchType = typeof(RunHistoryHook),
            Critical = false,
            ResolveTarget = () => HookPatch.Find(
                typeof(NMapPointHistory),
                nameof(NMapPointHistory.LoadHistory),
                typeof(RunHistory)),
            Apply = HookPatch.Postfix(typeof(RunHistoryHook), nameof(AfterHistoryLoaded))
        };
    }

    private static void AfterRunHistoryCreated(SerializableRun __0)
    {
        StitchState.RecordHistorySeeds(__0);
    }

    private static void AfterHistoryLoaded(NMapPointHistory __instance, RunHistory __0)
    {
        RunHistorySeeds.Attach(__instance, __0);
    }
}
