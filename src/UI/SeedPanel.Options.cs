using Godot;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.UI;

internal static partial class SeedPanel
{
    private const string OptionsButtonName = "StitchOptionsButton";
    private const string OptionsName = "StitchOptions";
    private const string PolicyName = "StitchPolicy";
    private const string AncientsName = "StitchAncients";

    private static void StyleButton(Button button, Label? source, int fontSize)
    {
        CopyLabelStyle(source, button);
        button.AddThemeFontSizeOverride("font_size", fontSize);
        var gold = new Color(0.9372549f, 0.78431374f, 0.31764707f);
        foreach (string color in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" })
        {
            button.AddThemeColorOverride(color, gold);
        }

        button.AddThemeStyleboxOverride("normal",
            ToggleBox(new Color(0f, 0f, 0f, 0.55f), new Color(gold, 0.35f), 1));
        button.AddThemeStyleboxOverride("hover",
            ToggleBox(new Color(0f, 0f, 0f, 0.7f), new Color(gold, 0.8f), 1));
        button.AddThemeStyleboxOverride("pressed",
            ToggleBox(new Color(gold, 0.18f), new Color(gold, 1f), 2));
        button.AddThemeStyleboxOverride("focus",
            ToggleBox(new Color(0f, 0f, 0f, 0f), new Color(gold, 0.9f), 2));
    }

    private static void AddOptions(Control screen, Control host, PanelContainer panel, VBoxContainer seeds, Label? source)
    {
        Button MakeButton(string name)
        {
            var button = new Button
            {
                Name = name,
                CustomMinimumSize = new Vector2(96, ToggleHeight),
                MouseDefaultCursorShape = Control.CursorShape.PointingHand
            };
            StyleButton(button, source, 17);
            return button;
        }

        var open = MakeButton(OptionsButtonName);
        open.Text = L10n.OptionsTitle;
        open.ToggleMode = true;
        open.Visible = false;
        host.AddChild(open);
        open.ResetSize();

        var options = new VBoxContainer { Name = OptionsName, Visible = false };
        options.AddThemeConstantOverride("separation", 4);
        panel.AddChild(options);
        var heading = new Label { Text = L10n.StreamHeading, HorizontalAlignment = HorizontalAlignment.Center };
        CopyLabelStyle(source, heading);
        heading.AddThemeFontSizeOverride("font_size", 16);
        options.AddChild(heading);
        var policy = MakeButton(PolicyName);
        policy.TooltipText = L10n.ChangePolicy;
        options.AddChild(policy);
        var hint = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(PanelWidth - 24, 0),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        CopyLabelStyle(source, hint);
        hint.AddThemeFontSizeOverride("font_size", 14);
        options.AddChild(hint);
        var ancients = MakeButton(AncientsName);
        ancients.TooltipText = L10n.AncientHint;
        options.AddChild(ancients);

        void RefreshOptions()
        {
            StreamPolicy mode = StitchState.PreferredPolicy;
            policy.Text = $"{(int)mode + 1}/3   {L10n.PolicyName(mode)}";
            hint.Text = L10n.PolicyHint(mode);
            ancients.Text = L10n.AncientOption(StitchState.PreferUniqueAncients);
            panel.ResetSize();
        }

        void Save()
        {
            StitchState.PersistSettings();
            RefreshOptions();
        }

        policy.Pressed += () =>
        {
            StitchState.SetPreferredPolicy(StitchState.PreferredPolicy switch
            {
                StreamPolicy.Reset => StreamPolicy.Continue,
                StreamPolicy.Continue => StreamPolicy.Resume,
                _ => StreamPolicy.Reset
            });
            Save();
        };
        ancients.Pressed += () =>
        {
            StitchState.SetUniqueAncients(!StitchState.PreferUniqueAncients);
            Save();
        };
        open.Toggled += show =>
        {
            seeds.Visible = !show;
            options.Visible = show;
            open.Text = show ? L10n.BackToSeeds : L10n.OptionsTitle;
            RefreshOptions();
            RewireFocus(screen, panel.Visible);
            if (show)
            {
                policy.GrabFocus();
            }
        };
        foreach (Button button in new[] { open, policy, ancients })
        {
            button.GuiInput += input =>
            {
                if (open.ButtonPressed && input.IsActionPressed("ui_cancel"))
                {
                    button.AcceptEvent();
                    open.ButtonPressed = false;
                    open.GrabFocus();
                }
            };
        }
    }

    private static void WireOptions(Control screen, Button? toggle, Control? dropdown, Control? buttons, LineEdit act1)
    {
        if (toggle == null || toggle.GetParent().GetNodeOrNull<Button>(OptionsButtonName) is not { Visible: true } open)
        {
            return;
        }

        toggle.FocusNeighborLeft = open.GetPath();
        open.FocusNeighborRight = toggle.GetPath();
        open.FocusNeighborLeft = open.FocusNeighborTop = open.GetPath();
        open.FocusNeighborBottom = act1.GetPath();
        if (!open.ButtonPressed || FindPanel(screen)?.GetNodeOrNull<VBoxContainer>(OptionsName) is not { } options)
        {
            return;
        }

        Button policy = options.GetNode<Button>(PolicyName);
        Button ancients = options.GetNode<Button>(AncientsName);
        open.FocusNeighborBottom = toggle.FocusNeighborBottom = policy.GetPath();
        policy.FocusNeighborTop = open.GetPath();
        policy.FocusNeighborBottom = ancients.GetPath();
        ancients.FocusNeighborTop = policy.GetPath();
        ancients.FocusNeighborBottom = open.GetPath();
        if (dropdown != null)
        {
            dropdown.FocusNeighborRight = policy.GetPath();
            policy.FocusNeighborLeft = dropdown.GetPath();
        }
        if (buttons != null)
        {
            foreach (Node child in buttons.GetChildren())
            {
                if (child is Control control)
                {
                    control.FocusNeighborTop = ancients.GetPath();
                }
            }
            if (buttons.GetChildCount() > 0 && buttons.GetChild(0) is Control first)
            {
                ancients.FocusNeighborBottom = first.GetPath();
            }
        }
    }
}
