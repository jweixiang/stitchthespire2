using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.Unlocks;

partial class Program
{
    static void SpoilsMapChecks(Assembly mod)
    {
        var manager = RunManager.Instance;
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var previousSync = manager.MapSelectionSynchronizer;
        var replay = mod.GetType("StitchtheSpire2.Core.ActRoomReplay");
        var compute = AccessTools.Method(replay, "TryCompute");
        var fault = new Harmony("stitch.verify.spoils");
        object Call(string type, string method, params object[] args) =>
            AccessTools.Method(mod.GetType("StitchtheSpire2." + type), method).Invoke(null, args);
        object State(string method, params object[] args) => Call("Core.StitchState", method, args);

        static RunState WithSpoils(RunState run)
        {
            var player = run.Players[0];
            var card = run.CreateCard<SpoilsMap>(player);
            AccessTools.Method(player.Deck.GetType(), "AddInternal")
                .Invoke(player.Deck, new object[] { card, -1, true });
            return run;
        }

        string Generate(RunState run)
        {
            SetField(manager, "<State>k__BackingField", run);
            run.CurrentActIndex = 1;
            manager.GenerateMap().GetAwaiter().GetResult();
            return JsonSerializer.Serialize(SerializableActMap.FromActMap(run.Map), AncientRngOptions);
        }

        try
        {
            var ctor = AccessTools.Constructor(typeof(SpoilsActMap), new[] { typeof(IRunState), typeof(MapPointTypeCounts) });
            Check("SpoilsActMap constructor uses the installed map seed hook",
                ctor != null && Harmony.GetPatchInfo(ctor)?.Transpilers.Any(p =>
                    p.PatchMethod.DeclaringType == mod.GetType("StitchtheSpire2.Hooks.MapSeedHook")) == true);

            // The synchronizer constructor starts Godot's logger. GenerateMap only needs its vote list.
            var sync = (MapSelectionSynchronizer)RuntimeHelpers.GetUninitializedObject(typeof(MapSelectionSynchronizer));
            GC.SuppressFinalize(sync);
            SetField(sync, "_votes", new List<MapVote?>());
            SetField(manager, "<MapSelectionSynchronizer>k__BackingField", sync);
            State("ClearDraft");
            State("SetPanelExpanded", true);
            var opening = WithSpoils(GeneratedRun("1"));
            string original = Generate(opening);
            var target = WithSpoils(GeneratedRun("19"));
            string expected = Generate(target);
            Check("the game generates distinct Spoils maps for seeds 1 and 19",
                opening.Map is SpoilsActMap && target.Map is SpoilsActMap && original != expected);

            var multiplayer = WithSpoils(RunState.CreateForTest(seed: "1", isCustomGame: true,
                players: new[] { Player.CreateForNewRun<Deprived>(UnlockState.all, 1),
                    Player.CreateForNewRun<Deprived>(UnlockState.all, 2) }));
            string multiplayerMap = Generate(multiplayer);

            State("SetDraftSeed", 1, "19");
            foreach (string scenario in new[] { "failed self-check", "failed replay", "full stitch" })
            {
                var run = WithSpoils(GeneratedRun("1"));
                BeginTestRun(state, run);
                run.Rng.Shuffle.NextInt();
                run.Players[0].PlayerRng.Shops.NextInt();
                string before = AncientRngState(run);
                if (scenario == "failed self-check")
                    Call("Core.ActRoomReplay", "Restore", false, "test");
                if (scenario == "failed replay")
                    fault.Patch(compute, prefix: new HarmonyMethod(typeof(Program), nameof(FailTargetReplay)));
                try { Call("Hooks.ActTransitionHook", "BeforeSetAct", manager, 1); }
                finally
                {
                    if (scenario == "failed replay")
                        fault.Unpatch(compute, HarmonyPatchType.Prefix, fault.Id);
                }

                bool full = scenario == "full stitch";
                string afterTransition = AncientRngState(run);
                string map = Generate(run);
                Check($"Spoils Map after {scenario} matches the displayed Act 2 seed",
                    State("ResultFor", 1).ToString() == (full ? "Full" : "MapOnly") &&
                    (string)Call("UI.SeedDisplay", "Readout", run, 1) == "19" &&
                    run.Map is SpoilsActMap && map == expected);
                var source = full ? target : opening;
                Check($"Spoils Map after {scenario} preserves the expected rooms, root and streams",
                    RoomSig(run.Act.GetRoomsDebug()) == RoomSig(source.Act.GetRoomsDebug()) &&
                    run.Rng.Seed == source.Rng.Seed && AncientRngState(run) == afterTransition &&
                    (full || before == afterTransition));
            }

            Check("an ordinary run with the same opening seed ignores the stitched Spoils seed",
                Generate(WithSpoils(RunState.CreateForTest(seed: "1"))) == original);
            Check("a multiplayer run with the same opening seed keeps its own Spoils map",
                Generate(multiplayer) == multiplayerMap && multiplayer.Map is SpoilsActMap);
        }
        finally
        {
            State("OnRunEnded", false, true, AccessTools.Property(state, "CurrentRun").GetValue(null));
            State("ClearDraft");
            SetField(manager, "<MapSelectionSynchronizer>k__BackingField", previousSync);
            SetField(manager, "<State>k__BackingField", null);
        }
    }
}
