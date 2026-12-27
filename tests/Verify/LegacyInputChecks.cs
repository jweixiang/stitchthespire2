using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using HarmonyLib;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

partial class Program
{
    static void LegacyInputChecks(Assembly mod, string dir)
    {
        const long time = 88053;
        string folder = Directory.CreateDirectory(Path.Combine(dir, "legacy-inputs")).FullName;
        string primary = Path.Combine(folder, "active_run1.json");
        string backup = Path.Combine(folder, "active_run1.backup.json");
        string history = Path.Combine(folder, "history_seeds1.json");
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var dataDir = AccessTools.Property(state, "DataDirectoryOverride");
        object Call(string type, string name, params object[] args) =>
            AccessTools.Method(mod.GetType("StitchtheSpire2." + type), name).Invoke(null, args);
        object State(string name, params object[] args) => Call("Core.StitchState", name, args);
        string Notice() => AccessTools.Property(state, "Notice").GetValue(null).ToString();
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

        // Match the fields written by each release independently of today's serializer.
        JsonObject Record(int patch, GameMode mode, bool blank = false)
        {
            var file = new JsonObject
            {
                ["schema"] = 1, ["mod_version"] = $"1.0.{patch}", ["game_version"] = "0.115.0",
                ["replay_trusted"] = true, ["run_seed"] = "1", ["start_time"] = time,
                ["act1"] = "1", ["act2"] = "19", ["act3"] = blank ? "" : "01"
            };
            if (patch >= 3)
            {
                file["fixed_first_act"] = false;
                file["reseeded_acts"] = 2;
            }
            if (patch >= 4)
            {
                file["inputs"] = new JsonArray(blank ? "" : "1", "i9", blank ? "" : "oI");
                file["results"] = new JsonArray("RunSeed", "Full", "Unplayed");
            }
            if (patch >= 5) file["game_mode"] = mode.ToString();
            return file;
        }

        bool HistoryMatches(SerializableRun save, string[] expected, bool blank)
        {
            File.Delete(history);
            State("RecordHistorySeeds", save);
            if (!File.Exists(history)) return false;
            var entry = ReadJson(history).GetProperty("entries").GetProperty(time.ToString());
            var inputs = entry.GetProperty("inputs").Deserialize<string[]>();
            string[] seeds = { "1", "19", blank ? "1" : "01" };
            if (expected == null ? inputs != null : inputs == null || !inputs.SequenceEqual(expected)) return false;
            for (int i = 0; i < seeds.Length; i++)
            {
                string seed = StringProp(entry, $"act{i + 1}");
                var tooltip = (string)Call("UI.RunHistorySeeds", "SeedTooltip", seed, inputs, i);
                string suffix = expected == null ? "" : "\nInput  " + (expected[i] == "" ? "Blank" : expected[i]);
                if (seed != seeds[i] || tooltip != seed + suffix) return false;
            }
            return true;
        }

        bool Upgraded(RunState loaded, string notice, string[] inputs, string third)
        {
            if (Notice() != notice || !(bool)State("IsStitchedRun", loaded) ||
                loaded.Rng.Seed != new RunRngSet("19").Seed || !File.Exists(backup) ||
                File.ReadAllText(primary) != File.ReadAllText(backup)) return false;
            var file = ReadJson(primary);
            return StringProp(file, "mod_version") == ExpectedModVersion && StringProp(file, "stream_policy") == "Reset" &&
                StringProp(file, "act3") == third && file.GetProperty("results")[2].GetString() == "Unplayed" &&
                file.GetProperty("inputs").Deserialize<string[]>().SequenceEqual(inputs);
        }

        try
        {
            dataDir.SetValue(null, folder);
            Call("Core.L10n", "SetLanguageOverrideForTest", "eng");
            SetField(RunManager.Instance, "_startTime", time);
            State("SetPanelExpanded", true);
            State("ClearDraft");
            State("SetDraftSeed", 1, "i9");
            State("SetDraftSeed", 2, "oI");
            string[] reconstructed = { null, "19", "01" };
            string[] seeds = { "1", "19", "01" };
            Check("previously upgraded history shows only the seed for each act",
                Enumerable.Range(0, seeds.Length).All(i =>
                    (string)Call("UI.RunHistorySeeds", "SeedTooltip", seeds[i], reconstructed, i) == seeds[i]));
            foreach (var mode in new[] { GameMode.Standard, GameMode.Dread })
            {
                var run = GeneratedRun("1", mode: mode);
                State("BeginRun", run);
                Enter(run, 1);
                var save = SaveSnapshot(run, time);
                if (mode == GameMode.Standard)
                {
                    var previous = Record(5, mode);
                    previous["inputs"] = JsonSerializer.SerializeToNode(reconstructed);
                    previous["results"][1] = "LegacyStitched";
                    State("OnSavedRunAbandoned");
                    File.WriteAllText(primary, previous.ToJsonString());
                    Check("a run already upgraded by 1.0.5 keeps reconstructed inputs out of history",
                        Upgraded(Load(save), "None", reconstructed, "01") && HistoryMatches(save, null, false));
                }
                for (int patch = mode == GameMode.Standard ? 0 : 5; patch <= 5; patch++)
                {
                    string label = $"1.0.{patch} {mode}";
                    foreach (bool blank in patch < 4 ? new[] { false } : new[] { false, true })
                    {
                        string third = blank ? "" : "01";
                        string[] expected = patch < 4 ? null : new[] { blank ? "" : "1", "i9", blank ? "" : "oI" };
                        string name = $"{label} with {(patch < 4 ? "unknown inputs" : blank ? "blanks" : "literal spelling")}";
                        State("OnSavedRunAbandoned");
                        File.WriteAllText(primary, Record(patch, mode, blank).ToJsonString());
                        Check($"{name} in menu history before upgrade", HistoryMatches(save, expected, blank));
                        bool upgraded = Upgraded(Load(save), "None", expected ?? reconstructed, third);
                        var loaded = Load(save);
                        Check($"{name} survives two loads",
                            upgraded && Upgraded(loaded, "None", expected ?? reconstructed, third));
                        Enter(loaded, 2);
                        Check($"{name} in history after Continue and Act 3",
                            loaded.Rng.Seed == new RunRngSet(blank ? "1" : third).Seed &&
                            HistoryMatches(SaveSnapshot(loaded, time), expected, blank));
                    }

                    var good = Record(patch, mode);
                    good["act3"] = "22";
                    string[] intact = { "1", "19", "22" };
                    if (patch >= 4) good["inputs"] = JsonSerializer.SerializeToNode(intact);
                    var faults = patch < 4 ? new[] { "missing act3" } : new[] { "missing act3", "changed act3", "null input" };
                    foreach (string fault in faults)
                    {
                        var damaged = good.DeepClone().AsObject();
                        if (fault == "missing act3") damaged.Remove("act3");
                        else if (fault == "changed act3") damaged["act3"] = "51";
                        else damaged["inputs"][2] = null;
                        State("OnSavedRunAbandoned");
                        string bad = damaged.ToJsonString();
                        File.WriteAllText(primary, bad);
                        Check($"{label} {fault} leaves the only copy untouched",
                            !(bool)State("IsStitchedRun", Load(save)) && Notice() == "Corrupt" &&
                            File.ReadAllText(primary) == bad && !File.Exists(backup));
                        if (patch < 4) continue;
                        File.WriteAllText(backup, good.ToJsonString());
                        Check($"{label} {fault} recovers before upgrade and loads again",
                            Upgraded(Load(save), "RecoveredCorrupt", intact, "22") &&
                            Upgraded(Load(save), "None", intact, "22"));
                    }
                }
            }
        }
        finally
        {
            State("OnSavedRunAbandoned");
            State("ClearDraft");
            dataDir.SetValue(null, dir);
            Call("Core.L10n", "SetLanguageOverrideForTest", (object)null);
            SetField(RunManager.Instance, "_startTime", 0L);
            SetField(RunManager.Instance, "<State>k__BackingField", null);
        }
    }
}
