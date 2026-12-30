using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Nodes.Screens.CustomRun;
using MegaCrit.Sts2.Core.Runs;

partial class Program
{
    static StartRunLobby ConfirmRun(Assembly mod, RunState run, bool fixedFirst = false,
        GameMode? mode = null, string seed = null)
    {
        var screen = (NCustomRunScreen)RuntimeHelpers.GetUninitializedObject(typeof(NCustomRunScreen));
        GC.SuppressFinalize(screen);
        var lobby = (StartRunLobby)RuntimeHelpers.GetUninitializedObject(typeof(StartRunLobby));
        SetField(screen, "_lobby", lobby);
        SetField(lobby, "<NetService>k__BackingField",
            RuntimeHelpers.GetUninitializedObject(typeof(NetSingleplayerGameService)));
        SetField(lobby, "<IsCustom>k__BackingField", true);
        lobby.GameMode = mode ?? run.GameMode;
        // Explicit selection skips the game's discovery lookup for Underdocks.
        lobby.Act1 = !run.Acts[0].IsDefault ? "underdocks" : fixedFirst ? "overgrowth" : "random";

        // Each lobby passes its own list through the fade, even when it's empty.
        var modifiers = run.Modifiers.ToList();
        SetField(lobby, "_modifiers", modifiers);
        SetField(run, "<Modifiers>k__BackingField", modifiers);
        var capture = AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks.RunSetupHook"), "CaptureFirstAct");
        object[] args = [screen, seed ?? run.Rng.StringSeed, run.Acts.ToList(), modifiers];
        capture.Invoke(null, args);
        return lobby;
    }

    static void ConfirmationChecks(Assembly mod, string dir)
    {
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var setup = AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks.RunSetupHook"), "AfterSingleplayerSetup");
        var policy = mod.GetType("StitchtheSpire2.Core.StreamPolicy");
        var data = AccessTools.Property(state, "DataDirectoryOverride");
        var profile = AccessTools.Property(state, "ProfileIdOverride");
        var manager = RunManager.Instance;
        var priorRun = manager.DebugOnlyGetState();
        var priorAscension = manager.AscensionManager;
        var priorTime = AccessTools.Field(typeof(RunManager), "_startTime").GetValue(manager);
        var priorDir = data.GetValue(null);
        var priorProfile = profile.GetValue(null);
        string folder = Directory.CreateDirectory(Path.Combine(dir, "confirmation")).FullName;
        string primary = Path.Combine(folder, "active_run1.json");
        object State(string name, params object[] args) => AccessTools.Method(state, name).Invoke(null, args);
        object Get(string name) => AccessTools.Property(state, name).GetValue(null);
        string[] Seeds(string name) => (string[])AccessTools.Field(state, name).GetValue(null);
        void Draft(params string[] seeds)
        {
            for (int i = 0; i < seeds.Length; i++) State("SetDraftSeed", i, seeds[i]);
        }
        void ExpectVanilla(string label, RunState run)
        {
            setup.Invoke(null, null);
            Check(label, !(bool)State("IsStitchedRun", run) && !Directory.EnumerateFiles(folder, "active_run*").Any());
            State("OnRunEnded", true, false, run);
        }

        try
        {
            data.SetValue(null, folder);
            profile.SetValue(null, 1);
            State("LoadPersisted");
            SetField(manager, "_startTime", 88003L);
            var run = GeneratedRun("1");
            Draft("i", "i9", "oI");
            SetTestOptions(state, Enum.Parse(policy, "Continue"), true);
            var lobby = ConfirmRun(mod, run, fixedFirst: true);
            Draft("7", "22", "38");
            State("SetPanelExpanded", false);
            SetTestOptions(state, Enum.Parse(policy, "Reset"), false);
            lobby.Act1 = "random";
            lobby.GameMode = GameMode.Dread;
            setup.Invoke(null, null);
            Check("edits during the fade keep all three confirmed seeds and options",
                (bool)State("IsStitchedRun", run) && Seeds("ActiveSeeds").SequenceEqual(["1", "19", "01"]) &&
                Get("ActivePolicy").ToString() == "Continue" && (bool)Get("AvoidRepeatAncients") &&
                (bool)Get("FixedFirstAct"));
            var record = File.Exists(primary) ? ReadJson(primary) : default;
            Check("the opening record keeps the confirmed spelling, mode and first region",
                File.Exists(primary) && StringProp(record, "game_mode") == "Standard" &&
                record.GetProperty("inputs").EnumerateArray().Select(x => x.GetString()).SequenceEqual(["i", "i9", "oI"]) &&
                record.GetProperty("fixed_first_act").GetBoolean() && StringProp(record, "stream_policy") == "Continue" &&
                record.GetProperty("avoid_repeat_ancients").GetBoolean());
            Check("setup leaves the next lobby's edits intact",
                Seeds("DraftSeeds").SequenceEqual(["7", "22", "38"]) && !(bool)Get("PanelExpanded") &&
                Get("PreferredPolicy").ToString() == "Reset" && !(bool)Get("PreferUniqueAncients"));
            State("OnRunEnded", true, false, run);

            State("SetPanelExpanded", true);
            Draft("1", "19", "22");
            ExpectVanilla("a consumed confirmation cannot start another run", run);
            run = GeneratedRun("1");
            ExpectVanilla("setup without a confirmation ignores the draft", run);
            State("SetPanelExpanded", false);
            ConfirmRun(mod, run);
            State("SetPanelExpanded", true);
            ExpectVanilla("expanding after confirmation leaves a collapsed run vanilla", run);
            Draft("1", "", "");
            ConfirmRun(mod, run);
            Draft("1", "19", "22");
            ExpectVanilla("filling blank later acts during the fade cannot enable stitching", run);

            ConfirmRun(mod, run);
            run = GeneratedRun("1");
            ExpectVanilla("another lobby with the same seed cannot inherit a cancelled start", run);
            ConfirmRun(mod, run, seed: "7");
            ExpectVanilla("a different opening seed rejects the confirmation", run);
            ConfirmRun(mod, run, mode: GameMode.Dread);
            ExpectVanilla("Standard cannot consume Dread's confirmation", run);
            const string raw = " aBCdefGHjkLmn ";
            const string seed = "ABCDEFGHJKLMN";
            run = GeneratedRun(seed);
            Draft(raw, raw, raw);
            ConfirmRun(mod, run);
            setup.Invoke(null, null);
            Check("all three confirmed fields keep long seed spelling and the same full seed",
                (bool)State("IsStitchedRun", run) && Seeds("ActiveSeeds").SequenceEqual([seed, seed, seed]) &&
                ReadJson(primary).GetProperty("inputs").EnumerateArray().Select(x => x.GetString()).SequenceEqual([raw, raw, raw]));
            State("OnRunEnded", true, false, run);

            run = GeneratedRun("1");
            Draft("1", "19", "22");
            ConfirmRun(mod, run);
            profile.SetValue(null, 2);
            ExpectVanilla("switching save slots during the fade cannot move a confirmed run", run);
        }
        finally
        {
            State("LoadPersisted");
            data.SetValue(null, priorDir);
            profile.SetValue(null, priorProfile);
            SetField(manager, "_startTime", priorTime);
            SetField(manager, "<State>k__BackingField", priorRun);
            SetField(manager, "<AscensionManager>k__BackingField", priorAscension);
        }
    }
}
