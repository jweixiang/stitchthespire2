using System.Collections.Generic;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.Hooks;

/// <summary>
/// Continue / abandon seams.
///
/// On load, restore the active-run seeds by matching the game mode, seed and
/// start time. Act 2/3 content is already baked into the save, so nothing is
/// regenerated here. The Custom Run draft fields are not touched.
///
/// The main menu's Abandon Run button deletes a saved run without loading it,
/// so RunManager.OnEnded is never called. Delete that profile's active record
/// here so abandoning a saved run also removes active_runN.json.
/// </summary>
internal static class SavedRunHook
{
    internal static IEnumerable<HookBinding> Bindings()
    {
        yield return new("RunManager.InitializeSavedRun", critical: true,
            static () => AccessTools.Method(typeof(RunManager), "InitializeSavedRun", [typeof(SerializableRun)]),
            postfix: static () => AfterSavedRunLoaded);

        yield return new("NMainMenu.AbandonRun", critical: false,
            static () => AccessTools.Method(typeof(NMainMenu), nameof(NMainMenu.AbandonRun), []),
            prefix: static () => BeforeSavedRunAbandoned,
            postfix: static () => AfterSavedRunAbandoned);
    }

    private static void AfterSavedRunLoaded(SerializableRun __0)
    {
        StitchState.AdoptFromSave(__0);

        // RunRngSet.FromSave recomputes the root seed from the run seed, so put it
        // back on the loaded act's seed before any encounter/event RNG is created.
        if (StitchState.ApplyRootSeedForCurrentRun())
        {
            ModLog.Info("[StitchtheSpire2] root seed follows the loaded act");
        }
    }

    // RefreshButtons replaces the menu's saved-run result before the postfix.
    // Keep the save that the player actually chose to abandon.
    private static void BeforeSavedRunAbandoned(
        ReadSaveResult<SerializableRun>? ____readRunSaveResult, out SerializableRun? __state)
    {
        __state = ____readRunSaveResult is { Success: true, SaveData: { } save } &&
            StitchState.CaptureMenuSelection(save) ? save : null;
    }

    private static void AfterSavedRunAbandoned(SerializableRun? __state, bool __runOriginal)
    {
        if (__state != null) StitchState.AbandonSavedRun(__state, __runOriginal);
    }
}
