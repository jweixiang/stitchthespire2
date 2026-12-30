using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using HarmonyLib;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Managers;
using MegaCrit.Sts2.Core.Saves.Test;

partial class Program
{
    static void RecordIdentityChecks(Assembly mod, string dir, MockGodotFileIo gameFiles)
    {
        const long time = 88007;
        string primary = Path.Combine(dir, "active_run1.json");
        string backup = Path.Combine(dir, "active_run1.backup.json");
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        object State(string method, params object[] args) => AccessTools.Method(state, method).Invoke(null, args);
        string Notice() => AccessTools.Property(state, "Notice").GetValue(null).ToString();
        RunState Reload(SerializableRun save)
        {
            State("OnProfileChanged", 1);
            SetField(RunManager.Instance, "_startTime", save.StartTime);
            var loaded = RunState.FromSerializable(save);
            SetField(RunManager.Instance, "<State>k__BackingField", loaded);
            AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks.SavedRunHook"), "AfterSavedRunLoaded")
                .Invoke(null, new object[] { save });
            return loaded;
        }
        bool Load(SerializableRun save) => (bool)State("IsStitchedRun", Reload(save));
        void CheckRemainingSave()
        {
            var manager = RunManager.Instance;
            bool ended = manager.HasRunEnded, abandoned = manager.IsAbandoned;
            var end = mod.GetType("StitchtheSpire2.Hooks.RunEndHook");
            var menu = mod.GetType("StitchtheSpire2.Hooks.SavedRunHook");
            var saves = SaveManager.Instance;
            string path = RunSaveManager.GetRunSavePath(1, "current_run.save");
            try
            {
                foreach (string action in new[] { "victory", "in-run abandon", "menu abandon" })
                foreach (string suffix in action == "in-run abandon" ? new[] { "", ".backup", null } : new[] { "", ".backup" })
                {
                    State("SetDraftSeed", 1, "19");
                    var run = GeneratedRun("1");
                    BeginTestRun(state, run);
                    var save = SaveSnapshot(run, time);
                    string expected = File.ReadAllText(primary);
                    var writing = suffix == null ? new TaskCompletionSource() : null;
                    SetField(saves, "<CurrentRunSaveTask>k__BackingField", writing?.Task);
                    if (writing == null)
                    {
                        gameFiles.WriteFile(path + suffix, "{}");
                        gameFiles.UndeletablePaths.Add(path + suffix);
                    }
                    if (action == "menu abandon")
                    {
                        State("OnProfileChanged", 1);
                        SetField(manager, "<State>k__BackingField", null);
                        object[] args = [new ReadSaveResult<SerializableRun>(save), null];
                        AccessTools.Method(menu, "BeforeSavedRunAbandoned").Invoke(null, args);
                        saves.DeleteCurrentRun();
                        AccessTools.Method(menu, "AfterSavedRunAbandoned").Invoke(null, [args[1], true]);
                    }
                    else
                    {
                        SetField(manager, "<HasRunEnded>k__BackingField", false);
                        SetField(manager, "<IsAbandoned>k__BackingField", action == "in-run abandon");
                        object[] args = [manager, null];
                        AccessTools.Method(end, "BeforeEnded").Invoke(null, args);
                        SetField(manager, "<HasRunEnded>k__BackingField", true);
                        saves.DeleteCurrentRun();
                        AccessTools.Method(end, "AfterEnded").Invoke(null, [manager, action == "victory", args[1], true]);
                    }
                    if (writing != null)
                    {
                        gameFiles.WriteFile(path, "{}");
                        writing.SetResult();
                    }
                    Check(writing != null ? "in-run abandon preserves both records when the game finishes saving later" :
                        $"{action} preserves both records while current_run.save{suffix} survives deletion",
                        saves.HasRunSave && !(bool)State("IsStitchedRun", run) &&
                        File.Exists(primary) && File.Exists(backup) && File.ReadAllText(primary) == expected &&
                        File.ReadAllText(backup) == expected && Load(save));
                    gameFiles.UndeletablePaths.Clear();
                    saves.DeleteCurrentRun();
                }
            }
            finally
            {
                gameFiles.UndeletablePaths.Clear();
                saves.DeleteCurrentRun();
                SetField(manager, "<HasRunEnded>k__BackingField", ended);
                SetField(saves, "<CurrentRunSaveTask>k__BackingField", null);
                SetField(manager, "<IsAbandoned>k__BackingField", abandoned);
            }
        }
        void CheckEndOwnership()
        {
            var manager = RunManager.Instance;
            bool ended = manager.HasRunEnded;
            var hook = mod.GetType("StitchtheSpire2.Hooks.RunEndHook");
            try
            {
                State("SetDraftSeed", 1, "19");
                foreach (string action in new[] { "skipped", "duplicate", "unconfirmed", "replaced", "victory" })
                {
                    var current = GeneratedRun("1");
                    BeginTestRun(state, current);
                    SetField(manager, "<HasRunEnded>k__BackingField", action == "duplicate");
                    object[] args = [manager, null];
                    AccessTools.Method(hook, "BeforeEnded").Invoke(null, args);
                    if (action == "replaced")
                    {
                        current = GeneratedRun("1");
                        BeginTestRun(state, current);
                    }
                    string expected = File.ReadAllText(primary);
                    SetField(manager, "<HasRunEnded>k__BackingField", action != "unconfirmed");
                    AccessTools.Method(hook, "AfterEnded").Invoke(null, [manager, true, args[1], action != "skipped"]);
                    bool active = (bool)State("IsStitchedRun", current);
                    bool won = action == "victory";
                    Check($"only the original confirmed victory can remove the selected run ({action})",
                        active != won &&
                        (won ? !File.Exists(primary) && !File.Exists(backup) :
                            File.Exists(primary) && File.ReadAllText(primary) == expected &&
                            File.Exists(backup) && File.ReadAllText(backup) == expected));
                }
            }
            finally { SetField(manager, "<HasRunEnded>k__BackingField", ended); }
        }
        void Enter(RunState run, int index)
        {
            AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks.ActTransitionHook"), "BeforeSetAct")
                .Invoke(null, new object[] { RunManager.Instance, index });
            SetField(run, "_currentActIndex", index);
        }
        void CheckTruncatedBackup(string policy, string second)
        {
            string label = $"{policy} 1/{second}/22";
            State("SetPreferredPolicy", Enum.Parse(mod.GetType("StitchtheSpire2.Core.StreamPolicy"), policy));
            State("SetDraftSeed", 1, second);
            State("SetDraftSeed", 2, "22");
            var run = GeneratedRun("1");
            BeginTestRun(state, run);
            Enter(run, 1);
            var saved = SaveSnapshot(run, time);
            string intact = File.ReadAllText(primary);
            File.WriteAllText(backup, "{");
            run = Reload(saved);
            Check($"{label} Act 2 reload repairs a truncated backup without a suspended snapshot",
                (bool)State("IsStitchedRun", run) && Notice() == "None" &&
                AccessTools.Property(state, "OpeningSnapshot").GetValue(null) == null &&
                File.ReadAllText(primary) == intact && File.ReadAllText(backup) == intact, Notice());

            Enter(run, 2);
            Check($"{label} both records advance to Act 3 after repair",
                Notice() == "None" && ReadJson(primary).GetProperty("results")[2].GetString() == "Full" &&
                File.ReadAllText(backup) == File.ReadAllText(primary), Notice());
            run = Reload(SaveSnapshot(run, time));
            Check($"{label} Act 3 reload keeps the stitched run on seed 22",
                (bool)State("IsStitchedRun", run) && Notice() == "None" &&
                run.Rng.Seed == new RunRngSet("22").Seed, Notice());
        }

        try
        {
            SetField(RunManager.Instance, "_startTime", time);
            State("SetPanelExpanded", true);
            State("ClearDraft");
            var preferred = AccessTools.Property(state, "PreferredPolicy").GetValue(null);
            CheckTruncatedBackup("Reset", "19");
            CheckTruncatedBackup("Continue", "19");
            CheckTruncatedBackup("Resume", "1");
            State("SetPreferredPolicy", preferred);

            string current = File.ReadAllText(primary);
            File.WriteAllText(backup, "{");
            State("RefreshActiveRecord");
            Check("a refresh preserves a backup truncated after the last load",
                Notice() == "WriteFailed" && File.ReadAllText(primary) == current && File.ReadAllText(backup) == "{");
            CheckEndOwnership();
            CheckRemainingSave();

            State("SetDraftSeed", 1, "19");
            State("SetDraftSeed", 2, "22");
            var run = GeneratedRun("1");
            BeginTestRun(state, run);
            var saved = SaveSnapshot(run, time);
            State("OnRunEnded", false, false, run);
            string good = File.ReadAllText(backup);

            File.SetLastWriteTimeUtc(primary, DateTime.UnixEpoch);
            File.SetLastWriteTimeUtc(backup, DateTime.UnixEpoch);
            Check("Continue preserves both modification times when the pair is current",
                Load(saved) && Notice() == "None" && File.GetLastWriteTimeUtc(primary) == DateTime.UnixEpoch &&
                File.GetLastWriteTimeUtc(backup) == DateTime.UnixEpoch);

            BeginTestRun(state, run);
            string other = File.ReadAllText(primary);
            State("OnRunEnded", false, false, run);
            Check("each start gets an independent ID even for an identical plan and timestamp",
                Guid.TryParse((string)JsonNode.Parse(good)["run_id"], out var firstId) &&
                firstId != ReadJson(primary).GetProperty("run_id").GetGuid());
            void CheckMenuRefusal(string label, string a, string b)
            {
                string history = Path.Combine(dir, "history_seeds1.json");
                File.Delete(history);
                State("OnProfileChanged", 1);
                SetField(RunManager.Instance, "<State>k__BackingField", null);
                object[] args = [new ReadSaveResult<SerializableRun>(saved), null];
                var hook = mod.GetType("StitchtheSpire2.Hooks.SavedRunHook");
                AccessTools.Method(hook, "BeforeSavedRunAbandoned").Invoke(null, args);
                State("RecordHistorySeeds", saved);
                AccessTools.Method(hook, "AfterSavedRunAbandoned").Invoke(null, [args[1], true]);
                Check(label, !File.Exists(history) && File.Exists(primary) && File.ReadAllText(primary) == a &&
                    File.Exists(backup) && File.ReadAllText(backup) == b);
            }

            File.WriteAllText(primary, good);
            File.WriteAllText(backup, other);
            Check("Continue refuses different IDs even for an identical plan and timestamp",
                !Load(saved) && Notice() == "Mismatch" &&
                File.ReadAllText(primary) == good && File.ReadAllText(backup) == other);
            CheckMenuRefusal("menu abandon refuses different IDs even for an identical plan and timestamp", good, other);

            foreach (bool damagedPrimary in new[] { true, false })
            foreach (bool truncated in new[] { true, false })
            {
                string source = damagedPrimary ? good : other;
                var damaged = JsonNode.Parse(source);
                damaged["progress_checksum"] = "broken";
                string broken = truncated ? source[..^1] : damaged.ToJsonString();
                string a = damagedPrimary ? broken : good;
                string b = damagedPrimary ? other : broken;
                File.WriteAllText(primary, a);
                File.WriteAllText(backup, b);
                string label = $"{(truncated ? "truncated" : "checksum-damaged")} {(damagedPrimary ? "primary" : "backup")}";
                Check($"a {label} keeps its independent run ID",
                    Load(saved) == !damagedPrimary && Notice() == (damagedPrimary ? "Corrupt" : "WriteFailed") &&
                    File.ReadAllText(primary) == a && File.ReadAllText(backup) == b);
            }

            void CheckBackup(string label, string damaged, bool preserve)
            {
                File.WriteAllText(primary, good);
                File.WriteAllText(backup, damaged);
                Check(label, Load(saved) && Notice() == (preserve ? "WriteFailed" : "None") &&
                    File.ReadAllText(primary) == good && File.ReadAllText(backup) == (preserve ? damaged : good),
                    Notice());
            }
            CheckBackup("a truncated backup from the same start can be repaired", good[..^1], false);
            string CutAfterId(string text)
            {
                string id = JsonNode.Parse(text)["run_id"].GetValue<string>();
                return text[..(text.IndexOf(id, StringComparison.Ordinal) + id.Length)];
            }
            string cut = CutAfterId(other);
            CheckBackup("a foreign GUID missing only its closing quote protects the backup", cut, true);
            CheckBackup("a matching GUID missing its closing quote allows repair", CutAfterId(good), false);
            CheckBackup("a nested unterminated GUID cannot identify a run", "{\"child\":" + cut, false);
            string CutAfterPlan(string text) => "{\"plan_checksum\":" +
                JsonNode.Parse(text)["plan_checksum"].ToJsonString() + ",";
            CheckBackup("a different complete plan protects a backup truncated before its ID", CutAfterPlan(other), true);
            CheckBackup("the same plan permits repair of a backup truncated before its ID", CutAfterPlan(good), false);
            CheckBackup("a nested plan cannot claim a truncated backup", "{\"child\":" + CutAfterPlan(other), false);
            File.WriteAllText(primary, CutAfterPlan(other));
            File.WriteAllText(backup, good);
            Check("an intact foreign plan protects a primary truncated before its ID",
                !Load(saved) && File.ReadAllText(primary) == CutAfterPlan(other) && File.ReadAllText(backup) == good);
            File.WriteAllText(primary, cut);
            File.WriteAllText(backup, good);
            Check("a foreign GUID missing only its closing quote protects the primary",
                !Load(saved) && File.ReadAllText(primary) == cut && File.ReadAllText(backup) == good);
            CheckBackup("a nested run ID cannot claim a truncated backup", "{\"nested\":" + other, false);
            CheckBackup("a partial start time cannot identify a different run", "{\"start_time\":88", false);
            CheckBackup("a complete start time protects a truncated backup", "{\"start_time\":88,", true);
            CheckBackup("a different seed protects a truncated backup", "{\"run_seed\":\"2\"", true);
            CheckBackup("a different mode protects a truncated backup", "{\"game_mode\":\"Dread\"", true);
            foreach (string field in new[] { "\"schema\":2", "\"game_version\":\"0.114.9\"", "\"mod_version\":\"1.2.0\"" })
            {
                string torn = "{" + field + ",";
                CheckBackup($"an incompatible {field} protects a truncated backup", torn, true);
                File.WriteAllText(primary, torn);
                File.WriteAllText(backup, good);
                Check($"an incompatible {field} protects a truncated primary",
                    !Load(saved) && File.ReadAllText(primary) == torn && File.ReadAllText(backup) == good);
            }
            foreach (bool differentAct in new[] { false, true })
            {
                File.WriteAllText(primary, good);
                File.WriteAllText(backup, good);
                State("OnProfileChanged", 1);
                var currentRun = RunState.FromSerializable(saved);
                if (differentAct) SetField(currentRun, "_currentActIndex", 1);
                SetField(RunManager.Instance, "_startTime", differentAct ? time : time + 1);
                SetField(RunManager.Instance, "<State>k__BackingField", currentRun);
                State("AdoptFromSave", saved);
                Check($"the selected save cannot bind to a loaded run with a different {(differentAct ? "act" : "start time")}",
                    !(bool)State("IsStitchedRun", currentRun) && Notice() == "Mismatch" &&
                    File.ReadAllText(primary) == good && File.ReadAllText(backup) == good);
            }
            foreach (var (key, value) in new (string, string)[]
            {
                ("run_id", JsonNode.Parse(other)["run_id"].ToJsonString()),
                (@"ru\u006e_id", JsonNode.Parse(other)["run_id"].ToJsonString()),
                ("plan_checksum", JsonNode.Parse(other)["plan_checksum"].ToJsonString()),
                ("run_seed", "\"2\""), ("start_time", "15"), ("game_mode", "\"Dread\""),
                ("mod_version", "\"1.2.0\""), ("schema", "4")
            })
            {
                // The last occurrence is the complete, otherwise valid record.
                string ambiguous = "{\"" + key + "\":" + value + "," + good[1..];
                CheckBackup($"a repeated {key} in the backup blocks a repair", ambiguous, true);
                File.WriteAllText(primary, ambiguous);
                File.WriteAllText(backup, good);
                Check($"Continue preserves both copies on a conflicting primary {key}",
                    !Load(saved) && File.ReadAllText(primary) == ambiguous && File.ReadAllText(backup) == good);

                CheckMenuRefusal($"a menu click cannot record or remove a run with a conflicting {key}", ambiguous, good);
            }
            foreach (string invalid in new[] { @"\uD800", @"\uDFFF" })
            {
                try
                {
                    string damaged = good.Replace(firstId.ToString(), invalid);
                    CheckBackup($"a run ID containing {invalid} can be repaired without escaping the load hook", damaged, false);
                    File.WriteAllText(primary, damaged);
                    Check($"a primary run ID containing {invalid} recovers from a matching backup",
                        Load(saved) && Notice() == "RecoveredCorrupt" && File.ReadAllText(primary) == good &&
                        File.ReadAllText(backup) == good);
                    File.WriteAllText(primary, damaged);
                    File.WriteAllText(backup, damaged);
                    Check($"two run IDs containing {invalid} leave no valid source for repair",
                        !Load(saved) && Notice() == "Corrupt" && File.ReadAllText(primary) == damaged &&
                        File.ReadAllText(backup) == damaged);
                    CheckBackup($"an unreadable run seed containing {invalid} can be repaired from the primary",
                        "{\"run_seed\":\"" + invalid + "\"}", false);
                    CheckBackup($"a run ID containing {invalid} cannot hide a later conflicting seed",
                        "{\"run_id\":\"" + invalid + "\",\"run_seed\":\"2\"", true);
                }
                catch (TargetInvocationException ex) when (ex.InnerException is InvalidOperationException)
                {
                    Check($"an invalid surrogate {invalid} stays inside the file reader", false, ex.InnerException.Message);
                }
            }

            foreach (string version in new[] { null, "unknown", "1.1.0" })
            {
                var stripped = JsonNode.Parse(good).AsObject();
                if (version == null) stripped.Remove("mod_version");
                else stripped["mod_version"] = version;
                stripped.Remove("plan_checksum");
                stripped.Remove("progress_checksum");
                stripped["avoid_repeat_ancients"] = !(bool)stripped["avoid_repeat_ancients"];
                File.WriteAllText(primary, stripped.ToJsonString());
                File.Delete(backup);
                Check($"a current run ID still requires both checksums with {version ?? "missing"} version",
                    !Load(saved) && Notice() == "Corrupt" && !File.Exists(backup));
                File.WriteAllText(backup, good);
                Check($"a checked backup replaces unsigned options with {version ?? "missing"} version",
                    Load(saved) && Notice() == "RecoveredCorrupt" && File.ReadAllText(primary) == good &&
                    File.ReadAllText(backup) == good);
            }

            State("SetDraftSeed", 1, "22");
            var foreign = GeneratedRun("1");
            BeginTestRun(state, foreign);
            var transplanted = JsonNode.Parse(File.ReadAllText(primary));
            State("OnRunEnded", false, false, foreign);
            State("SetDraftSeed", 1, "19");
            var originalHeader = JsonNode.Parse(good);
            transplanted["run_id"] = originalHeader["run_id"].DeepClone();
            transplanted["plan_checksum"] = originalHeader["plan_checksum"].DeepClone();
            string splice = transplanted.ToJsonString();
            File.WriteAllText(primary, splice);
            File.Delete(backup);
            Check("an intact progress block from another run cannot borrow the first run's header",
                (string)transplanted["act2"] == "22" && (string)originalHeader["act2"] == "19" &&
                !Load(saved) && Notice() == "Corrupt" && File.ReadAllText(primary) == splice && !File.Exists(backup));
            File.WriteAllText(backup, good);
            Check("a transplanted progress block cannot replace the original backup",
                Load(saved) && Notice() == "RecoveredCorrupt" &&
                File.ReadAllText(primary) == good && File.ReadAllText(backup) == good);

            // Build the pre-ID checksums independently of the mod's helpers.
            var original = JsonNode.Parse(good).AsObject();
            original.Remove("run_id");
            string unsignedId = original.ToJsonString();
            File.WriteAllText(primary, unsignedId);
            File.Delete(backup);
            Check("a run ID cannot disappear from a checked plan",
                !Load(saved) && Notice() == "Corrupt" && File.ReadAllText(primary) == unsignedId);
            original["plan_checksum"] = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                RunSeed = "1", StartTime = time, Mode = saved.GameMode, Policy = (string)original["stream_policy"],
                AvoidRepeatAncients = (bool)original["avoid_repeat_ancients"], FixedFirstAct = (bool)original["fixed_first_act"]
            })));
            original["progress_checksum"] = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                Act2 = original["act2"], Act3 = original["act3"], Inputs = original["inputs"], Results = original["results"],
                ReseededActs = original["reseeded_acts"], ReplayTrusted = original["replay_trusted"],
                Snapshot = (object)null, Visit = (object)null, BeforeBacktrack = (object)null, EarlierVisits = (object)null,
                SupersededProgress = (object)null, OlderProgress = (object)null
            })));
            string preId = original.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(primary, preId);
            Check("a valid pre-ID 1.1.1 plan still loads, repairs its backup and preserves its checksum",
                Load(saved) && Notice() == "None" && File.ReadAllText(primary) == preId &&
                File.Exists(backup) && File.ReadAllText(backup) == preId);

            string oldPlan = Record110(primary);
            foreach (string legacyCopy in new[] { oldPlan, preId })
            foreach (var (damage, identified) in new[]
                { ("complete ID", good), ("truncated ID", CutAfterId(good)), ("plan missing its ID", unsignedId) })
            foreach (bool oldPrimary in new[] { true, false })
            {
                string a = oldPrimary ? legacyCopy : identified;
                string b = oldPrimary ? identified : legacyCopy;
                File.WriteAllText(primary, a);
                File.WriteAllText(backup, b);
                bool adopted = Load(saved);
                string versionName = legacyCopy == oldPlan ? "1.1.0" : "pre-ID";
                if (legacyCopy == preId && identified == good)
                    Check($"Continue refuses a checked pre-ID {(oldPrimary ? "primary" : "backup")} paired with an identified run",
                        !adopted && Notice() == "Mismatch", Notice());
                Check($"a {versionName} {(oldPrimary ? "primary" : "backup")} cannot replace a {damage}",
                    File.ReadAllText(primary) == a && File.ReadAllText(backup) == b, Notice());
            }
            var changedPlan = JsonNode.Parse(oldPlan).AsObject();
            changedPlan["avoid_repeat_ancients"] = !(bool)changedPlan["avoid_repeat_ancients"];
            foreach (bool oldPrimary in new[] { false, true })
            foreach (bool mixedIds in new[] { false, true })
            {
                string older = mixedIds ? oldPlan : changedPlan.ToJsonString();
                string newer = mixedIds ? good : preId;
                string left = oldPrimary ? older : newer;
                string right = oldPrimary ? newer : older;
                File.WriteAllText(primary, left);
                File.WriteAllText(backup, right);
                Check($"a 1.1.0 {(oldPrimary ? "primary" : "backup")} with a different {(mixedIds ? "run ID" : "plan")} stays intact",
                    !Load(saved) && Notice() is "Mismatch" or "Corrupt" &&
                    File.ReadAllText(primary) == left && File.ReadAllText(backup) == right);
            }

            foreach (string version in new[] { ExpectedModVersion, "1.1.2" })
            foreach (string field in new[] { "plan_checksum", "progress_checksum", "both" })
            foreach (bool missing in new[] { true, false })
            {
                var edited = JsonNode.Parse(good).AsObject();
                edited["mod_version"] = version;
                foreach (string key in new[] { "plan_checksum", "progress_checksum" })
                {
                    if (field != "both" && key != field) continue;
                    if (missing) edited.Remove(key);
                    else edited[key] = null;
                }
                string label = $"{version} {field} {(missing ? "missing" : "null")}";
                string damaged = edited.ToJsonString();
                File.WriteAllText(primary, damaged);
                File.Delete(backup);
                Check($"{label} cannot be upgraded as a legacy record",
                    !Load(saved) && Notice() == "Corrupt" &&
                    File.ReadAllText(primary) == damaged && !File.Exists(backup));
                File.WriteAllText(backup, good);
                Check($"{label} recovers from the checked backup",
                    Load(saved) && Notice() == "RecoveredCorrupt" &&
                    File.ReadAllText(primary) == good && File.ReadAllText(backup) == good);
            }

            // The original progress checksum protects the seed inputs and snapshot,
            // but a valid-looking option can also change how later acts play.
            foreach (string field in new[] { "stream_policy", "avoid_repeat_ancients", "fixed_first_act" })
            {
                var edited = JsonNode.Parse(good).AsObject();
                if (field == "stream_policy")
                    edited[field] = (string)edited[field] == "Reset" ? "Continue" : "Reset";
                else
                    edited[field] = !(bool)edited[field];
                string changed = edited.ToJsonString();
                File.WriteAllText(primary, changed);
                File.Delete(backup);
                Check($"a changed {field} without a backup is refused without rewriting it",
                    !Load(saved) && Notice() == "Corrupt" &&
                    File.ReadAllText(primary) == changed && !File.Exists(backup));
                File.WriteAllText(primary, changed);
                File.WriteAllText(backup, good);
                Check($"a changed {field} is restored from the intact backup",
                    Load(saved) && Notice() == "RecoveredCorrupt" &&
                    File.ReadAllText(primary) == good && File.ReadAllText(backup) == good);
            }

            var early = JsonNode.Parse(good).AsObject();
            early.Remove("mod_version");
            early["fixed_first_act"] = !(bool)early["fixed_first_act"];
            File.WriteAllText(primary, early.ToJsonString());
            File.WriteAllText(backup, good);
            Check("a missing version cannot bypass a present plan checksum",
                Load(saved) && Notice() == "RecoveredCorrupt" &&
                File.ReadAllText(primary) == good && File.ReadAllText(backup) == good);

            foreach (string version in new[] { null, "unknown" })
            {
                early = JsonNode.Parse(preId).AsObject();
                if (version == null) early.Remove("mod_version");
                else early["mod_version"] = version;
                early.Remove("plan_checksum");
                early.Remove("progress_checksum");
                File.WriteAllText(primary, early.ToJsonString());
                File.WriteAllText(backup, early.ToJsonString());
                Check($"matching unsigned copies with {version ?? "missing"} version still upgrade",
                    Load(saved) && Notice() == "None" &&
                    File.ReadAllText(primary) == preId && File.ReadAllText(backup) == preId);
            }

            early = JsonNode.Parse(preId).AsObject();
            early["mod_version"] = "1.1.0";
            early.Remove("plan_checksum");
            string progressOnly = early.ToJsonString();
            early["avoid_repeat_ancients"] = !(bool)early["avoid_repeat_ancients"];
            string otherPlan = early.ToJsonString();
            File.WriteAllText(primary, progressOnly);
            File.WriteAllText(backup, otherPlan);
            Check("the old progress checksum cannot decide between different 1.1.0 plans",
                !Load(saved) && Notice() == "Corrupt" &&
                File.ReadAllText(primary) == progressOnly && File.ReadAllText(backup) == otherPlan);
            File.WriteAllText(primary, progressOnly);
            File.WriteAllText(backup, progressOnly);
            CheckMenuRefusal("menu abandon requires the original 1.1.0 checksum format", progressOnly, progressOnly);
            Check("matching 1.1.0 records gain a plan checksum without changing the progress checksum",
                Load(saved) && Notice() == "None" && File.ReadAllText(primary) == preId &&
                File.ReadAllText(backup) == preId && StringProp(ReadJson(primary), "plan_checksum").Length == 64);

            early = JsonNode.Parse(progressOnly).AsObject();
            early.Remove("progress_checksum");
            early["stream_policy"] = "Reset";
            string reset = early.ToJsonString();
            early["stream_policy"] = "Continue";
            string continued = early.ToJsonString();
            File.WriteAllText(primary, reset);
            File.WriteAllText(backup, continued);
            Check("unsigned 1.1 records with conflicting policies stay untouched",
                !Load(saved) && Notice() == "Corrupt" &&
                File.ReadAllText(primary) == reset && File.ReadAllText(backup) == continued);
            File.WriteAllText(primary, continued);
            Check("matching unsigned 1.1 records still upgrade with the selected policy",
                Load(saved) && Notice() == "None" &&
                StringProp(ReadJson(primary), "stream_policy") == "Continue" &&
                File.ReadAllText(primary) == File.ReadAllText(backup));
            File.WriteAllText(backup, good);

            SetField(RunManager.Instance, "_startTime", time + 3600);
            State("SetPanelExpanded", false);
            var ordinary = GeneratedRun("1");
            Check("the new same-seed run starts unstitched", !BeginTestRun(state, ordinary));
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
            File.WriteAllText(backup, good);
            Check("a dated 1.0.0 primary cannot claim a new run's backup with the same start time",
                !Load(saved) && Notice() == "Mismatch" && File.ReadAllText(primary) == legacy.ToJsonString() &&
                File.ReadAllText(backup) == good);
            File.Delete(backup);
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
            BeginTestRun(state, dread);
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
            string dreadRecord = File.ReadAllText(primary);
            File.WriteAllText(backup, good);
            Check("a complete Standard backup cannot block a Dread primary with the same seed and start time",
                Load(dreadSave) && File.ReadAllText(primary) == dreadRecord && File.ReadAllText(backup) == good, Notice());
            File.WriteAllText(backup, dreadRecord);
            File.WriteAllText(primary, legacy.ToJsonString());
            Check("a legacy Standard primary blocks a matching Dread backup",
                !Load(dreadSave) && File.ReadAllText(primary) == legacy.ToJsonString());
        }
        finally
        {
            ClearTestRun(mod, dir);
            State("ClearDraft");
            State("SetPanelExpanded", true);
            SetField(RunManager.Instance, "_startTime", 0L);
            SetField(RunManager.Instance, "<State>k__BackingField", null);
        }
    }
}
