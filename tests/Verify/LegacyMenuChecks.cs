using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using HarmonyLib;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

partial class Program
{
    static string Record110(string primary, string secondInput = null)
    {
        var file = JsonNode.Parse(File.ReadAllText(primary)).AsObject();
        RemoveVisitFields(file);
        file["mod_version"] = "1.1.0";
        file.Remove("run_id");
        file.Remove("plan_checksum");
        if (secondInput != null) file["inputs"][1] = secondInput;
        var progress = new
        {
            Act2 = file["act2"], Act3 = file["act3"], Inputs = file["inputs"],
            Snapshot = file["run_seed_snapshot"], BeforeBacktrack = (object)null, SecondDeparture = (object)null
        };
        file["progress_checksum"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(progress)));
        return file.ToJsonString();
    }

    static RunState ContinueLegacyRun(Assembly mod, SerializableRun save)
    {
        AccessTools.Method(mod.GetType("StitchtheSpire2.Core.StitchState"), "OnProfileChanged").Invoke(null, [1]);
        var loaded = RunState.FromSerializable(save);
        SetField(RunManager.Instance, "<State>k__BackingField", loaded);
        AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks.SavedRunHook"), "AfterSavedRunLoaded")
            .Invoke(null, [save]);
        return loaded;
    }

    static SerializableRun UpgradeOneLegacyCopy(Assembly mod, string folder, string held,
        string record, SerializableRun save, bool advance)
    {
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var manager = RunManager.Instance;
        string primary = Path.Combine(folder, "active_run1.json");
        string backup = Path.Combine(folder, "active_run1.backup.json");
        string writable = held == primary ? backup : primary;
        File.WriteAllText(primary, record);
        File.WriteAllText(backup, record);
        var attributes = File.GetAttributes(held);
        try
        {
            File.SetAttributes(held, attributes | FileAttributes.ReadOnly);
            var loaded = ContinueLegacyRun(mod, save);
            if (advance)
            {
                AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks.ActTransitionHook"), "BeforeSetAct")
                    .Invoke(null, [manager, 2]);
                SetField(loaded, "_currentActIndex", 2);
            }
            var current = SaveSnapshot(loaded, save.StartTime);
            var updated = ReadJson(writable);
            string version = StringProp(ReadJson(held), "mod_version");
            Check($"Continue from {version} upgrades only {Path.GetFileName(writable)} in Act {current.CurrentActIndex + 1}",
                (bool)AccessTools.Method(state, "IsStitchedRun").Invoke(null, [loaded]) &&
                AccessTools.Property(state, "Notice").GetValue(null).ToString() == "WriteFailed" &&
                File.ReadAllText(held) == record && StringProp(updated, "mod_version") == ExpectedModVersion &&
                !updated.TryGetProperty("run_id", out _) && updated.TryGetProperty("plan_checksum", out _) &&
                updated.GetProperty("results")[2].GetString() == (advance ? "Full" : "Unplayed"));
            return current;
        }
        finally { File.SetAttributes(held, attributes); }
    }

    static void CheckUpgradedLegacyTransitions(Assembly mod, string folder,
        SerializableRun opening, string openingRecord, SerializableRun second, string secondRecord,
        Func<SerializableRun, SerializableRun, bool> matches)
    {
        if (!OperatingSystem.IsWindows()) return;
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var transition = AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks.ActTransitionHook"), "BeforeSetAct");
        string primary = Path.Combine(folder, "active_run1.json");
        string backup = Path.Combine(folder, "active_run1.backup.json");
        string version = JsonNode.Parse(openingRecord)["mod_version"].GetValue<string>();
        string Notice() => AccessTools.Property(state, "Notice").GetValue(null).ToString();
        foreach (string held in new[] { primary, backup })
        {
            string writable = held == primary ? backup : primary;
            string Advance(SerializableRun save, string record, int target, string unrelated = null)
            {
                string label = $"{version} upgraded in Act {save.CurrentActIndex + 1}, {Path.GetFileName(held)} read-only through Act {target + 1}";
                File.WriteAllText(primary, record);
                File.WriteAllText(backup, record);
                var run = ContinueLegacyRun(mod, save);
                string upgraded = File.ReadAllText(held);
                var initial = ReadJson(held);
                string start = StringProp(initial, "progress_checksum");
                Check(label + " starts with two upgraded copies", Notice() == "None" &&
                    upgraded == File.ReadAllText(writable) && StringProp(initial, "mod_version") == ExpectedModVersion &&
                    !initial.TryGetProperty("run_id", out _) && initial.TryGetProperty("plan_checksum", out _) &&
                    start is { Length: 64 });

                var attributes = File.GetAttributes(held);
                string previous = start;
                try
                {
                    File.SetAttributes(held, attributes | FileAttributes.ReadOnly);
                    for (int act = save.CurrentActIndex + 1; act <= target; act++)
                    {
                        transition.Invoke(null, [RunManager.Instance, act]);
                        SetField(run, "_currentActIndex", act);
                        var updated = ReadJson(writable);
                        Check(label + $" links Act {act + 1} to the previous progress", Notice() == "WriteFailed" &&
                            File.ReadAllText(held) == upgraded && !updated.TryGetProperty("run_id", out _) &&
                            updated.GetProperty("results")[act].GetString() == "Full" &&
                            StringProp(updated.GetProperty("before_backtrack"), "progress_checksum") == previous &&
                            (act - save.CurrentActIndex == 1 ||
                                StringProp(updated.GetProperty("earlier_visits")[0], "progress_checksum") == start));
                        previous = StringProp(updated, "progress_checksum");
                    }
                }
                finally { File.SetAttributes(held, attributes); }

                var current = SaveSnapshot(run, save.StartTime);
                if (target - save.CurrentActIndex == 2)
                    CheckLegacyMenuAbandon(mod, folder, current, label + " records history before restart",
                        () => matches(save, current), live: run);
                CheckLegacyMenuAbandon(mod, folder, current, label + " records history and keeps both copies",
                    () => matches(save, current));
                if (unrelated != null)
                {
                    File.WriteAllText(held, unrelated);
                    CheckLegacyMenuAbandon(mod, folder, current, label + " rejects an independent Act 2 upgrade");
                    File.WriteAllText(held, upgraded);
                }
                var resumed = ContinueLegacyRun(mod, current);
                Check(label + " restores the latest progress on Continue",
                    (bool)AccessTools.Method(state, "IsStitchedRun").Invoke(null, [resumed]) &&
                    resumed.Rng.Seed == new RunRngSet(StringProp(initial, $"act{target + 1}")).Seed &&
                    File.ReadAllText(primary) == File.ReadAllText(backup) &&
                    StringProp(ReadJson(primary), "progress_checksum") == previous);
                return upgraded;
            }

            string independentSecond = Advance(second, secondRecord, 2);
            Advance(opening, openingRecord, 1);
            Advance(opening, openingRecord, 2, independentSecond);
        }
    }

    static void CheckLegacyMenuAbandon(Assembly mod, string folder, SerializableRun save, string label,
        Func<bool> recorded = null, RunState live = null)
    {
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var hook = mod.GetType("StitchtheSpire2.Hooks.SavedRunHook");
        string primary = Path.Combine(folder, "active_run1.json");
        string backup = Path.Combine(folder, "active_run1.backup.json");
        string history = Path.Combine(folder, "history_seeds1.json");
        static (string, DateTime) Copy(string path) => File.Exists(path)
            ? (File.ReadAllText(path), File.GetLastWriteTimeUtc(path)) : default;
        var before = Copy(primary);
        var other = Copy(backup);
        File.Delete(history);
        if (live == null) AccessTools.Method(state, "OnProfileChanged").Invoke(null, [1]);
        SetField(RunManager.Instance, "<State>k__BackingField", null);
        bool IsActive() => (bool)AccessTools.Method(state, "IsStitchedRun").Invoke(null, [live]);
        bool wasActive = live != null && IsActive();
        object[] args = [new ReadSaveResult<SerializableRun>(save), null];
        AccessTools.Method(hook, "BeforeSavedRunAbandoned").Invoke(null, args);
        AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks.RunHistoryHook"), "AfterRunHistoryCreated")
            .Invoke(null, [save]);
        AccessTools.Method(hook, "AfterSavedRunAbandoned").Invoke(null, [args[1], true]);
        string notice = AccessTools.Property(state, "Notice").GetValue(null).ToString();
        bool matches = recorded == null ? !File.Exists(history) : notice == "None" && File.Exists(history) && recorded();
        Check(label, ReferenceEquals(args[1], save) && matches && Copy(primary) == before && Copy(backup) == other &&
            !Directory.EnumerateFiles(folder, "*.pending*").Any(), matches ? "" : $"history {File.Exists(history)}, notice {notice}");
        if (live != null) Check(label + " and releases the abandoned run", wasActive && !IsActive());
    }

    static void LegacyMenuChecks(Assembly mod, string dir)
    {
        const long time = 245010;
        var folder = Directory.CreateDirectory(Path.Combine(dir, "legacy-menu")).FullName;
        string primary = Path.Combine(folder, "active_run1.json");
        string backup = Path.Combine(folder, "active_run1.backup.json");
        string history = Path.Combine(folder, "history_seeds1.json");
        var manager = RunManager.Instance;
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var data = AccessTools.Property(state, "DataDirectoryOverride");
        void State(string method, params object[] args) => AccessTools.Method(state, method).Invoke(null, args);
        void Hook(string type, string method, params object[] args) =>
            AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks." + type), method).Invoke(null, args);

        try
        {
            data.SetValue(null, folder);
            State("SetPanelExpanded", true);
            State("SetDraftSeed", 0, "1");
            State("SetDraftSeed", 1, "i9");
            State("SetDraftSeed", 2, "22");
            SetField(manager, "_startTime", time);
            var run = GeneratedRun("1");
            BeginTestRun(state, run);
            var opening = SaveSnapshot(run, time);
            string openingRecord = Record110(primary);
            Hook("ActTransitionHook", "BeforeSetAct", manager, 1);
            SetField(run, "_currentActIndex", 1);
            var save = SaveSnapshot(run, time);
            string identified = File.ReadAllText(primary);
            string record = Record110(primary);
            string differentInput = Record110(primary, "19");

            string Change(string key, JsonNode value, string source = null)
            {
                var json = JsonNode.Parse(source ?? record);
                json[key] = value;
                return json.ToJsonString();
            }

            bool Matches(SerializableRun current)
            {
                var entry = ReadJson(history).GetProperty("entries").GetProperty(time.ToString());
                return HistorySeeds(state, time) is ["1", "19", "22"] &&
                    entry.GetProperty("inputs").Deserialize<string[]>() is ["1", "i9", "22"] &&
                    entry.GetProperty("results").Deserialize<string[]>().SequenceEqual(
                        new[] { "RunSeed", "Full", current.CurrentActIndex == 2 ? "Full" : "Unplayed" });
            }

            void Abandon(string label, string a, string b, bool recorded = false)
            {
                if (a == null) File.Delete(primary);
                else File.WriteAllText(primary, a);
                File.WriteAllText(backup, b);
                CheckLegacyMenuAbandon(mod, folder, save, "1.1.0 cold menu abandon " + label,
                    recorded ? () => Matches(save) : null);
            }

            Abandon("records Act 2 while quietly preserving both verified copies", record, record, true);
            Abandon("refuses a lone backup", null, record);
            string other = Change("start_time", time - 1);
            Abandon("rejects the same seeds from an older run", other, other);
            string broken = Change("progress_checksum", "broken");
            Abandon("preserves damaged copies", broken, broken);
            string differentOption = Change("avoid_repeat_ancients", !JsonNode.Parse(record)["avoid_repeat_ancients"].GetValue<bool>());
            Abandon("requires both copies to agree on the plan", record, differentOption);

            CheckUpgradedLegacyTransitions(mod, folder, opening, openingRecord, save, record,
                (_, current) => Matches(current));

            foreach (string held in OperatingSystem.IsWindows() ? new[] { primary, backup } : Array.Empty<string>())
            foreach (bool advance in new[] { false, true })
            {
                var current = UpgradeOneLegacyCopy(mod, folder, held, record, save, advance);
                string label = $"1.1.0 {Path.GetFileName(held)} after a partial upgrade in Act {current.CurrentActIndex + 1}";
                CheckLegacyMenuAbandon(mod, folder, current, label + " keeps both files and labels history",
                    () => Matches(current));
                if (advance) continue;

                foreach (var (reason, invalid) in new[] { ("different options", differentOption),
                    ("different input spelling", differentInput), ("an older run", other), ("a bad legacy checksum", broken) })
                {
                    File.WriteAllText(held, invalid);
                    CheckLegacyMenuAbandon(mod, folder, current, label + " rejects " + reason);
                }
                File.WriteAllText(held, record);
                string writable = held == primary ? backup : primary;
                string upgraded = File.ReadAllText(writable);
                foreach (var (reason, invalid) in new[]
                {
                    ("a changed upgrade timestamp", Change("start_time", time - 1, upgraded)),
                    ("a bad upgrade checksum", Change("progress_checksum", "broken", upgraded)),
                    ("an identified run with the same plan", identified)
                })
                {
                    File.WriteAllText(writable, invalid);
                    CheckLegacyMenuAbandon(mod, folder, current, label + " rejects " + reason);
                }
            }
        }
        finally
        {
            State("OnProfileChanged", 1);
            State("ClearDraft");
            data.SetValue(null, dir);
            SetField(manager, "_startTime", 0L);
            SetField(manager, "<State>k__BackingField", null);
        }
    }
}
