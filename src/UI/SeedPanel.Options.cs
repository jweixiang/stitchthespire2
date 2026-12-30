using Godot;
using MegaCrit.Sts2.Core.ControllerInput;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.UI;

internal sealed partial class SeedPanel
{
    private Button MakeButton(Control parent, string name, float width = 96, int fontSize = 17)
    {
        var button = new Button
        {
            Name = name,
            CustomMinimumSize = new Vector2(width, ToggleHeight),
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        CopyStyle(_labels[0], button);
        button.AddThemeFontSizeOverride("font_size", fontSize);
        var gold = new Color(0.9372549f, 0.78431374f, 0.31764707f);
        foreach (string color in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" })
            button.AddThemeColorOverride(color, gold);

        void Style(string state, Color background, float opacity, int border)
        {
            var style = new StyleBoxFlat { BgColor = background, BorderColor = new Color(gold, opacity) };
            style.SetBorderWidthAll(border);
            style.SetCornerRadiusAll(4);
            style.SetContentMarginAll(4);
            button.AddThemeStyleboxOverride(state, style);
        }

        Style("normal", new Color(0, 0, 0, 0.55f), 0.35f, 1);
        Style("hover", new Color(0, 0, 0, 0.7f), 0.8f, 1);
        Style("pressed", new Color(gold, 0.18f), 1, 2);
        Style("focus", new Color(0, 0, 0, 0), 0.9f, 2);
        parent.AddChild(button);
        return button;
    }

    private void AddOptions()
    {
        _toggle.ToggleMode = _open.ToggleMode = true;
        _options.Visible = false;
        _heading.HorizontalAlignment = _hint.HorizontalAlignment = HorizontalAlignment.Center;
        _hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _hint.CustomMinimumSize = new Vector2(PanelWidth - 24, 0);

        _policy.Pressed += () =>
        {
            if (!CanEditPanel || !_options.Visible) return;
            StitchState.SetPreferredPolicy(StitchState.PreferredPolicy switch
            {
                StreamPolicy.Reset => StreamPolicy.Continue,
                StreamPolicy.Continue => StreamPolicy.Resume,
                _ => StreamPolicy.Reset
            });
            StitchState.PersistSettings();
            RefreshOptions();
        };
        _ancients.Pressed += () =>
        {
            if (!CanEditPanel || !_options.Visible) return;
            StitchState.SetUniqueAncients(!StitchState.PreferUniqueAncients);
            StitchState.PersistSettings();
            RefreshOptions();
        };
        _open.Toggled += show =>
        {
            if (!CanEditPanel) return;
            if (show) StitchState.OpenSettings();
            _seeds.Visible = !show;
            _options.Visible = show;
            _open.Text = show ? L10n.BackToSeeds : L10n.OptionsTitle;
            RefreshOptions();
            RewireFocus();
            if (show) _policy.GrabFocus();
        };

        void Cancel(InputEvent input)
        {
            if (!CanEditPanel) return;
            Key pressed = input is InputEventKey { Pressed: true, Echo: false } key ? key.Keycode : Key.None;
            if (!ShouldCloseOptions(_open.ButtonPressed, pressed, input.IsActionPressed(MegaInput.cancel))) return;
            _open.AcceptEvent();
            _open.ButtonPressed = false;
            _open.GrabFocus();
        }

        _toggle.GuiInput += Cancel;
        _open.GuiInput += Cancel;
        _policy.GuiInput += Cancel;
        _ancients.GuiInput += Cancel;
    }

    private void RefreshOptions()
    {
        StreamPolicy mode = StitchState.PreferredPolicy;
        _heading.Text = L10n.StreamHeading;
        _policy.TooltipText = L10n.ChangePolicy;
        _policy.Text = $"{(int)mode + 1}/3   {L10n.PolicyName(mode)}";
        _hint.Text = L10n.PolicyHint(mode);
        _ancients.TooltipText = L10n.AncientHint;
        _ancients.Text = L10n.AncientOption(StitchState.PreferUniqueAncients);
        _panel.ResetSize();
    }

    // Escape also triggers the lobby's back action unless the focused button consumes it.
    private static bool ShouldCloseOptions(bool open, Key pressed, bool cancel) =>
        open && (pressed == Key.Escape || cancel);
}
