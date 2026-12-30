using System.Collections.Generic;
using HarmonyLib;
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
internal static class RunHistoryHook
{
    internal static IEnumerable<HookBinding> Bindings()
    {
        yield return new("RunHistoryUtilities.CreateRunHistoryEntry", critical: false,
            static () => AccessTools.Method(typeof(RunHistoryUtilities), nameof(RunHistoryUtilities.CreateRunHistoryEntry)),
            postfix: static () => AfterRunHistoryCreated);

        yield return new("NMapPointHistory.LoadHistory", critical: false,
            static () => AccessTools.Method(typeof(NMapPointHistory), nameof(NMapPointHistory.LoadHistory), [typeof(RunHistory)]),
            postfix: static () => AfterHistoryLoaded);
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
