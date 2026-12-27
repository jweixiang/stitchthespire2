using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

partial class Program
{
    static void QueuedWriteChecks(Assembly mod, string dir)
    {
        if (!OperatingSystem.IsWindows()) return;

        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var dataDir = AccessTools.Property(state, "DataDirectoryOverride");
        var policy = mod.GetType("StitchtheSpire2.Core.StreamPolicy");
        string folder = Path.Combine(dir, "queued");
        string primary = Path.Combine(folder, "active_run1.json");
        string backup = Path.Combine(folder, "active_run1.backup.json");
        object State(string name, params object[] args) => AccessTools.Method(state, name).Invoke(null, args);
        string Notice() => AccessTools.Property(state, "Notice").GetValue(null).ToString();
        static FileStream Hold(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        static bool Clean(string path) => !Directory.EnumerateFiles(path, "*.pending*").Any();
        static bool Eventually(Func<bool> condition) => SpinWait.SpinUntil(condition, 4000);
        RunState Begin(long time)
        {
            SetField(RunManager.Instance, "_startTime", time);
            var run = GeneratedRun("1");
            State("BeginRun", run);
            return run;
        }
        void Enter(RunState run, int act)
        {
            AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks.ActTransitionHook"), "BeforeSetAct")
                .Invoke(null, new object[] { RunManager.Instance, act });
            SetField(run, "_currentActIndex", act);
        }
        RunState Load(SerializableRun saved)
        {
            State("OnProfileChanged", 1);
            var loaded = RunState.FromSerializable(saved);
            SetField(RunManager.Instance, "<State>k__BackingField", loaded);
            AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks.SavedRunHook"), "AfterSavedRunLoaded")
                .Invoke(null, new object[] { saved });
            return loaded;
        }
        // The queue has no entries for these paths, just as after a restart.
        string CopyRecords(string name, string source)
        {
            string copy = Directory.CreateDirectory(Path.Combine(folder, name)).FullName;
            foreach (string file in Directory.EnumerateFiles(source, "active_run1*.json*"))
            {
                if (file.EndsWith(".tmp")) continue;
                string target = Path.Combine(copy, Path.GetFileName(file));
                File.Copy(file, target);
                File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(file));
            }
            return copy;
        }

        dataDir.SetValue(null, folder);
        try
        {
            State("OnProfileChanged", 1);
            State("SetPanelExpanded", true);
            State("SetOptions", Enum.Parse(policy, "Resume"), false);
            State("SetDraftSeed", 0, "1");
            State("SetDraftSeed", 1, "19");
            State("SetDraftSeed", 2, "22");
            var run = Begin(88021);
            using (Hold(primary))
            using (Hold(backup))
            {
                Enter(run, 1);
                using (Hold(primary + ".pending"))
                using (Hold(backup + ".pending"))
                {
                    Enter(run, 2);
                    Check("locked records and staging files accept Act 3 without a write error", Notice() == "None");
                    var save = SaveSnapshot(run, 88021);
                    string restart = CopyRecords("continue", folder);
                    string changed = CopyRecords("external", folder);
                    string superseded = CopyRecords("superseded", folder);
                    var loaded = Load(save);
                    Check("Continue sees Act 3 before any reader closes",
                        (bool)State("IsStitchedRun", loaded) && loaded.Rng.Seed == new RunRngSet("22").Seed &&
                        State("ResultFor", 2).ToString() == "Full" && Notice() == "None");
                    dataDir.SetValue(null, restart);
                    loaded = Load(save);
                    Check("a restarted profile selects the newest staged act for both copies",
                        (bool)State("IsStitchedRun", loaded) && loaded.Rng.Seed == new RunRngSet("22").Seed &&
                        State("ResultFor", 2).ToString() == "Full" && Clean(restart));

                    dataDir.SetValue(null, superseded);
                    using (Hold(Path.Combine(superseded, Path.GetFileName(primary))))
                    {
                        // The first staging file is free again. A new deletion
                        // must still supersede the second file across restarts.
                        State("OnSavedRunAbandoned");
                        dataDir.SetValue(null, CopyRecords("second-restart", superseded));
                        Check("a deletion after restart supersedes both earlier stages on disk",
                            !(bool)State("IsStitchedRun", Load(save)));
                    }

                    dataDir.SetValue(null, changed);
                    string target = Path.Combine(changed, Path.GetFileName(primary));
                    DateTime stamp = File.GetLastWriteTimeUtc(target);
                    string future = File.ReadAllText(target).Replace(ExpectedModVersion, "1.2.0");
                    File.WriteAllText(target, future);
                    File.SetLastWriteTimeUtc(target, stamp);
                    Check("the newest stage respects same-length external edits with unchanged timestamps",
                        !(bool)State("IsStitchedRun", Load(save)) && Notice() == "Incompatible" &&
                        File.ReadAllText(target) == future);
                    dataDir.SetValue(null, folder);
                }
            }
            Check("both records advance to Act 3 after release without another save",
                Eventually(() => Clean(folder)) && File.ReadAllText(primary) == File.ReadAllText(backup) &&
                ReadJson(primary).GetProperty("results")[2].GetString() == "Full");

            run = Begin(88022);
            using (var reader = Hold(primary))
            {
                Enter(run, 1);
                using (Hold(primary + ".pending"))
                {
                    var save = SaveSnapshot(run, 88022);
                    State("OnSavedRunAbandoned");
                    string restart = CopyRecords("abandon", folder);
                    Check("abandon immediately hides the pending transition", !(bool)State("IsStitchedRun", Load(save)));
                    dataDir.SetValue(null, restart);
                    Check("a restarted profile finishes the queued deletion",
                        !(bool)State("IsStitchedRun", Load(save)) &&
                        Eventually(() => !Directory.EnumerateFiles(restart, "active_run1*").Any()));
                    dataDir.SetValue(null, folder);
                    reader.Dispose();
                    Check("abandon deletes the run even while the older staging file is held",
                        Eventually(() => !File.Exists(primary) && !File.Exists(backup)));
                }
            }
            Check("abandon clears both staged operations and leaves no run to resume",
                Eventually(() => Clean(folder)) && !File.Exists(primary) && !File.Exists(backup));

            // Capture the disk state *before* any reader closes. The copied
            // paths cannot see in-memory retries or a graceful shutdown.
            run = Begin(88023);
            string snapshot, deleted, rewritten;
            SerializableRun third, following;
            using (Hold(primary))
            using (Hold(backup))
            {
                State("RefreshActiveRecord");
                using var first = Hold(primary + ".pending");
                using var firstBackup = Hold(backup + ".pending");
                Enter(run, 1);
                using var next = Hold(primary + ".pending.next");
                using var nextBackup = Hold(backup + ".pending.next");
                Enter(run, 2);
                third = SaveSnapshot(run, 88023);
                snapshot = CopyRecords("all-held", folder);
                Check("all six locked files still allow a durable Act 3 update", Notice() == "None");

                string Extra(string path) => Directory.EnumerateFiles(folder, Path.GetFileName(path) + ".pending.*")
                    .SingleOrDefault(f => long.TryParse(Path.GetExtension(f).AsSpan(1), out _));
                string extra = Extra(primary), extraBackup = Extra(backup);
                Check("both locked copies have a newer stage on disk", extra != null && extraBackup != null);
                using (extra == null ? null : Hold(extra))
                using (extraBackup == null ? null : Hold(extraBackup))
                {
                    State("OnSavedRunAbandoned");
                    deleted = CopyRecords("abandoned-all-held", folder);
                    Check("abandon persists even with both additional stages held", Notice() == "None");
                }
                // The first staging slot is free now. Reusing it would let
                // the newer deletion hide the next run after a restart.
                first.Dispose();
                firstBackup.Dispose();
                var newer = Begin(88024);
                following = SaveSnapshot(newer, 88024);
                rewritten = CopyRecords("next-run", folder);
            }
            Check("the delayed deletion cannot remove the following run after release",
                Eventually(() => Clean(folder)) && ReadJson(primary).GetProperty("start_time").GetInt64() == 88024 &&
                File.ReadAllText(primary) == File.ReadAllText(backup));

            string edited = CopyRecords("edited-all-held", snapshot);
            string targetFile = Path.Combine(edited, Path.GetFileName(primary));
            var originalTime = File.GetLastWriteTimeUtc(targetFile);
            string incompatible = File.ReadAllText(targetFile).Replace(ExpectedModVersion, "1.2.0");
            File.WriteAllText(targetFile, incompatible);
            File.SetLastWriteTimeUtc(targetFile, originalTime);
            dataDir.SetValue(null, edited);
            Check("numbered stages respect an external replacement with unchanged length and timestamp",
                !(bool)State("IsStitchedRun", Load(third)) && Notice() == "Incompatible" &&
                File.ReadAllText(targetFile) == incompatible);

            dataDir.SetValue(null, snapshot);
            string main = Path.Combine(snapshot, Path.GetFileName(primary));
            string copy = Path.Combine(snapshot, Path.GetFileName(backup));
            File.SetLastWriteTimeUtc(main + ".pending", DateTime.UtcNow.AddMinutes(1));
            File.Delete(copy + ".pending.next");
            string unrelated = main + ".pending.notes";
            File.WriteAllText(unrelated, "keep");
            var recovered = Load(third);
            Check("restart orders by slot even when an older stage is newer by time or missing",
                (bool)State("IsStitchedRun", recovered) && Notice() == "None" &&
                recovered.Rng.Seed == new RunRngSet("22").Seed && State("ResultFor", 2).ToString() == "Full" &&
                File.ReadAllText(main) == File.ReadAllText(copy));
            Check("cleanup keeps unrelated files with the same prefix",
                File.Exists(unrelated) && File.ReadAllText(unrelated) == "keep" &&
                Directory.EnumerateFiles(snapshot, "*.pending*").Count() == 1);

            dataDir.SetValue(null, deleted);
            Check("restart after abandonment cannot revive any of the staged acts",
                !(bool)State("IsStitchedRun", Load(third)) &&
                Eventually(() => !Directory.EnumerateFiles(deleted, "active_run1*").Any()) &&
                !(bool)State("IsStitchedRun", Load(third)));
            dataDir.SetValue(null, rewritten);
            Check("restart after a newer run ignores the superseded deletion",
                (bool)State("IsStitchedRun", Load(following)) && Notice() == "None" && Clean(rewritten) &&
                ReadJson(Path.Combine(rewritten, Path.GetFileName(primary))).GetProperty("start_time").GetInt64() == 88024);
        }
        finally
        {
            dataDir.SetValue(null, folder);
            State("OnSavedRunAbandoned");
            State("ClearDraft");
            State("OnProfileChanged", 1);
            dataDir.SetValue(null, dir);
            SetField(RunManager.Instance, "_startTime", 0L);
            SetField(RunManager.Instance, "<State>k__BackingField", null);
        }
    }
}
