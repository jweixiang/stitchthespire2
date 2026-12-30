using System.Reflection;
using System.Text.Json;
using HarmonyLib;

partial class Program
{
    static void CheckStoreOperation(string label, Func<bool> operation)
    {
        try { Check(label, operation()); }
        catch (Exception error) { Check(label, false, error.GetBaseException().ToString()); }
    }

    private sealed class StoreFixture
    {
        private readonly string _root;
        public readonly Func<string, string> Read;
        public readonly Func<string, string, bool> Write;

        public StoreFixture(Assembly mod, string root)
        {
            _root = root;
            var store = mod.GetType("StitchtheSpire2.Core.SeedFileStore");
            Read = AccessTools.Method(store, "Read").CreateDelegate<Func<string, string>>();
            Write = AccessTools.Method(store, "WriteEdit").CreateDelegate<Func<string, string, bool>>();
        }

        public string Target(string folder, string name, string initial)
        {
            string path = Path.Combine(Directory.CreateDirectory(Path.Combine(_root, folder)).FullName, name);
            File.WriteAllText(path, initial);
            return path;
        }

        public bool Clean(string path) => !Directory.EnumerateFiles(Path.GetDirectoryName(path))
            .Any(file => file.StartsWith(path + ".", StringComparison.Ordinal));
    }

    static void FileStoreChecks(Assembly mod, string dir)
    {
        var store = new StoreFixture(mod, Path.Combine(dir, "writers"));
        CheckHistoryWrites(store);
        CheckStartupWrites(mod, store);
    }

    private static object HistoryRow(int id, string seed) =>
        new { start_time = id, run_seed = "1", act1 = "1", act2 = "1", act3 = seed };

    private static string HistoryEdit(int id, string seed) => JsonSerializer.Serialize(new
    {
        schema = 1,
        entries = new Dictionary<string, object> { [id.ToString()] = HistoryRow(id, seed) }
    });

    private static bool HistoryMatches(string json, params string[] seeds)
    {
        using var doc = JsonDocument.Parse(json);
        var rows = doc.RootElement.GetProperty("entries");
        return rows.EnumerateObject().Count() == seeds.Length && seeds.Select((seed, i) =>
            rows.TryGetProperty((i + 1).ToString(), out var row) &&
            row.GetProperty("start_time").GetInt32() == i + 1 && StringProp(row, "act3") == seed).All(ok => ok);
    }

    private static void CheckHistoryWrites(StoreFixture store)
    {
        string Target(string folder, string initial) => store.Target(folder, "history_seeds1.json", initial);
        void Save(string path, int id, string seed) => store.Write(path, HistoryEdit(id, seed));

        if (OperatingSystem.IsWindows())
        {
            CheckStoreOperation("repeated edits share one pending file and recover on the next read", () =>
            {
                string path = Target("locked", HistoryEdit(1, "21"));
                using (File.OpenRead(path))
                {
                    Save(path, 2, "22");
                    Save(path, 3, "23");
                    Save(path, 2, "32");
                    if (!HistoryMatches(File.ReadAllText(path), "21") ||
                        Directory.GetFiles(Path.GetDirectoryName(path), "*.pending*").Length != 1) return false;
                }
                return HistoryMatches(store.Read(path), "21", "32", "23") && store.Clean(path);
            });
        }

        CheckStoreOperation("the history limit trims the oldest keys and keeps the last edit to a retained run", () =>
        {
            string path = Target("limit", JsonSerializer.Serialize(new
            {
                schema = 1,
                entries = Enumerable.Range(1, 300).ToDictionary(id => id.ToString(), id => HistoryRow(id, "21"))
            }));
            bool Expected(string text)
            {
                using var doc = JsonDocument.Parse(text);
                var rows = doc.RootElement.GetProperty("entries");
                return rows.EnumerateObject().Count() == 300 &&
                    Enumerable.Range(3, 300).All(id => rows.TryGetProperty(id.ToString(), out _)) &&
                    StringProp(rows.GetProperty("299"), "act3") == "31" &&
                    StringProp(rows.GetProperty("301"), "act3") == "22" &&
                    StringProp(rows.GetProperty("302"), "act3") == "23";
            }
            Save(path, 301, "22");
            Save(path, 299, "11");
            Save(path, 302, "23");
            Save(path, 299, "31");
            return store.Clean(path) && Expected(File.ReadAllText(path));
        });

        CheckStoreOperation("history keeps unknown modes and nested data while adding a run", () =>
        {
            string path = Target("future", """{"schema":1,"extra":true,"entries":{"1":{"start_time":1,"game_mode":"Future","data":[42]}}}""");
            Save(path, 2, "22");
            var json = ReadJson(path);
            return json.GetProperty("extra").GetBoolean() &&
                json.GetProperty("entries").GetProperty("1").GetProperty("data")[0].GetInt32() == 42 &&
                json.GetProperty("entries").GetProperty("2").GetProperty("start_time").GetInt64() == 2;
        });

        foreach (var (damage, broken) in new[]
        {
            ("duplicate-root", """{"schema":1,"entries":{"1":{"start_time":1}},"entries":{}}"""),
            ("duplicate-time", """{"schema":1,"entries":{"1":{"start_time":1,"act3":"11"},"\u0031":{"start_time":1,"act3":"21"}}}"""),
            ("duplicate-owner", """{"schema":1,"entries":{"1":{"start_time":1,"run_seed":"A","run_\u0073eed":"B"}}}"""),
            ("high-key", """{"schema":1,"entries":{"\uD800":{}}}"""),
            ("low-key", """{"schema":1,"entries":{"\uDFFF":{}}}"""),
            ("bad-value", """{"schema":1,"entries":{"1":{"start_time":1,"act3":"\uDFFF"}}}"""),
            ("null-row", """{"schema":1,"entries":{"1":null}}"""),
            ("wrong-type", """{"schema":1,"entries":[]}"""),
            ("future-schema", """{"schema":2,"entries":{}}"""),
            ("truncated", """{"schema":1,"entries":{""")
        })
        {
            CheckStoreOperation($"saving a new entry preserves unreadable history ({damage})", () =>
            {
                string path = Target("damaged-" + damage, broken);
                try { Save(path, 2, "22"); return false; }
                catch (JsonException) { return store.Clean(path) && File.ReadAllText(path) == broken; }
            });
        }
    }

    private static void CheckStartupWrites(Assembly mod, StoreFixture store)
    {
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var data = AccessTools.Property(state, "DataDirectoryOverride");
        var profile = AccessTools.Property(state, "ProfileIdOverride");
        var priorDirectory = data.GetValue(null);
        var priorProfile = profile.GetValue(null);
        void State(string method, params object[] args) => AccessTools.Method(state, method).Invoke(null, args);
        try
        {
            profile.SetValue(null, 1);
            CheckStoreOperation("Run History still reads an older row with missing acts after adding a run", () =>
            {
                string path = store.Target("legacy", "history_seeds1.json",
                    """{"schema":1,"entries":{"1":{"start_time":1,"run_seed":"1","act3":"21"}}}""");
                data.SetValue(null, Path.GetDirectoryName(path));
                return HistorySeeds(state, 1) is ["1", "1", "21"] && store.Write(path, HistoryEdit(2, "22")) &&
                    HistorySeeds(state, 1) is ["1", "1", "21"] && HistorySeeds(state, 2) is ["1", "1", "22"];
            });

            if (!OperatingSystem.IsWindows()) return;
            CheckStoreOperation("Run History recovers a staged edit only for the matching profile", () =>
            {
                string path = store.Target("profiles", "history_seeds1.json", """{"schema":1,"entries":{}}""");
                string other = store.Target("profiles", "history_seeds2.json", HistoryEdit(1, "91"));
                data.SetValue(null, Path.GetDirectoryName(path));
                using (File.OpenRead(path))
                {
                    store.Write(path, HistoryEdit(1, "21"));
                    if (!HistoryMatches(File.ReadAllText(path)) || HistorySeeds(state, 1)?[2] != "21") return false;
                    profile.SetValue(null, 2);
                    if (HistorySeeds(state, 1)?[2] != "91") return false;
                }
                profile.SetValue(null, 1);
                return HistorySeeds(state, 1)?[2] == "21" && store.Clean(path) && HistoryMatches(File.ReadAllText(path), "21") &&
                    File.ReadAllText(other) == HistoryEdit(1, "91");
            });

            profile.SetValue(null, 1);
            CheckStoreOperation("run start retries locked settings and applies the first choice without changing the saved layout", () =>
            {
                string path = store.Target("lobby", "settings.json",
                    """{"panel_expanded":false,"stream_policy":"Reset","avoid_repeat_ancients":true}""");
                data.SetValue(null, Path.GetDirectoryName(path));
                using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None)) State("LoadPersisted");
                State("SetDraftSeed", 1, "19");
                using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    State("SetPreferredPolicy", Enum.Parse(mod.GetType("StitchtheSpire2.Core.StreamPolicy"), "Continue"));
                    State("PersistSettings");
                }
                var run = FakeRun("1", true);
                bool active = BeginTestRun(state, run) &&
                    AccessTools.Property(state, "ActivePolicy").GetValue(null).ToString() == "Continue" &&
                    (bool)AccessTools.Property(state, "AvoidRepeatAncients").GetValue(null);
                State("OnRunEnded", true, false, run);
                if (!active) return false;
                State("OpenSettings");
                if (!store.Clean(path)) return false;
                var restored = ReadJson(path);
                return StringProp(restored, "stream_policy") == "Continue" &&
                    restored.GetProperty("avoid_repeat_ancients").GetBoolean() && !restored.GetProperty("panel_expanded").GetBoolean();
            });
        }
        finally
        {
            profile.SetValue(null, priorProfile);
            data.SetValue(null, priorDirectory);
            State("LoadPersisted");
        }
    }
}
