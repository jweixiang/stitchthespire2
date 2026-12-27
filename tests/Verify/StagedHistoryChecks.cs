using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Runs;

partial class Program
{
    static void StagedHistoryChecks(Assembly mod, string dir)
    {
        if (!OperatingSystem.IsWindows()) return;

        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var dataDir = AccessTools.Property(state, "DataDirectoryOverride");
        var profile = AccessTools.Property(state, "ProfileIdOverride");
        var policy = mod.GetType("StitchtheSpire2.Core.StreamPolicy");
        string folder = Path.Combine(dir, "staged-history");
        string restart = Directory.CreateDirectory(Path.Combine(folder, "restart")).FullName;
        string history = Path.Combine(folder, "history_seeds1.json");
        string other = Path.Combine(folder, "history_seeds2.json");
        string settings = Path.Combine(folder, "settings.json");
        object State(string name, params object[] args) => AccessTools.Method(state, name).Invoke(null, args);
        static FileStream Hold(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        static bool Clean(string path) => !Directory.EnumerateFiles(path, "*.pending*").Any();
        void Select(string path, int slot)
        {
            dataDir.SetValue(null, path);
            profile.SetValue(null, slot);
            State("OnProfileChanged", slot);
        }
        void Record(long time, string third)
        {
            SetField(RunManager.Instance, "_startTime", time);
            State("SetPanelExpanded", true);
            State("SetDraftSeed", 0, "1");
            State("SetDraftSeed", 1, "19");
            State("SetDraftSeed", 2, third);
            State("BeginRun", FakeRun("1", true));
            State("RecordHistorySeeds", FakeSaveRun("1", time));
        }
        bool HistoryMatches(params string[] thirds)
        {
            for (int i = 0; i < thirds.Length; i++)
            {
                object[] args = { 88031L + i, null };
                if (!(bool)State("TryGetHistorySeeds", args) ||
                    !((string[])args[1]).SequenceEqual(new[] { "1", "19", thirds[i] })) return false;
            }
            return true;
        }
        void SaveOptions(string name, bool unique, bool expanded = true)
        {
            State("SetPanelExpanded", expanded);
            State("SetOptions", Enum.Parse(policy, name), unique);
            State("PersistSettings");
        }
        bool LatestOptions()
        {
            State("SetPanelExpanded", true);
            State("SetOptions", Enum.Parse(policy, "Resume"), false);
            State("LoadPersisted");
            return !(bool)AccessTools.Property(state, "PanelExpanded").GetValue(null) &&
                (bool)AccessTools.Property(state, "PreferUniqueAncients").GetValue(null) &&
                AccessTools.Property(state, "PreferredPolicy").GetValue(null).ToString() == "Continue";
        }

        try
        {
            Select(folder, 2);
            Record(88031, "99");
            string untouched = File.ReadAllText(other);
            Select(folder, 1);
            Record(88031, "21");
            SaveOptions("Resume", false);
            using (Hold(history))
            using (Hold(settings))
            {
                Record(88032, "22");
                SaveOptions("Reset", false);
                using var firstHistory = Hold(history + ".pending");
                using var firstSettings = Hold(settings + ".pending");
                Record(88033, "23");
                SaveOptions("Resume", true);
                using var nextHistory = Hold(history + ".pending.next");
                using var nextSettings = Hold(settings + ".pending.next");
                Record(88034, "24");
                SaveOptions("Continue", false);
                Record(88035, "25");
                SaveOptions("Continue", true, expanded: false);

                // Copy while all six handles are open. The retry queue only knows the original paths.
                foreach (string target in new[] { history, settings, other })
                {
                    var stages = Directory.EnumerateFiles(folder, Path.GetFileName(target) + ".pending*");
                    foreach (string file in stages.Prepend(target))
                    {
                        if (file.EndsWith(".tmp")) continue;
                        string copy = Path.Combine(restart, Path.GetFileName(file));
                        File.Copy(file, copy);
                        File.SetLastWriteTimeUtc(copy, File.GetLastWriteTimeUtc(file));
                    }
                }
                Check("the locked profile sees every queued history entry and the last settings edit",
                    HistoryMatches("21", "22", "23", "24", "25") && LatestOptions());
                Select(restart, 1);
                Check("startup recovers all three options saved with both staging files locked", LatestOptions());
                Check("startup merges every staged history entry with the original history",
                    HistoryMatches("21", "22", "23", "24", "25"));
                bool recovered = SpinWait.SpinUntil(() => Clean(restart), 4000);
                var entries = ReadJson(Path.Combine(restart, Path.GetFileName(history))).GetProperty("entries");
                var options = ReadJson(Path.Combine(restart, Path.GetFileName(settings)));
                Check("startup commits history and settings and clears their stages without another save",
                    recovered && entries.EnumerateObject().Count() == 5 && entries.TryGetProperty("88035", out var last) &&
                    StringProp(last, "act3") == "25" && StringProp(options, "stream_policy") == "Continue" &&
                    options.GetProperty("avoid_repeat_ancients").GetBoolean() &&
                    !options.GetProperty("panel_expanded").GetBoolean());
                State("PersistSettings");
                Record(88036, "26");
                Check("saving again after restart keeps the recovered history and settings and clears the stages",
                    Clean(restart) && HistoryMatches("21", "22", "23", "24", "25", "26") && LatestOptions());
                Select(restart, 2);
                Check("the other profile retains its own seeds for the same start time after recovery",
                    HistoryMatches("99") && File.ReadAllText(Path.Combine(restart, Path.GetFileName(other))) == untouched);
                Select(folder, 2);
            }
            Check("releasing the readers commits the queued files and clears every stage without another save",
                SpinWait.SpinUntil(() => Clean(folder), 4000));
            Check("retrying in another profile leaves its history intact", File.ReadAllText(other) == untouched);
            Select(folder, 1);
            Check("the original profile commits every queued entry and the last settings edit",
                HistoryMatches("21", "22", "23", "24", "25") && LatestOptions());
        }
        finally
        {
            Select(folder, 1);
            State("OnSavedRunAbandoned");
            State("ClearDraft");
            State("SetPanelExpanded", true);
            State("SetOptions", Enum.Parse(policy, "Resume"), false);
            dataDir.SetValue(null, dir);
            SetField(RunManager.Instance, "_startTime", 0L);
        }
    }
}
