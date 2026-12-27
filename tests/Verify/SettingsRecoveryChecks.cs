using System.Reflection;
using HarmonyLib;

partial class Program
{
    static void SettingsRecoveryChecks(Assembly mod, string dir)
    {
        if (!OperatingSystem.IsWindows()) return;

        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var dataDir = AccessTools.Property(state, "DataDirectoryOverride");
        var policy = mod.GetType("StitchtheSpire2.Core.StreamPolicy");
        string root = Directory.CreateDirectory(Path.Combine(dir, "settings-recovery")).FullName;
        string folder = root;
        string Settings() => Path.Combine(folder, "settings.json");
        void State(string name, params object[] args) => AccessTools.Method(state, name).Invoke(null, args);
        void Select(string name)
        {
            folder = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
            dataDir.SetValue(null, folder);
        }
        static FileStream Hold(string path, FileShare share = FileShare.None) =>
            new(path, FileMode.Open, FileAccess.Read, share);
        static void Copy(string file, string to)
        {
            string target = Path.Combine(to, Path.GetFileName(file));
            File.Copy(file, target);
            File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(file));
        }
        static bool Clean(string path) =>
            SpinWait.SpinUntil(() => !Directory.EnumerateFiles(path, "settings.json.pending*").Any(), 4000);
        bool Matches(bool expanded, string mode, bool unique) =>
            (bool)AccessTools.Property(state, "PanelExpanded").GetValue(null) == expanded &&
            AccessTools.Property(state, "PreferredPolicy").GetValue(null).ToString() == mode &&
            (bool)AccessTools.Property(state, "PreferUniqueAncients").GetValue(null) == unique;
        void Save(string setter, object value)
        {
            State(setter, value);
            State("PersistSettings");
        }

        try
        {
            Select("source");
            State("LoadPersisted");
            State("SetOptions", Enum.Parse(policy, "Reset"), true);
            State("PersistSettings");
            string source = Settings();
            using (Hold(source, FileShare.Read))
            {
                Save("SetPreferredPolicy", Enum.Parse(policy, "Continue"));
                foreach (bool staged in new[] { false, true })
                {
                    string label = staged ? "latest pending settings" : "primary settings";
                    string expected = staged ? "Continue" : "Reset";
                    string Prepare(string name)
                    {
                        Select(label + "-" + name);
                        Copy(source, folder);
                        if (staged) Copy(source + ".pending", folder);
                        return Settings() + (staged ? ".pending" : "");
                    }

                    using (Hold(Prepare("startup"))) State("LoadPersisted");
                    Save("SetPanelExpanded", false);
                    Check($"collapse after unlocking {label} refreshes both preferences", Matches(false, expected, true));
                    State("LoadPersisted");
                    Check($"collapse after unlocking {label} changes only the panel on disk", Matches(false, expected, true));
                    State("SetOptions", Enum.Parse(policy, "Resume"), false);
                    State("PersistSettings");
                    State("LoadPersisted");
                    Check($"both preferences remain editable after recovering {label}", Matches(false, "Resume", false));

                    using (Hold(Prepare("policy"))) State("LoadPersisted");
                    Save("SetPreferredPolicy", Enum.Parse(policy, "Resume"));
                    State("LoadPersisted");
                    Check($"explicit Resume after locked {label} keeps the Ancient option", Matches(true, "Resume", true));

                    using (Hold(Prepare("ancients"))) State("LoadPersisted");
                    Save("SetUniqueAncients", false);
                    State("LoadPersisted");
                    Check($"disabling Ancient filtering after locked {label} keeps the policy", Matches(true, expected, false));

                    // A new directory has no in-memory retries. Copy the locked
                    // file before opening it, then the edits made under the lock.
                    string locked = Prepare("held");
                    string restart = Directory.CreateDirectory(Path.Combine(root, label + "-restart")).FullName;
                    Copy(locked, restart);
                    using (Hold(locked))
                    {
                        State("LoadPersisted");
                        Save("SetPanelExpanded", false);
                        Save("SetPanelExpanded", true);
                        Save("SetPanelExpanded", false);
                        foreach (string file in Directory.EnumerateFiles(folder, "settings.json*"))
                        {
                            if (file != locked && !file.EndsWith(".tmp")) Copy(file, restart);
                        }
                    }
                    Check($"queued collapse commits after releasing {label}", Clean(folder));
                    State("LoadPersisted");
                    Check($"queued collapse keeps both preferences from {label}", Matches(false, expected, true));
                    dataDir.SetValue(null, restart);
                    State("LoadPersisted");
                    Check($"a cold restart merges edits saved while {label} was locked",
                        Matches(false, expected, true) && Clean(restart));
                    State("LoadPersisted");
                    Check($"edits made under locked {label} survive a second restart", Matches(false, expected, true));
                }
            }
            Check("the original settings queue finishes after its reader closes", Clean(Path.GetDirectoryName(source)));
        }
        finally
        {
            dataDir.SetValue(null, dir);
            State("LoadPersisted");
            State("SetPanelExpanded", true);
            State("SetOptions", Enum.Parse(policy, "Resume"), false);
        }
    }
}
