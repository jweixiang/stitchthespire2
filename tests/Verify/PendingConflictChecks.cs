using System.Reflection;
using System.Text.Json.Nodes;
using HarmonyLib;
using MegaCrit.Sts2.Core.Runs;

partial class Program
{
    static void PendingConflictChecks(Assembly mod, string dir)
    {
        if (!OperatingSystem.IsWindows()) return;

        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var dataDir = AccessTools.Property(state, "DataDirectoryOverride");
        var root = Directory.CreateDirectory(Path.Combine(dir, "pending-conflicts")).FullName;
        object State(string name, params object[] args) => AccessTools.Method(state, name).Invoke(null, args);
        string Notice() => AccessTools.Property(state, "Notice").GetValue(null).ToString();
        string Select(string name)
        {
            string target = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
            dataDir.SetValue(null, target);
            State("OnProfileChanged", 1);
            return target;
        }
        static FileStream Hold(string path, FileShare share = FileShare.None) =>
            new(path, FileMode.Open, FileAccess.Read, share);
        static bool Clean(string path) => SpinWait.SpinUntil(() =>
            !Directory.EnumerateFiles(path, "*.pending*").Any(), 4000);
        static void Copy(string path, string directory)
        {
            string target = Path.Combine(directory, Path.GetFileName(path));
            File.Copy(path, target);
            File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(path));
        }
        void Draft(long time, string third)
        {
            SetField(RunManager.Instance, "_startTime", time);
            State("SetPanelExpanded", true);
            State("SetDraftSeed", 0, "1");
            State("SetDraftSeed", 1, "19");
            State("SetDraftSeed", 2, third);
        }
        void Record(int i)
        {
            Draft(88030L + i, (20 + i).ToString());
            State("BeginRun", FakeRun("1", true));
            State("RecordHistorySeeds", FakeSaveRun("1", 88030L + i));
        }
        static bool Matches(string folder, int count)
        {
            if (!Clean(folder)) return false;
            var entries = ReadJson(Path.Combine(folder, "history_seeds1.json")).GetProperty("entries");
            return entries.EnumerateObject().Count() == count && Enumerable.Range(1, count).All(i =>
                entries.TryGetProperty((88030 + i).ToString(), out var entry) &&
                StringProp(entry, "act3") == (20 + i).ToString());
        }

        try
        {
            foreach (int depth in new[] { 1, 3 })
            {
                const string file = "history_seeds1.json";
                string source = Select($"source-{depth}");
                string history = Path.Combine(source, file);
                string restart = Directory.CreateDirectory(Path.Combine(root, $"restart-{depth}")).FullName;
                string copy = Directory.CreateDirectory(Path.Combine(root, $"copy-{depth}")).FullName;
                Record(1);
                using (Hold(history, FileShare.Read))
                {
                    Record(2);
                    if (depth == 3)
                    {
                        using var first = Hold(history + ".pending", FileShare.Read);
                        Record(3);
                        using var second = Hold(history + ".pending.next", FileShare.Read);
                        Record(4);
                    }
                    foreach (string path in Directory.EnumerateFiles(source, file + "*"))
                    {
                        if (path.EndsWith(".tmp")) continue;
                        Copy(path, restart);
                        Copy(path, copy);
                    }
                }
                Check($"the original history commits through stage {depth}", Matches(source, depth + 1));
                Select(restart);
                string latest = Path.Combine(restart, file + (depth == 1 ? ".pending" : ".pending.0000000000000003"));
                using (Hold(latest))
                {
                    Record(depth + 2);
                    Record(depth + 3);
                    // Recreate a second shutdown before the first reader closes.
                    foreach (string path in Directory.EnumerateFiles(restart, file + ".pending*"))
                    {
                        if (!path.EndsWith(".tmp") && !File.Exists(Path.Combine(copy, Path.GetFileName(path))))
                            Copy(path, copy);
                    }
                }
                Check($"unlocking stage {depth} commits both new entries exactly once without another save",
                    Matches(restart, depth + 3));
                Select(copy);
                object[] lookup = { 88030L + depth + 3, null };
                Check($"another restart recovers the writes behind locked stage {depth}",
                    (bool)State("TryGetHistorySeeds", lookup) && Matches(copy, depth + 3));
                Record(depth + 4);
                Check($"the next save keeps the entries recovered from stage {depth}", Matches(copy, depth + 4));
            }

            string active = Select("active");
            string primary = Path.Combine(active, "active_run1.json");
            string backup = Path.Combine(active, "active_run1.backup.json");
            Draft(88040, "22");
            var run = GeneratedRun("1");
            State("BeginRun", run);
            string original = File.ReadAllText(primary);
            DateTime stamp = File.GetLastWriteTimeUtc(primary);
            JsonNode pending;
            using (Hold(primary))
            {
                AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks.ActTransitionHook"), "BeforeSetAct")
                    .Invoke(null, new object[] { RunManager.Instance, 1 });
                SetField(run, "_currentActIndex", 1);
                pending = JsonNode.Parse(File.ReadAllText(primary + ".pending"));
                Check("an exclusive reader does not hide the last committed active record",
                    (string)pending["Original"] == original);
            }
            var save = SaveSnapshot(run, 88040);
            Check("the original queued transition commits after the exclusive lock closes", Clean(active));
            bool Load()
            {
                State("OnProfileChanged", 1);
                var loaded = RunState.FromSerializable(save);
                SetField(RunManager.Instance, "<State>k__BackingField", loaded);
                State("AdoptFromSave", save);
                return (bool)State("IsStitchedRun", loaded);
            }

            foreach (bool legacy in new[] { false, true })
            foreach (bool foreign in new[] { false, true })
            {
                string label = legacy ? "stage without original text" : "stage with original text";
                string folder = Select($"recover-{legacy}-{foreign}");
                string target = Path.Combine(folder, Path.GetFileName(primary));
                string external = foreign ? original.Replace(ExpectedModVersion, "1.2.0") : original;
                File.WriteAllText(target, external);
                File.SetLastWriteTimeUtc(target, stamp);
                pending["Original"] = legacy ? null : original;
                File.WriteAllText(target + ".pending", pending.ToJsonString());
                Copy(backup, folder);
                using (Hold(target))
                    Check($"{label} waits for a locked {(foreign ? "external" : "original")} primary despite a readable backup",
                        !Load() && Notice() == "Busy");
                if (foreign)
                {
                    Check($"{label} preserves an incompatible replacement with identical length and timestamp",
                        !Load() && Notice() == "Incompatible" && File.ReadAllText(target) == external);
                }
                else
                {
                    Check($"{label} recovers the queued transition once the original can be read",
                        Load() && Notice() == "None" && Clean(folder) &&
                        ReadJson(target).GetProperty("results")[1].GetString() == "Full");
                }
            }

            string older = Select("older-original");
            string pathWithStages = Path.Combine(older, Path.GetFileName(primary));
            string changed = original.Replace(ExpectedModVersion, "1.1.8");
            File.WriteAllText(pathWithStages, changed);
            File.SetLastWriteTimeUtc(pathWithStages, stamp);
            pending["Original"] = original;
            File.WriteAllText(pathWithStages + ".pending", pending.ToJsonString());
            pending["Original"] = null;
            File.WriteAllText(pathWithStages + ".pending.next", pending.ToJsonString());
            var store = mod.GetType("StitchtheSpire2.Core.SeedFileStore");
            Check("an earlier stage can identify a same-length edit even within a compatible patch release",
                (string)AccessTools.Method(store, "Read").Invoke(null, new object[] { pathWithStages, null }) == changed);
            using (Hold(pathWithStages))
            using (Hold(pathWithStages + ".pending.next"))
            {
                AccessTools.Method(store, "Write").Invoke(null,
                    new object[] { pathWithStages, (string)pending["Content"], null });
                Check("a new exclusive lock carries the older original forward across another restart",
                    StringProp(ReadJson(pathWithStages + ".pending.0000000000000003"), "Original") == original);
            }
            Check("the retry respects the earlier evidence after both readers release the files",
                Clean(older) && File.ReadAllText(pathWithStages) == changed);
        }
        finally
        {
            Select("active");
            State("OnSavedRunAbandoned");
            State("ClearDraft");
            dataDir.SetValue(null, dir);
            SetField(RunManager.Instance, "_startTime", 0L);
            SetField(RunManager.Instance, "<State>k__BackingField", null);
        }
    }
}
