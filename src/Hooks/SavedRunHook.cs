using System.Collections.Generic;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.Hooks;

/// <summary>
/// Continue / abandon seams.
///
/// On load, restore the active-run seeds by matching the saved seed string and
/// start time. Act 2/3 content is already baked into the save, so nothing is
/// regenerated here. The Custom Run draft fields are not touched.
///
/// The main menu's Abandon Run button deletes a saved run without loading it,
/// so RunManager.OnEnded is never called. Delete that profile's active record
/// here so abandoning a saved run also removes active_runN.json.
/// </summary>
internal sealed class SavedRunHook : ModHook
{
    public override string Component => "saved run";

    protected override IEnumerable<HookBinding> CreateBindings()
    {
        yield return new HookBinding
        {
            Id = "RunManager.InitializeSavedRun",
            PatchType = typeof(SavedRunHook),
            Critical = true,
            ResolveTarget = () => HookPatch.Find(
                typeof(RunManager),
                "InitializeSavedRun",
                typeof(SerializableRun)),
            Apply = HookPatch.Postfix(typeof(SavedRunHook), nameof(AfterSavedRunLoaded))
        };

        yield return new HookBinding
        {
            Id = "NMainMenu.AbandonRun",
            PatchType = typeof(SavedRunHook),
            Critical = false,
            ResolveTarget = () => HookPatch.Find(
                typeof(NMainMenu),
                nameof(NMainMenu.AbandonRun)),
            Apply = HookPatch.Postfix(typeof(SavedRunHook), nameof(AfterSavedRunAbandoned))
        };
    }

    private static void AfterSavedRunLoaded(SerializableRun __0)
    {
        StitchState.AdoptFromSave(__0.SerializableRng.Seed ?? string.Empty, __0.StartTime,
            __0.IsCustomGame && __0.GameMode == GameMode.Standard);

        // RunRngSet.FromSave recomputes the root seed from the run seed, so put it
        // back on the loaded act's seed before any encounter/event RNG is created.
        if (StitchState.ApplyRootSeedForCurrentRun())
        {
            ModLog.Info("[StitchtheSpire2] root seed follows the loaded act");
        }
    }

    private static void AfterSavedRunAbandoned()
    {
        StitchState.OnSavedRunAbandoned();
    }
}
