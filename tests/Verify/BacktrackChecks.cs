using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Entities.Rngs;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;

partial class Program
{
    static void BacktrackChecks(Assembly mod, string dir)
    {
        const long time = 88009;
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var policyType = mod.GetType("StitchtheSpire2.Core.StreamPolicy");
        var primary = Path.Combine(dir, "active_run1.json");
        object Call(string type, string method, params object[] args) =>
            AccessTools.Method(mod.GetType("StitchtheSpire2." + type), method).Invoke(null, args);
        object State(string method, params object[] args) => AccessTools.Method(state, method).Invoke(null, args);
        object Get(string name) => AccessTools.Property(state, name).GetValue(null);
        string Result(int index) => State("ResultFor", index).ToString();
        void Enter(RunState run, int index)
        {
            Call("Hooks.ActTransitionHook", "BeforeSetAct", RunManager.Instance, index);
            run.CurrentActIndex = index;
        }
        RunState Reload(RunState run)
        {
            var save = SaveSnapshot(run, time);
            State("OnProfileChanged", 1);
            var loaded = RunState.FromSerializable(save);
            SetField(RunManager.Instance, "<State>k__BackingField", loaded);
            Call("Hooks.SavedRunHook", "AfterSavedRunLoaded", save);
            return loaded;
        }
        static IEnumerable<Rng> Streams(RunState run) =>
            Enum.GetValues<RunRngType>().Select(run.Rng.GetRng)
                .Concat(Enum.GetValues<PlayerRngType>().Select(run.Players[0].PlayerRng.GetRng));
        static string Progress(RunState run) => string.Join("|", Streams(run).Select(rng =>
        {
            var s = rng.ToSerializable();
            return $"{s.counter}:{s.state0}:{s.state1}:{s.state2}:{s.state3}";
        }));
        static bool OnSeed(RunState run, string seed) => run.Rng.Seed == new RunRngSet(seed).Seed &&
            run.Players[0].PlayerRng.Seed == StringHelper.GetDeterministicHashCode(seed);

        void CheckReentryFault(int target, bool failSetter)
        {
            State("SetOptions", Enum.Parse(policyType, "Resume"), true);
            State("SetDraftSeed", 1, "19");
            State("SetDraftSeed", 2, "22");
            var run = GeneratedRun("1", 10);
            State("BeginRun", run);
            int next = target + 1;
            string opening = RoomSig(run.Acts[next].GetRoomsDebug());
            Enter(run, 1);
            Enter(run, 2);
            string stitched = RoomSig(run.Acts[next].GetRoomsDebug());
            Enter(run, target);
            run = Reload(run);

            var fault = new Harmony("stitch.verify.backtrack");
            var method = failSetter
                ? AccessTools.Method(typeof(ActModel), "SetSharedAncientSubset")
                : AccessTools.Method(mod.GetType("StitchtheSpire2.Core.ActRoomReplay"), "TryCompute");
            try
            {
                if (failSetter)
                {
                    failAfterSubset = run.Acts[next];
                    fault.Patch(method, postfix: new HarmonyMethod(typeof(Program), nameof(ThrowAfterSubset)));
                }
                else
                {
                    fault.Patch(method, prefix: new HarmonyMethod(typeof(Program), nameof(FailTargetReplay)));
                }
                Enter(run, next);
            }
            finally
            {
                failAfterSubset = null;
                fault.Unpatch(method, HarmonyPatchType.All, fault.Id);
            }
            run = Reload(run);
            string stage = failSetter ? "install" : "computation";
            Check($"Act {next + 1} keeps opening rooms if {stage} fails after a backtrack and reload",
                (bool)State("IsStitchedRun", run) && Get("Notice").ToString() == "None" &&
                Result(next) == "MapOnly" && OnSeed(run, "1") &&
                stitched != opening && RoomSig(run.Act.GetRoomsDebug()) == opening);
        }

        void Exercise(GameMode mode, string policy, int from, int to, string second, string third, bool trusted = true)
        {
            string label = $"{mode} {policy} 1/{second}/{third} Act {from + 1} to {to + 1}" +
                (trusted ? "" : " map only");
            State("SetOptions", Enum.Parse(policyType, policy), false);
            State("SetDraftSeed", 1, second);
            State("SetDraftSeed", 2, third);
            var run = GeneratedRun("1", mode: mode);
            State("BeginRun", run);
            if (!trusted) Call("Core.ActRoomReplay", "SetTrustedForTest", false, "backtrack check");

            string[] seeds = { "1", second == "" ? "1" : second, third == "" ? "1" : third };
            string target = trusted ? seeds[to] : "1";
            string expectedMap = "", opening = "";
            for (int i = 0; i <= from; i++)
            {
                if (i > 0) Enter(run, i);
                if (i == to) expectedMap = MapSignature(run);
                foreach (var rng in Streams(run)) rng.NextInt();
                if (seeds[i] == "1") opening = Progress(run);
            }

            var player = run.Players[0];
            var drawn = RelicFactory.PullNextRelicFromFront(player, RelicRarity.Common).Id;
            var odds = player.PlayerOdds.ToSerializable();
            odds.CardRarityOddsValue = 0.12f;
            odds.PotionRewardOddsValue = 0.70f;
            player.PlayerOdds.LoadFromSerializable(odds);
            string live = Progress(run);
            string expected = !trusted || (seeds[from] == target && policy != "Reset") ? live :
                target == "1" && policy == "Resume" ? opening :
                Progress(RunState.CreateForTest(seed: target, isCustomGame: true));
            var rooms = run.Acts[to].GetRoomsDebug();
            Enter(run, to);
            var results = ReadJson(primary).GetProperty("results");
            Check($"{label} restores the target streams, map and rooms and clears later results",
                OnSeed(run, target) && Progress(run) == expected && MapSignature(run) == expectedMap &&
                ReferenceEquals(rooms, run.Act.GetRoomsDebug()) &&
                (string)Call("UI.SeedDisplay", "Readout", run, to) == seeds[to] &&
                Enumerable.Range(to + 1, 2 - to).All(i => results[i].GetString() == "Unplayed") &&
                (to != 0 || Get("OpeningSnapshot") == null));

            foreach (var rng in Streams(run)) rng.NextInt();
            string after = Progress(run);
            string bag = BagSig(player.RelicGrabBag);
            run = Reload(run);
            Enter(run, to);
            odds = run.Players[0].PlayerOdds.ToSerializable();
            Check($"{label} reload and duplicate entry preserve progress, odds and remaining relics",
                (bool)State("IsStitchedRun", run) && Get("Notice").ToString() == "None" &&
                OnSeed(run, target) && Progress(run) == after && MapSignature(run) == expectedMap &&
                !BagContains(bag, drawn.ToString()) && BagSig(run.Players[0].RelicGrabBag) == bag &&
                odds.CardRarityOddsValue == 0.12f && odds.PotionRewardOddsValue == 0.70f);

            for (int i = to + 1; i <= 2; i++)
            {
                Enter(run, i);
                string input = i == 1 ? second : third;
                Check($"{label} advances to Act {i + 1} on the correct seed",
                    Result(i) == (input == "" ? "RunSeed" : trusted ? "Full" : "MapOnly") &&
                    OnSeed(run, trusted ? seeds[i] : "1") &&
                    (third != "" || policy != "Resume" || Progress(run) == live) &&
                    !BagContains(BagSig(run.Players[0].RelicGrabBag), drawn.ToString()));
            }
        }

        try
        {
            SetField(RunManager.Instance, "_startTime", time);
            State("ClearDraft");
            State("SetPanelExpanded", true);
            foreach (int target in new[] { 0, 1 })
            foreach (bool failSetter in new[] { false, true })
                CheckReentryFault(target, failSetter);

            foreach (var mode in new[] { GameMode.Standard, GameMode.Dread })
            foreach (string policy in new[] { "Resume", "Continue", "Reset" })
            {
                Exercise(mode, policy, 2, 1, "19", "22");
                Exercise(mode, policy, 2, 0, "19", "22");
                Exercise(mode, policy, 1, 0, "19", "22");
                Exercise(mode, policy, 2, 1, "", "22");
                Exercise(mode, policy, 2, 1, "19", "");
                Exercise(mode, policy, 2, 1, "19", "19");
                Exercise(mode, policy, 2, 1, "19", "22", trusted: false);
            }
        }
        finally
        {
            State("OnSavedRunAbandoned");
            State("ClearDraft");
            State("SetOptions", Enum.Parse(policyType, "Resume"), false);
            SetField(RunManager.Instance, "_startTime", 0L);
            SetField(RunManager.Instance, "<State>k__BackingField", null);
        }
    }
}
