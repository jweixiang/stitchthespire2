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
        return notice == RecordNotice.None ? seed : $"{seed} · {L10n.RecordLabel(notice)}";
    }

    public static void ShowActSeed(RunState run, int actIndex) =>
        UpdateLabel(run, actIndex, NRun.Instance);

    internal static string ReadoutTooltip(RunState run)
    {
        string notice = L10n.RecordMessage(StitchState.NoticeFor(run));
        if (ActRoomReplay.Trusted || !StitchState.IsStitchedRun(run)) return notice;
        return notice.Length == 0 ? L10n.StatusReplayUnavailable : $"{notice}\n{L10n.StatusReplayUnavailable}";
    }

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
            label.TooltipText = ReadoutTooltip(run);
            label.MouseFilter = Control.MouseFilterEnum.Pass;
        }
    }
}
