using Godot;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.addons.mega_text;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.UI;

/// <summary>Refresh the vanilla seed label after setup, Continue and each switch.</summary>
internal static class SeedDisplay
{
    internal static string Readout(RunState run, int actIndex)
    {
        var notice = StitchState.NoticeFor(run);
        if (!StitchState.IsStitchedRun(run))
        {
            // Do not present the vanilla string seed as the source of saved
            // rooms after a refused Continue. Leave ordinary runs untouched.
            return L10n.RecordLabel(notice);
        }

        string seed = StitchState.TryGetActSeedText(run, actIndex, out string target)
            ? target : run.Rng.StringSeed;
        string status = actIndex == 0 && !ActRoomReplay.Trusted
            ? L10n.LaterMapsOnly
            : L10n.Outcome(StitchState.ResultFor(actIndex));
        string warning = notice == RecordNotice.None ? "" : " · " + L10n.RecordLabel(notice);
        return $"{seed} · {status}{warning}";
    }

    public static void ShowActSeed(RunState run, int actIndex) =>
        UpdateLabel(run, actIndex, NRun.Instance);

    internal static void OnRunReady(NRun __instance)
    {
        if (RunManager.Instance?.DebugOnlyGetState() is RunState run)
        {
            UpdateLabel(run, run.CurrentActIndex, __instance);
        }
    }

    private static void UpdateLabel(RunState run, int actIndex, NRun? node)
    {
        if (node == null || !GodotObject.IsInstanceValid(node) ||
            actIndex < 0 || actIndex >= StitchState.ActCount)
        {
            return;
        }

        string text = Readout(run, actIndex);
        if (text.Length == 0)
        {
            return;
        }

        var label = node.GetNodeOrNull<MegaLabel>("%DebugSeed");
        if (label != null && GodotObject.IsInstanceValid(label))
        {
            label.SetTextAutoSize(text);
            label.TooltipText = L10n.RecordMessage(StitchState.NoticeFor(run));
            label.MouseFilter = Control.MouseFilterEnum.Pass;
        }
    }
}
