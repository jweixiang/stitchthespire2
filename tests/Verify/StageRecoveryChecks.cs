using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

partial class Program
{
    // Use the 1.1.0 disk format so recovery also covers upgrades.
    static JsonObject Stage(string path, string? content) => new()
    {
        ["LastWrite"] = File.GetLastWriteTimeUtc(path).Ticks,
        ["Length"] = new FileInfo(path).Length,
        ["Original"] = File.ReadAllText(path),
        ["Content"] = content
    };

    static void StageRecoveryChecks(Assembly mod, string dir)
    {
        var store = new StoreFixture(mod, Path.Combine(dir, "stage-recovery"));

        foreach (bool settings in new[] { true, false })
        {
            string name = settings ? "settings.json" : "history_seeds1.json";
            string initial = settings ? """{"stream_policy":"Reset","extra":"🌱"}""" : HistoryEdit(1, "21");
            string update = settings ? """{"avoid_repeat_ancients":true}""" : HistoryEdit(2, "22");
            string next = settings ? """{"panel_expanded":false}""" : HistoryEdit(3, "23");
            bool Preserved(string text, bool recovered, bool edited)
            {
                using var doc = JsonDocument.Parse(text);
                var data = doc.RootElement;
                if (settings)
                    return StringProp(data, "stream_policy") == "Reset" && StringProp(data, "extra") == "🌱" &&
                        (data.TryGetProperty("avoid_repeat_ancients", out var flag) && flag.GetBoolean()) == recovered &&
                        (!edited || !data.GetProperty("panel_expanded").GetBoolean());
                var rows = data.GetProperty("entries");
                return rows.EnumerateObject().Count() == 1 + (recovered ? 1 : 0) + (edited ? 1 : 0) &&
                    StringProp(rows.GetProperty("1"), "act3") == "21" &&
                    (!recovered || StringProp(rows.GetProperty("2"), "act3") == "22") &&
                    (!edited || StringProp(rows.GetProperty("3"), "act3") == "23");
            }

            CheckStoreOperation($"{name} merges the linked edits left by an older version", () =>
            {
                string path = store.Target("chain", name, initial), slot = path + ".pending";
                File.WriteAllText(slot, Stage(path, update).ToJsonString());
                var last = Stage(path, next);
                last["Previous"] = 1;
                File.WriteAllText(slot + ".0000000000000003", last.ToJsonString());
                return Preserved(store.Read(path), true, true) && store.Clean(path) &&
                    Preserved(File.ReadAllText(path), true, true);
            });

            foreach (bool hasOriginal in new[] { true, false })
            CheckStoreOperation($"{name} protects a same-size restore (original recorded: {hasOriginal})", () =>
            {
                string path = store.Target("restored", name, initial);
                var stamp = File.GetLastWriteTimeUtc(path);
                var pending = Stage(path, update);
                if (!hasOriginal) pending["Original"] = null;
                File.WriteAllText(path + ".pending", pending.ToJsonString());
                string restored = settings ? initial.Replace("extra", "other") : HistoryEdit(1, "91");
                File.WriteAllText(path, restored);
                File.SetLastWriteTimeUtc(path, stamp);
                return store.Read(path) == restored && File.ReadAllText(path) == restored;
            });

            foreach (string damage in new[] { "valid", "null", "delete", "duplicate", "self", "negative",
                "missing", "broken-link", "directory", "wrong-shape", "wrong-type", "invalid-value", "empty",
                "truncated", "invalid-json", "invalid-unicode" })
            {
                CheckStoreOperation($"{name} recovers safely and accepts the next edit with a {damage} stage", () =>
                {
                    string path = store.Target(damage, name, initial), slot = path + ".pending";
                    var stage = Stage(path, update);
                    switch (damage)
                    {
                        case "null": stage["Content"] = null; break;
                        case "delete": stage["Content"] = null; stage["Delete"] = true; break;
                        case "self": stage["Previous"] = 1; break;
                        case "negative": stage["Previous"] = -1; break;
                        case "missing":
                        case "broken-link":
                        case "directory":
                            if (damage == "broken-link") File.WriteAllText(slot, "{");
                            if (damage == "directory") Directory.CreateDirectory(slot);
                            stage["Previous"] = 1;
                            slot += ".next";
                            break;
                        case "invalid-json": stage["Content"] = "{"; break;
                        case "wrong-shape": stage["Content"] = "[]"; break;
                        case "empty": stage["Content"] = settings ? "{}" : """{"schema":1,"entries":{}}"""; break;
                        case "wrong-type":
                            stage["Content"] = settings ? """{"stream_policy":null,"panel_expanded":"false"}""" :
                                """{"schema":1,"entries":{"1":{}}}""";
                            break;
                        case "invalid-value":
                            stage["Content"] = settings ? """{"stream_policy":"Other"}""" :
                                update.Replace("\"start_time\":2", "\"start_time\":1");
                            break;
                        case "invalid-unicode":
                            stage["Content"] = settings ? """{"stream_policy":"\uD800"}""" :
                                update.Replace("22", @"\uDFFF");
                            break;
                    }
                    string json = stage.ToJsonString();
                    if (damage == "duplicate") json = json[..^1] + ",\"Content\":null}";
                    if (damage == "truncated") json = json[..^1];
                    File.WriteAllText(slot, json);
                    bool recover = damage is "valid" or "missing" or "broken-link" or "directory";
                    if (!Preserved(store.Read(path), recover, false)) return false;
                    string saved = File.ReadAllText(path);
                    if (recover ? !Preserved(saved, true, false) : saved != initial) return false;
                    store.Write(path, next);
                    return store.Clean(path) && Preserved(File.ReadAllText(path), recover, true) &&
                        (damage != "directory" || Directory.Exists(path + ".pending"));
                });
            }
        }

        CheckPendingHistoryRows(store);
    }

    private static void CheckPendingHistoryRows(StoreFixture store)
    {
        string original = HistoryEdit(1, "21");
        string next = HistoryEdit(2, "22");
        void CheckRow(string name, Action<JsonObject> change, bool recover = false)
        {
            CheckStoreOperation($"pending history {(recover ? "accepts" : "rejects")} {name} on read and write", () =>
            {
                var edit = JsonNode.Parse(HistoryEdit(1, "31"));
                change(edit["entries"]["1"].AsObject());
                string content = edit.ToJsonString();
                string StagedPath(string operation)
                {
                    string path = store.Target(operation + "-" + name, "history_seeds1.json", original);
                    File.WriteAllText(path + ".pending", Stage(path, content).ToJsonString());
                    return path;
                }
                var expected = JsonNode.Parse(recover ? content : original)["entries"].AsObject();
                bool Matches(string text) => JsonNode.DeepEquals(JsonNode.Parse(text)["entries"], expected);

                string source = StagedPath("read");
                string read = store.Read(source), saved = File.ReadAllText(source);
                if (recover ? !Matches(read) || !Matches(saved) || !store.Clean(source) :
                    read != original || saved != original) return false;

                string target = StagedPath("write");
                expected["2"] = JsonSerializer.SerializeToNode(HistoryRow(2, "22"));
                return store.Write(target, next) && store.Clean(target) && Matches(File.ReadAllText(target));
            });
        }

        CheckRow("time only", row => { row.Clear(); row["start_time"] = 1; });
        CheckRow("time and seed only", row => { row.Remove("act1"); row.Remove("act2"); row.Remove("act3"); });
        foreach (string field in new[] { "run_seed", "act1", "act2", "act3" })
        {
            CheckRow("missing " + field, row => row.Remove(field));
            CheckRow("blank " + field, row => row[field] = " ");
            CheckRow("null " + field, row => row[field] = null);
        }
        CheckRow("wrong opening seed", row => row["act1"] = "2");
        foreach (object mode in new object[] { "Future", 999 })
            CheckRow("unsupported mode " + mode, row => row["game_mode"] = JsonSerializer.SerializeToNode(mode));

        CheckRow("short inputs", row => row["inputs"] = new JsonArray("1", ""));
        CheckRow("long inputs", row => row["inputs"] = new JsonArray("1", "", "31", ""));
        CheckRow("null second input", row => row["inputs"] = new JsonArray("1", null, "31"));
        CheckRow("null third input", row => row["inputs"] = new JsonArray("1", "", null));
        CheckRow("wrong second input", row => row["inputs"] = new JsonArray("1", "19", "31"));
        CheckRow("wrong third input", row => row["inputs"] = new JsonArray("1", "", "32"));
        CheckRow("blank input with a different seed", row => row["inputs"] = new JsonArray("1", "", ""));
        CheckRow("whitespace input with a different seed", row => row["inputs"] = new JsonArray("1", "", " "));
        CheckRow("short results", row => row["results"] = new JsonArray("RunSeed", "RunSeed"));
        CheckRow("long results", row => row["results"] = new JsonArray("RunSeed", "RunSeed", "Full", "Full"));
        CheckRow("wrong opening result", row => row["results"] = new JsonArray("Full", "RunSeed", "Full"));
        CheckRow("unknown result", row => row["results"] = new JsonArray("RunSeed", "RunSeed", 999));

        CheckRow("legacy seeds without arrays", _ => { }, recover: true);
        CheckRow("whitespace inheriting the run seed", row => row["inputs"] = new JsonArray("1", " ", "31"), recover: true);
        CheckRow("unknown legacy inputs", row =>
        {
            row["inputs"] = null;
            row["results"] = new JsonArray("RunSeed", "RunSeed", "LegacyStitched");
        }, recover: true);
        CheckRow("reconstructed legacy inputs", row =>
        {
            row["inputs"] = new JsonArray(null, "", "31");
            row["results"] = new JsonArray("RunSeed", "RunSeed", "LegacyStitched");
        }, recover: true);
        CheckRow("blank and canonicalized inputs", row =>
        {
            row["inputs"] = new JsonArray("", "", "3i");
            row["results"] = new JsonArray("RunSeed", "RunSeed", "Full");
        }, recover: true);
    }
}
