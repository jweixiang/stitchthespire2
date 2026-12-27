using System.Reflection;
using System.Text.Json.Nodes;
using HarmonyLib;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

partial class Program
{
    static void RecordIdentityChecks(Assembly mod, string dir)
    {
        const long time = 88007;
        string primary = Path.Combine(dir, "active_run1.json");
        string backup = Path.Combine(dir, "active_run1.backup.json");
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        object State(string method, params object[] args) => AccessTools.Method(state, method).Invoke(null, args);
        string Notice() => AccessTools.Property(state, "Notice").GetValue(null).ToString();
        bool Load(SerializableRun save)
        {
            State("OnProfileChanged", 1);
            SetField(RunManager.Instance, "_startTime", save.StartTime);
            var loaded = RunState.FromSerializable(save);
            SetField(RunManager.Instance, "<State>k__BackingField", loaded);
            State("AdoptFromSave", save);
            return (bool)State("IsStitchedRun", loaded);
        }

        try
        {
            SetField(RunManager.Instance, "_startTime", time);
            State("SetPanelExpanded", true);
            State("ClearDraft");
            State("SetDraftSeed", 1, "19");
            State("SetDraftSeed", 2, "22");
            var run = GeneratedRun("1");
            State("BeginRun", run);
            var saved = SaveSnapshot(run, time);
            State("OnRunEnded", false, false, run);
            string good = File.ReadAllText(backup);

            SetField(RunManager.Instance, "_startTime", time + 3600);
            State("SetPanelExpanded", false);
            var ordinary = GeneratedRun("1");
            Check("the new same-seed run starts unstitched", !(bool)State("BeginRun", ordinary));
            var later = SaveSnapshot(ordinary, time + 3600);
            foreach (bool missing in new[] { true, false })
            {
                string label = missing ? "missing" : "zero";
                var record = JsonNode.Parse(good).AsObject();
                if (missing) record.Remove("start_time");
                else record["start_time"] = 0L;
                string altered = record.ToJsonString();
                File.WriteAllText(primary, altered);
                Check($"a {label} start time cannot claim a later run after death",
                    !Load(later) && File.ReadAllText(primary) == altered && File.ReadAllText(backup) == good);
                Check($"a {label} start time recovers only from the matching dated backup",
                    Load(saved) && Notice() == "RecoveredCorrupt" && File.ReadAllText(primary) == good);
                File.Delete(primary);
                File.WriteAllText(backup, altered);
                Check($"a backup with a {label} start time cannot establish ownership",
                    !Load(saved) && !File.Exists(primary) && File.ReadAllText(backup) == altered);
                File.WriteAllText(backup, good);
            }

            var legacy = new JsonObject
            {
                ["schema"] = 1, ["mod_version"] = "1.0.0", ["game_version"] = "0.115.0",
                ["run_seed"] = "1", ["act1"] = "1", ["act2"] = "19", ["act3"] = "22"
            };
            File.WriteAllText(primary, legacy.ToJsonString());
            Check("an undated legacy record cannot claim a dated run", !Load(later));
            Check("an undated legacy record can still resume an undated Standard save",
                Load(SaveSnapshot(run, 0L)) && Notice() == "None");
            legacy["start_time"] = time;
            File.WriteAllText(primary, legacy.ToJsonString());
            Check("a dated 1.0.0 Standard record upgrades when the start time matches",
                Load(saved) && Notice() == "None" && StringProp(ReadJson(primary), "mod_version") == ExpectedModVersion);

            void Preserve(string label, Action<JsonObject> change, bool incompatible = false)
            {
                var record = JsonNode.Parse(good).AsObject();
                change(record);
                string edited = record.ToJsonString();
                File.WriteAllText(primary, edited);
                File.WriteAllText(backup, good);
                Check(label, !Load(saved) && (!incompatible || Notice() == "Incompatible") &&
                    File.ReadAllText(primary) == edited && File.ReadAllText(backup) == good, Notice());
            }

            Preserve("a future mod with an unknown mode cannot be overwritten", record =>
            {
                record["mod_version"] = "1.2.0";
                record["game_mode"] = "FutureMode";
            }, incompatible: true);
            Preserve("a future schema can change the run identity and snapshot formats", record =>
            {
                record["schema"] = 2;
                record.Remove("run_seed");
                record["start_time"] = new JsonObject();
                record["run_seed_snapshot"] = "FutureSnapshot";
            }, incompatible: true);
            Preserve("an unsupported game version is checked before the mode", record =>
            {
                record["game_version"] = "0.114.9";
                record["game_mode"] = "Unknown";
            }, incompatible: true);
            Preserve("a damaged Dread record still blocks a Standard backup", record =>
            {
                record["game_mode"] = "Dread";
                record["stream_policy"] = "Unknown";
            });
            Preserve("an invalid mask cannot hide a different start time", record =>
            {
                record["start_time"] = time + 1;
                record["reseeded_acts"] = -1;
            });
            Preserve("an unreadable mode cannot hide a different run seed", record =>
            {
                record["run_seed"] = "2";
                record["game_mode"] = "Unknown";
            });

            SetField(RunManager.Instance, "_startTime", time);
            State("SetPanelExpanded", true);
            var dread = GeneratedRun("1", mode: GameMode.Dread);
            State("BeginRun", dread);
            var dreadSave = SaveSnapshot(dread, time);
            foreach (var mode in new JsonNode[] { null, "Unknown", 999 })
            {
                var damaged = JsonNode.Parse(File.ReadAllText(backup)).AsObject();
                if (mode == null) damaged.Remove("game_mode");
                else damaged["game_mode"] = mode;
                File.WriteAllText(primary, damaged.ToJsonString());
                Check($"current game_mode={mode?.ToString() ?? "missing"} recovers from an exact Dread backup",
                    Load(dreadSave) && Notice() == "RecoveredCorrupt" &&
                    StringProp(ReadJson(primary), "game_mode") == "Dread");
            }
            File.WriteAllText(primary, legacy.ToJsonString());
            Check("a legacy Standard primary blocks a matching Dread backup",
                !Load(dreadSave) && File.ReadAllText(primary) == legacy.ToJsonString());
        }
        finally
        {
            State("OnSavedRunAbandoned");
            State("ClearDraft");
            State("SetPanelExpanded", true);
            SetField(RunManager.Instance, "_startTime", 0L);
            SetField(RunManager.Instance, "<State>k__BackingField", null);
        }
    }
}
