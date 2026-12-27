using System.Reflection;
using System.Text.Json.Nodes;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Entities.Rngs;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

partial class Program
{
    static void FailAfterStreamRestore() => throw new InvalidOperationException("injected snapshot restore failure");

    static void StreamChecks(Assembly mod, string dir)
    {
        const long time = 88004;
        string primary = Path.Combine(dir, "active_run1.json");
        string backup = Path.Combine(dir, "active_run1.backup.json");
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var policyType = mod.GetType("StitchtheSpire2.Core.StreamPolicy");
        object State(string method, params object[] args) => AccessTools.Method(state, method).Invoke(null, args);
        object Get(string name) => AccessTools.Property(state, name).GetValue(null);
        void Options(string policy, bool unique = false) => State("SetOptions", Enum.Parse(policyType, policy), unique);
        RunState Begin(string policy, string second, string third, GameMode mode = GameMode.Standard, int ascension = 0)
        {
            Options(policy);
            State("SetDraftSeed", 1, second);
            State("SetDraftSeed", 2, third);
            var run = GeneratedRun("1", ascension, mode: mode);
            State("BeginRun", run);
            return run;
        }
        void Enter(RunState run, int index)
        {
            AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks.ActTransitionHook"), "BeforeSetAct")
                .Invoke(null, new object[] { RunManager.Instance, index });
            SetField(run, "_currentActIndex", index);
        }
        RunState Load(SerializableRun saved)
        {
            State("OnProfileChanged", 1);
            var run = RunState.FromSerializable(saved);
            SetField(RunManager.Instance, "<State>k__BackingField", run);
            AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks.SavedRunHook"), "AfterSavedRunLoaded")
                .Invoke(null, new object[] { saved });
            return run;
        }

        static IEnumerable<Rng> Streams(RunState run) =>
            Enum.GetValues<RunRngType>().Select(run.Rng.GetRng)
                .Concat(Enum.GetValues<PlayerRngType>().Select(run.Players[0].PlayerRng.GetRng));
        static void Advance(RunState run)
        {
            int count = 1;
            foreach (var rng in Streams(run))
            {
                for (int i = 0; i < count; i++) rng.NextInt();
                count++;
            }
        }
        // Compare counters and three future draws without consuming the live streams.
        static string Future(RunState run) => string.Join("|", Streams(run).Select(rng =>
        {
            var saved = rng.ToSerializable();
            var copy = new Rng(saved);
            return $"{saved.counter}:{copy.NextInt()},{copy.NextInt()},{copy.NextInt()}";
        }));
        static string Fresh(string seed) => Future(RunState.CreateForTest(seed: seed, isCustomGame: true));
        static string Bag(RunState run) => BagSig(run.Players[0].RelicGrabBag);
        static string Rooms(RunState run) => RoomSig(run.Acts[2].GetRoomsDebug());
        static void ReverseCommon(RunState run)
        {
            var bag = run.Players[0].RelicGrabBag;
            var order = bag.ToSerializable();
            order.RelicIdLists[RelicRarity.Common].Reverse();
            bag.LoadFromSerializable(order);
        }

        void CheckReturn(string third, GameMode mode)
        {
            string label = $"{mode} 1/19/{(third == "" ? "blank" : third)}";
            var run = Begin("Resume", "19", third, mode);
            Advance(run);
            ReverseCommon(run);
            string opening = Future(run);
            string rooms = Rooms(run);
            string shared = BagSig(run.SharedRelicGrabBag);
            var original = run.Players[0].RelicGrabBag.ToSerializable();
            Enter(run, 1);
            Advance(run);
            var player = run.Players[0];
            Check($"{label} switching to 19 leaves the shared bag alone", BagSig(run.SharedRelicGrabBag) == shared);
            var drawn = RelicFactory.PullNextRelicFromFront(player, RelicRarity.Common).Id;
            // The game's draw can remove the same relic from the shared bag.
            string sharedAfterDraw = BagSig(run.SharedRelicGrabBag);
            original.RelicIdLists[RelicRarity.Common].Remove(drawn);
            var expected = new RelicGrabBag();
            expected.LoadFromSerializable(original);
            var odds = player.PlayerOdds.ToSerializable();
            odds.CardRarityOddsValue = 0.12f;
            odds.PotionRewardOddsValue = 0.70f;
            player.PlayerOdds.LoadFromSerializable(odds);
            string second = Future(run);
            string secondBag = Bag(run);
            var saved = SaveSnapshot(run, time);
            Options("Reset", true);
            if (third == "") File.WriteAllText(primary, "{");
            run = Load(saved);
            Check($"{label} Act 2 reload preserves progress and the original options",
                Get("ActivePolicy").ToString() == "Resume" && !(bool)Get("AvoidRepeatAncients") &&
                Get("OpeningSnapshot") != null && Future(run) == second && Bag(run) == secondBag &&
                (third != "" || Get("Notice").ToString() == "RecoveredCorrupt"));
            Enter(run, 2);
            odds = run.Players[0].PlayerOdds.ToSerializable();
            Check($"{label} resumes every opening stream and preserves current odds",
                Future(run) == opening && Rooms(run) == rooms && run.Rng.Seed == new RunRngSet("1").Seed &&
                odds.CardRarityOddsValue == 0.12f && odds.PotionRewardOddsValue == 0.70f);
            Check($"{label} restores the saved order without replenishing the bag",
                Bag(run) == BagSig(expected) && !BagContains(Bag(run), drawn.ToString()),
                $"drawn {drawn}");
            Check($"{label} keeps the shared bag as it stood at the end of Act 2",
                BagSig(run.SharedRelicGrabBag) == sharedAfterDraw && sharedAfterDraw != shared);
            Advance(run);
            string progress = Future(run);
            run = Load(SaveSnapshot(run, time));
            Enter(run, 2);
            Check($"{label} Act 3 reload keeps new progress", (bool)State("IsStitchedRun", run) &&
                Future(run) == progress && Bag(run) == BagSig(expected));
        }

        void CheckRollback(GameMode mode, int ascension)
        {
            string VanillaMap(string seed)
            {
                var run = GeneratedRun(seed, ascension, mode: mode);
                SetField(run, "_currentActIndex", 2);
                return MapSignature(run);
            }
            State("OnProfileChanged", 1);
            string openingMap = VanillaMap("1");
            Check($"{mode} A{ascension} unstitched Act 3 maps differ for 1 and 19", openingMap != VanillaMap("19"));
            var readout = AccessTools.Method(mod.GetType("StitchtheSpire2.UI.SeedDisplay"), "Readout");
            foreach (string third in new[] { "", "1" })
            {
                string label = $"{mode} A{ascension} 1/19/{(third == "" ? "blank" : third)}";
                var run = Begin("Resume", "19", third, mode, ascension);
                Advance(run);
                Enter(run, 1);
                Advance(run);
                string live = Future(run);
                string liveBag = Bag(run);
                run = Load(SaveSnapshot(run, time));
                Enter(run, 2);
                Check($"{label} failed restore rolls every stream back to 19 and keeps the live queue",
                    State("ResultFor", 2).ToString() == "RestoreFailed" && Future(run) == live &&
                    run.Rng.Seed == new RunRngSet("19").Seed && Bag(run) == liveBag);
                var failedSave = SaveSnapshot(run, time);
                State("RecordHistorySeeds", failedSave);
                var entry = ReadJson(Path.Combine(dir, "history_seeds1.json"))
                    .GetProperty("entries").GetProperty(time.ToString());
                Check($"{label} map, readout and history agree on 1 after rollback",
                    MapSignature(run) == openingMap && (string)readout.Invoke(null, new object[] { run, 2 }) == "1" &&
                    StringProp(entry, "act3") == "1" && entry.GetProperty("inputs")[2].GetString() == third);
                run = Load(failedSave);
                Check($"{label} Continue keeps the opening map and the actual stream source",
                    (bool)State("IsStitchedRun", run) && Future(run) == live &&
                    run.Rng.Seed == new RunRngSet("19").Seed && MapSignature(run) == openingMap);
            }
        }

        try
        {
            SetField(RunManager.Instance, "_startTime", time);
            State("ClearDraft");
            State("SetPanelExpanded", true);
            foreach (var (second, third) in new[] { ("1", "1"), ("", "1"), ("1", "") })
            {
                var same = Begin("Resume", second, third);
                for (int index = 1; index <= 2; index++)
                {
                    Advance(same);
                    string next = Future(same);
                    var rooms = same.Acts[index].GetRoomsDebug();
                    string bag = Bag(same);
                    Enter(same, index);
                    Check($"1/{(second == "" ? "blank" : second)}/{(third == "" ? "blank" : third)} keeps Act {index + 1} progress",
                        Future(same) == next && Get("OpeningSnapshot") == null &&
                        Bag(same) == bag && ReferenceEquals(rooms, same.Acts[index].GetRoomsDebug()));
                }
            }

            foreach (string policy in new[] { "Continue", "Resume", "Reset" })
            {
                string rooms = Rooms(GeneratedRun("19"));
                var same = Begin(policy, "i9", "19");
                Enter(same, 1);
                Advance(same);
                ReverseCommon(same);
                same = Load(SaveSnapshot(same, time));
                string next = Future(same);
                string bag = Bag(same);
                Enter(same, 2);
                Check($"{policy} 1/i9/19 installs Act 3 rooms and uses the selected stream policy",
                    Rooms(same) == rooms && Future(same) == (policy == "Reset" ? Fresh("19") : next) &&
                    (policy == "Reset" || Bag(same) == bag));
            }
            CheckReturn("", GameMode.Standard);
            CheckReturn("1", GameMode.Dread);

            // An active record can reach disk a transition ahead of the game.
            var ahead = Begin("Resume", "19", "");
            Advance(ahead);
            var firstSave = SaveSnapshot(ahead, time);
            Enter(ahead, 1);
            ahead = Load(firstSave);
            Check("Act 1 Continue drops an uncommitted departure from the opening seed",
                (bool)State("IsStitchedRun", ahead) && Get("OpeningSnapshot") == null &&
                State("ResultFor", 1).ToString() == "Unplayed");
            Advance(ahead);
            string departure = Future(ahead);
            Enter(ahead, 1);
            var secondSave = SaveSnapshot(ahead, time);
            Enter(ahead, 2);
            SetField(RunManager.Instance, "<State>k__BackingField", null);
            State("OnProfileChanged", 1);
            State("AdoptFromSave", secondSave);
            Check("loading before the live run exists respects the saved act and preserves its snapshot",
                Get("OpeningSnapshot") != null && State("ResultFor", 2).ToString() == "Unplayed" &&
                File.ReadAllText(primary) == File.ReadAllText(backup));
            ahead = Load(secondSave);
            Enter(ahead, 2);
            Check("Act 2 Continue retains the latest opening snapshot even if Act 3 was recorded",
                (bool)State("IsStitchedRun", ahead) && Future(ahead) == departure);
            Advance(ahead);
            string current = Future(ahead);
            Enter(ahead, 2);
            Check("a duplicate Act 3 callback cannot rewind the restored streams", Future(ahead) == current);

            var legacy = Begin("Reset", "19", "");
            Advance(legacy);
            Enter(legacy, 1);
            Advance(legacy);
            var oldFile = JsonNode.Parse(File.ReadAllText(primary)).AsObject();
            oldFile["mod_version"] = "1.0.5";
            oldFile.Remove("stream_policy");
            oldFile.Remove("avoid_repeat_ancients");
            File.WriteAllText(primary, oldFile.ToJsonString());
            Options("Resume", true);
            legacy = Load(SaveSnapshot(legacy, time));
            Enter(legacy, 2);
            Check("1.0.5 runs keep legacy resets and allow repeats despite current preferences",
                (bool)State("IsStitchedRun", legacy) && Get("ActivePolicy").ToString() == "Reset" &&
                !(bool)Get("AvoidRepeatAncients") && Future(legacy) == Fresh("1"));

            foreach (var (policy, second, third, target) in new[] {
                ("Continue", "19", "", "1"), ("Reset", "1", "1", "1"), ("Resume", "19", "22", "22") })
            {
                string rooms = Rooms(GeneratedRun(target));
                var run = Begin(policy, second, third);
                Advance(run);
                Enter(run, 1);
                Advance(run);
                Enter(run, 2);
                Check($"{policy} 1/{second}/{third} starts fresh on {target}",
                    Rooms(run) == rooms && Future(run) == Fresh(target));
            }

            var fallback = Begin("Resume", "19", "");
            Advance(fallback);
            string untouched = Future(fallback);
            AccessTools.Method(mod.GetType("StitchtheSpire2.Core.ActRoomReplay"), "SetTrustedForTest")
                .Invoke(null, new object[] { false, "stream fallback check" });
            Enter(fallback, 1);
            Enter(fallback, 2);
            Check("map-only Act 2 leaves no snapshot and no streams to restore",
                State("ResultFor", 1).ToString() == "MapOnly" && Get("OpeningSnapshot") == null &&
                Future(fallback) == untouched);

            var faultPatch = new Harmony("stitch.verify.snapshotrollback");
            var restore = AccessTools.Method(mod.GetType("StitchtheSpire2.Core.RunSeedSnapshot"), "Restore");
            var mapCtor = AccessTools.Constructor(typeof(StandardActMap), new[] { typeof(Rng), typeof(ActModel),
                typeof(bool), typeof(bool), typeof(bool), typeof(MapPointTypeCounts), typeof(bool) });
            var mapHook = mod.GetType("StitchtheSpire2.Hooks.MapSeedHook");
            try
            {
                faultPatch.Patch(mapCtor, prefix: new HarmonyMethod(mapHook, "BeforeConstructor"));
                faultPatch.Patch(restore, postfix: new HarmonyMethod(typeof(Program), nameof(FailAfterStreamRestore)));
                foreach (var mode in new[] { GameMode.Standard, GameMode.Dread })
                foreach (var ascension in new[] { 0, 10 })
                    CheckRollback(mode, ascension);
            }
            finally
            {
                faultPatch.Unpatch(restore, HarmonyPatchType.Postfix, faultPatch.Id);
                faultPatch.Unpatch(mapCtor, HarmonyPatchType.Prefix, faultPatch.Id);
            }

            var damaged = Begin("Resume", "19", "");
            Advance(damaged);
            Enter(damaged, 1);
            var saved = SaveSnapshot(damaged, time);
            string valid = File.ReadAllText(primary);
            File.Delete(backup);
            foreach (string fault in new[] { "seed", "root", "stream", "state", "counter", "missing" })
            {
                var record = JsonNode.Parse(valid);
                var snapshot = record["run_seed_snapshot"];
                switch (fault)
                {
                    case "seed": snapshot["seed"] = "22"; break;
                    case "root": snapshot["root_seed"] = 0; break;
                    case "stream": snapshot["run_rngs"].AsObject().Remove("Shuffle"); break;
                    case "state": snapshot["player_rngs"]["Shops"].AsObject().Remove("state3"); break;
                    case "counter": snapshot["player_rngs"]["Rewards"]["counter"] = -1; break;
                    case "missing": record.AsObject().Remove("run_seed_snapshot"); break;
                }
                File.WriteAllText(primary, record.ToJsonString());
                var loaded = Load(saved);
                Check($"invalid snapshot {fault} cannot take ownership of the run",
                    !(bool)State("IsStitchedRun", loaded) && Get("OpeningSnapshot") == null);
            }
        }
        finally
        {
            State("OnSavedRunAbandoned");
            State("ClearDraft");
            Options("Resume");
            SetField(RunManager.Instance, "_startTime", 0L);
            SetField(RunManager.Instance, "<State>k__BackingField", null);
        }
    }
}
