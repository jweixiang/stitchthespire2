using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Nodes.Screens.CustomRun;
using MegaCrit.Sts2.Core.Runs;

partial class Program
{
    static Action? _onSettingsShown;

    static bool SkipPanelRendering()
    {
        _onSettingsShown?.Invoke();
        return false;
    }

    static void SettingsRecoveryChecks(Assembly mod, string dir)
    {
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var dataDir = AccessTools.Property(state, "DataDirectoryOverride");
        var policy = mod.GetType("StitchtheSpire2.Core.StreamPolicy");
        string folder = Directory.CreateDirectory(Path.Combine(dir, "settings-recovery")).FullName;
        string path = Path.Combine(folder, "settings.json");

        void State(string name, params object[] args) => AccessTools.Method(state, name).Invoke(null, args);
        void Load(string text)
        {
            File.WriteAllText(path, text);
            State("LoadPersisted");
        }
        void Save(string setter, object value)
        {
            State(setter, value);
            State("PersistSettings");
        }
        bool Matches(bool expanded, string mode, bool unique) =>
            (bool)AccessTools.Property(state, "PanelExpanded").GetValue(null) == expanded &&
            AccessTools.Property(state, "PreferredPolicy").GetValue(null).ToString() == mode &&
            (bool)AccessTools.Property(state, "PreferUniqueAncients").GetValue(null) == unique;
        bool Saved(bool expanded, string mode, bool unique)
        {
            var settings = ReadJson(path);
            return settings.TryGetProperty("panel_expanded", out var layout) && layout.GetBoolean() == expanded &&
                StringProp(settings, "stream_policy") == mode &&
                settings.TryGetProperty("avoid_repeat_ancients", out var ancients) && ancients.GetBoolean() == unique;
        }

        var panel = mod.GetType("StitchtheSpire2.UI.SeedPanel");
        var render = AccessTools.Method(panel, "ShowSingleplayerPanel");
        var patch = new Harmony("stitch.verify.settings");
        void EnterLobby(string label, bool expanded, string mode, bool unique)
        {
            var screen = (NCustomRunScreen)RuntimeHelpers.GetUninitializedObject(typeof(NCustomRunScreen));
            GC.SuppressFinalize(screen);
            var lobby = (StartRunLobby)RuntimeHelpers.GetUninitializedObject(typeof(StartRunLobby));
            SetField(lobby, "<NetService>k__BackingField",
                RuntimeHelpers.GetUninitializedObject(typeof(NetSingleplayerGameService)));
            SetField(lobby, "<IsCustom>k__BackingField", true);
            SetField(lobby, "<GameMode>k__BackingField", GameMode.Standard);
            SetField(screen, "_lobby", lobby);

            // Capture the first frame's settings without drawing Godot controls.
            bool displayed = false;
            _onSettingsShown = () => displayed = Matches(expanded, mode, unique);
            AccessTools.Method(panel, "OnSingleplayerInitialized").Invoke(null, [screen]);
            Check(label, displayed);
        }

        try
        {
            dataDir.SetValue(null, folder);
            foreach (var (initial, text) in new[] { ("missing", null), ("malformed", "{"), ("null", "null") })
            {
                if (text != null) File.WriteAllText(path, text);
                State("LoadPersisted");
                Check($"{initial} settings start with defaults", Matches(true, "Resume", false));
                Save("SetUniqueAncients", true);
                Check($"the first edit writes only the three controls for {initial} settings",
                    Saved(true, "Resume", true) && ReadJson(path).EnumerateObject().Count() == 3);
            }

            Load("""{"PanelExpanded":false,"extra":"kept"}""");
            Save("SetUniqueAncients", true);
            var legacy = ReadJson(path);
            Check("editing a legacy file keeps its layout and unknown keys and fills missing defaults",
                Saved(false, "Resume", true) && !legacy.TryGetProperty("PanelExpanded", out _) &&
                StringProp(legacy, "extra") == "kept");

            const string damaged = """{"panel_expanded":false,"stream_policy":"Reset","avoid_repeat_ancients":1,"extra":{"key":[5]}}""";
            Load(damaged);
            Check("an invalid Ancient flag leaves the layout, policy and file intact",
                Matches(false, "Reset", false) && File.ReadAllText(path) == damaged);
            Save("SetUniqueAncients", true);
            Check("repairing the flag preserves nested settings from other versions",
                Saved(false, "Reset", true) && ReadJson(path).GetProperty("extra").GetProperty("key")[0].GetInt32() == 5);

            foreach (var (input, expected) in new[] {
                ("0", "Resume"), ("1", "Resume"), ("Reset, Continue", "Resume"), (" Continue ", "Continue") })
            {
                string text = $$"""{"stream_policy":"{{input}}","panel_expanded":false,"avoid_repeat_ancients":true}""";
                Load(text);
                Check($"policy '{input}' selects {expected} and preserves the other settings and file",
                    Matches(false, expected, true) && File.ReadAllText(path) == text);
            }

            foreach (string invalid in new[] { @"\uD800", @"\uDFFF" })
            {
                string text = $$"""{"stream_policy":"{{invalid}}","panel_expanded":false,"avoid_repeat_ancients":true,"extra":"\uD83C\uDF31","{{invalid}}":0,"nested":[{"name":"{{invalid}}"}]}""";
                Load(text);
                Check($"a policy containing {invalid} keeps the other settings and leaves the file untouched",
                    Matches(false, "Resume", true) && File.ReadAllText(path) == text);
                Save("SetPanelExpanded", true);
                Check($"editing the layout drops fields containing {invalid} and preserves valid Unicode",
                    Saved(true, "Resume", true) && StringProp(ReadJson(path), "extra") == "\U0001F331" &&
                    ReadJson(path).EnumerateObject().Count() == 4);
                Save("SetPreferredPolicy", Enum.Parse(policy, "Continue"));
                State("LoadPersisted");
                Check($"the updated policy survives a reload after repairing {invalid}", Matches(true, "Continue", true));
            }

            if (!OperatingSystem.IsWindows()) return;
            const string saved = """{"panel_expanded":false,"stream_policy":"Reset","avoid_repeat_ancients":true,"extra":"kept"}""";
            Load(saved);
            File.SetAttributes(path, FileAttributes.ReadOnly);
            try
            {
                Save("SetPreferredPolicy", Enum.Parse(policy, "Continue"));
                Save("SetUniqueAncients", false);
                State("LoadPersisted");
                Check("startup recovers staged settings without changing a read-only file",
                    File.ReadAllText(path) == saved && Matches(false, "Continue", false));
            }
            finally { File.SetAttributes(path, FileAttributes.Normal); }
            State("OpenSettings");
            Check("opening settings after unlock saves both edits and preserves other fields",
                Saved(false, "Continue", false) && StringProp(ReadJson(path), "extra") == "kept" &&
                !File.Exists(path + ".pending"));

            patch.Patch(render, prefix: new HarmonyMethod(typeof(Program), nameof(SkipPanelRendering)));
            File.WriteAllText(path, saved);
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None)) State("LoadPersisted");
            EnterLobby("the first lobby restores the saved layout after a startup lock", false, "Reset", true);

            foreach (bool viewed in new[] { false, true })
            {
                using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    State("LoadPersisted");
                    EnterLobby($"unavailable settings show defaults (viewed={viewed})", true, "Resume", false);
                    State("SetDraftSeed", 1, "19");
                    if (viewed) State("OpenSettings");
                }
                State("OpenSettings");
                string expected = viewed ? "Resume" : "Reset";
                Check($"opening options fills only unseen preferences and keeps the seed rows (viewed={viewed})",
                    Matches(true, expected, !viewed));
                var run = FakeRun("1", true);
                Check($"confirmation uses the visible options and ACT2 seed (viewed={viewed})",
                    BeginTestRun(state, run) &&
                    ((string[])AccessTools.Field(state, "ActiveSeeds").GetValue(null))[1] == "19" &&
                    AccessTools.Property(state, "ActivePolicy").GetValue(null).ToString() == expected &&
                    (bool)AccessTools.Property(state, "AvoidRepeatAncients").GetValue(null) == !viewed);
                State("OnRunEnded", true, false, run);
                EnterLobby($"the next lobby restores the saved layout and preferences (viewed={viewed})",
                    false, "Reset", true);
            }
        }
        finally
        {
            _onSettingsShown = null;
            patch.Unpatch(render, HarmonyPatchType.Prefix, patch.Id);
            dataDir.SetValue(null, dir);
            State("LoadPersisted");
            State("SetPanelExpanded", true);
            SetTestOptions(state, Enum.Parse(policy, "Resume"), false);
        }
    }
}
