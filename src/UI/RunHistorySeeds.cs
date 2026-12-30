using System;
using Godot;
using MegaCrit.Sts2.Core.Nodes.Screens.RunHistoryScreen;
using MegaCrit.Sts2.Core.Runs;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.UI;

// The game stores only the opening seed. Use the matching history entry
// to add each act's seed to the left of its title.
internal static class RunHistorySeeds
{
    private const string ActsPath = "%Acts";
    private const string TitlePath = "%Title";
    private const string LabelName = "StitchActSeed";
    private const float LabelWidth = 128f;
    private const int LabelFontSize = 17;

    private static readonly string[] ShadowColors = ["font_shadow_color", "font_outline_color"];
    private static readonly string[] ShadowMetrics = ["shadow_offset_x", "shadow_offset_y", "outline_size"];
    private static readonly Color SeedColor = new(0.9372549f, 0.78431374f, 0.31764707f);

    public static void Attach(NMapPointHistory mapPointHistory, RunHistory history)
    {
        try
        {
            if (mapPointHistory == null ||
                history == null ||
                history.StartTime == 0 ||
                !StitchState.TryReadHistorySeedsEntry(history.StartTime, out var record) ||
                !record.Matches(history))
            {
                return;
            }

            if (mapPointHistory.GetNodeOrNull<Control>(ActsPath) is not { } acts) return;

            string[] seeds = record.Seeds();
            int act = 0;
            foreach (Node child in acts.GetChildren())
            {
                // LoadHistory leaves the previous rows queued until the frame ends.
                if (child is not NActHistoryEntry entry || entry.IsQueuedForDeletion()) continue;
                if (act >= seeds.Length) break;

                string seed = seeds[act];
                AddSeedLabel(entry, seed, SeedTooltip(seed, record.Inputs, act));
                act++;
            }
        }
        catch (Exception e)
        {
            GD.PushWarning($"[StitchtheSpire2] run-history seed labels failed: {e.Message}");
        }
    }

    // Earlier upgrades also saved [null, Act2, Act3] in finished runs.
    private static string SeedTooltip(string seed, string?[]? inputs, int act) =>
        inputs is [not null, _, _] ? $"{seed}\n{L10n.Input(inputs[act])}" : seed;

    private static void AddSeedLabel(NActHistoryEntry entry, string seed, string tooltip)
    {
        if (string.IsNullOrEmpty(seed) || entry.GetNodeOrNull<Label>(LabelName) != null) return;

        var label = new Label
        {
            Name = LabelName,
            Text = seed,
            TooltipText = tooltip,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            CustomMinimumSize = new Vector2(LabelWidth, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Pass
        };

        // Inherit the title's font, outline and shadow. Seed labels have
        // their own size and color even when the title overrides both.
        var title = entry.GetNodeOrNull<Label>(TitlePath);
        if (title != null && GodotObject.IsInstanceValid(title))
        {
            if (title.HasThemeFontOverride("font"))
                label.AddThemeFontOverride("font", title.GetThemeFont("font"));
            foreach (string key in ShadowColors)
                if (title.HasThemeColorOverride(key)) label.AddThemeColorOverride(key, title.GetThemeColor(key));
            foreach (string key in ShadowMetrics)
                if (title.HasThemeConstantOverride(key)) label.AddThemeConstantOverride(key, title.GetThemeConstant(key));
        }
        label.AddThemeFontSizeOverride("font_size", LabelFontSize);
        label.AddThemeColorOverride("font_color", SeedColor);

        entry.AddChild(label);
        entry.MoveChild(label, 0);
    }
}
