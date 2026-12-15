using System;
using System.Reflection;
using Godot;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.Screens.CustomRun;
using MegaCrit.Sts2.Core.Runs;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.UI;

/// <summary>
/// Adds a vanilla-styled box with three stacked seed rows (ACT1, ACT2, ACT3) to
/// the Custom Run screen only, plus a small arrow button above it.
///
/// Act 1 is the screen's own seed field, reparented into the box so the lobby
/// seed keeps working; Act 2 and Act 3 are added below it. Collapsing the box
/// (arrow up) puts the native seed row back where the screen built it, which is
/// exactly the vanilla screen; expanding it (arrow down) moves the row into the
/// box again. A collapsed run is a plain Custom Run: StitchState.BeginRun only
/// arms stitching while the box is expanded, so leftover ACT2/ACT3 text cannot
/// leak into a vanilla run. In a multiplayer lobby the box is forced collapsed
/// and the arrow is hidden. Normal runs never see this panel either way.
/// </summary>
internal static class SeedPanel
{
    private const string PanelName = "StitchSeedPanel";
    private const string BoxName = "StitchSeedBox";
    private const string ToggleName = "StitchSeedToggle";
    private const string ArrowName = "StitchSeedArrow";
    private const string StatusName = "StitchSeedStatus";
    private const string BannerName = "StitchSeedBanner";
    private const string Act1EditName = "StitchAct1Seed";
    private const string Act2EditName = "StitchAct2Seed";
    private const string Act3EditName = "StitchAct3Seed";

    private const float PanelWidth = 350f;
    private const float RowHeight = 44f;
    private const float LabelWidth = 74f;
    private const float ToggleWidth = 44f;
    private const float ToggleHeight = 36f;
    private const float ArrowSize = 24f;

    // The vanilla row's own layout values, captured once per screen so the
    // collapsed state is byte-for-byte what the game built.
    private static int _seedRowIndex = 1;
    private static Vector2 _seedRowMinSize = Vector2.Zero;
    private static bool _seedRowHadSeparation;
    private static int _seedRowSeparation;
    private static Vector2 _seedLabelMinSize = Vector2.Zero;
    private static string _seedLabelText = "Seed: ";
    private static Control.SizeFlags _dropdownSizeFlags = Control.SizeFlags.ShrinkEnd;
    private static bool _dropdownFlagsCaptured;

    // The screen the panel was attached to, so a runtime disable (a root-seed
    // write failure, for example) can turn the box into the disabled banner
    // immediately instead of waiting for the next screen open.
    private static WeakReference<Control>? _lastScreen;
    private static bool _healthSubscribed;

    internal static void OnReady(Control __instance)
    {
        try
        {
            RememberScreen(__instance);
            SubscribeHealth();

            // 1.0 startup guard: if a required hook or the game version gate
            // failed, keep the screen vanilla and explain why instead of showing
            // a box that cannot stitch.
            if (!ModHealth.Usable)
            {
                AttachBanner(__instance);
                return;
            }

            Attach(__instance);
        }
        catch (Exception e)
        {
            GD.PushWarning($"[StitchtheSpire2] panel build failed: {e.Message}");
        }
    }

    private static void RememberScreen(Control screen)
    {
        _lastScreen = new WeakReference<Control>(screen);
    }

    private static void SubscribeHealth()
    {
        if (_healthSubscribed)
        {
            return;
        }

        _healthSubscribed = true;
        ModHealth.Changed += OnHealthChanged;
    }

    private static void OnHealthChanged()
    {
        if (ModHealth.Usable)
        {
            return;
        }

        if (_lastScreen == null ||
            !_lastScreen.TryGetTarget(out Control? screen) ||
            !GodotObject.IsInstanceValid(screen))
        {
            return;
        }

        ApplyDisabledState(screen);
    }

    /// <summary>
    /// Turns a live panel into the disabled state: put the vanilla seed row back
    /// first (hiding a box that still contains ACT1 would hide the game's own
    /// field), then hide the box and the arrow and show the banner.
    /// </summary>
    private static void ApplyDisabledState(Control screen)
    {
        try
        {
            bool restored = ApplyMode(screen, false);
            PanelContainer? panel = FindPanel(screen);
            if (restored && panel != null)
            {
                panel.Visible = false;
            }

            SetToggleVisible(screen, false);
            AttachBanner(screen);
        }
        catch (Exception e)
        {
            GD.PushWarning($"[StitchtheSpire2] could not show the disabled state: {e.Message}");
        }
    }

    /// <summary>
    /// Called after the singleplayer Custom Run lobby exists. Applies the remembered
    /// mode and refreshes the rows from the persisted seeds (Act 1 goes through the
    /// screen's own seed field, which updates the lobby seed).
    /// </summary>
    internal static void OnSingleplayerInitialized(Control __instance)
    {
        try
        {
            // The disabled state is explained by the banner attached in _Ready;
            // never touch the vanilla screen in that case.
            if (!ModHealth.Usable)
            {
                return;
            }

            if (__instance is NCustomRunScreen screen && screen.Lobby.GameMode != GameMode.Standard)
            {
                OnMultiplayerInitialized(__instance);
                return;
            }

            ApplyMode(__instance, StitchState.PanelExpanded);
            SetToggleVisible(__instance, true);
            Refresh(__instance);
            RewireFocus(__instance, StitchState.PanelExpanded);
            UpdateStatus(__instance);
            Reposition(__instance);
        }
        catch (Exception e)
        {
            GD.PushWarning($"[StitchtheSpire2] seed sync failed: {e.Message}");
        }
    }

    /// <summary>
    /// Called after a multiplayer Custom Run lobby exists. Per-act seeds are
    /// singleplayer only, so the screen is forced back to the vanilla single-seed
    /// layout and the arrow is hidden. The session draft is deliberately not
    /// applied: no multiplayer run is ever stitched.
    /// </summary>
    internal static void OnMultiplayerInitialized(Control __instance)
    {
        try
        {
            if (!ModHealth.Usable)
            {
                return;
            }

            // Only hide the toggle if the native seed row really went back to the
            // screen's own HBox; otherwise keep the panel usable rather than
            // leaving multiplayer without any seed field.
            if (ApplyMode(__instance, false))
            {
                SetToggleVisible(__instance, false);
            }

            RewireFocus(__instance, false);
        }
        catch (Exception e)
        {
            GD.PushWarning($"[StitchtheSpire2] multiplayer seed gate failed: {e.Message}");
        }
    }

    internal static void OnModeChanged(NCustomRunScreen __instance)
    {
        if (__instance.Lobby.NetService.Type == NetGameType.Singleplayer)
        {
            OnSingleplayerInitialized(__instance);
        }
    }

    private static void SetToggleVisible(Control screen, bool visible)
    {
        if (screen.FindChild(ToggleName, recursive: true, owned: false) is Button toggle)
        {
            toggle.Visible = visible;
        }
    }

    private static PanelContainer? FindPanel(Control screen) =>
        screen.GetNodeOrNull<PanelContainer>("LeftContainer/" + PanelName)
        ?? screen.GetNodeOrNull<PanelContainer>(PanelName);

    internal static void OnFocusRefresh(Control __instance)
    {
        try
        {
            if (!ModHealth.Usable)
            {
                return;
            }

            // The panel's own visibility says which layout this screen currently
            // shows; a multiplayer lobby has it collapsed even if the remembered
            // singleplayer preference is expanded.
            PanelContainer? panel = FindPanel(__instance);
            RewireFocus(__instance, panel?.Visible ?? StitchState.PanelExpanded);
        }
        catch (Exception e)
        {
            GD.PushWarning($"[StitchtheSpire2] focus wiring failed: {e.Message}");
        }
    }

    private static void Attach(Control screen)
    {
        if (screen.GetNodeOrNull<Control>("LeftContainer/" + PanelName) != null)
        {
            return;
        }

        Control? left = screen.GetNodeOrNull<Control>("LeftContainer");
        LineEdit? nativeSeed = screen.GetNodeOrNull<LineEdit>("%SeedInput");
        Label? nativeLabel = screen.GetNodeOrNull<Label>("%SeedLabel");
        Control? nativeRow = nativeSeed?.GetParent() as Control;
        Control? seedRowParent = nativeRow?.GetParent() as Control;

        // Remember the vanilla row before touching it, so collapsing can put it
        // back exactly where the screen built it.
        if (nativeRow != null && seedRowParent != null)
        {
            _seedRowIndex = nativeRow.GetIndex();
            _seedRowMinSize = nativeRow.CustomMinimumSize;
            _seedRowHadSeparation = nativeRow.HasThemeConstantOverride("separation");
            _seedRowSeparation = _seedRowHadSeparation ? nativeRow.GetThemeConstant("separation") : 0;
            _seedLabelMinSize = nativeLabel?.CustomMinimumSize ?? Vector2.Zero;
            _seedLabelText = nativeLabel?.Text ?? "Seed: ";

            Control? dropdownContainer = seedRowParent.GetNodeOrNull<Control>("GameModeDropdownContainer");
            _dropdownFlagsCaptured = dropdownContainer != null;
            if (dropdownContainer != null)
            {
                _dropdownSizeFlags = dropdownContainer.SizeFlagsHorizontal;
            }
        }

        // The screen still owns Act 1's text; mirror it into our seed table even
        // while the panel is collapsed, so toggling back and forth is lossless.
        if (nativeSeed != null)
        {
            nativeSeed.TextChanged += text =>
            {
                if (screen is NCustomRunScreen custom &&
                    custom.Lobby?.NetService.Type == NetGameType.Singleplayer &&
                    custom.Lobby.GameMode == GameMode.Standard)
                {
                    StitchState.SetDraftSeed(0, text);
                }
            };
        }

        var panel = new PanelContainer
        {
            Name = PanelName,
            CustomMinimumSize = new Vector2(PanelWidth, 0)
        };
        ApplyVanillaFrame(panel);

        var box = new VBoxContainer { Name = BoxName };
        box.AddThemeConstantOverride("separation", 4);
        panel.AddChild(box);

        AddSeedRow(box, Act2EditName, 1, nativeSeed, nativeLabel);
        AddSeedRow(box, Act3EditName, 2, nativeSeed, nativeLabel);
        AddStatusRow(box, nativeLabel);

        Button toggle = CreateToggle(screen, nativeLabel);

        Control host = left ?? (Control)screen;
        host.AddChild(panel);
        host.AddChild(toggle);

        // 1.0: the box is placed from the live vanilla seed row and follows it
        // on every resize instead of hardcoding the 520/529 offsets that only
        // matched one resolution.
        panel.ResetSize();
        PlacePanel(host, seedRowParent, panel, toggle);
        HookResize(screen, host, seedRowParent, panel, toggle);
        Callable.From(() =>
        {
            if (GodotObject.IsInstanceValid(panel))
            {
                PlacePanel(host, seedRowParent, panel, toggle);
            }
        }).CallDeferred();

        // Put the screen into the mode the player last chose. Attaching happens
        // before the lobby exists, so this only reparents and hides/shows nodes.
        ApplyMode(screen, StitchState.PanelExpanded);
    }

    private static Button CreateToggle(Control screen, Label? styleLabel)
    {
        var toggle = new Button
        {
            Name = ToggleName,
            ToggleMode = true,
            Alignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(ToggleWidth, ToggleHeight),
            Size = new Vector2(ToggleWidth, ToggleHeight),
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };

        CopyLabelStyle(styleLabel, toggle);
        toggle.AddThemeFontSizeOverride("font_size", 22);

        var gold = new Color(0.9372549f, 0.78431374f, 0.31764707f);
        toggle.AddThemeColorOverride("font_color", gold);
        toggle.AddThemeColorOverride("font_hover_color", gold);
        toggle.AddThemeColorOverride("font_pressed_color", gold);
        toggle.AddThemeColorOverride("font_focus_color", gold);

        toggle.AddThemeStyleboxOverride("normal",
            ToggleBox(new Color(0f, 0f, 0f, 0.55f), new Color(gold, 0.35f), 1));
        toggle.AddThemeStyleboxOverride("hover",
            ToggleBox(new Color(0f, 0f, 0f, 0.7f), new Color(gold, 0.8f), 1));
        toggle.AddThemeStyleboxOverride("pressed",
            ToggleBox(new Color(gold, 0.18f), new Color(gold, 1f), 2));
        toggle.AddThemeStyleboxOverride("focus",
            ToggleBox(new Color(0f, 0f, 0f, 0f), new Color(gold, 0.9f), 2));

        // The game's own tiny arrow, rotated a quarter turn: down means "expand
        // this box", up means "put it away". No text on the button.
        Texture2D? arrowTexture = null;
        try
        {
            arrowTexture = GD.Load<Texture2D>(
                "res://images/atlases/ui_atlas.sprites/settings_tiny_left_arrow.tres");
        }
        catch
        {
            // Text arrows below are the fallback.
        }

        if (arrowTexture != null)
        {
            var arrow = new TextureRect
            {
                Name = ArrowName,
                Texture = arrowTexture,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                PivotOffset = new Vector2(ArrowSize / 2f, ArrowSize / 2f),
                CustomMinimumSize = new Vector2(ArrowSize, ArrowSize),
                Size = new Vector2(ArrowSize, ArrowSize),
                Position = new Vector2(
                    (ToggleWidth - ArrowSize) / 2f,
                    (ToggleHeight - ArrowSize) / 2f)
            };
            toggle.AddChild(arrow);
        }

        toggle.Toggled += pressed => OnToggle(screen, pressed);
        return toggle;
    }

    private static void UpdateArrow(Button toggle, bool expanded)
    {
        toggle.TooltipText = L10n.ToggleHint(expanded);
        if (toggle.GetNodeOrNull<TextureRect>(ArrowName) is TextureRect arrow)
        {
            // The asset points left, so -90° is down and +90° is up.
            arrow.Rotation = expanded ? Mathf.Pi / 2f : -Mathf.Pi / 2f;
            toggle.Text = "";
        }
        else
        {
            toggle.Text = expanded ? "▲" : "▼";
        }
    }

    private static void OnToggle(Control screen, bool expanded)
    {
        try
        {
            StitchState.SetPanelExpanded(expanded);
            StitchState.PersistSettings();
            ApplyMode(screen, expanded);
            if (expanded)
            {
                // Reopening the screen while collapsed leaves the ACT1 field
                // blank while the draft still holds its last value. Refresh so the
                // field always shows the seed the run will actually use.
                Refresh(screen);
            }
            RewireFocus(screen, expanded);
            if (expanded)
            {
                Reposition(screen);
            }
        }
        catch (Exception e)
        {
            GD.PushWarning($"[StitchtheSpire2] seed panel toggle failed: {e.Message}");
        }
    }

    /// <summary>
    /// Expanded: the vanilla seed row becomes ACT1 inside the box and the screen
    /// shows three per-act rows. Collapsed: the box is hidden and the row goes
    /// back to the screen's own HBoxContainer, i.e. the unmodded layout.
    /// </summary>
    private static bool ApplyMode(Control screen, bool expanded)
    {
        Control? left = screen.GetNodeOrNull<Control>("LeftContainer");
        Control? hbox = screen.GetNodeOrNull<Control>("LeftContainer/HBoxContainer");
        PanelContainer? panel = FindPanel(screen);
        VBoxContainer? box = panel?.GetNodeOrNull<VBoxContainer>(BoxName);
        LineEdit? act1 = screen.GetNodeOrNull<LineEdit>("%SeedInput");
        Label? act1Label = screen.GetNodeOrNull<Label>("%SeedLabel");
        Button? toggle = (left ?? (Control?)screen)?.GetNodeOrNull<Button>(ToggleName);
        Control? dropdown = screen.GetNodeOrNull<Control>("%GameModeDropdownContainer");

        if (panel == null || hbox == null || box == null || act1 == null || act1Label == null)
        {
            return false;
        }

        if (act1.GetParent() is not Control row)
        {
            return false;
        }

        if (expanded)
        {
            if (row.GetParent() != box)
            {
                row.Reparent(box, keepGlobalTransform: false);
                box.MoveChild(row, 0);
            }

            row.AddThemeConstantOverride("separation", 6);
            row.CustomMinimumSize = new Vector2(row.CustomMinimumSize.X, RowHeight);
            act1Label.Text = L10n.ActLabel(0);
            act1Label.CustomMinimumSize = new Vector2(LabelWidth, 0);

            // The game-mode dropdown used to be right-aligned next to the seed
            // field; stretch it when the field lives in our box instead.
            if (dropdown != null)
            {
                dropdown.SizeFlagsHorizontal = Control.SizeFlags.Fill;
            }

            panel.Visible = true;
        }
        else
        {
            if (row.GetParent() != hbox)
            {
                row.Reparent(hbox, keepGlobalTransform: false);
                hbox.MoveChild(row, Math.Min(_seedRowIndex, hbox.GetChildCount() - 1));
            }

            if (_seedRowHadSeparation)
            {
                row.AddThemeConstantOverride("separation", _seedRowSeparation);
            }
            else
            {
                row.RemoveThemeConstantOverride("separation");
            }
            row.CustomMinimumSize = _seedRowMinSize;
            act1Label.Text = _seedLabelText;
            act1Label.CustomMinimumSize = _seedLabelMinSize;

            if (_dropdownFlagsCaptured && dropdown != null)
            {
                dropdown.SizeFlagsHorizontal = _dropdownSizeFlags;
            }

            panel.Visible = false;
        }

        if (toggle != null)
        {
            toggle.SetPressedNoSignal(expanded);
            UpdateArrow(toggle, expanded);
        }

        return true;
    }

    private static StyleBoxFlat ToggleBox(Color background, Color border, int borderWidth)
    {
        var style = new StyleBoxFlat
        {
            BgColor = background,
            BorderColor = border
        };
        style.SetBorderWidthAll(borderWidth);
        style.SetCornerRadiusAll(4);
        style.SetContentMarginAll(4);
        return style;
    }

    private static void AddSeedRow(
        VBoxContainer box,
        string editName,
        int act,
        LineEdit? styleInput,
        Label? styleLabel)
    {
        var row = new HBoxContainer { Name = editName + "Row" };
        row.AddThemeConstantOverride("separation", 6);
        row.CustomMinimumSize = new Vector2(0, RowHeight);

        var label = new Label
        {
            Text = L10n.ActLabel(act),
            CustomMinimumSize = new Vector2(LabelWidth, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        CopyLabelStyle(styleLabel, label);
        row.AddChild(label);

        var edit = new LineEdit
        {
            Name = editName,
            Text = StitchState.DraftSeeds[act],
            PlaceholderText = L10n.Placeholder(act),
            MaxLength = 12,
            CustomMinimumSize = new Vector2(0, RowHeight),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        CopyInputStyle(styleInput, edit);
        edit.TextChanged += text => StitchState.SetDraftSeed(act, text);
        row.AddChild(edit);

        box.AddChild(row);
    }

    /// <summary>
    /// The 1.0 status line: a failed room replay or a refused saved-run record
    /// is visible on the screen where the player sets the seeds, not only in the
    /// log. Hidden when there is nothing to say.
    /// </summary>
    private static void AddStatusRow(VBoxContainer box, Label? styleLabel)
    {
        var label = new Label
        {
            Name = StatusName,
            Visible = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        CopyLabelStyle(styleLabel, label);
        label.AddThemeFontSizeOverride("font_size", 12);
        label.AddThemeColorOverride("font_color", new Color(0.95f, 0.72f, 0.3f));
        box.AddChild(label);
    }

    private static void UpdateStatus(Control screen)
    {
        Label? label = screen.FindChild(StatusName, recursive: true, owned: false) as Label;
        if (label == null)
        {
            return;
        }

        string text = "";
        if (!ActRoomReplay.Trusted)
        {
            text = L10n.StatusReplayUnavailable;
            if (!string.IsNullOrEmpty(ActRoomReplay.Reason))
            {
                text += "\n" + ActRoomReplay.Reason;
            }
        }
        else if (!string.IsNullOrEmpty(StitchState.RecordIssue))
        {
            text = string.Format(L10n.StatusRecordRejected, StitchState.RecordIssue);
        }

        label.Text = text;
        label.Visible = text.Length > 0;
    }

    private static void Refresh(Control screen)
    {
        // Act 1: the native field. Only prefill it while the per-act box is
        // expanded; a collapsed screen should open with the normal blank/random
        // Custom Run seed.
        if (StitchState.PanelExpanded &&
            screen.GetNodeOrNull<LineEdit>("%SeedInput") is LineEdit act1)
        {
            string act1Seed = StitchState.DraftSeeds[0];
            SetText(act1, act1Seed);

            // Setting LineEdit.Text from code does not emit text_changed, so the
            // screen's own handler (which calls Lobby.SetSeed) never runs. Push
            // the value through that handler explicitly: a reopened screen gets
            // a fresh lobby whose seed is null, and the box must not show a seed
            // the run will not use.
            PushLobbySeed(screen, act1Seed);
        }

        SetEdit(screen, Act2EditName, StitchState.DraftSeeds[1]);
        SetEdit(screen, Act3EditName, StitchState.DraftSeeds[2]);
    }

    /// <summary>
    /// Runs the screen's own <c>OnSeedInputSubmitted</c> handler, the same path
    /// typing takes, so the lobby seed always matches the ACT1 field the player
    /// sees. A missing handler only warns; the field still shows the seed.
    /// </summary>
    private static void PushLobbySeed(Control screen, string text)
    {
        try
        {
            MethodInfo? submitted = screen.GetType().GetMethod(
                "OnSeedInputSubmitted",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            submitted?.Invoke(screen, new object[] { text ?? "" });
        }
        catch (Exception e)
        {
            GD.PushWarning($"[StitchtheSpire2] could not apply the ACT1 seed: {e.Message}");
        }
    }

    private static void SetEdit(Node screen, string name, string text)
    {
        if (screen.FindChild(name, recursive: true, owned: false) is LineEdit edit)
        {
            SetText(edit, text);
        }
    }

    private static void SetText(LineEdit edit, string text)
    {
        if (edit.Text != text)
        {
            edit.Text = text;
        }
    }

    /// <summary>
    /// Places the box so its right edge lines up with the vanilla seed row's
    /// right edge, and the toggle just above it. Recomputed on every resize, so
    /// window scaling, 1080p/1440p/4K and windowed mode all keep the box on the
    /// same anchor as the row it belongs to instead of relying on hardcoded
    /// 520/529 offsets.
    /// </summary>
    private static void PlacePanel(Control host, Control? seedRow, Control panel, Button? toggle)
    {
        if (!GodotObject.IsInstanceValid(panel) || !GodotObject.IsInstanceValid(host))
        {
            return;
        }

        Vector2 origin = host.GlobalPosition;
        Vector2 target;
        if (seedRow != null && GodotObject.IsInstanceValid(seedRow))
        {
            Vector2 rowPosition = seedRow.GlobalPosition - origin;
            float rowWidth = seedRow.Size.X > 0f ? seedRow.Size.X : 700f;
            target = new Vector2(rowPosition.X + rowWidth - PanelWidth, rowPosition.Y);
        }
        else
        {
            float width = host.Size.X > 0f ? host.Size.X : 1280f;
            target = new Vector2(
                Mathf.Max(0f, width * 0.5f - PanelWidth * 0.5f),
                host.Size.Y * 0.45f);
        }

        panel.Position = target;
        if (toggle != null && GodotObject.IsInstanceValid(toggle))
        {
            toggle.Position = new Vector2(
                target.X + PanelWidth - ToggleWidth,
                target.Y - ToggleHeight - 6f);
        }
    }

    /// <summary>
    /// Keeps the box anchored to the live seed row when the window or the row
    /// is resized. Attaching happens once per screen, so no duplicate handlers.
    /// </summary>
    private static void HookResize(
        Control screen,
        Control host,
        Control? seedRow,
        Control panel,
        Button? toggle)
    {
        try
        {
            screen.Resized += () =>
            {
                if (GodotObject.IsInstanceValid(panel))
                {
                    PlacePanel(host, seedRow, panel, toggle);
                }
            };

            if (seedRow != null)
            {
                seedRow.Resized += () =>
                {
                    if (GodotObject.IsInstanceValid(panel))
                    {
                        PlacePanel(host, seedRow, panel, toggle);
                    }
                };
            }
        }
        catch (Exception e)
        {
            GD.PushWarning($"[StitchtheSpire2] could not hook the seed box resize: {e.Message}");
        }
    }

    private static void Reposition(Control screen)
    {
        Control? left = screen.GetNodeOrNull<Control>("LeftContainer");
        Control host = left ?? (Control)screen;
        Control? seedRowParent = screen.GetNodeOrNull<Control>("LeftContainer/HBoxContainer");
        PanelContainer? panel = host.GetNodeOrNull<PanelContainer>(PanelName);
        Button? toggle = host.GetNodeOrNull<Button>(ToggleName);
        if (panel == null)
        {
            return;
        }

        PlacePanel(host, seedRowParent, panel, toggle);
    }

    /// <summary>
    /// Shown instead of the seed box when the 1.0 startup guard disabled the
    /// mod. The screen itself stays vanilla; this only explains why there is no
    /// per-act box, so a broken install is visible in game.
    /// </summary>
    private static void AttachBanner(Control screen)
    {
        Control? left = screen.GetNodeOrNull<Control>("LeftContainer");
        Control host = left ?? (Control)screen;
        if (host.GetNodeOrNull<Control>(BannerName) != null)
        {
            return;
        }

        Label? styleLabel = screen.GetNodeOrNull<Label>("%SeedLabel");
        var panel = new PanelContainer
        {
            Name = BannerName,
            CustomMinimumSize = new Vector2(430, 0)
        };
        ApplyVanillaFrame(panel);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 4);
        panel.AddChild(box);

        var title = new Label { Text = L10n.DisabledTitle };
        CopyLabelStyle(styleLabel, title);
        title.AddThemeFontSizeOverride("font_size", 18);
        title.AddThemeColorOverride("font_color", new Color(0.95f, 0.72f, 0.3f));
        box.AddChild(title);

        var body = new Label
        {
            Text = string.Format(L10n.DisabledReason, ModHealth.Reason),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(406, 0)
        };
        CopyLabelStyle(styleLabel, body);
        body.AddThemeFontSizeOverride("font_size", 12);
        body.AddThemeColorOverride("font_color", new Color(0.85f, 0.85f, 0.85f));
        box.AddChild(body);

        host.AddChild(panel);

        Control? seedRowParent = screen.GetNodeOrNull<Control>("LeftContainer/HBoxContainer");
        PlaceBanner(host, seedRowParent, panel);
        Callable.From(() =>
        {
            if (GodotObject.IsInstanceValid(panel))
            {
                PlaceBanner(host, seedRowParent, panel);
            }
        }).CallDeferred();

        try
        {
            screen.Resized += () =>
            {
                if (GodotObject.IsInstanceValid(panel))
                {
                    PlaceBanner(host, seedRowParent, panel);
                }
            };
        }
        catch (Exception e)
        {
            GD.PushWarning($"[StitchtheSpire2] could not hook the banner resize: {e.Message}");
        }
    }

    private static void PlaceBanner(Control host, Control? seedRowParent, Control panel)
    {
        if (!GodotObject.IsInstanceValid(panel) || !GodotObject.IsInstanceValid(host))
        {
            return;
        }

        if (seedRowParent != null && GodotObject.IsInstanceValid(seedRowParent))
        {
            Vector2 rowPosition = seedRowParent.GlobalPosition - host.GlobalPosition;
            panel.Position = new Vector2(rowPosition.X, Mathf.Max(0f, rowPosition.Y - 120f));
        }
        else
        {
            panel.Position = new Vector2(170f, 360f);
        }
    }

    /// <summary>
    /// The screen and character buttons point their focus neighbours at the old
    /// seed field. Keep controller navigation sane for whichever layout is shown.
    /// </summary>
    private static void RewireFocus(Control screen, bool expanded)
    {
        if (FindPanel(screen) == null)
        {
            return;
        }

        LineEdit? act1 = screen.GetNodeOrNull<LineEdit>("%SeedInput");
        LineEdit? act2 = screen.FindChild(Act2EditName, recursive: true, owned: false) as LineEdit;
        LineEdit? act3 = screen.FindChild(Act3EditName, recursive: true, owned: false) as LineEdit;
        if (act1 == null || act2 == null || act3 == null)
        {
            return;
        }

        Control? dropdown = screen.GetNodeOrNull<Control>("%GameModeDropdownContainer");
        Control? buttons = screen.GetNodeOrNull<Control>("LeftContainer/CharSelectButtons/ButtonContainer");
        Button? toggle = screen.FindChild(ToggleName, recursive: true, owned: false) as Button;

        foreach (LineEdit edit in new[] { act1, act2, act3 })
        {
            edit.FocusNeighborLeft = edit.GetPath();
            edit.FocusNeighborRight = edit.GetPath();
        }

        if (!expanded)
        {
            // Collapsed is the vanilla screen: the seed row is back in the
            // HBox and the character buttons point at it again.
            Control? first = buttons != null && buttons.GetChildCount() > 0
                ? buttons.GetChild(0) as Control
                : null;

            if (dropdown != null)
            {
                dropdown.FocusNeighborRight = act1.GetPath();
                act1.FocusNeighborLeft = dropdown.GetPath();
                act1.FocusNeighborBottom = first != null ? first.GetPath() : act1.GetPath();
            }

            if (buttons != null)
            {
                foreach (Node child in buttons.GetChildren())
                {
                    if (child is Control control)
                    {
                        control.FocusNeighborTop = act1.GetPath();
                    }
                }
            }

            RewireToggleOrTop(toggle, act1, dropdown);
            return;
        }

        if (dropdown != null)
        {
            dropdown.FocusNeighborRight = act1.GetPath();
            act1.FocusNeighborLeft = dropdown.GetPath();
        }

        act1.FocusNeighborTop = toggle?.GetPath() ?? dropdown?.GetPath() ?? act1.GetPath();
        act1.FocusNeighborBottom = act2.GetPath();
        act2.FocusNeighborTop = act1.GetPath();
        act2.FocusNeighborBottom = act3.GetPath();
        act3.FocusNeighborTop = act2.GetPath();

        if (buttons != null && buttons.GetChildCount() > 0)
        {
            foreach (Node child in buttons.GetChildren())
            {
                if (child is Control control)
                {
                    control.FocusNeighborTop = act3.GetPath();
                }
            }

            if (buttons.GetChild(0) is Control first)
            {
                act3.FocusNeighborBottom = first.GetPath();
            }
        }

        RewireToggleOrTop(toggle, act1, dropdown);
    }

    /// <summary>
    /// A visible toggle is the "go up" neighbour. In a multiplayer lobby the
    /// toggle is hidden, so "up" falls back to the game-mode dropdown.
    /// </summary>
    private static void RewireToggleOrTop(Button? toggle, LineEdit act1, Control? dropdown)
    {
        if (toggle != null && toggle.Visible)
        {
            RewireToggle(toggle, act1);
            return;
        }

        act1.FocusNeighborTop = dropdown?.GetPath() ?? act1.GetPath();
    }

    private static void RewireToggle(Button? toggle, LineEdit act1)
    {
        if (toggle == null)
        {
            return;
        }

        toggle.FocusNeighborLeft = toggle.GetPath();
        toggle.FocusNeighborRight = toggle.GetPath();
        toggle.FocusNeighborTop = toggle.GetPath();
        toggle.FocusNeighborBottom = act1.GetPath();
        act1.FocusNeighborTop = toggle.GetPath();
    }

    private static void CopyLabelStyle(Label? source, Control target)
    {
        if (source == null)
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
        CopyConstant(source, target, "shadow_outline_size");
    }

    private static void CopyInputStyle(LineEdit? source, LineEdit target)
    {
        if (source == null)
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
        CopyColor(source, target, "font_placeholder_color");
        CopyColor(source, target, "caret_color");
        CopyColor(source, target, "selection_color");

        foreach (string styleName in new[] { "normal", "focus", "read_only" })
        {
            if (source.HasThemeStyleboxOverride(styleName))
            {
                target.AddThemeStyleboxOverride(styleName, source.GetThemeStylebox(styleName));
            }
        }
    }

    private static void CopyColor(Control source, Control target, string name)
    {
        if (source.HasThemeColorOverride(name))
        {
            target.AddThemeColorOverride(name, source.GetThemeColor(name));
        }
    }

    private static void CopyConstant(Control source, Control target, string name)
    {
        if (source.HasThemeConstantOverride(name))
        {
            target.AddThemeConstantOverride(name, source.GetThemeConstant(name));
        }
    }

    /// <summary>
    /// The game's own box frame (the one used by the ascension panel): a
    /// nine-patch texture darkened to 50%, with 12px patch and content margins.
    /// </summary>
    private static void ApplyVanillaFrame(PanelContainer panel)
    {
        Texture2D? texture = null;
        try
        {
            texture = GD.Load<Texture2D>("res://images/ui/tiny_nine_patch.png");
        }
        catch
        {
            // Fall through to the flat fallback.
        }

        if (texture == null)
        {
            var flat = new StyleBoxFlat { BgColor = new Color(0f, 0f, 0f, 0.55f) };
            flat.SetContentMarginAll(12);
            flat.SetCornerRadiusAll(4);
            panel.AddThemeStyleboxOverride("panel", flat);
            return;
        }

        var style = new StyleBoxTexture
        {
            Texture = texture,
            TextureMarginLeft = 12,
            TextureMarginTop = 12,
            TextureMarginRight = 12,
            TextureMarginBottom = 12,
            ContentMarginLeft = 12,
            ContentMarginTop = 12,
            ContentMarginRight = 12,
            ContentMarginBottom = 12,
            ModulateColor = new Color(0f, 0f, 0f, 0.5f)
        };
        panel.AddThemeStyleboxOverride("panel", style);
    }
}
