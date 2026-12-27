using System.Reflection;
using System.Text.Json;
using HarmonyLib;
using MegaCrit.Sts2.Core.Runs;

partial class Program
{
    static void OrphanStageChecks(Assembly mod, string dir)
    {
        if (!OperatingSystem.IsWindows()) return;

        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var dataDir = AccessTools.Property(state, "DataDirectoryOverride");
        var profile = AccessTools.Property(state, "ProfileIdOverride");
        object State(string name, params object[] args) => AccessTools.Method(state, name).Invoke(null, args);
        string Folder(string name) => Directory.CreateDirectory(Path.Combine(dir, "orphans", name)).FullName;
        static FileStream Hold(string path, FileShare share = FileShare.Read) =>
            new(path, FileMode.Open, FileAccess.Read, share);
        static bool Gone(params string[] paths) => SpinWait.SpinUntil(() => !paths.Any(File.Exists), 4000);
        void Begin(long time)
        {
            SetField(RunManager.Instance, "_startTime", time);
            State("SetPanelExpanded", true);
            State("SetDraftSeed", 0, "1");
            State("SetDraftSeed", 1, "19");
            State("SetDraftSeed", 2, "22");
            State("BeginRun", FakeRun("1", true));
        }

        const string main = "active_run1.json", copy = "active_run1.backup.json";
        const string third = ".pending.0000000000000003";
        string source = Folder("source"), restart = Folder("restart"), direct = Folder("direct");
        string primary = Path.Combine(source, main), backup = Path.Combine(source, copy);
        string live = Path.Combine(restart, "active_run2.json");
        string history = Path.Combine(restart, "history_seeds1.json");
        try
        {
            dataDir.SetValue(null, source);
            State("OnProfileChanged", 1);
            Begin(88041);
            using (var reader = Hold(primary))
            using (var other = Hold(backup))
            {
                State("RefreshActiveRecord");
                using var first = Hold(primary + ".pending");
                using var firstBackup = Hold(backup + ".pending");
                State("RefreshActiveRecord");
                using var next = Hold(primary + ".pending.next");
                using var nextBackup = Hold(backup + ".pending.next");
                Begin(88042);
                State("RecordHistorySeeds", FakeSaveRun("1", 88042));
                File.Copy(Path.Combine(source, "history_seeds1.json"), history);

                // Keep a recoverable update in another profile, but lose its backup.
                File.Copy(primary, live);
                File.SetLastWriteTimeUtc(live, File.GetLastWriteTimeUtc(primary));
                File.Copy(primary + third, live + third);
                File.Copy(backup + ".pending.next", Path.Combine(restart, "active_run2.backup.json.pending.next"));

                State("OnSavedRunAbandoned");
                reader.Dispose();
                other.Dispose();
                Check("abandon deletes both targets while the older stages are held", Gone(primary, backup));

                // Capture the interrupted cleanup under paths unknown to the retry queue.
                foreach (string path in new[] { primary, backup })
                {
                    foreach (string suffix in new[] { ".pending", ".pending.next", third })
                        File.Copy(path + suffix, Path.Combine(restart, Path.GetFileName(path) + suffix));
                    File.Copy(path + ".pending", Path.Combine(direct, Path.GetFileName(path) + ".pending"));
                }
            }

            string[] keep = {
                "settings.json.pending", "history_seeds2.json.pending.next", "active_run.json.pending",
                "active_run0.json.pending", "active_run01.json.pending", "active_run2147483648.json.pending",
                "active_run1.extra.json.pending", main + ".pending.notes", main + ".pending.next.tmp",
                main + ".pending.3", main + ".pending.0000000000000002", main + ".pending.00000000000000003",
                main + ".pending.9223372036854775808"
            };
            foreach (string file in keep) File.WriteAllText(Path.Combine(restart, file), "keep");
            string record = File.ReadAllText(live), update = File.ReadAllText(live + third);
            string entries = File.ReadAllText(history);
            dataDir.SetValue(null, restart);
            string held = Path.Combine(restart, main + ".pending");
            using (Hold(held, FileShare.None))
            using (Hold(live, FileShare.None))
            {
                State("LoadPersisted");
                Check("startup clears every abandoned backup stage before Continue",
                    Gone(Path.Combine(restart, copy + ".pending"), Path.Combine(restart, copy + ".pending.next"),
                        Path.Combine(restart, copy + third)));
                Check("startup also clears a lone backup stage in another profile",
                    Gone(Path.Combine(restart, "active_run2.backup.json.pending.next")));
            }
            Check("startup retries an exclusively locked orphan without another game action",
                Gone(held, held + ".next", Path.Combine(restart, main + third)) &&
                !File.Exists(Path.Combine(restart, main)) && !File.Exists(Path.Combine(restart, copy)));
            Check("orphan cleanup leaves other data and unrecognized names alone",
                keep.All(file => File.ReadAllText(Path.Combine(restart, file)) == "keep"));
            Check("abandon history survives cleanup exactly once",
                File.ReadAllText(history) == entries && ReadJson(history).GetProperty("entries")
                    .EnumerateObject().Single().Name == "88042");
            Check("a locked primary protects its valid pending update",
                File.ReadAllText(live) == record && File.ReadAllText(live + third) == update);
            profile.SetValue(null, 2);
            State("OnProfileChanged", 2);
            State("AdoptFromSave", FakeSaveRun("1", 88042));
            Check("Continue can still commit the other profile's pending run",
                !File.Exists(live + third) && ReadJson(live).GetProperty("start_time").GetInt64() == 88042);

            dataDir.SetValue(null, direct);
            profile.SetValue(null, 1);
            State("OnProfileChanged", 1);
            string target = Path.Combine(direct, main), mirror = Path.Combine(direct, copy);
            using (Hold(target + ".pending", FileShare.None))
            {
                State("AdoptFromSave", FakeSaveRun("1", 88041));
                Check("a direct load skips abandoned stages even if startup did not run",
                    !File.Exists(target) && !File.Exists(mirror) && Gone(mirror + ".pending"));
                Begin(88043);
            }
            Check("a cleanup retry cannot remove the replacement run",
                Gone(target + ".pending") && ReadJson(target).GetProperty("start_time").GetInt64() == 88043 &&
                File.ReadAllText(target) == File.ReadAllText(mirror));

            // A second writer can add a stage or reuse an existing slot while
            // cleanup of a committed run is still blocked by the first slot.
            static string Stage(string path, string content)
            {
                var file = new FileInfo(path);
                return JsonSerializer.Serialize(new
                {
                    LastWrite = file.LastWriteTimeUtc.Ticks, file.Length,
                    Original = File.ReadAllText(path), Content = content
                });
            }
            var store = mod.GetType("StitchtheSpire2.Core.SeedFileStore");
            var gate = AccessTools.Field(store, "Gate").GetValue(null);
            var waiting = (System.Collections.IDictionary)AccessTools.Field(store, "Waiting").GetValue(null);
            bool Queued(string path)
            {
                lock (gate) return waiting.Contains(path);
            }
            string stale = Stage(target, File.ReadAllText(target));
            Begin(88044);
            string following = File.ReadAllText(target);
            foreach (bool overwrite in new[] { false, true })
            {
                string folder = Folder(overwrite ? "overwrite-slot" : "add-slot");
                string path = Path.Combine(folder, main), first = path + ".pending", next = first + ".next";
                dataDir.SetValue(null, folder);
                State("OnProfileChanged", 1);
                File.WriteAllText(first, stale);
                if (overwrite)
                {
                    File.WriteAllText(next, stale);
                    File.SetLastWriteTimeUtc(next, DateTime.UtcNow.AddMinutes(-1));
                }
                string incoming;
                bool blocked;
                using (Hold(first, FileShare.None))
                {
                    State("LoadPersisted");
                    Begin(88043);
                    incoming = Stage(path, following);
                    blocked = Queued(path) && (!overwrite ||
                        (File.Exists(next) && File.ReadAllText(next) == stale && stale.Length == incoming.Length));
                    File.WriteAllText(next, incoming);
                }
                bool preserved = SpinWait.SpinUntil(() => !Queued(path), 4000) &&
                    File.Exists(next) && File.ReadAllText(next) == incoming;
                State("OnProfileChanged", 1);
                State("AdoptFromSave", FakeSaveRun("1", 88044));
                Check($"cleanup preserves another writer's {(overwrite ? "rewritten" : "new")} .pending.next for Continue",
                    blocked && preserved && !File.Exists(next) &&
                    ReadJson(path).GetProperty("start_time").GetInt64() == 88044);
            }
        }
        finally
        {
            profile.SetValue(null, 1);
            State("OnProfileChanged", 1);
            State("ClearDraft");
            dataDir.SetValue(null, dir);
            SetField(RunManager.Instance, "_startTime", 0L);
        }
    }
}
