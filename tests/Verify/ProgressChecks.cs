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
            State("BeginRun", run);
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
        try
        {
            data.SetValue(null, folder);
            State("SetPanelExpanded", true);
            State("SetDraftSeed", 0, "1");
            SetField(manager, "_startTime", time);
            State("SetOptions", Enum.Parse(mod.GetType("StitchtheSpire2.Core.StreamPolicy"), "Resume"), false);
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
                    Hook("SavedRunHook", "AfterSavedRunAbandoned");
                }
                net.SetValue(manager, originalService);
                bool removed = SpinWait.SpinUntil(() => !Directory.EnumerateFiles(folder, "active_run*").Any(), 4000);
                Check($"menu abandon after {previous} uses only matching history and clears both records",
                    removed && (previous == "wrong backup" ? !File.Exists(history) :
                    File.Exists(history) && ReadJson(history).GetProperty("entries").GetProperty(time.ToString())
                        .GetProperty("inputs")[1].GetString() == "i9"));
            }

            foreach (var mode in new[] { GameMode.Standard, GameMode.Dread })
            {
                var run = Start(mode: mode);
                Enter(run, 1);
                Enter(run, 2);
                var third = SaveSnapshot(run, time);
                string good = File.ReadAllText(backup);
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
                early.Remove("progress_checksum");
                early.Remove("second_departure");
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
                Enter(run, 1);
                var currentSecond = SaveSnapshot(run, time);
                string rewound = File.ReadAllText(primary);
                run = Load(third);
                Check($"{mode} interruption before the game's backward save retains Act 3",
                    Active(run) && run.Rng.Seed == new RunRngSet("22").Seed && State("ResultFor", 2).ToString() == "Full" &&
                    Active(Load(third)) && File.ReadAllText(primary) == File.ReadAllText(backup));
                File.WriteAllText(primary, rewound);
                File.WriteAllText(backup, rewound);
                run = Load(currentSecond);
                Check($"{mode} completing the backward save keeps Act 3 unplayed",
                    Active(run) && run.Rng.Seed == new RunRngSet("19").Seed && State("ResultFor", 2).ToString() == "Unplayed");

                run = Start("19", "", mode);
                run.Rng.Shuffle.NextInt();
                Enter(run, 1);
                run.Rng.Shuffle.NextInt();
                var second = SaveSnapshot(run, time);
                Enter(run, 2);
                int expected = run.Rng.Shuffle.NextInt();
                RelicFactory.PullNextRelicFromFront(run.Players[0], RelicRarity.Common);
                Enter(run, 1);
                run = Load(second);
                Enter(run, 2);
                Check($"{mode} an older Act 2 save restores its original suspended streams and relics",
                    Active(run) && run.Rng.Shuffle.NextInt() == expected);

                // Returning to B can reproduce the first visit's RNG states
                // exactly. A loaded Act 3 proves that earlier save is gone.
                foreach (var last in new[] { "", "1" })
                {
                    run = Start("19", last, mode);
                    run.Rng.Shuffle.NextInt();
                    Enter(run, 1);
                    run.Rng.Shuffle.NextInt();
                    Enter(run, 2);
                    run.Rng.Shuffle.NextInt();
                    run = Load(SaveSnapshot(run, time));
                    var thirdNow = run.Rng.Shuffle.ToSerializable();
                    Enter(run, 1);
                    run.Rng.Shuffle.NextInt();
                    run = Load(SaveSnapshot(run, time));
                    Enter(run, 2);
                    Check($"{mode} 1/19/{last} keeps the latest Act 3 streams after a confirmed reload and return",
                        Active(run) && run.Rng.Shuffle.NextInt() == new MegaCrit.Sts2.Core.Random.Rng(thirdNow).NextInt());
                }
            }
        }
        finally
        {
            net.SetValue(manager, originalService);
            State("OnSavedRunAbandoned");
            State("ClearDraft");
            SetField(manager, "_startTime", 0L);
            SetField(manager, "<State>k__BackingField", null);
            data.SetValue(null, dir);
        }
    }
}
