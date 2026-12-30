using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Nodes.Screens.CustomRun;
using MegaCrit.Sts2.Core.Runs;
using Control = Godot.Control;
using Key = Godot.Key;
using LineEdit = Godot.LineEdit;
using Mode = MegaCrit.Sts2.Core.Entities.UI.MultiplayerUiMode;

partial class Program
{
    static readonly Dictionary<LineEdit, string> LobbyText = new(ReferenceEqualityComparer.Instance);
    static bool _lobbyEditable;
    static int _textWrites;
    static string ReadLobbyText(LineEdit input) => LobbyText[input];
    static void WriteLobbyText(LineEdit input, string text)
    {
        LobbyText[input] = text;
        _textWrites++;
    }
    static void WriteLobbyEditable(LineEdit _, bool editable) => _lobbyEditable = editable;

    static IEnumerable<CodeInstruction> StubLobbyInput(IEnumerable<CodeInstruction> instructions)
    {
        var reads = Transpilers.MethodReplacer(instructions,
            AccessTools.PropertyGetter(typeof(LineEdit), nameof(LineEdit.Text)),
            AccessTools.Method(typeof(Program), nameof(ReadLobbyText)));
        var code = Transpilers.MethodReplacer(reads,
            AccessTools.PropertySetter(typeof(LineEdit), nameof(LineEdit.Text)),
            AccessTools.Method(typeof(Program), nameof(WriteLobbyText)));
        var body = Transpilers.MethodReplacer(code,
            AccessTools.PropertySetter(typeof(LineEdit), nameof(LineEdit.Editable)),
            AccessTools.Method(typeof(Program), nameof(WriteLobbyEditable))).ToArray();
        if (body.Any(i => i.operand is MemberInfo m && m.DeclaringType?.Assembly == typeof(LineEdit).Assembly))
            throw new InvalidOperationException("Seed panel check still calls Godot");
        return body;
    }

    static void PanelInputChecks(Type panel)
    {
        var row = PatchProcessor.GetOriginalInstructions(AccessTools.Method(panel, "AddSeedRow"));
        var get = AccessTools.PropertyGetter(typeof(LineEdit), nameof(LineEdit.MaxLength));
        var set = AccessTools.PropertySetter(typeof(LineEdit), nameof(LineEdit.MaxLength));
        var text = AccessTools.PropertySetter(typeof(LineEdit), nameof(LineEdit.Text));
        Check("ACT2 and ACT3 copy the native seed length limit before loading the draft",
            row.Count(i => i.Calls(set)) == 1 && row.FindIndex(i => i.Calls(set)) < row.FindIndex(i => i.Calls(text)) &&
            row.Zip(row.Skip(1)).Any(p => p.First.Calls(get) && p.Second.Calls(set)));

        var close = panel.GetMethod("ShouldCloseOptions", BindingFlags.NonPublic | BindingFlags.Static);
        var cancel = close?.CreateDelegate<Func<bool, Key, bool, bool>>();
        Check("Settings consumes raw Escape and the game's cancel action only while open",
            cancel != null && cancel(true, Key.Escape, false) && cancel(true, Key.None, true) &&
            !cancel(true, Key.Enter, false) && !cancel(false, Key.Escape, true));

        var options = PatchProcessor.GetOriginalInstructions(AccessTools.Method(panel, "AddOptions"));
        var subscribe = AccessTools.EventAdder(typeof(Control), nameof(Control.GuiInput));
        var accept = AccessTools.Method(typeof(Control), nameof(Control.AcceptEvent));
        var action = AccessTools.Field(typeof(MegaInput), nameof(MegaInput.cancel));
        var grabFocus = AccessTools.Method(typeof(Control), nameof(Control.GrabFocus));
        var setPressed = AccessTools.PropertySetter(typeof(Godot.BaseButton), nameof(Godot.BaseButton.ButtonPressed));
        var handler = options.Where(i => i.opcode == System.Reflection.Emit.OpCodes.Ldftn)
            .Select(i => (MethodInfo)i.operand).Distinct().Select(m => PatchProcessor.GetOriginalInstructions(m))
            .SingleOrDefault(body => close != null && body.Any(i => i.Calls(close)));
        Check("The arrow and all three settings buttons handle cancellation",
            options.Count(i => i.Calls(subscribe)) == 4 && handler != null &&
            handler.Any(i => Equals(i.operand, action)) && handler.Any(i => i.Calls(accept)));
        Check("Cancelling settings restores focus after closing the options",
            handler != null && handler.Any(i => i.Calls(setPressed)) &&
            handler.FindIndex(i => i.Calls(setPressed)) < handler.FindIndex(i => i.Calls(grabFocus)));
    }

    static void LobbySeedChecks(Assembly mod, MethodInfo single, MethodInfo host, MethodInfo client)
    {
        var panel = mod.GetType("StitchtheSpire2.UI.SeedPanel");
        PanelInputChecks(panel);

        static MethodInfo Prefix(MethodInfo method) =>
            method != null && Harmony.GetPatchInfo(method)?.Prefixes is [var prefix] ? prefix.PatchMethod : null;

        var before = Prefix(single);
        bool shared = before?.DeclaringType?.Assembly == mod && before == Prefix(host) && before == Prefix(client) &&
            before.GetParameters().Select(p => p.ParameterType).SequenceEqual([typeof(MethodBase), typeof(Mode), typeof(LineEdit)]);
        Check("Custom Run singleplayer, host and client share the lobby seed prefix", shared);
        if (!shared) return;

        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var drafts = (string[])AccessTools.Field(state, "DraftSeeds").GetValue(null);
        var expanded = AccessTools.Property(state, "PanelExpanded");
        var health = AccessTools.Property(mod.GetType("StitchtheSpire2.Core.ModHealth"), "State");
        var oldDrafts = drafts.ToArray();
        var oldExpanded = expanded.GetValue(null);
        var oldHealth = health.GetValue(null);
        string[] seeds = ["i9", new string('7', 300), new string('x', 128) + "  "];
        var inputs = seeds.Select(_ => (LineEdit)RuntimeHelpers.GetUninitializedObject(typeof(LineEdit))).ToArray();
        foreach (var input in inputs) GC.SuppressFinalize(input);
        var refresh = AccessTools.Method(panel, "RefreshDraft");
        var patch = new Harmony("stitch.verify.lobbyseed");

        void Enter(Mode from, MethodInfo next, string text, string expected, bool editable, bool disabled = false)
        {
            LobbyText[inputs[0]] = text;
            _lobbyEditable = from != Mode.Client;
            before.Invoke(null, [next, from, inputs[0]]);
            Check($"{(disabled ? "Disabled " : "")}Custom Run {from} to {next.Name} with '{text}' prepares the seed field",
                (LobbyText[inputs[0]], _lobbyEditable) == (expected, editable));
        }

        try
        {
            patch.Patch(before, transpiler: new HarmonyMethod(typeof(Program), nameof(StubLobbyInput)));
            seeds.CopyTo(drafts, 0);
            expanded.SetValue(null, false);
            Enter(Mode.None, single, "7", "7", true);
            Enter(Mode.None, host, "7", "7", true);
            Enter(Mode.None, client, "7", "", true);
            Enter(Mode.Singleplayer, single, "i9", "i9", true);
            Enter(Mode.Host, host, "7", "7", true);
            Enter(Mode.Client, client, "HOST42", "", false);
            Enter(Mode.Singleplayer, client, "   ", "", true);
            Check("Reopening a lobby preserves the singleplayer draft and collapsed preference",
                drafts.SequenceEqual(seeds) && !(bool)expanded.GetValue(null));

            expanded.SetValue(null, true);
            Enter(Mode.Singleplayer, client, "i9", "", true);
            Enter(Mode.Singleplayer, host, "i9", "", true);
            Enter(Mode.Host, single, "7", "", true);
            Enter(Mode.Host, client, "7", "", true);
            Enter(Mode.Client, single, "HOST42", "", true);
            Enter(Mode.Client, host, "HOST42", "", true);
            // Exercise the real ACT1 submission path with the same three fields across lobbies.
            var screen = (NCustomRunScreen)RuntimeHelpers.GetUninitializedObject(typeof(NCustomRunScreen));
            GC.SuppressFinalize(screen);
            var view = RuntimeHelpers.GetUninitializedObject(panel);
            SetField(view, "_screen", screen);
            SetField(view, "_inputs", inputs);
            var above = AccessTools.Method(panel, "AboveCharacters")
                .CreateDelegate<Func<bool, Control, Control, Control>>();
            Check("Leaving the panel restores character navigation to the visible mode dropdown or native seed",
                ReferenceEquals(above(false, inputs[1], inputs[0]), inputs[1]) &&
                ReferenceEquals(above(false, null, inputs[0]), inputs[0]) &&
                ReferenceEquals(above(true, inputs[1], inputs[2]), inputs[2]) &&
                ReferenceEquals(above(true, inputs[1], inputs[0]), inputs[0]));
            patch.Patch(refresh, transpiler: new HarmonyMethod(typeof(Program), nameof(StubLobbyInput)));
            void Reopen(int expectedWrites)
            {
                var lobby = (StartRunLobby)RuntimeHelpers.GetUninitializedObject(typeof(StartRunLobby));
                SetField(lobby, "<NetService>k__BackingField", RuntimeHelpers.GetUninitializedObject(typeof(NetSingleplayerGameService)));
                SetField(lobby, "<LobbyListener>k__BackingField", DispatchProxy.Create<IStartRunLobbyListener, LobbyListener>());
                SetField(lobby, "<IsCustom>k__BackingField", true);
                SetField(lobby, "<GameMode>k__BackingField", GameMode.Standard);
                SetField(screen, "_lobby", lobby);
                _textWrites = 0;
                refresh.Invoke(view, null);
                Check($"Reopening submits ACT1 and preserves long drafts with {expectedWrites} changed fields",
                    _textWrites == expectedWrites && lobby.Seed == seeds[0] &&
                    inputs.Select(ReadLobbyText).SequenceEqual(seeds) && drafts.SequenceEqual(seeds));
            }
            foreach (var input in inputs) LobbyText[input] = "";
            Reopen(3);
            Reopen(0);
            LobbyText[inputs[0]] = "HOST42";
            Reopen(1);

            var edit = AccessTools.Method(panel, "OnActSeedChanged").CreateDelegate<Action<int, string>>(view);
            var options = PatchProcessor.GetOriginalInstructions(AccessTools.Method(panel, "AddOptions"))
                .Where(i => i.opcode == System.Reflection.Emit.OpCodes.Ldftn)
                .Select(i => (MethodInfo)i.operand).Distinct().ToArray();
            void LateEvents(string context)
            {
                edit(1, "late2");
                edit(2, "late3");
                // These callbacks must return before accessing any uninitialized Godot controls.
                foreach (var handler in options)
                    handler.Invoke(view, handler.GetParameters().Select(p => p.ParameterType == typeof(bool) ? (object)true : null).ToArray());
                Check($"Late ACT2/3 and settings events are ignored {context}",
                    options.Length == 4 && drafts.SequenceEqual(seeds));
            }

            var lobby = screen.Lobby;
            var solo = lobby.NetService;
            foreach (var mode in new[] { GameMode.Standard, GameMode.Dread })
            {
                SetField(lobby, "<GameMode>k__BackingField", mode);
                edit(1, "22");
                edit(2, "33");
                Check($"ACT2/3 edits reach the expanded {mode} draft", drafts.SequenceEqual([seeds[0], "22", "33"]));
                seeds.CopyTo(drafts, 0);
            }
            expanded.SetValue(null, false);
            LateEvents("after collapse");
            expanded.SetValue(null, true);
            SetField(lobby, "<GameMode>k__BackingField", GameMode.Blitz);
            LateEvents("in Blitz");
            SetField(lobby, "<GameMode>k__BackingField", GameMode.Standard);
            foreach (var service in new[] { typeof(NetHostGameService), typeof(NetClientGameService) })
            {
                SetField(lobby, "<NetService>k__BackingField", RuntimeHelpers.GetUninitializedObject(service));
                LateEvents($"with {service.Name}");
            }
            SetField(lobby, "<NetService>k__BackingField", solo);
            SetField(screen, "_lobby", null);
            AccessTools.Method(panel, "OnModeChanged").Invoke(null, [screen]);
            LateEvents("after lobby cleanup");
            SetField(screen, "_lobby", lobby);
            health.SetValue(null, Enum.Parse(health.PropertyType, "Disabled"));
            LateEvents("after disabling the mod");
            AccessTools.Method(panel, "OnNativeSeedChanged").Invoke(null, [screen, "ignored"]);
            Check("Disabling the panel isolates the draft from late native edits", drafts.SequenceEqual(seeds));
            Enter(Mode.Client, single, "HOST42", "HOST42", false, disabled: true);
            Check("Switching lobby roles preserves the singleplayer draft and expanded preference",
                drafts.SequenceEqual(seeds) && (bool)expanded.GetValue(null));
        }
        finally
        {
            patch.Unpatch(before, HarmonyPatchType.Transpiler, patch.Id);
            patch.Unpatch(refresh, HarmonyPatchType.Transpiler, patch.Id);
            LobbyText.Clear();
            oldDrafts.CopyTo(drafts, 0);
            expanded.SetValue(null, oldExpanded);
            health.SetValue(null, oldHealth);
        }
    }
}
