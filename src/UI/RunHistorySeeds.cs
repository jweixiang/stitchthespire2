using System;
using Godot;
using MegaCrit.Sts2.Core.Nodes.Screens.RunHistoryScreen;
using MegaCrit.Sts2.Core.Runs;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.UI;

/// <summary>
/// Adds the act's seed to the left of its row on the Run History screen.
///
/// Vanilla history keeps only the run seed, so the mod records the effective
/// seeds of a finished stitched run in its own history store (keyed by the same
/// start time the game uses for the history file name). This class only draws
/// them: an entry with no mod record stays exactly vanilla.
///
/// Each act is one HBoxContainer row (Title then the floor icons), so a label
/// inserted at index 0 sits to the left of the act title and travels with the
/// row. The label copies the title's font and shadow, then uses a smaller gold
/// size so it reads as metadata rather than part of the act name.
/// </summary>
internal static class RunHistorySeeds
{
    private const string ActsPath = "%Acts";
    private const string TitlePath = "%Title";
    private const string LabelName = "StitchActSeed";
    private const float LabelWidth = 128f;
    private const int LabelFontSize = 17;

    private static readonly Color SeedColor = new(0.9372549f, 0.78431374f, 0.31764707f);

    /// <summary>
    /// Called after NMapPointHistory.LoadHistory has rebuilt the act rows. The
    /// game queues the previous rows for deletion but they are still returned by
    /// GetChildren in this frame, so queued rows are skipped.
    /// </summary>
    public static void Attach(NMapPointHistory mapPointHistory, RunHistory history)
    {
        try
        {
            if (mapPointHistory == null ||
                history == null ||
                history.StartTime == 0 ||
                !StitchState.TryReadHistorySeedsEntry(history.StartTime, out var record))
            {
                return;
            }

            Control? acts = mapPointHistory.GetNodeOrNull<Control>(ActsPath);
            if (acts == null)
            {
                return;
            }

            string[] seeds = record.Seeds();
            int act = 0;
            foreach (Node child in acts.GetChildren())
            {
                if (child is not NActHistoryEntry entry || entry.IsQueuedForDeletion())
                {
                    continue;
                }
                if (act >= seeds.Length)
                {
                    break;
                }

                AddSeedLabel(entry, seeds[act], record, act);
                act++;
            }
        }
        catch (Exception e)
        {
            GD.PushWarning($"[StitchtheSpire2] run-history seed labels failed: {e.Message}");
        }
    }

    private static void AddSeedLabel(NActHistoryEntry entry, string seed, StitchHistorySeedsEntry record, int act)
    {
        if (string.IsNullOrEmpty(seed) ||
            entry.GetNodeOrNull<Label>(LabelName) != null)
        {
            return;
        }

        string text = seed;
        string tooltip = seed;
        if (record.Results is { Length: StitchState.ActCount } results)
        {
            text += "\n" + L10n.Outcome(results[act]);
            tooltip = text;
            if (record.Inputs is { Length: StitchState.ActCount } inputs)
            {
                tooltip += "\n" + L10n.Input(inputs[act]);
            }
        }

        Label? title = entry.GetNodeOrNull<Label>(TitlePath);
        var label = new Label
        {
            Name = LabelName,
            Text = text,
            TooltipText = tooltip,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            CustomMinimumSize = new Vector2(LabelWidth, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Pass
        };

        CopyLabelStyle(title, label);
        label.AddThemeFontSizeOverride("font_size", LabelFontSize);
        label.AddThemeColorOverride("font_color", SeedColor);

        entry.AddChild(label);
        entry.MoveChild(label, 0);
    }

    /// <summary>
    /// Copies the overrides the act title actually sets, so the seed uses the
    /// same font and shadow as the game's own label. Anything the title does
    /// not override is left to the theme, exactly as it is for the title.
    /// </summary>
    private static void CopyLabelStyle(Label? source, Label target)
    {
        if (source == null || !GodotObject.IsInstanceValid(source))
        {
            return;
        }

        if (source.HasThemeFontOverride("font"))
        {
            target.AddThemeFontOverride("font", source.GetThemeFont("font"));
        }
        if (source.HasThemeFontSizeOverride("font_size"))
        {
            target.AddThemeFontSizeOverride("font_size", source.GetThemeFontSize("font_size"));
        }
        CopyColor(source, target, "font_color");
        CopyColor(source, target, "font_shadow_color");
        CopyColor(source, target, "font_outline_color");
        CopyConstant(source, target, "shadow_offset_x");
        CopyConstant(source, target, "shadow_offset_y");
        CopyConstant(source, target, "outline_size");
    }

    private static void CopyColor(Label source, Label target, string name)
    {
        if (source.HasThemeColorOverride(name))
        {
            target.AddThemeColorOverride(name, source.GetThemeColor(name));
        }
    }

    private static void CopyConstant(Label source, Label target, string name)
    {
        if (source.HasThemeConstantOverride(name))
        {
            target.AddThemeConstantOverride(name, source.GetThemeConstant(name));
        }
    }
}
