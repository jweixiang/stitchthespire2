using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using HarmonyLib;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

partial class Program
{
    static void RecordRecoveryChecks(Assembly mod, string dir)
    {
        const long time = 88065;
        string folder = Directory.CreateDirectory(Path.Combine(dir, "record-recovery")).FullName;
        string primary = Path.Combine(folder, "active_run1.json");
        string backup = Path.Combine(folder, "active_run1.backup.json");
        string history = Path.Combine(folder, "history_seeds1.json");
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var dataDir = AccessTools.Property(state, "DataDirectoryOverride");
        object Call(string type, string method, params object[] args) =>
            AccessTools.Method(mod.GetType("StitchtheSpire2." + type), method).Invoke(null, args);
        object State(string name, params object[] args) => Call("Core.StitchState", name, args);
        string Notice() => AccessTools.Property(state, "Notice").GetValue(null).ToString();
        bool Active(RunState run) => (bool)State("IsStitchedRun", run);
        void Enter(RunState run, int act)
        {
            Call("Hooks.ActTransitionHook", "BeforeSetAct", RunManager.Instance, act);
            SetField(run, "_currentActIndex", act);
        }
        RunState Load(SerializableRun save)
        {
            State("OnProfileChanged", 1);
            var loaded = RunState.FromSerializable(save);
            SetField(RunManager.Instance, "<State>k__BackingField", loaded);
            Call("Hooks.SavedRunHook", "AfterSavedRunLoaded", save);
            return loaded;
        }
        void Pair(string main, string copy)
        {
            File.WriteAllText(primary, main);
            if (copy == null) File.Delete(backup);
            else File.WriteAllText(backup, copy);
        }
        void MenuHistory(SerializableRun save)
        {
            File.Delete(history);
            State("OnProfileChanged", 1);
            SetField(RunManager.Instance, "<State>k__BackingField", null);
            State("RecordHistorySeeds", save);
        }
        JsonElement Entry() => ReadJson(history).GetProperty("entries").GetProperty(time.ToString());
        try
        {
            dataDir.SetValue(null, folder);
            State("SetPanelExpanded", true);
            State("SetDraftSeed", 0, "1");
            State("SetDraftSeed", 1, "i9");
            State("SetDraftSeed", 2, "22");
            SetField(RunManager.Instance, "_startTime", time);
            foreach (var mode in new[] { GameMode.Standard, GameMode.Dread })
            foreach (string policy in new[] { "Resume", "Continue", "Reset" })
            {
                string label = $"{mode} {policy}";
                State("SetOptions", Enum.Parse(mod.GetType("StitchtheSpire2.Core.StreamPolicy"), policy), false);
                var run = GeneratedRun("1", mode: mode);
                State("BeginRun", run);
                var first = SaveSnapshot(run, time);
                string initial = File.ReadAllText(primary);
                Enter(run, 1);
                var second = SaveSnapshot(run, time);
                string earlier = File.ReadAllText(primary);
                Enter(run, 2);
                var third = SaveSnapshot(run, time);
                string latest = File.ReadAllText(primary);

                Pair(earlier, latest);
                MenuHistory(third);
                Check($"{label} menu history uses the copy covering the saved act without changing either file",
                    File.Exists(history) && Entry().GetProperty("results")[2].GetString() == "Full" &&
                    File.ReadAllText(primary) == earlier && File.ReadAllText(backup) == latest);
                var loaded = Load(third);
                Check($"{label} a stale primary recovers the saved third act and its streams",
                    Active(loaded) && Notice() == "RecoveredCorrupt" && loaded.Rng.Seed == new RunRngSet("22").Seed &&
                    File.ReadAllText(primary) == latest && File.ReadAllText(backup) == latest);

                foreach (var (save, field, expected) in new[] { (first, "act2", "19"), (second, "act3", "22") })
                {
                    var changed = JsonNode.Parse(latest);
                    changed[field] = "51";
                    string damaged = changed.ToJsonString();
                    Pair(damaged, null);
                    Check($"{label} rejects an inconsistent {field} ahead of the save without a backup",
                        !Active(Load(save)) && Notice() == "Corrupt" && !File.Exists(backup) &&
                        File.ReadAllText(primary) == damaged);
                    Pair(damaged, latest);
                    MenuHistory(save);
                    Check($"{label} menu history caps {field} at the saved progress and keeps the original seed",
                        File.Exists(history) && StringProp(Entry(), field) == expected &&
                        Entry().GetProperty("results")[save.CurrentActIndex + 1].GetString() == "Unplayed");
                    loaded = Load(save);
                    bool recovered = Active(loaded) && Notice() == "RecoveredCorrupt" &&
                        StringProp(ReadJson(backup), field) == expected && File.ReadAllText(primary) == File.ReadAllText(backup);
                    loaded = Load(save);
                    Enter(loaded, save.CurrentActIndex + 1);
                    Check($"{label} recovered {field} survives a second load and uses the intended seed",
                        recovered && Active(loaded) && Notice() == "None" && loaded.Rng.Seed == new RunRngSet(expected).Seed);
                }

                // The initial write predates the room replay self-check. Losing
                // the later staged write must not turn a failed check into a pass.
                var failed = JsonNode.Parse(initial);
                failed["replay_trusted"] = false;
                Pair(initial, failed.ToJsonString());
                File.WriteAllText(primary + ".pending", "{");
                loaded = Load(first);
                bool keptFailure = Active(loaded) && Notice() == "RecoveredCorrupt" &&
                    !ReadJson(backup).GetProperty("replay_trusted").GetBoolean() &&
                    File.ReadAllText(primary) == File.ReadAllText(backup);
                Enter(loaded, 1);
                Check($"{label} a truncated pending file cannot reverse a failed replay check",
                    keptFailure && State("ResultFor", 1).ToString() == "MapOnly" && loaded.Rng.Seed == new RunRngSet("1").Seed);

                if (policy != "Resume") continue;
                foreach (string conflict in new[] { "mode", "time", "settings", "spelling", "player", "version" })
                {
                    var other = JsonNode.Parse(latest);
                    switch (conflict)
                    {
                        case "mode": other["game_mode"] = mode == GameMode.Standard ? "Dread" : "Standard"; break;
                        case "time": other["start_time"] = time + 1; break;
                        case "settings": other["avoid_repeat_ancients"] = true; break;
                        case "spelling": other["inputs"][1] = "19"; break;
                        case "player": other["results"][2] = "MapOnly"; other["reseeded_acts"] = 2; break;
                        case "version": other["mod_version"] = "1.2.0"; break;
                    }
                    string edited = other.ToJsonString();
                    Pair(earlier, edited);
                    MenuHistory(third);
                    Check($"{label} conflicting backup ({conflict}) cannot claim the missing transition",
                        !File.Exists(history) && !Active(Load(third)) && Notice() == "Mismatch" &&
                        File.ReadAllText(primary) == earlier && File.ReadAllText(backup) == edited);
                }
            }
        }
        finally
        {
            State("OnSavedRunAbandoned");
            State("ClearDraft");
            dataDir.SetValue(null, dir);
            SetField(RunManager.Instance, "_startTime", 0L);
            SetField(RunManager.Instance, "<State>k__BackingField", null);
        }
    }
}
