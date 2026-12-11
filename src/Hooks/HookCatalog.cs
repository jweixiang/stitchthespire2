using System.Collections.Generic;
using System.Linq;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.Hooks;

/// <summary>
/// The one list of every seam the mod attaches to. ModEntry installs this
/// catalog; the startup guard reads its requirements. Adding a hook means
/// adding one component here, not editing a second requirement table.
/// </summary>
internal static class HookCatalog
{
    public static IReadOnlyList<ModHook> All { get; } = new ModHook[]
    {
        new MapSeedHook(),
        new ActTransitionHook(),
        new RunSetupHook(),
        new SavedRunHook(),
        new RunEndHook(),
        new RunHistoryHook(),
        new ProfileHook(),
        new CustomRunScreenHook(),
        new SeedReadoutHook(),
        new QuitHook()
    };

    /// <summary>Flattened bindings, in install order, for <see cref="ModHealth"/>.</summary>
    public static IReadOnlyList<PatchRequirement> Requirements() =>
        All.SelectMany(hook => hook.Bindings)
           .Select(binding => new PatchRequirement(
               binding.Id,
               binding.Target,
               binding.PatchType,
               binding.Critical))
           .ToArray();
}
