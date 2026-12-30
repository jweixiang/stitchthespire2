using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models.Dread;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Nodes.Screens.CustomRun;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

partial class Program
{
    public class LobbyListener : DispatchProxy
    {
        protected override object Invoke(MethodInfo targetMethod, object[] args) => null;
    }

    // Log.Info starts Godot's logger. Keep the game's Dominion selection and
    // application intact when exercising the real Dread callbacks offline.
    static void IgnoreInfo(string message, int level) { }

    static IEnumerable<CodeInstruction> SkipDreadLogging(IEnumerable<CodeInstruction> instructions) =>
        Transpilers.MethodReplacer(instructions, AccessTools.Method(typeof(Log), nameof(Log.Info)),
            AccessTools.Method(typeof(Program), nameof(IgnoreInfo)));

    static string MapSignature(RunState run) => string.Join("|", run.Act.CreateMap(run, false).GetAllMapPoints()
        .Select(p => $"{p}:{p.PointType}:{string.Join(",", p.Children.OrderBy(c => c.ToString()))}"));

    static void DreadChecks(Assembly mod, string dir)
    {
        var patch = new Harmony("stitch.verify.dread");
        var methods = new[] { "BeforeActEntered", "AfterRunLoaded", "ApplyCurrentDominion" }
            .Select(name => AccessTools.Method(typeof(DreadRunModel), name)).ToArray();
        try
        {
            foreach (var method in methods)
                patch.Patch(method, transpiler: new HarmonyMethod(typeof(Program), nameof(SkipDreadLogging)));
            CheckDreadRun(mod, dir);
        }
        finally
        {
            foreach (var method in methods)
                patch.Unpatch(method, HarmonyPatchType.Transpiler, patch.Id);
        }
    }

    static void CheckDreadRun(Assembly mod, string dir)
    {
        const long time = 88002;
        string primary = Path.Combine(dir, "active_run1.json");
        string backup = Path.Combine(dir, "active_run1.backup.json");
        string history = Path.Combine(dir, "history_seeds1.json");
        object Call(string type, string method, params object[] args) =>
            AccessTools.Method(mod.GetType("StitchtheSpire2." + type), method).Invoke(null, args);
        object State(string method, params object[] args) => Call("Core.StitchState", method, args);
        bool Stitched(RunState run) => (bool)State("IsStitchedRun", run);
        string Readout(RunState run) => (string)Call("UI.SeedDisplay", "Readout", run, run.CurrentActIndex);
        DreadRunModel Dread(RunState run) => run.RunModels.OfType<DreadRunModel>().Single();
        void Enter(RunState run, int index)
        {
            Call("Hooks.ActTransitionHook", "BeforeSetAct", RunManager.Instance, index);
            SetField(run, "_currentActIndex", index);
            Dread(run).BeforeActEntered().GetAwaiter().GetResult();
        }
        RunState Load(SerializableRun save)
        {
            State("OnProfileChanged", 1);
            var run = RunState.FromSerializable(save);
            SetField(RunManager.Instance, "<State>k__BackingField", run);
            Dread(run).OnRunLoaded(run);
            Call("Hooks.SavedRunHook", "AfterSavedRunLoaded", save);
            return run;
        }
        bool SameAct(RunState run, RunState expected) =>
            RoomSig(run.Act.GetRoomsDebug()) == RoomSig(expected.Act.GetRoomsDebug()) &&
            run.Rng.Seed == expected.Rng.Seed &&
            run.Players[0].PlayerRng.Seed == expected.Players[0].PlayerRng.Seed &&
            run.Dominion?.Id == expected.Act.DominionBossEncounter.GetDominion().Id &&
            MapSignature(run) == MapSignature(expected);

        NCustomRunScreen LobbyScreen(GameMode mode, bool custom = true)
        {
            var lobby = (StartRunLobby)RuntimeHelpers.GetUninitializedObject(typeof(StartRunLobby));
            SetField(lobby, "<NetService>k__BackingField",
                RuntimeHelpers.GetUninitializedObject(typeof(NetSingleplayerGameService)));
            SetField(lobby, "<LobbyListener>k__BackingField", DispatchProxy.Create<IStartRunLobbyListener, LobbyListener>());
            SetField(lobby, "<IsCustom>k__BackingField", custom);
            SetField(lobby, "<GameMode>k__BackingField", mode);
            var screen = (NCustomRunScreen)RuntimeHelpers.GetUninitializedObject(typeof(NCustomRunScreen));
            GC.SuppressFinalize(screen);
            SetField(screen, "_lobby", lobby);
            return screen;
        }
        void Submit(NCustomRunScreen screen, string text) =>
            AccessTools.Method(typeof(NCustomRunScreen), "OnSeedInputSubmitted").Invoke(screen, new object[] { text });
        string LobbySeed(GameMode mode, bool custom = true, string submitted = null)
        {
            var screen = LobbyScreen(mode, custom);
            if (submitted != null) Submit(screen, submitted);
            Call("Hooks.RunSetupHook", "ForceDraftAct1Seed", screen.Lobby);
            return screen.Lobby.Seed;
        }
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var drafts = (string[])AccessTools.Field(state, "DraftSeeds").GetValue(null);
        foreach (var mode in new[] { GameMode.Standard, GameMode.Dread })
        foreach (var (name, input, expected) in new[] {
            ("empty", "", null), ("U+0020", " ", null), ("U+3000", "\u3000", null), ("i9", "i9", "19") })
        {
            State("SetDraftSeed", 0, input);
            Check($"Custom {mode} submits ACT1 {name} as {expected ?? "null"} and preserves the draft",
                LobbySeed(mode, submitted: input) == expected && drafts[0] == input);
        }
        State("SetDraftSeed", 0, " ");
        Check("ordinary Dread and Custom Blitz keep their lobby seed on a blank draft",
            LobbySeed(GameMode.Dread, false, "7") == "7" && LobbySeed(GameMode.Blitz, submitted: "7") == "7");
        State("SetPanelExpanded", false);
        Check("collapsed Custom Run keeps the lobby seed on a blank draft",
            LobbySeed(GameMode.Standard, submitted: "7") == "7");
        State("SetPanelExpanded", true);
        State("SetDraftSeed", 0, "i9");
        Check("Custom Dread syncs the canonical ACT1 seed on ready", LobbySeed(GameMode.Dread) == "19");
        Check("ordinary Dread and Custom Blitz ignore the ACT1 draft",
            LobbySeed(GameMode.Dread, false) == null && LobbySeed(GameMode.Blitz) == null);

        // Both TextChanged handlers run on the same screen and lobby across mode switches.
        void Edit(NCustomRunScreen screen, string text)
        {
            Submit(screen, text);
            Call("UI.SeedPanel", "OnNativeSeedChanged", screen, text);
        }
        State("SetDraftSeed", 1, "i9");
        State("SetDraftSeed", 2, "22");
        foreach (var (label, expanded, text, draft, ready) in new[] {
            ("collapsed edit", false, "i7", "i7", "17"),
            ("collapsed clear", false, "", "", null),
            ("expanded preference", true, "i7", "1", "1") })
        {
            var screen = LobbyScreen(GameMode.Standard);
            State("SetPanelExpanded", expanded);
            Edit(screen, "1");
            screen.Lobby.GameMode = GameMode.Blitz;
            Edit(screen, text);
            Call("Hooks.RunSetupHook", "ForceDraftAct1Seed", screen.Lobby);
            Check($"Blitz ({label}) keeps the native lobby seed and the expected ACT1 draft",
                screen.Lobby.Seed == (text == "" ? null : text) && drafts[0] == draft);
            screen.Lobby.GameMode = GameMode.Standard;
            State("SetPanelExpanded", true);
            Call("UI.SeedPanel", "PushLobbySeed", screen, drafts[0]);
            Call("Hooks.RunSetupHook", "ForceDraftAct1Seed", screen.Lobby);
            Check($"Standard after Blitz ({label}) starts with the displayed ACT1 and keeps ACT2/3",
                screen.Lobby.Seed == ready && drafts.SequenceEqual(new[] { draft, "i9", "22" }));
        }
        State("SetPanelExpanded", false);
        foreach (var service in new[] { typeof(NetHostGameService), typeof(NetClientGameService) })
        {
            var screen = LobbyScreen(GameMode.Blitz);
            SetField(screen.Lobby, "<NetService>k__BackingField", RuntimeHelpers.GetUninitializedObject(service));
            Call("UI.SeedPanel", "OnNativeSeedChanged", screen, "7");
            Check($"{service.Name} Blitz edits leave the singleplayer draft alone", drafts[0] == "1");
        }
        State("SetPanelExpanded", true);

        SetField(RunManager.Instance, "_startTime", time);
        State("SetDraftSeed", 0, "1");
        var standard = GeneratedRun("1", 10);
        var second = GeneratedRun("19", 10, mode: GameMode.Dread);
        var third = GeneratedRun("22", 10, mode: GameMode.Dread);
        SetField(second, "_currentActIndex", 1);
        SetField(third, "_currentActIndex", 2);
        var run = GeneratedRun("1", 10, mode: GameMode.Dread);
        Dread(run).OnRunCreated(run);
        var original = run.Acts[0].GetRoomsDebug();
        var ordinary = RunState.CreateForTest(seed: "1", gameMode: GameMode.Dread, isCustomGame: false);
        Check("Dread outside Custom ignores the draft", !BeginTestRun(state, ordinary));
        State("SetPanelExpanded", false);
        Check("collapsed Dread keeps one seed", LobbySeed(GameMode.Dread) == null &&
            !BeginTestRun(state, run) && !File.Exists(primary));
        State("SetPanelExpanded", true);
        ConfirmRun(mod, run);
        Call("Hooks.RunSetupHook", "AfterSingleplayerSetup");
        Check("Custom Dread passes the opening replay and records its mode",
            Stitched(run) && Readout(run) == "1" && ReadJson(primary).GetProperty("replay_trusted").GetBoolean() &&
            StringProp(ReadJson(primary), "game_mode") == "Dread" && File.ReadAllText(primary) == File.ReadAllText(backup));
        Check("Standard cannot take ownership of a Dread run with the same seed and time", !Stitched(standard));
        State("RecordHistorySeeds", FakeSaveRun("1", time));
        Check("Standard cannot record live Dread inputs in history",
            !File.Exists(history) || !ReadJson(history).GetProperty("entries").TryGetProperty(time.ToString(), out _));

        Enter(run, 1);
        Check("Dread Act 2 matches seed 19's map, rooms, Dominion and relic order",
            SameAct(run, second) && Readout(run) == "19" && ReferenceEquals(original, run.Acts[0].GetRoomsDebug()) &&
            BagSig(run.Players[0].RelicGrabBag) == BagSig(second.Players[0].RelicGrabBag));
        var saved = SaveSnapshot(run, time);
        CheckUpgradeFrom105(primary, backup, saved, Load);
        var loaded = Load(saved);
        Check("Dread Continue restores the act root and Dominion at A10",
            loaded.AscensionLevel == 10 && Stitched(loaded) && SameAct(loaded, second) && Readout(loaded) == "19");
        Enter(loaded, 2);
        Check("Dread Act 3 matches seed 22 including both bosses and Dominion",
            third.Act.HasSecondBoss && SameAct(loaded, third) && Readout(loaded) == "22");
        var finished = SaveSnapshot(loaded, time);
        State("OnProfileChanged", 1);
        State("RecordHistorySeeds", finished);
        var entry = ReadJson(history).GetProperty("entries").GetProperty(time.ToString());
        Check("Dread menu abandon preserves canonical seeds and original inputs",
            StringProp(entry, "game_mode") == "Dread" && StringProp(entry, "act2") == "19" &&
            StringProp(entry, "act3") == "22" && entry.GetProperty("inputs")[1].GetString() == "i9");
        object[] lookup = { time, null };
        State("TryReadHistorySeedsEntry", lookup);
        bool MatchesRow(GameMode mode)
        {
            var row = new RunHistory { StartTime = time, Seed = "1", IsCustomGame = true, GameMode = mode };
            return (bool)AccessTools.Method(lookup[1].GetType(), "Matches").Invoke(lookup[1], new[] { row });
        }
        Check("Dread history label matches its own run", MatchesRow(GameMode.Dread));
        Check("Dread history label stays off another mode's row", !MatchesRow(GameMode.Standard));

        string valid = File.ReadAllText(primary);
        var wrong = JsonNode.Parse(valid);
        wrong["game_mode"] = "Standard";
        File.WriteAllText(primary, wrong.ToJsonString());
        Check("Dread rejects a Standard primary even with a matching backup", !Stitched(Load(saved)));
        File.Delete(primary);
        File.WriteAllText(backup, wrong.ToJsonString());
        Check("Dread rejects a Standard backup with the same seed and time", !Stitched(Load(saved)) && !File.Exists(primary));
        wrong.AsObject().Remove("game_mode");
        wrong["mod_version"] = "1.0.4";
        File.WriteAllText(primary, wrong.ToJsonString());
        Check("Dread rejects legacy records without a mode", !Stitched(Load(saved)));
        var multi = SaveSnapshot(run, time);
        multi.Players.Add(multi.Players[0]);
        File.WriteAllText(primary, valid);
        State("AdoptFromSave", multi);
        Check("multiplayer Dread ignores even a matching singleplayer record",
            !(bool)State("IsStitchedRun", run) && File.ReadAllText(primary) == valid);
        File.WriteAllText(backup, valid);
        File.Delete(primary);
        loaded = Load(saved);
        Check("matching Dread backup recovers Act 2 and discards the later transition",
            Stitched(loaded) && SameAct(loaded, second) && State("ResultFor", 2).ToString() == "Unplayed");

        State("SetDraftSeed", 2, "");
        run = GeneratedRun("1", 10, mode: GameMode.Dread);
        Dread(run).OnRunCreated(run);
        var last = RoomSig(run.Acts[2].GetRoomsDebug());
        BeginTestRun(state, run);
        Enter(run, 1);
        Enter(run, 2);
        Check("blank Dread Act 3 returns to the run seed and its original bosses",
            Readout(run) == "1" && run.Rng.Seed == new RunRngSet("1").Seed &&
            RoomSig(run.Act.GetRoomsDebug()) == last && run.Dominion?.Id == run.Act.DominionBossEncounter.GetDominion().Id);
        State("OnRunEnded", true, false, run);
        Check("Dread victory clears both seed records", !File.Exists(primary) && !File.Exists(backup));

        var resume = Enum.Parse(mod.GetType("StitchtheSpire2.Core.StreamPolicy"), "Resume");
        State("SetDraftSeed", 1, "4");
        State("SetDraftSeed", 2, "2");
        RunState DreadWithRepeatOption(bool enabled)
        {
            SetTestOptions(state, resume, enabled);
            var current = GeneratedRun("1", 10, mode: GameMode.Dread);
            Dread(current).OnRunCreated(current);
            BeginTestRun(state, current);
            Enter(current, 1);
            current = Load(SaveSnapshot(current, time));
            Enter(current, 2);
            return current;
        }
        var control = DreadWithRepeatOption(false);
        string controlMap = MapSignature(control);
        var replacement = DreadWithRepeatOption(true);
        Check("Dread A10 avoids repeated DARV without changing the map, double boss or Dominion",
            control.Act.Ancient.Id.Entry == "DARV" && replacement.Act.Ancient.Id != control.Act.Ancient.Id &&
            controlMap == MapSignature(replacement) && control.Act.BossEncounter.Id == replacement.Act.BossEncounter.Id &&
            control.Act.HasSecondBoss && control.Act.SecondBossEncounter.Id == replacement.Act.SecondBossEncounter.Id &&
            control.Dominion != null && control.Dominion.Id == replacement.Dominion?.Id);
        State("OnRunEnded", true, false, replacement);
        SetTestOptions(state, resume, false);
        State("ClearDraft");
        SetField(RunManager.Instance, "_startTime", 0L);
        SetField(RunManager.Instance, "<State>k__BackingField", null);
    }
}
