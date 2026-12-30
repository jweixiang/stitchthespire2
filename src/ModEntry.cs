using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Rooms;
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

            ModLog.Info($"[StitchtheSpire2] loaded {ModHealth.ModVersion} (Revision 1)");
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

    public static void InstallHooks(Harmony harmony)
    {
        foreach (var binding in HookCatalog.All) binding.Install(harmony);
    }

    internal static IReadOnlyList<PatchRequirement> BuildRequirements() =>
        HookCatalog.All.Select(binding => binding.Requirement).ToArray();

    internal static IReadOnlyList<FieldRequirement> BuildFieldRequirements() =>
    [
        new("RunRngSet.<Seed>k__BackingField", StitchState.RootSeedField, typeof(ulong), true),
        new("ActModel._rooms", ActRoomReplay.RoomsField, typeof(RoomSet), true),
        new("ActModel._sharedAncientSubset", ActRoomReplay.SharedAncientSubsetField, typeof(List<AncientEventModel>), true),
        new("RunManager._startTime", StitchState.StartTimeField, typeof(long), false)
    ];
}
