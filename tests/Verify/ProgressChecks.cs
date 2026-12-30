using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

partial class Program
{
    static void ProgressChecks(Assembly mod, string dir)
    {
        const long time = 88901;
        string folder = Directory.CreateDirectory(Path.Combine(dir, "progress")).FullName;
        string primary = Path.Combine(folder, "active_run1.json");
        string backup = Path.Combine(folder, "active_run1.backup.json");
        string history = Path.Combine(folder, "history_seeds1.json");
        var manager = RunManager.Instance;
        var net = AccessTools.Property(typeof(RunManager), "NetService");
        object originalService = net.GetValue(manager);
        Type state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var data = AccessTools.Property(state, "DataDirectoryOverride");
        object State(string method, params object[] args) => AccessTools.Method(state, method).Invoke(null, args);
        void Hook(string type, string method, params object[] args) =>
            AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks." + type), method).Invoke(null, args);
        bool Active(RunState run) => (bool)State("IsStitchedRun", run);
        string Notice() => AccessTools.Property(state, "Notice").GetValue(null).ToString();
        void Enter(RunState run, int act)
        {
            Hook("ActTransitionHook", "BeforeSetAct", manager, act);
            SetField(run, "_currentActIndex", act);
        }
        RunState Start(string second = "i9", string third = "22", GameMode mode = GameMode.Standard)
        {
            State("SetDraftSeed", 1, second);
            State("SetDraftSeed", 2, third);
            var run = GeneratedRun("1", mode: mode);
            BeginTestRun(state, run);
            return run;
        }
        RunState Load(SerializableRun save)
        {
            State("OnProfileChanged", 1);
            var loaded = RunState.FromSerializable(save);
            SetField(manager, "<State>k__BackingField", loaded);
            Hook("SavedRunHook", "AfterSavedRunLoaded", save);
            return loaded;
        }
        static void VisitRoom(RunState run) => run.AppendToMapPointHistory(MegaCrit.Sts2.Core.Map.MapPointType.Monster,
            MegaCrit.Sts2.Core.Rooms.RoomType.Monster, null);
        SerializableRun SaveWithHistory(RunState run)
        {
            var save = SaveSnapshot(run, time);
            save.MapPointHistory = run.MapPointHistory.Select(act => act.ToList()).ToList();
            return save;
        }
        try
        {
            data.SetValue(null, folder);
            State("SetPanelExpanded", true);
            State("SetDraftSeed", 0, "1");
            SetField(manager, "_startTime", time);
            SetTestOptions(state, Enum.Parse(mod.GetType("StitchtheSpire2.Core.StreamPolicy"), "Resume"), false);
            foreach (string previous in new[] { "NetHostGameService", "NetClientGameService", "NetReplayGameService",
                "primary", "pending", "wrong backup" })
            {
                File.Delete(history);
                var run = Start();
                Enter(run, 1);
                var save = SaveSnapshot(run, time);
                State("OnProfileChanged", 1);
                SetField(manager, "<State>k__BackingField", null);
                string held = null;
                if (previous.StartsWith("Net"))
                {
                    var type = typeof(RunManager).Assembly.GetTypes().Single(t => t.Name == previous);
                    object service = RuntimeHelpers.GetUninitializedObject(type);
                    GC.SuppressFinalize(service);
                    net.SetValue(manager, service);
                    SetField(manager, "<State>k__BackingField", run);
                    Hook("RunHistoryHook", "AfterRunHistoryCreated", save);
                    Check($"live {previous} cannot write singleplayer history", !File.Exists(history));
                    SetField(manager, "<State>k__BackingField", null);
                    save.Players.Add(save.Players[0]);
                    Hook("RunHistoryHook", "AfterRunHistoryCreated", save);
                    Check($"menu refuses a multiplayer save after {previous}", !File.Exists(history));
                    save.Players.RemoveAt(1);
                }
                else
                {
                    held = primary;
                    if (previous == "pending")
                    {
                        held += ".pending";
                        File.WriteAllText(held, "{}");
                    }
                    if (previous == "wrong backup")
                    {
                        var other = JsonNode.Parse(File.ReadAllText(backup));
                        other["start_time"] = time - 1;
                        File.WriteAllText(backup, other.ToJsonString());
                    }
                }
                using (held == null ? null : File.Open(held, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    Hook("RunHistoryHook", "AfterRunHistoryCreated", save);
                    object[] args = [new ReadSaveResult<SerializableRun>(save), null];
                    Hook("SavedRunHook", "BeforeSavedRunAbandoned", args);
                    Hook("SavedRunHook", "AfterSavedRunAbandoned", args[1], true);
                }
                net.SetValue(manager, originalService);
                bool preserved = held != null;
                Check($"menu abandon after {previous} preserves a locked pair and uses only matching history",
                    File.Exists(primary) == preserved && File.Exists(backup) == preserved &&
                    (previous == "wrong backup" ? !File.Exists(history) :
                     File.Exists(history) && ReadJson(history).GetProperty("entries").GetProperty(time.ToString())
                        .GetProperty("inputs")[1].GetString() == "i9"));
            }

            File.Delete(history);
            var interrupted = Start();
            var opening = SaveSnapshot(interrupted, time);
            string originalPair = File.ReadAllText(primary);
            Enter(interrupted, 2);
            State("RecordHistorySeeds", SaveSnapshot(interrupted, time));
            bool stopped = !Active(interrupted) && Notice() == "UnexpectedAct";
            State("OnRunEnded", true, false, interrupted);
            Check("an unexpected act stops stitching without changing the last good save or history",
                stopped && !File.Exists(history) && File.ReadAllText(primary) == originalPair &&
                File.ReadAllText(backup) == originalPair && Active(Load(opening)));

            foreach (var mode in new[] { GameMode.Standard, GameMode.Dread })
            {
                var run = Start(mode: mode);
                Enter(run, 1);
                Enter(run, 2);
                var third = SaveSnapshot(run, time);
                string good = File.ReadAllText(backup);
                Check($"{mode} the Act 3 record keeps just one copy of the opening random streams",
                    good.Split("\"run_rngs\"").Length == 2);
                foreach (string fault in new[] { "past seed", "past input", "lost input", "shuffle", "order", "duplicate" })
                {
                    var record = JsonNode.Parse(good);
                    var snapshot = record["run_seed_snapshot"];
                    var order = snapshot["relic_order"]["Common"].AsArray();
                    var shuffle = snapshot["run_rngs"]["Shuffle"];
                    switch (fault)
                    {
                        case "past seed": record["act2"] = "29"; break;
                        case "past input": record["inputs"][1] = "29"; break;
                        case "lost input": record["inputs"][0] = null; break;
                        case "shuffle": shuffle["state1"] = shuffle["state1"].GetValue<ulong>() ^ (1UL << 35); break;
                        case "order":
                            var item = order[1];
                            order.RemoveAt(1);
                            order.Insert(0, item);
                            break;
                        case "duplicate": order.Insert(0, order[1].DeepClone()); break;
                    }
                    File.WriteAllText(primary, record.ToJsonString());
                    File.WriteAllText(backup, good);
                    run = Load(third);
                    Check($"{mode} {fault} recovers the exact original before synchronizing both copies",
                        Active(run) && Notice() == "RecoveredCorrupt" && File.ReadAllText(primary) == good &&
                        File.ReadAllText(backup) == good && Active(Load(third)) && Notice() == "None");
                }

                var early = JsonNode.Parse(good).AsObject();
                early["mod_version"] = "1.1.0";
                early.Remove("run_id");
                early.Remove("plan_checksum");
                early.Remove("progress_checksum");
                RemoveVisitFields(early);
                string original = early.ToJsonString();
                File.WriteAllText(backup, original);
                early["run_seed_snapshot"]["run_rngs"]["Shuffle"]["state1"] = 1UL;
                string damaged = early.ToJsonString();
                File.WriteAllText(primary, damaged);
                Check($"{mode} preserves both early 1.1 copies if their unsigned snapshots disagree",
                    !Active(Load(third)) && Notice() == "Corrupt" &&
                    File.ReadAllText(primary) == damaged && File.ReadAllText(backup) == original);
                File.WriteAllText(primary, original);
                run = Load(third);
                Check($"{mode} matching early 1.1 snapshots acquire a checksum on adoption",
                    Active(run) && ReadJson(primary).GetProperty("progress_checksum").GetString().Length == 64 &&
                    File.ReadAllText(primary) == File.ReadAllText(backup));

                // Only one copy was upgraded after an old first switch in Act 3.
                run = Start("1", "22", mode);
                Enter(run, 1);
                Enter(run, 2);
                var late = SaveSnapshot(run, time);
                string upgradedThird = File.ReadAllText(backup);
                var oldThird = JsonNode.Parse(upgradedThird);
                oldThird["run_seed_snapshot"] = JsonNode.Parse(good)["run_seed_snapshot"].DeepClone();
                File.WriteAllText(primary, oldThird.ToJsonString());
                string legacyThird = Record110(primary);
                File.WriteAllText(primary, legacyThird);
                File.WriteAllText(backup, legacyThird);
                bool firstLoad = Active(Load(late));
                File.WriteAllText(primary, legacyThird);
                Check($"{mode} a first switch in Act 3 survives a partially upgraded 1.1.0 pair",
                    firstLoad && Active(Load(late)) && Notice() == "None" && File.ReadAllText(primary) == File.ReadAllText(backup) &&
                    !ReadJson(primary).TryGetProperty("run_seed_snapshot", out _));

                foreach (string last in new[] { "", "1" })
                {
                    run = Start("19", last, mode);
                    VisitRoom(run);
                    run.Rng.Shuffle.NextInt();
                    var suspended = run.Rng.Shuffle.ToSerializable();
                    Enter(run, 1);
                    VisitRoom(run);
                    run.Rng.Shuffle.NextInt();
                    var savedSecond = SaveWithHistory(run);
                    Enter(run, 2);
                    var savedThird = SaveWithHistory(run);
                    savedSecond.SaveTime = savedThird.SaveTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    string record = File.ReadAllText(primary);
                    string expectedRelic = RelicFactory.PullNextRelicFromFront(run.Players[0], RelicRarity.Common).Id.ToString();

                    bool MatchesThird(RunState loaded) =>
                        Active(loaded) && State("ResultFor", 2).ToString() == (last == "" ? "RunSeed" : "Full") &&
                        loaded.Rng.Shuffle.ToSerializable() == suspended &&
                        loaded.Rng.Shuffle.NextInt() == new MegaCrit.Sts2.Core.Random.Rng(suspended).NextInt() &&
                        RelicFactory.PullNextRelicFromFront(loaded.Players[0], RelicRarity.Common).Id.ToString() == expectedRelic &&
                        File.ReadAllText(primary) == File.ReadAllText(backup);

                    var resumed = Load(savedSecond);
                    bool beforeEntry = Active(resumed) && State("ResultFor", 2).ToString() == "Unplayed" &&
                        File.ReadAllText(primary) == File.ReadAllText(backup);
                    Enter(resumed, 2);
                    Check($"{mode} 1/19/{last} Continue after an interrupted Act 3 entry preserves the next shuffle",
                        beforeEntry && MatchesThird(resumed));

                    File.WriteAllText(primary, record);
                    File.WriteAllText(backup, record);
                    Check($"{mode} 1/19/{last} Continue from the first Act 3 save keeps that same shuffle",
                        MatchesThird(Load(savedThird)));

                    if (last != "") continue;
                    string legacy = Record110(primary);
                    // The 1.1.0 checksum covered the snapshot but omitted the act outcomes.
                    var fallback = JsonNode.Parse(legacy);
                    fallback["results"][1] = "RelicFallback";
                    foreach (bool changedPrimary in new[] { false, true })
                    {
                        string main = changedPrimary ? fallback.ToJsonString() : legacy;
                        string copy = changedPrimary ? legacy : fallback.ToJsonString();
                        File.WriteAllText(primary, main);
                        File.WriteAllText(backup, copy);
                        Check($"{mode} a 1.1.0 checksum cannot resolve conflicting Act 2 results (changed primary {changedPrimary})",
                            !Active(Load(savedThird)) && Notice() == "Mismatch" &&
                            File.ReadAllText(primary) == main && File.ReadAllText(backup) == copy);
                    }
                    File.WriteAllText(primary, legacy);
                    File.WriteAllText(backup, legacy);
                    var upgraded = Load(savedSecond);
                    bool accepted = Active(upgraded);
                    upgraded = Load(savedSecond);
                    Enter(upgraded, 2);
                    Check($"{mode} a 1.1.0 Act 2 save survives two loads after an interrupted Act 3 entry",
                        accepted && MatchesThird(upgraded));
                }
            }
        }
        finally
        {
            net.SetValue(manager, originalService);
            State("OnProfileChanged", 1);
            State("ClearDraft");
            SetField(manager, "_startTime", 0L);
            SetField(manager, "<State>k__BackingField", null);
            data.SetValue(null, dir);
        }
    }
}
