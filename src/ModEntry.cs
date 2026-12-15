using System;
using System.Collections.Generic;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Modding;
using StitchtheSpire2.Core;
using StitchtheSpire2.Hooks;

namespace StitchtheSpire2;

[ModInitializer(nameof(Initialize))]
public static class ModEntry
{
    public static void Initialize()
    {
        try
        {
            StitchState.LoadPersisted();

            var harmony = new Harmony("com.chop.stitchthespire2");
            InstallHooks(harmony);

            // 1.0 startup guard: one deliberate state instead of a half-applied mod.
            ModHealth.Evaluate(BuildRequirements(), BuildFieldRequirements());
            StitchState.SetEnabled(ModHealth.Usable);

            ModLog.Info($"[StitchtheSpire2] loaded {ModHealth.ModVersion}");
        }
        catch (Exception e)
        {
            // The guard is supposed to turn a broken install into a disabled mod,
            // so an unexpected startup exception must do the same instead of
            // failing the whole assembly load.
            ModHealth.Disable("startup failed: " + e.Message);
            StitchState.SetEnabled(false);
            ModLog.Error($"[StitchtheSpire2] startup failed: {e}");
        }
    }

    /// <summary>
    /// Installs every hook component once. Public so the offline verifier calls
    /// the same path the game does instead of re-binding patches by hand.
    /// </summary>
    public static void InstallHooks(Harmony harmony)
    {
        foreach (ModHook hook in HookCatalog.All)
        {
            hook.Install(harmony);
        }
    }

    /// <summary>
    /// Every hook the mod relies on, with whether a missing one is fatal. The
    /// catalog is the single source of truth: adding a hook component also adds
    /// its requirement, so this cannot drift from what is installed.
    /// </summary>
    internal static IReadOnlyList<PatchRequirement> BuildRequirements() =>
        HookCatalog.Requirements();

    /// <summary>
    /// Private/backing fields the mod reflects on at runtime. Missing the root
    /// seed backing field would leave events and monster AI on SEED1 while maps
    /// and rooms follow SEEDN, so it is treated as fatal just like a missing
    /// critical hook. The relic grab bag fields are optional: without them an act
    /// still stitches its map and rooms, but keeps the run's own relic queue.
    /// </summary>
    internal static IReadOnlyList<FieldRequirement> BuildFieldRequirements()
    {
        return new[]
        {
            new FieldRequirement(
                "RunRngSet.<Seed>k__BackingField",
                StitchState.ResolveRootSeedField(),
                typeof(ulong),
                true),
            new FieldRequirement(
                "ActModel._sharedAncientSubset",
                ActRoomReplay.SharedAncientSubsetField,
                typeof(List<AncientEventModel>),
                true),
            new FieldRequirement(
                "RunManager._startTime",
                StitchState.ResolveStartTimeField(),
                typeof(long),
                false),
            new FieldRequirement(
                "RelicGrabBag._deques",
                RelicBagStitch.DequesField,
                typeof(Dictionary<RelicRarity, List<RelicModel>>),
                false),
            new FieldRequirement(
                "RelicGrabBag._originalRelics",
                RelicBagStitch.OriginalRelicsField,
                typeof(List<RelicModel>),
                false)
        };
    }
}
