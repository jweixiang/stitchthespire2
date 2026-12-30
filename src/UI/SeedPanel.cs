using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using Godot;
using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Entities.UI;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.CustomRun;
using MegaCrit.Sts2.Core.Runs;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.UI;

internal sealed partial class SeedPanel
{
    private const float PanelWidth = 350, RowHeight = 44, LabelWidth = 74;
    private const float ToggleWidth = 44, ToggleHeight = 36, ArrowSize = 24;
    private const string BannerName = "StitchSeedBanner";
    private static readonly Color WarningColor = new(0.95f, 0.72f, 0.3f);

    // A submenu can serve several lobbies. Keep its controls and original layout together.
    private static readonly ConditionalWeakTable<NCustomRunScreen, SeedPanel> Panels = new();
    private static readonly MethodInfo? Submit = typeof(NCustomRunScreen).GetMethod(
        "OnSeedInputSubmitted", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, [typeof(string)]);

    private readonly NCustomRunScreen _screen;
    private readonly Control _host, _row, _parent;
    private readonly Control? _positioner, _dropdown, _characters;
    private readonly int _rowIndex;
    private readonly int? _separation;
    private readonly Vector2 _rowSize, _labelSize;
    private readonly Control.SizeFlags? _dropdownFlags;
    private readonly string _labelText;

    private readonly LineEdit[] _inputs = new LineEdit[StitchState.ActCount];
    private readonly Label[] _labels = new Label[StitchState.ActCount];
    private readonly PanelContainer _panel;
    private readonly VBoxContainer _seeds, _options;
    private readonly Label _status, _heading, _hint;
    private readonly Button _toggle, _open, _policy, _ancients;
    private readonly TextureRect? _arrow;

    static SeedPanel() => ModHealth.Changed += OnHealthChanged;

    internal static void OnReady(NCustomRunScreen __instance)
    {
        try
        {
            if (ModHealth.Usable) Panels.GetValue(__instance, static screen => new SeedPanel(screen));
            else AttachBanner(__instance);
        }
        catch (Exception e)
        {
            GD.PushWarning($"[StitchtheSpire2] panel build failed: {e.Message}");
        }
    }

    private static void OnHealthChanged()
    {
        if (ModHealth.Usable) return;
        foreach (var (screen, panel) in Panels)
        {
            if (!GodotObject.IsInstanceValid(screen)) continue;
            try
            {
                panel.ApplyLayout(singleplayer: false);
                AttachBanner(screen);
            }
            catch (Exception e)
            {
                GD.PushWarning($"[StitchtheSpire2] could not show the disabled state: {e.Message}");
            }
        }
    }

    // Vanilla submits any leftover text before the new lobby opens, even for a client.
    internal static void BeforeLobby(MethodBase __originalMethod, MultiplayerUiMode ____uiMode, LineEdit ____seedInput)
    {
        if (!ModHealth.Usable || ____seedInput is null) return;
        var next = __originalMethod.Name switch
        {
            nameof(NCustomRunScreen.InitializeSingleplayer) => MultiplayerUiMode.Singleplayer,
            nameof(NCustomRunScreen.InitializeMultiplayerAsHost) => MultiplayerUiMode.Host,
            _ => MultiplayerUiMode.Client
        };
        if (next == MultiplayerUiMode.Client || (____uiMode != MultiplayerUiMode.None && ____uiMode != next))
            ____seedInput.Text = "";
        if (____uiMode == MultiplayerUiMode.Client && next != MultiplayerUiMode.Client)
            ____seedInput.Editable = true;
    }

    internal static void OnSingleplayerInitialized(NCustomRunScreen __instance) =>
        RefreshSingleplayer(__instance, newLobby: true);

    internal static void OnModeChanged(NCustomRunScreen __instance)
    {
        if (__instance.Lobby is { NetService.Type: NetGameType.Singleplayer })
            RefreshSingleplayer(__instance, newLobby: false);
    }

    private static void RefreshSingleplayer(NCustomRunScreen screen, bool newLobby)
    {
        if (!ModHealth.Usable) return;
        try
        {
            StitchState.RetrySettings(keepLayout: !newLobby);
            ShowSingleplayerPanel(screen);
        }
        catch (Exception e)
        {
            GD.PushWarning($"[StitchtheSpire2] seed sync failed: {e.Message}");
        }
    }

    private static void ShowSingleplayerPanel(NCustomRunScreen screen)
    {
        if (Panels.TryGetValue(screen, out var panel))
            panel.ApplyLayout(StitchState.SupportsLobby(screen.Lobby));
    }

    internal static void OnMultiplayerInitialized(NCustomRunScreen __instance)
    {
        if (!ModHealth.Usable) return;
        try
        {
            if (Panels.TryGetValue(__instance, out var panel)) panel.ApplyLayout(singleplayer: false);
        }
        catch (Exception e)
        {
            GD.PushWarning($"[StitchtheSpire2] multiplayer seed gate failed: {e.Message}");
        }
    }

    internal static void OnFocusRefresh(NCustomRunScreen __instance)
    {
        try
        {
            // The game also refreshes the dropdown before the new lobby layout is applied.
            if (Panels.TryGetValue(__instance, out var panel) && panel.CanUsePanel && panel._toggle.Visible)
                panel.RewireFocus();
        }
        catch (Exception e)
        {
            GD.PushWarning($"[StitchtheSpire2] focus wiring failed: {e.Message}");
        }
    }

    private SeedPanel(NCustomRunScreen screen)
    {
        _screen = screen;
        _host = screen.GetNodeOrNull<Control>("LeftContainer") ?? screen;
        _inputs[0] = screen.GetNode<LineEdit>("%SeedInput");
        _labels[0] = screen.GetNode<Label>("%SeedLabel");
        _row = _inputs[0].GetParent<Control>();
        _parent = _row.GetParent<Control>();
        _positioner = screen.GetNodeOrNull<Control>("%GameModeDropdownContainer");
        _dropdown = screen.GetNodeOrNull<Control>("%GameModeDropdown");
        _characters = screen.GetNodeOrNull<Control>("LeftContainer/CharSelectButtons/ButtonContainer");
        _rowIndex = _row.GetIndex();
        _rowSize = _row.CustomMinimumSize;
        _separation = _row.HasThemeConstantOverride("separation") ? _row.GetThemeConstant("separation") : null;
        _labelText = _labels[0].Text;
        _labelSize = _labels[0].CustomMinimumSize;
        _dropdownFlags = _positioner?.SizeFlagsHorizontal;

        _panel = Frame("StitchSeedPanel", PanelWidth);
        _seeds = Stack(_panel, "StitchSeedBox");
        for (int act = 1; act < _inputs.Length; act++) AddSeedRow(act);
        _status = AddLabel(_seeds, _labels[0], 12);
        _status.Name = "StitchSeedStatus";
        // Give the hidden label its wrap width before its first minimum-height calculation.
        _status.CustomMinimumSize = new Vector2(PanelWidth - 24, 0);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.AddThemeColorOverride("font_color", WarningColor);
        _status.Visible = false;

        _toggle = MakeButton(_host, "StitchSeedToggle", ToggleWidth, 22);
        _toggle.Size = _toggle.CustomMinimumSize;
        _arrow = AddArrow(_toggle);
        _open = MakeButton(_host, "StitchOptionsButton");
        _options = Stack(_panel, "StitchOptions");
        _heading = AddLabel(_options, _labels[0], 16);
        _policy = MakeButton(_options, "StitchPolicy");
        _hint = AddLabel(_options, _labels[0], 14);
        _ancients = MakeButton(_options, "StitchAncients");
        AddOptions();

        // Wait for the lobby to decide whether any of these controls should be visible.
        _panel.Visible = _toggle.Visible = _open.Visible = false;
        _host.AddChild(_panel);
        _inputs[0].TextChanged += text => OnNativeSeedChanged(screen, text);
        _inputs[0].GuiInput += OnSeedInput;
        _toggle.Toggled += OnToggle;
        _panel.Resized += PlacePanel;
        FollowRow(screen, _host, _parent, _panel, PlacePanel);
    }

    private void AddSeedRow(int act)
    {
        string name = $"StitchAct{act + 1}Seed";
        var row = new HBoxContainer { Name = name + "Row", CustomMinimumSize = new Vector2(0, RowHeight) };
        row.AddThemeConstantOverride("separation", 6);
        _seeds.AddChild(row);
        var label = _labels[act] = AddLabel(row, _labels[0]);
        label.CustomMinimumSize = new Vector2(LabelWidth, 0);
        label.VerticalAlignment = VerticalAlignment.Center;
        var input = _inputs[act] = new LineEdit
        {
            Name = name,
            MaxLength = _inputs[0].MaxLength,
            Text = StitchState.DraftSeeds[act],
            CustomMinimumSize = new Vector2(0, RowHeight),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        CopyStyle(_inputs[0], input);
        input.TextChanged += text => OnActSeedChanged(act, text);
        row.AddChild(input);
    }

    private static TextureRect? AddArrow(Button toggle)
    {
        var texture = LoadTexture("res://images/atlases/ui_atlas.sprites/settings_tiny_left_arrow.tres");
        if (texture == null) return null;
        var size = new Vector2(ArrowSize, ArrowSize);
        var arrow = new TextureRect
        {
            Name = "StitchSeedArrow",
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            PivotOffset = size / 2,
            CustomMinimumSize = size,
            Size = size,
            Position = (toggle.Size - size) / 2
        };
        toggle.AddChild(arrow);
        return arrow;
    }

    private bool CanUsePanel => ModHealth.Usable && StitchState.SupportsLobby(_screen.Lobby);
    private bool CanEditPanel => CanUsePanel && StitchState.PanelExpanded;

    private void OnActSeedChanged(int act, string text)
    {
        if (CanEditPanel) StitchState.SetDraftSeed(act, text);
    }

    private void OnToggle(bool expanded)
    {
        if (!CanUsePanel) return;
        try
        {
            StitchState.SetPanelExpanded(expanded);
            StitchState.PersistSettings();
            ApplyLayout(singleplayer: true);
        }
        catch (Exception e)
        {
            GD.PushWarning($"[StitchtheSpire2] seed panel toggle failed: {e.Message}");
        }
    }

    private void ApplyLayout(bool singleplayer)
    {
        bool expanded = singleplayer && StitchState.PanelExpanded;
        _open.SetPressedNoSignal(false);
        _seeds.Visible = true;
        _options.Visible = false;

        // Restore ACT1 before hiding the panel, even when Settings was open.
        Control parent = expanded ? _seeds : _parent;
        if (_row.GetParent() != parent)
        {
            _row.Reparent(parent, keepGlobalTransform: false);
            parent.MoveChild(_row, expanded ? 0 : Math.Min(_rowIndex, parent.GetChildCount() - 1));
        }
        int? separation = expanded ? 6 : _separation;
        if (separation.HasValue) _row.AddThemeConstantOverride("separation", separation.Value);
        else _row.RemoveThemeConstantOverride("separation");
        _row.CustomMinimumSize = expanded ? new Vector2(_rowSize.X, RowHeight) : _rowSize;
        _labels[0].Text = expanded ? L10n.ActLabel(0) : _labelText;
        _labels[0].CustomMinimumSize = expanded ? new Vector2(LabelWidth, 0) : _labelSize;
        if (_positioner != null && _dropdownFlags.HasValue)
            _positioner.SizeFlagsHorizontal = expanded ? Control.SizeFlags.Fill : _dropdownFlags.Value;

        _panel.Visible = _open.Visible = expanded;
        _toggle.Visible = singleplayer;
        _toggle.SetPressedNoSignal(expanded);
        _toggle.TooltipText = L10n.ToggleHint(expanded);
        if (_arrow != null) _arrow.Rotation = expanded ? Mathf.Pi / 2 : -Mathf.Pi / 2;
        else _toggle.Text = expanded ? "▲" : "▼";

        if (expanded)
        {
            _open.Text = L10n.OptionsTitle;
            _open.ResetSize();
            for (int act = 1; act < _inputs.Length; act++)
            {
                _labels[act].Text = L10n.ActLabel(act);
                _inputs[act].PlaceholderText = L10n.Placeholder(act);
            }
            RefreshDraft();
            UpdateStatus();
            _panel.ResetSize();
        }
        RewireFocus();
        PlacePanel();
    }

    private void OnSeedInput(InputEvent input)
    {
        // An editing LineEdit consumes Left even when the caret cannot move any farther.
        if (input is not InputEventKey { Keycode: Key.Left, Pressed: true, Echo: false } key ||
            key.GetModifiersMask() != 0) return;

        var seed = _inputs[0];
        if (!seed.IsEditing() || seed.CaretColumn != 0 || seed.HasSelection() || seed.HasImeText() ||
            !CanUsePanel || _dropdown == null || !_dropdown.IsVisibleInTree() ||
            _dropdown.GetFocusModeWithOverride() == Control.FocusModeEnum.None ||
            NInputManager.Instance?.GetCurrentHotkey(MegaInput.left) != Key.Left) return;

        seed.AcceptEvent();
        _dropdown.GrabFocus();
    }

    private static void OnNativeSeedChanged(NCustomRunScreen screen, string text)
    {
        if (!ModHealth.Usable) return;
        var lobby = screen.Lobby;
        // With the panel collapsed the same native field stays visible across modes.
        if (StitchState.SupportsLobby(lobby) || (!StitchState.PanelExpanded &&
            lobby is { IsCustom: true, GameMode: GameMode.Blitz, NetService.Type: NetGameType.Singleplayer }))
            StitchState.SetDraftSeed(0, text);
    }

    private void RefreshDraft()
    {
        for (int act = 0; act < _inputs.Length; act++)
        {
            string seed = StitchState.DraftSeeds[act];
            if (_inputs[act].Text != seed) _inputs[act].Text = seed;
        }
        // Setting Text emits no signal. A new lobby needs ACT1 even if the field already matches.
        PushLobbySeed(_screen, StitchState.DraftSeeds[0]);
    }

    private static void PushLobbySeed(NCustomRunScreen screen, string text)
    {
        try
        {
            Submit?.Invoke(screen, [text]);
        }
        catch (Exception e)
        {
            GD.PushWarning($"[StitchtheSpire2] could not apply the ACT1 seed: {e.Message}");
        }
    }

    private void UpdateStatus()
    {
        string text = StitchState.RecordIssue;
        if (text.Length == 0 && !ActRoomReplay.Trusted)
        {
            text = L10n.StatusReplayUnavailable;
            if (!string.IsNullOrEmpty(ActRoomReplay.Reason)) text += "\n" + ActRoomReplay.Reason;
        }
        _status.Text = text;
        _status.Visible = text.Length > 0;
    }

    private void PlacePanel()
    {
        var row = _parent.GlobalPosition - _host.GlobalPosition;
        // Grow upwards from the native row. The ascension controls start just below it.
        var end = row + _parent.Size;
        _panel.Position = end - _panel.Size;
        float top = _panel.Visible ? _panel.Position.Y : row.Y;
        _toggle.Position = new Vector2(end.X - _toggle.Size.X, top - _toggle.Size.Y - 6);
        _open.Position = _toggle.Position - new Vector2(_open.Size.X + 6, 0);
    }

    private static void FollowRow(Control screen, Control host, Control? row, Control frame, Action place)
    {
        void Layout()
        {
            if (GodotObject.IsInstanceValid(frame) && GodotObject.IsInstanceValid(host) &&
                (row == null || GodotObject.IsInstanceValid(row))) place();
        }

        Layout();
        Callable.From(Layout).CallDeferred();
        screen.Resized += Layout;
        if (row != null) row.Resized += Layout;
    }

    private static void AttachBanner(Control screen)
    {
        var host = screen.GetNodeOrNull<Control>("LeftContainer") ?? screen;
        if (host.GetNodeOrNull<Control>(BannerName) != null) return;
        var source = screen.GetNodeOrNull<Label>("%SeedLabel");
        var frame = Frame(BannerName, 430);
        var box = Stack(frame, "BannerText");
        var title = AddLabel(box, source, 18);
        title.Text = L10n.DisabledTitle;
        title.AddThemeColorOverride("font_color", WarningColor);
        var body = AddLabel(box, source, 12);
        body.Text = string.Format(L10n.DisabledReason, ModHealth.Reason);
        body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.CustomMinimumSize = new Vector2(406, 0);
        body.AddThemeColorOverride("font_color", new Color(0.85f, 0.85f, 0.85f));
        host.AddChild(frame);

        var anchor = host.GetNodeOrNull<Control>("HBoxContainer");
        FollowRow(screen, host, anchor, frame, () =>
        {
            if (anchor == null) frame.Position = new Vector2(170, 360);
            else
            {
                var row = anchor.GlobalPosition - host.GlobalPosition;
                frame.Position = new Vector2(row.X, Mathf.Max(0, row.Y - 120));
            }
        });
    }

    private static Control AboveCharacters(bool toggleVisible, Control? visibleDropdown, Control last) =>
        toggleVisible ? last : visibleDropdown ?? last;

    private void RewireFocus()
    {
        bool settings = _open.ButtonPressed;
        bool toggleVisible = _toggle.Visible;
        var dropdown = _dropdown is { Visible: true } ? _dropdown : null;
        Control first = settings ? _policy : _inputs[0];
        Control last = settings ? _ancients : _panel.Visible ? _inputs[^1] : first;
        if (settings)
        {
            _policy.FocusNeighborTop = _open.GetPath();
            _policy.FocusNeighborBottom = _ancients.GetPath();
            _ancients.FocusNeighborTop = _policy.GetPath();
            _ancients.FocusNeighborBottom = _open.GetPath();
        }
        else
        {
            int count = _panel.Visible ? _inputs.Length : 1;
            for (int i = 0; i < count; i++)
            {
                var edit = _inputs[i];
                edit.FocusNeighborLeft = edit.FocusNeighborRight = edit.GetPath();
                if (i > 0) edit.FocusNeighborTop = _inputs[i - 1].GetPath();
                edit.FocusNeighborBottom = i + 1 < count ? _inputs[i + 1].GetPath() : edit.GetPath();
            }
            first.FocusNeighborTop = (toggleVisible ? _toggle : dropdown ?? first).GetPath();
        }

        // The positioner only copies its neighbours on visibility changes. Both need the live path.
        if (_positioner != null) _positioner.FocusNeighborRight = first.GetPath();
        if (_dropdown != null) _dropdown.FocusNeighborRight = first.GetPath();
        first.FocusNeighborLeft = (dropdown ?? first).GetPath();

        if (toggleVisible)
        {
            _toggle.FocusNeighborLeft = _open.Visible ? _open.GetPath() : _toggle.GetPath();
            _toggle.FocusNeighborRight = _toggle.FocusNeighborTop = _toggle.GetPath();
            _toggle.FocusNeighborBottom = first.GetPath();
            _open.FocusNeighborLeft = _open.FocusNeighborTop = _open.GetPath();
            _open.FocusNeighborRight = _toggle.GetPath();
            _open.FocusNeighborBottom = first.GetPath();
        }
        if (_characters == null || _characters.GetChildCount() == 0) return;
        var above = AboveCharacters(toggleVisible, dropdown, last).GetPath();
        foreach (Node child in _characters.GetChildren())
            if (child is Control button) button.FocusNeighborTop = above;
        if (_characters.GetChild(0) is Control top) last.FocusNeighborBottom = top.GetPath();
    }

    private static VBoxContainer Stack(Control parent, string name)
    {
        var box = new VBoxContainer { Name = name };
        box.AddThemeConstantOverride("separation", 4);
        parent.AddChild(box);
        return box;
    }

    private static Label AddLabel(Control parent, Label? source, int? size = null)
    {
        var label = new Label();
        if (source != null) CopyStyle(source, label);
        if (size.HasValue) label.AddThemeFontSizeOverride("font_size", size.Value);
        parent.AddChild(label);
        return label;
    }

    private static void CopyStyle(Control source, Control target)
    {
        if (source.HasThemeFontOverride("font"))
            target.AddThemeFontOverride("font", source.GetThemeFont("font"));
        if (source.HasThemeFontSizeOverride("font_size"))
            target.AddThemeFontSizeOverride("font_size", source.GetThemeFontSize("font_size"));

        string[] colors = source is LineEdit
            ? ["font_color", "font_placeholder_color", "caret_color", "selection_color"]
            : ["font_color", "font_shadow_color", "font_outline_color"];
        foreach (string name in colors)
            if (source.HasThemeColorOverride(name)) target.AddThemeColorOverride(name, source.GetThemeColor(name));
        if (source is LineEdit)
        {
            foreach (string name in new[] { "normal", "focus", "read_only" })
                if (source.HasThemeStyleboxOverride(name))
                    target.AddThemeStyleboxOverride(name, source.GetThemeStylebox(name));
        }
        else
        {
            foreach (string name in new[] { "shadow_offset_x", "shadow_offset_y", "outline_size", "shadow_outline_size" })
                if (source.HasThemeConstantOverride(name))
                    target.AddThemeConstantOverride(name, source.GetThemeConstant(name));
        }
    }

    private static Texture2D? LoadTexture(string path)
    {
        try { return GD.Load<Texture2D>(path); }
        catch { return null; }
    }

    private static PanelContainer Frame(string name, float width)
    {
        var panel = new PanelContainer { Name = name, CustomMinimumSize = new Vector2(width, 0) };
        var texture = LoadTexture("res://images/ui/tiny_nine_patch.png");
        StyleBox frame;
        if (texture == null)
        {
            var flat = new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.55f) };
            flat.SetCornerRadiusAll(4);
            frame = flat;
        }
        else
        {
            frame = new StyleBoxTexture
            {
                Texture = texture,
                TextureMarginLeft = 12, TextureMarginTop = 12, TextureMarginRight = 12, TextureMarginBottom = 12,
                ModulateColor = new Color(0, 0, 0, 0.5f)
            };
        }
        frame.SetContentMarginAll(12);
        panel.AddThemeStyleboxOverride("panel", frame);
        return panel;
    }
}
