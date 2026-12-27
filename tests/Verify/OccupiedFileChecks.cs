using System.Reflection;
using System.Text.Json.Nodes;
using HarmonyLib;
using MegaCrit.Sts2.Core.Runs;

partial class Program
{
    static void OccupiedFileChecks(Assembly mod, string dir)
    {
        string folder = Path.Combine(dir, "occupied");
        string primary = Path.Combine(folder, "active_run1.json");
        string backup = Path.Combine(folder, "active_run1.backup.json");
        string draft = Path.Combine(folder, "run_seeds.json");
        string settings = Path.Combine(folder, "settings.json");
        string history = Path.Combine(folder, "history_seeds1.json");
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var dataDir = AccessTools.Property(state, "DataDirectoryOverride");
        var policy = mod.GetType("StitchtheSpire2.Core.StreamPolicy");
        object State(string name, params object[] args) => AccessTools.Method(state, name).Invoke(null, args);
        RunState Start(long time, string second = "19", string third = "22")
        {
            SetField(RunManager.Instance, "_startTime", time);
            State("SetDraftSeed", 1, second);
            State("SetDraftSeed", 2, third);
            var run = GeneratedRun("1", 10, mode: GameMode.Dread);
            State("BeginRun", run);
            return run;
        }
        void Enter(RunState run, int index)
        {
            AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks.ActTransitionHook"), "BeforeSetAct")
                .Invoke(null, new object[] { RunManager.Instance, index });
            SetField(run, "_currentActIndex", index);
        }

        // A PowerShell reader allows writes but blocks replacement on Windows.
        static FileStream Hold(string path, FileShare share = FileShare.ReadWrite) =>
            new(path, FileMode.Open, FileAccess.Read, share);
        static JsonNode Read(string path)
        {
            using var stream = Hold(path, FileShare.ReadWrite | FileShare.Delete);
            return JsonNode.Parse(stream);
        }
        static bool Eventually(Func<bool> ready)
        {
            long deadline = Environment.TickCount64 + 3000;
            do
            {
                // Leave time for replacement with no test reader on the target.
                Thread.Sleep(20);
                try { if (ready()) return true; }
                catch (IOException) { }
            } while (Environment.TickCount64 < deadline);
            return false;
        }
        bool BothUpdated(long time, string outcome)
        {
            var record = Read(primary);
            return (long)record["start_time"] == time && (string)record["results"][1] == "Full" &&
                (string)record["results"][2] == outcome && JsonNode.DeepEquals(record, Read(backup));
        }
        void CheckReload(string label, RunState run, long time, string outcome, string seed)
        {
            run.Rng.Shuffle.NextInt();
            run.Players[0].PlayerRng.Shops.NextInt();
            var saved = SaveSnapshot(run, time);
            State("OnProfileChanged", 1);
            var loaded = RunState.FromSerializable(saved);
            SetField(RunManager.Instance, "<State>k__BackingField", loaded);
            AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks.SavedRunHook"), "AfterSavedRunLoaded")
                .Invoke(null, new object[] { saved });
            Check($"{label} reload retains Act 3 and the next shuffle and shop draws",
                (bool)State("IsStitchedRun", loaded) && State("ResultFor", 2).ToString() == outcome &&
                loaded.CurrentActIndex == 2 && loaded.Rng.Seed == new RunRngSet(seed).Seed &&
                loaded.Rng.Shuffle.NextInt() == run.Rng.Shuffle.NextInt() &&
                loaded.Players[0].PlayerRng.Shops.NextInt() == run.Players[0].PlayerRng.Shops.NextInt());
        }

        dataDir.SetValue(null, folder);
        try
        {
            State("OnProfileChanged", 1);
            State("SetPanelExpanded", true);
            State("SetOptions", Enum.Parse(policy, "Resume"), false);
            State("ClearDraft");
            State("SetDraftSeed", 0, "1");
            var run = Start(88011, "1", "");
            Enter(run, 1);
            using (Hold(primary))
            {
                Enter(run, 2);
                Check("a Windows reader keeps the previous Act 2 record until the hook returns",
                    !OperatingSystem.IsWindows() || (string)Read(primary)["results"][2] == "Unplayed");
                Check("the unlocked backup receives Act 3 before the primary reader closes",
                    (string)Read(backup)["results"][2] == "RunSeed");
            }
            Check("Dread A10 1/1/blank updates both copies after the reader closes without another hook",
                Eventually(() => BothUpdated(88011, "RunSeed")));
            State("RecordHistorySeeds", SaveSnapshot(run, 88011));
            CheckReload("primary lock", run, 88011, "RunSeed", "1");

            run = Start(88012);
            Enter(run, 1);
            using (Hold(backup)) Enter(run, 2);
            Check("a locked backup catches up with the primary after release",
                Eventually(() => BothUpdated(88012, "Full")));
            using (Hold(history)) State("RecordHistorySeeds", SaveSnapshot(run, 88012));
            Check("history retries preserve earlier runs and add the latest Act 3",
                Eventually(() =>
                {
                    var entries = Read(history)["entries"];
                    return (string)entries["88011"]?["act3"] == "1" && (string)entries["88012"]?["act3"] == "22";
                }));
            CheckReload("backup lock", run, 88012, "Full", "22");

            run = Start(88013);
            using (Hold(primary, FileShare.None))
            {
                Enter(run, 1);
                Enter(run, 2);
            }
            Check("two transitions under one exclusive lock persist the latest act in both copies",
                Eventually(() => BothUpdated(88013, "Full")));

            using (Hold(history, FileShare.None))
            {
                State("RecordHistorySeeds", SaveSnapshot(run, 88013));
                run = Start(88015, "4", "2");
                State("RecordHistorySeeds", SaveSnapshot(run, 88015));
            }
            Check("two finished runs merge with the older history after an exclusive lock", Eventually(() =>
            {
                var entries = Read(history)["entries"];
                return entries.AsObject().Count == 4 && (string)entries["88011"]?["act3"] == "1" &&
                    (string)entries["88013"]?["act3"] == "22" && (string)entries["88015"]?["act3"] == "2";
            }));

            // Capture a second directory at the instant of a locked shutdown.
            // No queued writer in this process knows the copied paths.
            run = Start(88016);
            Enter(run, 1);
            string restart = Directory.CreateDirectory(Path.Combine(folder, "restart")).FullName;
            string[] files = { primary, backup };
            foreach (string path in files)
            {
                string copy = Path.Combine(restart, Path.GetFileName(path));
                File.Copy(path, copy);
                File.SetLastWriteTimeUtc(copy, File.GetLastWriteTimeUtc(path));
            }
            using (Hold(primary, FileShare.None))
            using (Hold(backup, FileShare.None))
            {
                Enter(run, 2);
                foreach (string path in files)
                {
                    string copy = Path.Combine(restart, Path.GetFileName(path));
                    if (File.Exists(path + ".pending")) File.Copy(path + ".pending", copy + ".pending");
                    else if (!OperatingSystem.IsWindows()) File.Copy(path, copy, true);
                }
                CheckReload("both copies still locked", run, 88016, "Full", "22");
            }
            Check("unlocking both copies commits the same transition and clears staged data",
                Eventually(() => BothUpdated(88016, "Full") && files.All(path => !File.Exists(path + ".pending"))));
            dataDir.SetValue(null, restart);
            CheckReload("restart from disk with no queued writer", run, 88016, "Full", "22");
            Check("successful Continue replaces both outdated files in the restarted profile",
                files.All(path => (string)Read(Path.Combine(restart, Path.GetFileName(path)))["results"][2] == "Full") &&
                !Directory.EnumerateFiles(restart, "*.pending").Any());
            dataDir.SetValue(null, folder);

            run = Start(88017);
            string future;
            using (Hold(primary))
            {
                Enter(run, 1);
                var changed = Read(primary);
                changed["mod_version"] = "1.2.0";
                changed["game_mode"] = "FutureMode";
                future = changed.ToJsonString();
                File.WriteAllText(primary, future);
            }
            Check("a newer external record cancels delayed replacement",
                Eventually(() => !File.Exists(primary + ".pending")) && File.ReadAllText(primary) == future);
            var saved = SaveSnapshot(run, 88017);
            State("OnProfileChanged", 1);
            using (Hold(primary, FileShare.None)) State("AdoptFromSave", saved);
            Check("an exclusive read lock never authorizes overwriting an incompatible primary from backup",
                !(bool)State("IsStitchedRun", run) && File.ReadAllText(primary) == future &&
                !File.Exists(primary + ".pending") &&
                AccessTools.Property(state, "Notice").GetValue(null).ToString() is "Busy" or "Incompatible");

            run = Start(88014);
            using (Hold(primary))
            {
                Enter(run, 1);
                State("OnSavedRunAbandoned");
            }
            bool Gone() => !File.Exists(primary) && !File.Exists(backup);
            Check("abandon removes both copies and cancels the queued transition",
                Eventually(Gone) && !SpinWait.SpinUntil(() => !Gone(), 500));

            using (Hold(draft))
            {
                State("SetDraftSeed", 2, "31");
                State("SetDraftSeed", 2, "32");
            }
            Check("the draft retries the last edit after release", Eventually(() => (string)Read(draft)["act3"] == "32"));
            State("PersistSettings");
            using (Hold(settings))
            {
                State("SetOptions", Enum.Parse(policy, "Reset"), true);
                State("PersistSettings");
            }
            Check("settings retry the selected policy and Ancient option after release", Eventually(() =>
            {
                var options = Read(settings);
                return (string)options["stream_policy"] == "Reset" && (bool)options["avoid_repeat_ancients"];
            }));
        }
        finally
        {
            State("OnSavedRunAbandoned");
            State("ClearDraft");
            State("SetOptions", Enum.Parse(policy, "Resume"), false);
            State("OnProfileChanged", 1);
            dataDir.SetValue(null, dir);
            SetField(RunManager.Instance, "_startTime", 0L);
            SetField(RunManager.Instance, "<State>k__BackingField", null);
        }
    }
}
