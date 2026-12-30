using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using HarmonyLib;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

partial class Program
{
    static void RecordRecoveryChecks(Assembly mod, string dir)
    {
        const long time = 88065;
        string folder = Directory.CreateDirectory(Path.Combine(dir, "record-recovery")).FullName;
        string primary = Path.Combine(folder, "active_run1.json");
        string backup = Path.Combine(folder, "active_run1.backup.json");
        string history = Path.Combine(folder, "history_seeds1.json");
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var dataDir = AccessTools.Property(state, "DataDirectoryOverride");
        object Call(string type, string method, params object[] args) =>
            AccessTools.Method(mod.GetType("StitchtheSpire2." + type), method).Invoke(null, args);
        object State(string name, params object[] args) => Call("Core.StitchState", name, args);
        string Notice() => AccessTools.Property(state, "Notice").GetValue(null).ToString();
        bool Active(RunState run) => (bool)State("IsStitchedRun", run);
        void Enter(RunState run, int act)
        {
            Call("Hooks.ActTransitionHook", "BeforeSetAct", RunManager.Instance, act);
            SetField(run, "_currentActIndex", act);
        }
        RunState Load(SerializableRun save, bool live = false)
        {
            if (!live) State("OnProfileChanged", 1);
            var loaded = RunState.FromSerializable(save);
            SetField(RunManager.Instance, "<State>k__BackingField", loaded);
            Call("Hooks.SavedRunHook", "AfterSavedRunLoaded", save);
            return loaded;
        }
        void Pair(string main, string copy)
        {
            File.WriteAllText(primary, main);
            if (copy == null) File.Delete(backup);
            else File.WriteAllText(backup, copy);
        }
        void MenuHistory(SerializableRun save)
        {
            File.Delete(history);
            State("OnProfileChanged", 1);
            SetField(RunManager.Instance, "<State>k__BackingField", null);
            State("RecordHistorySeeds", save);
        }
        JsonElement Entry() => ReadJson(history).GetProperty("entries").GetProperty(time.ToString());
        static void Visit(RunState run) =>
            run.AppendToMapPointHistory(MapPointType.Monster, RoomType.Monster, null);
        RunState Start()
        {
            var run = GeneratedRun("1");
            BeginTestRun(state, run);
            Visit(run);
            return run;
        }
        static SerializableRun Save(RunState run)
        {
            var save = SaveSnapshot(run, time);
            save.MapPointHistory = run.MapPointHistory.Select(points => points.ToList()).ToList();
            return save;
        }
        bool Abandon(SerializableRun save, bool live, bool disableAfterCapture = false)
        {
            SetField(RunManager.Instance, "<State>k__BackingField", null);
            if (!live) State("OnProfileChanged", 1);
            object[] args = [new ReadSaveResult<SerializableRun>(save), null];
            Call("Hooks.SavedRunHook", "BeforeSavedRunAbandoned", args);
            if (disableAfterCapture) State("SetEnabled", false);
            Call("Hooks.RunHistoryHook", "AfterRunHistoryCreated", save);
            Call("Hooks.SavedRunHook", "AfterSavedRunAbandoned", args[1], true);
            return ReferenceEquals(args[1], save);
        }
        void CheckDisabledMenu()
        {
            State("SetDraftSeed", 1, "19");
            State("SetDraftSeed", 2, "22");
            var save = Save(Start());
            byte[] main = File.ReadAllBytes(primary), copy = File.ReadAllBytes(backup);
            foreach (bool afterCapture in new[] { false, true })
            {
                File.Delete(history);
                File.WriteAllBytes(primary, main);
                File.WriteAllBytes(backup, copy);
                try
                {
                    if (!afterCapture) State("SetEnabled", false);
                    bool captured = Abandon(save, live: false, disableAfterCapture: afterCapture);
                    Check($"disabling {(afterCapture ? "after" : "before")} menu capture preserves both records and skips history",
                        captured == afterCapture && File.Exists(primary) && File.Exists(backup) &&
                        File.ReadAllBytes(primary).SequenceEqual(main) && File.ReadAllBytes(backup).SequenceEqual(copy) &&
                        !File.Exists(history));
                }
                finally { State("SetEnabled", true); }
            }
            File.Delete(history);
            File.WriteAllBytes(primary, main);
            File.WriteAllBytes(backup, copy);
            Check("after re-enabling, menu abandon records history and removes both copies",
                Abandon(save, live: false) && !Directory.EnumerateFiles(folder, "active_run*").Any() &&
                File.Exists(history) && StringProp(Entry(), "act2") == "19" && StringProp(Entry(), "act3") == "22");
        }
        void CheckRunEndNotices()
        {
            State("SetDraftSeed", 1, "19");
            State("SetDraftSeed", 2, "22");
            string[] paths = [primary, backup];
            foreach (bool victory in new[] { true, false })
            {
                string ending = victory ? "victory" : "in-run abandon";
                var run = Start();
                string opening = File.ReadAllText(primary);
                try
                {
                    foreach (string path in paths) new FileInfo(path).IsReadOnly = true;
                    Enter(run, 1);
                    Check($"a failed Act 2 save warns and keeps both opening copies before {ending}",
                        Notice() == "WriteFailed" && State("NoticeFor", run).ToString() == "WriteFailed" &&
                        paths.All(path => File.ReadAllText(path) == opening));
                }
                finally
                {
                    foreach (string path in paths) new FileInfo(path).IsReadOnly = false;
                }
                if (victory)
                {
                    Visit(run);
                    Enter(run, 2);
                    var results = ReadJson(primary).GetProperty("results");
                    Check("the next act saves both transitions after write access returns",
                        Notice() == "None" && File.ReadAllText(primary) == File.ReadAllText(backup) &&
                        results[1].GetString() == "Full" && results[2].GetString() == "Full");
                }
                State("OnRunEnded", victory, !victory, run);
                Check($"{ending} removes both records and clears the earlier save error from the lobby",
                    !Active(run) && !Directory.EnumerateFiles(folder, "active_run*").Any() &&
                    Notice() == "None" && (string)AccessTools.Property(state, "RecordIssue").GetValue(null) == "");
            }

            var blocked = Start();
            string saved = File.ReadAllText(backup);
            try
            {
                new FileInfo(backup).IsReadOnly = true;
                State("OnRunEnded", true, false, blocked);
                Check("victory warns when the backup cannot be deleted",
                    !Active(blocked) && Notice() == "WriteFailed" && File.ReadAllText(backup) == saved);
            }
            finally { new FileInfo(backup).IsReadOnly = false; }
        }
        void CheckLoneOpeningRecord()
        {
            // A blank ACT2 keeps the opening player seed, but ACT3 still needs the record.
            State("SetDraftSeed", 1, "");
            State("SetDraftSeed", 2, "22");
            var run = Start();
            byte[] opening = File.ReadAllBytes(backup);
            ulong playerSeed = run.Players[0].PlayerRng.Seed;
            Enter(run, 1);
            Visit(run);
            run.Rng.Shuffle.NextInt();
            run.Players[0].PlayerRng.Shops.NextInt();
            var save = Save(run);
            string streams = AncientRngState(run);
            Check("1/blank/22 reaches Act 2 on the opening player seed",
                Active(run) && save.CurrentActIndex == 1 && save.Players[0].Rng.Seed == playerSeed &&
                State("ResultFor", 1).ToString() == "RunSeed" &&
                JsonSerializer.Deserialize<JsonElement>(opening).GetProperty("results")[1].GetString() == "Unplayed");

            bool Unchanged(string path) => File.Exists(path) && File.ReadAllBytes(path).SequenceEqual(opening) &&
                !File.Exists(path == primary ? backup : primary) && !File.Exists(history);
            Call("Core.L10n", "SetLanguageOverrideForTest", "eng");
            foreach (string path in new[] { primary, backup })
            {
                File.Delete(history);
                File.Delete(path == primary ? backup : primary);
                File.WriteAllBytes(path, opening);
                var loaded = Load(save);
                string label = Path.GetFileName(path);
                Check($"Act 2 refuses a lone Act 1 record with a visible mismatch ({label})",
                    !Active(loaded) && Notice() == "Mismatch" &&
                    (string)Call("UI.SeedDisplay", "Readout", loaded, 1) == "Save mismatch", Notice());
                State("RecordHistorySeeds", save);
                Check($"a refused Act 1 record leaves Act 2 streams and files intact without history ({label})",
                    AncientRngState(loaded) == streams && Unchanged(path));
            }

            // The same seed at a different start time can be an ordinary Custom run.
            State("SetDraftSeed", 2, "");
            SetField(RunManager.Instance, "_startTime", time + 1);
            var ordinary = Start();
            Enter(ordinary, 1);
            var unrelated = Load(SaveSnapshot(ordinary, time + 1));
            Check("an unrelated opening backup stays silent on an ordinary Act 2 Continue",
                !Active(unrelated) && Notice() == "None" &&
                (string)Call("UI.SeedDisplay", "Readout", unrelated, 1) == "" && Unchanged(backup));
            Call("Core.L10n", "SetLanguageOverrideForTest", (object)null);
            SetField(RunManager.Instance, "_startTime", time);
        }
        void CheckLegacyOpeningStage()
        {
            // A fresh v1.1.0 process could stage the next run without ever
            // reading the locked primary left by a defeat.
            State("SetDraftSeed", 1, "22");
            State("SetDraftSeed", 2, "1");
            SetField(RunManager.Instance, "_startTime", time - 1);
            Start();
            string prior = Record110(primary);
            SetField(RunManager.Instance, "_startTime", time);
            State("SetDraftSeed", 1, "19");
            var run = Start();
            var opening = Save(run);
            string first = Record110(primary);
            Enter(run, 1);
            Visit(run);
            var second = Save(run);
            string next = Record110(primary);
            string slot = primary + ".pending";

            string StageOpening(string copy, string content, long? change = null)
            {
                Pair(prior, copy);
                var edit = Stage(primary, content);
                edit["Original"] = null;
                if (change.HasValue) edit["OriginalChange"] = change.Value;
                string text = edit.ToJsonString();
                File.WriteAllText(slot, text);
                return text;
            }

            string ReadPrimary() => (string)Call("Core.SeedFileStore", "Read", primary);
            foreach (long change in new[] { -123L, 123L })
            {
                string edit = StageOpening(first, first, change);
                Check($"OriginalChange {change} without original text can neither replace a run nor corroborate a backup",
                    ReadPrimary() == prior && !Active(Load(opening)) && Notice() == "Mismatch" &&
                    File.ReadAllText(primary) == prior && File.ReadAllText(backup) == first &&
                    File.ReadAllText(slot) == edit);
            }

            string zero = StageOpening(first, first, 0);
            Check("an explicit zero change number permits only the independent v1.1.0 backup to resume",
                ReadPrimary() == prior && Active(Load(opening)) && Notice() == "WriteFailed" &&
                StringProp(ReadJson(backup), "mod_version") == ExpectedModVersion &&
                File.ReadAllText(primary) == prior && File.ReadAllText(slot) == zero);

            // Both originals describe identical JSON and have the same length and timestamp.
            Pair(" " + prior, null);
            var pending = Stage(primary, first);
            pending["OriginalChange"] = -123L;
            File.WriteAllText(slot, pending.ToJsonString());
            Check("an exact original permits a staged active edit even with a legacy change number",
                ReadPrimary() == first && File.ReadAllText(primary) == " " + prior);
            pending["Original"] = "\t" + prior;
            File.WriteAllText(slot, pending.ToJsonString());
            Check("a whitespace difference in the original invalidates a staged active edit",
                ReadPrimary() == " " + prior && File.ReadAllText(primary) == " " + prior);

            foreach (var (save, record) in new[] { (opening, first), (second, next) })
            {
                string edit = StageOpening(record, record);
                var loaded = Load(save);
                bool recovered = Active(loaded) && Notice() == "WriteFailed" &&
                    loaded.Rng.Seed == new RunRngSet(save == opening ? "1" : "19").Seed &&
                    StringProp(ReadJson(backup), "mod_version") == ExpectedModVersion;
                loaded = Load(save);
                recovered &= Active(loaded);
                if (save == opening) { Enter(loaded, 1); Visit(loaded); }
                var resumed = Load(Save(loaded));
                Check($"v1.1.0 Act {save.CurrentActIndex + 1} uses a corroborated backup after an exclusive opening lock",
                    recovered && Active(resumed) && resumed.CurrentActIndex == 1 && resumed.Rng.Seed == new RunRngSet("19").Seed &&
                    File.ReadAllText(primary) == prior && File.ReadAllText(slot) == edit);
            }
            foreach (string damage in new[] { "different progress", "corrupt", "wrong timestamp", "missing backup" })
            {
                string copy = damage == "missing backup" ? null : first;
                string edit = StageOpening(copy, damage == "different progress" ? next : damage == "corrupt" ? "{" : first);
                if (damage == "wrong timestamp")
                {
                    var stage = JsonNode.Parse(edit);
                    stage["LastWrite"] = 0;
                    edit = stage.ToJsonString();
                    File.WriteAllText(slot, edit);
                }
                Check($"a v1.1.0 stage alone cannot replace an earlier run ({damage})",
                    !Active(Load(opening)) && (copy == null || Notice() == "Mismatch") &&
                    File.ReadAllText(primary) == prior && File.ReadAllText(slot) == edit &&
                    (copy == null ? !File.Exists(backup) : File.ReadAllText(backup) == copy));
            }
            File.Delete(slot);
        }
        void CheckTruncatedMenuHistory()
        {
            SetTestOptions(state, Enum.Parse(mod.GetType("StitchtheSpire2.Core.StreamPolicy"), "Resume"), false);
            State("SetDraftSeed", 1, "i9");
            State("SetDraftSeed", 2, "");
            Start();
            string foreign = StringProp(ReadJson(primary), "run_id");
            static bool CorrectHistory(JsonElement entry) =>
                StringProp(entry, "run_seed") == "1" && StringProp(entry, "act2") == "19" &&
                StringProp(entry, "act3") == "1" && entry.GetProperty("inputs")[1].GetString() == "i9" &&
                entry.GetProperty("inputs")[2].GetString() == "" &&
                entry.GetProperty("results")[0].GetString() == "RunSeed" &&
                entry.GetProperty("results")[1].GetString() == "Full" &&
                entry.GetProperty("results")[2].GetString() == "Unplayed";

            foreach (string path in new[] { primary, backup })
            foreach (bool live in new[] { false, true })
            foreach (string evidence in new[] { "no ID", "matching ID", "foreign ID" })
            {
                File.Delete(history);
                var run = Start();
                Enter(run, 1);
                Visit(run);
                var save = Save(run);
                var record = ReadJson(path);
                string id = StringProp(record, "run_id");
                string intact = File.ReadAllText(path);
                int idStart = intact.IndexOf(id, StringComparison.Ordinal);
                string prefix = intact[..(idStart + id.Length + 1)];
                string torn = evidence switch
                {
                    "no ID" => intact[..idStart],
                    "foreign ID" => prefix.Replace(id, foreign),
                    _ => prefix
                };
                string main = path == primary ? torn : intact, copy = path == backup ? torn : intact;
                Pair(main, copy);
                Abandon(save, live);
                bool correct = evidence == "foreign ID" ? !File.Exists(history) :
                    File.Exists(history) && CorrectHistory(Entry());
                Check($"Act 2 menu {(live ? "live" : "cold")} with truncated {Path.GetFileName(path)} ({evidence}) " +
                    $"{(evidence == "foreign ID" ? "refuses" : "recovers")} history and preserves both files",
                    Guid.TryParse(id, out _) && Guid.TryParse(foreign, out _) && id != foreign &&
                    record.GetProperty("results")[1].GetString() == "Full" && correct && Notice() == "WriteFailed" &&
                    File.Exists(primary) && File.Exists(backup) && File.ReadAllText(primary) == main &&
                    File.ReadAllText(backup) == copy);
            }
        }
        void CheckSplitReplayVerdict()
        {
            SetTestOptions(state, Enum.Parse(mod.GetType("StitchtheSpire2.Core.StreamPolicy"), "Resume"), false);
            State("SetDraftSeed", 1, "19");
            static bool Matches(JsonElement record, int act) =>
                StringProp(record, "act2") == "19" && StringProp(record, "act3") == "22" &&
                record.GetProperty("results")[0].GetString() == "RunSeed" &&
                record.GetProperty("results")[1].GetString() == (act >= 1 ? "MapOnly" : "Unplayed") &&
                record.GetProperty("results")[2].GetString() == (act >= 2 ? "MapOnly" : "Unplayed");

            foreach (string held in new[] { primary, backup })
            foreach (int act in new[] { 0, 1, 2 })
            foreach (bool live in new[] { true, false })
            foreach (bool abandon in new[] { true, false })
            {
                string label = $"Act {act + 1}, {Path.GetFileName(held)} read-only during the failed replay check, " +
                    $"{(live ? "live" : "cold")} menu";
                File.Delete(history);
                var run = Start();
                string original = File.ReadAllText(held);
                string other = held == primary ? backup : primary;
                var rooms = run.Acts.Select(a => RoomSig(a.GetRoomsDebug())).ToArray();
                var rootSeed = run.Rng.Seed;
                var playerSeed = run.Players[0].PlayerRng.Seed;
                bool KeepsOpeningStreams(RunState current)
                {
                    int index = current.CurrentActIndex;
                    if (!Active(current) || current.Rng.Seed != rootSeed || current.Players[0].PlayerRng.Seed != playerSeed)
                        return false;
                    if (index == 0) return State("ResultFor", 0).ToString() == "RunSeed";
                    object[] args = [current, index, null];
                    return State("ResultFor", index).ToString() == "MapOnly" &&
                        (bool)State("TryGetActSeedText", args) && (string)args[2] == (index == 1 ? "19" : "22") &&
                        RoomSig(current.Acts[index].GetRoomsDebug()) == rooms[index];
                }
                var attributes = File.GetAttributes(held);
                bool correct = true;
                try
                {
                    File.SetAttributes(held, attributes | FileAttributes.ReadOnly);
                    Call("Core.ActRoomReplay", "Restore", false, "test");
                    State("RefreshActiveRecord");
                    for (int next = 1; next <= act; next++)
                    {
                        Enter(run, next);
                        Visit(run);
                        correct &= KeepsOpeningStreams(run);
                    }
                }
                finally { File.SetAttributes(held, attributes); }
                var save = Save(run);
                var initial = ReadJson(held);
                var failed = ReadJson(other);
                bool split = correct && File.ReadAllText(held) == original &&
                    initial.GetProperty("replay_trusted").GetBoolean() && Matches(initial, 0) &&
                    !failed.GetProperty("replay_trusted").GetBoolean() && Matches(failed, act) &&
                    StringProp(initial, "run_id") == StringProp(failed, "run_id") &&
                    StringProp(initial, "progress_checksum") != StringProp(failed, "progress_checksum");
                if (abandon)
                {
                    Abandon(save, live);
                    Check($"Abandon keeps only played acts in history and clears both records ({label})",
                        split && Notice() == "None" && !Directory.EnumerateFiles(folder, "active_run*").Any() &&
                        File.Exists(history) && Matches(Entry(), act));
                }
                else
                {
                    SetField(RunManager.Instance, "<State>k__BackingField", null);
                    var loaded = Load(save, live);
                    bool recovered = KeepsOpeningStreams(loaded) && File.ReadAllText(primary) == File.ReadAllText(backup) &&
                        !ReadJson(primary).GetProperty("replay_trusted").GetBoolean() && Matches(ReadJson(primary), act);
                    for (int next = act + 1; next <= 2; next++)
                    {
                        Enter(loaded, next);
                        Visit(loaded);
                        recovered &= KeepsOpeningStreams(loaded);
                    }
                    Check($"Continue repairs the provisional copy and keeps both later acts map-only ({label})",
                        split && recovered && !File.Exists(history) && Matches(ReadJson(primary), 2));
                }
            }

            // A valid true verdict after an actual transition is no longer provisional,
            // even if projecting it onto the Act 1 save makes the results look identical.
            Start();
            string unrelated = File.ReadAllText(primary);
            var first = Start();
            var opening = Save(first);
            string provisional = File.ReadAllText(primary);
            var damaged = JsonNode.Parse(provisional);
            damaged["progress_checksum"] = "damaged";
            Call("Core.ActRoomReplay", "Restore", false, "test");
            State("RefreshActiveRecord");
            string failure = File.ReadAllText(primary);
            Call("Core.ActRoomReplay", "Restore", true, "");
            State("RefreshActiveRecord");
            Enter(first, 1);
            Visit(first);
            var second = Save(first);
            string progressed = File.ReadAllText(primary);
            foreach (bool reverse in new[] { false, true })
            {
                File.Delete(history);
                string main = reverse ? failure : provisional, copy = reverse ? provisional : failure;
                Pair(main, copy);
                bool refused = !Active(Load(second)) && File.ReadAllText(primary) == main && File.ReadAllText(backup) == copy;
                Abandon(second, live: false);
                Check($"Neither opening verdict covers a later Act 2 save (failed primary {reverse})",
                    refused && Notice() == "WriteFailed" && !File.Exists(history) && File.Exists(primary) &&
                    File.Exists(backup) && File.ReadAllText(primary) == main && File.ReadAllText(backup) == copy);
            }
            foreach (var (reason, record) in new[] { ("another run", unrelated),
                ("a damaged checksum", damaged.ToJsonString()), ("a later trusted visit", progressed) })
            foreach (bool reverse in new[] { false, true })
            {
                File.Delete(history);
                string main = reverse ? failure : record, copy = reverse ? record : failure;
                Pair(main, copy);
                Abandon(opening, live: false);
                Check($"Abandon protects a failed replay paired with {reason} (failed primary {reverse})",
                    Notice() == "WriteFailed" && !File.Exists(history) && File.Exists(primary) && File.Exists(backup) &&
                    File.ReadAllText(primary) == main && File.ReadAllText(backup) == copy);
            }
        }
        try
        {
            dataDir.SetValue(null, folder);
            State("SetPanelExpanded", true);
            State("SetDraftSeed", 0, "1");
            SetField(RunManager.Instance, "_startTime", time);
            CheckDisabledMenu();
            if (OperatingSystem.IsWindows()) CheckRunEndNotices();
            CheckLoneOpeningRecord();
            CheckLegacyOpeningStage();
            CheckTruncatedMenuHistory();
            State("SetDraftSeed", 2, "22");
            if (OperatingSystem.IsWindows()) CheckSplitReplayVerdict();
            State("SetDraftSeed", 1, "i9");
            foreach (var mode in new[] { GameMode.Standard, GameMode.Dread })
            foreach (string policy in new[] { "Resume", "Continue", "Reset" })
            {
                string label = $"{mode} {policy}";
                SetTestOptions(state, Enum.Parse(mod.GetType("StitchtheSpire2.Core.StreamPolicy"), policy), false);
                var run = GeneratedRun("1", mode: mode);
                BeginTestRun(state, run);
                var first = SaveSnapshot(run, time);
                string initial = File.ReadAllText(primary);
                // Generate the failed verdict using the writer, so it is
                // distinct from a damaged bit in a record that passed.
                Call("Core.ActRoomReplay", "Restore", false, "test");
                State("RefreshActiveRecord");
                string failed = File.ReadAllText(primary);
                Call("Core.ActRoomReplay", "Restore", true, "");
                State("RefreshActiveRecord");
                Enter(run, 1);
                var second = SaveSnapshot(run, time);
                string earlier = File.ReadAllText(primary);
                Enter(run, 2);
                var third = SaveSnapshot(run, time);
                string latest = File.ReadAllText(primary);

                Pair(earlier, latest);
                MenuHistory(third);
                Check($"{label} menu history uses the copy covering the saved act without changing either file",
                    File.Exists(history) && Entry().GetProperty("results")[2].GetString() == "Full" &&
                    File.ReadAllText(primary) == earlier && File.ReadAllText(backup) == latest);
                var loaded = Load(third);
                Check($"{label} a stale primary recovers the saved third act and its streams",
                    Active(loaded) && Notice() == "RecoveredCorrupt" && loaded.Rng.Seed == new RunRngSet("22").Seed &&
                    File.ReadAllText(primary) == latest && File.ReadAllText(backup) == latest);

                foreach (var (save, field, expected) in new[] { (first, "act2", "19"), (second, "act3", "22") })
                {
                    var changed = JsonNode.Parse(latest);
                    changed[field] = "51";
                    string damaged = changed.ToJsonString();
                    Pair(damaged, null);
                    Check($"{label} rejects an inconsistent {field} ahead of the save without a backup",
                        !Active(Load(save)) && Notice() == "Corrupt" && !File.Exists(backup) &&
                        File.ReadAllText(primary) == damaged);
                    Pair(damaged, latest);
                    MenuHistory(save);
                    Check($"{label} menu history caps {field} at the saved progress and keeps the original seed",
                        File.Exists(history) && StringProp(Entry(), field) == expected &&
                        Entry().GetProperty("results")[save.CurrentActIndex + 1].GetString() == "Unplayed");
                    loaded = Load(save);
                    bool recovered = Active(loaded) && Notice() == "RecoveredCorrupt" &&
                        StringProp(ReadJson(backup), field) == expected && File.ReadAllText(primary) == File.ReadAllText(backup);
                    loaded = Load(save);
                    Enter(loaded, save.CurrentActIndex + 1);
                    Check($"{label} recovered {field} survives a second load and uses the intended seed",
                        recovered && Active(loaded) && Notice() == "None" && loaded.Rng.Seed == new RunRngSet(expected).Seed);
                }

                foreach (bool trusted in new[] { true, false })
                {
                    string original = trusted ? initial : failed;
                    var damaged = JsonNode.Parse(original);
                    damaged["replay_trusted"] = !trusted;
                    string changed = damaged.ToJsonString();
                    Pair(changed, changed);
                    Check($"{label} changing a signed replay verdict ({trusted}) on both copies prevents adoption",
                        !Active(Load(first)) && Notice() == "Corrupt" &&
                        File.ReadAllText(primary) == changed && File.ReadAllText(backup) == changed);
                    foreach (bool damagedPrimary in new[] { true, false })
                    {
                        Pair(damagedPrimary ? changed : original, damagedPrimary ? original : changed);
                        Check($"{label} only the intact replay verdict survives ({trusted}, primary damaged {damagedPrimary})",
                            Active(Load(first)) && Notice() == (damagedPrimary ? "RecoveredCorrupt" : "None") &&
                            File.ReadAllText(primary) == original && File.ReadAllText(backup) == original);
                    }
                }
                Pair(initial, failed);
                loaded = Load(first);
                bool keptFailure = Active(loaded) && Notice() == "RecoveredCorrupt" &&
                    !ReadJson(backup).GetProperty("replay_trusted").GetBoolean() &&
                    File.ReadAllText(primary) == File.ReadAllText(backup);
                Enter(loaded, 1);
                Check($"{label} a stale opening record cannot reverse a failed replay check",
                    keptFailure && State("ResultFor", 1).ToString() == "MapOnly" && loaded.Rng.Seed == new RunRngSet("1").Seed);

                if (policy != "Resume") continue;
                foreach (string conflict in new[] { "mode", "time", "settings", "spelling", "player", "version" })
                {
                    var other = JsonNode.Parse(latest);
                    switch (conflict)
                    {
                        case "mode": other["game_mode"] = mode == GameMode.Standard ? "Dread" : "Standard"; break;
                        case "time": other["start_time"] = time + 1; break;
                        case "settings": other["avoid_repeat_ancients"] = true; break;
                        case "spelling": other["inputs"][1] = "19"; break;
                        case "player": other["results"][2] = "MapOnly"; other["reseeded_acts"] = 2; break;
                        case "version": other["mod_version"] = "1.2.0"; break;
                    }
                    string edited = other.ToJsonString();
                    Pair(earlier, edited);
                    MenuHistory(third);
                    Check($"{label} conflicting backup ({conflict}) cannot claim the missing transition",
                        !File.Exists(history) && !Active(Load(third)) && Notice() == "Mismatch" &&
                        File.ReadAllText(primary) == earlier && File.ReadAllText(backup) == edited);
                }
            }
        }
        finally
        {
            State("OnProfileChanged", 1);
            State("ClearDraft");
            dataDir.SetValue(null, dir);
            SetField(RunManager.Instance, "_startTime", 0L);
            SetField(RunManager.Instance, "<State>k__BackingField", null);
        }
    }
}
