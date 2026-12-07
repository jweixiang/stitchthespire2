using Godot;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.addons.mega_text;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.UI;

/// <summary>
/// Keeps the run screen's top-right seed readout (the %DebugSeed label) in step with the
/// act that is actually being played.
///
/// Vanilla writes that label exactly once, in NRun._Ready, from RunState.Rng.StringSeed —
/// the run seed, which stays SEED1 for the whole run. Once Act 2/3 are stitched from their
/// own seeds, the run seed no longer describes the map on screen, so the readout is
/// refreshed at every act transition and whenever a mid-run save is loaded.
/// </summary>
internal static class SeedDisplay
{
    private const string LabelPath = "%DebugSeed";

    /// <summary>
    /// Called on every act transition, before the act's map is generated. Shows the
    /// act's stitched seed when it has one; otherwise it puts the run seed back, so
    /// an unstitched Act 3 does not keep showing the seed Act 2 was built from.
    /// </summary>
    public static void ShowActSeed(RunState run, int actIndex)
    {
        SetText(StitchState.TryGetActSeedText(run, actIndex, out string seed)
            ? seed
            : run.Rng.StringSeed);
    }

    /// <summary>
    /// A run node is built both for a new run and for a saved run, so this also covers
    /// loading a save that is already in Act 2 or 3.
    /// </summary>
    internal static void OnRunReady(NRun __instance)
    {
        RunState? run = RunManager.Instance?.DebugOnlyGetState();
        if (run == null || run.CurrentActIndex <= 0)
        {
            return;
        }
        if (StitchState.TryGetActSeedText(run, run.CurrentActIndex, out string seed))
        {
            SetText(seed, __instance);
        }
    }

    private static void SetText(string text, NRun? run = null)
    {
        run ??= NRun.Instance;
        if (run == null || !GodotObject.IsInstanceValid(run))
        {
            return;
        }

        MegaLabel? label = run.GetNodeOrNull<MegaLabel>(LabelPath);
        if (label == null || !GodotObject.IsInstanceValid(label))
        {
            return;
        }

        label.SetTextAutoSize(text);
    }
}
