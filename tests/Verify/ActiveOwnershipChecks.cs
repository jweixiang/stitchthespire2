using System.Reflection;
using System.Text.Json.Nodes;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

partial class Program
{
    static void ActiveOwnershipChecks(Assembly mod, string dir)
    {
        const long time = 88901;
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var menu = mod.GetType("StitchtheSpire2.Hooks.SavedRunHook");
        var manager = RunManager.Instance;
        var data = AccessTools.Property(state, "DataDirectoryOverride");
        var profile = AccessTools.Property(state, "ProfileIdOverride");
        var priorDir = data.GetValue(null);
        var priorProfile = profile.GetValue(null);
        var priorRun = manager.DebugOnlyGetState();
        var priorAscension = manager.AscensionManager;
        var priorTime = AccessTools.Field(typeof(RunManager), "_startTime").GetValue(manager);
        string folder = Directory.CreateDirectory(Path.Combine(dir, "run-owners")).FullName;
        string primary = Path.Combine(folder, "active_run1.json");
        string backup = Path.Combine(folder, "active_run1.backup.json");
        string history = Path.Combine(folder, "history_seeds1.json");

        object State(string name, params object[] args) => AccessTools.Method(state, name).Invoke(null, args);
        string Notice() => AccessTools.Property(state, "Notice").GetValue(null).ToString();
        bool Owns(RunState run) => (bool)State("IsStitchedRun", run);
        bool Matches(string path, string text) => File.Exists(path) && File.ReadAllText(path) == text;
        bool Pair(string text) => Matches(primary, text) && Matches(backup, text);
        bool Gone() => !File.Exists(primary) && !File.Exists(backup);
        bool RecordedAct2() => File.Exists(history) && ReadJson(history).GetProperty("entries")
            .GetProperty(time.ToString()).GetProperty("results")[1].GetString() == "Full";

        void SwitchProfile(int id)
        {
            profile.SetValue(null, id);
            State("OnProfileChanged", id);
            SetField(manager, "<State>k__BackingField", null);
        }

        RunState Start(string second = "19", long started = time)
        {
            SetField(manager, "_startTime", started);
            State("SetDraftSeed", 0, "1");
            State("SetDraftSeed", 1, second);
            State("SetDraftSeed", 2, "1");
            var run = GeneratedRun("1");
            if (!BeginTestRun(state, run)) throw new InvalidOperationException("run not armed");
            return run;
        }

        void Enter(RunState run, int act)
        {
            AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks.ActTransitionHook"), "BeforeSetAct")
                .Invoke(null, [manager, act]);
            SetField(run, "_currentActIndex", act);
        }

        RunState Load(SerializableRun save)
        {
            SwitchProfile(1);
            var loaded = RunState.FromSerializable(save);
            SetField(manager, "<State>k__BackingField", loaded);
            AccessTools.Method(menu, "AfterSavedRunLoaded").Invoke(null, [save]);
            return loaded;
        }

        void Abandon(SerializableRun save, Action afterClick = null, bool cancelled = false)
        {
            SetField(manager, "<State>k__BackingField", null);
            object[] args = [new ReadSaveResult<SerializableRun>(save), null];
            AccessTools.Method(menu, "BeforeSavedRunAbandoned").Invoke(null, args);
            afterClick?.Invoke();
            if (!cancelled)
                AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks.RunHistoryHook"), "AfterRunHistoryCreated")
                    .Invoke(null, [save]);
            AccessTools.Method(menu, "AfterSavedRunAbandoned").Invoke(null, [args[1], !cancelled]);
        }

        void CheckLiveOwner()
        {
            var previous = Start();
            Enter(previous, 1);
            string id = StringProp(ReadJson(primary), "run_id");
            var current = Start();
            Enter(current, 1);
            string expected = File.ReadAllText(primary);
            State("OnRunEnded", true, false, previous);
            Check("a late victory cannot claim a same-second restart with identical seeds",
                StringProp(ReadJson(primary), "run_id") != id && Pair(expected) &&
                !Owns(previous) && !(bool)State("TryGetActSeedText", previous, 1, null) && Owns(current));

            var save = SaveSnapshot(current, time);
            SwitchProfile(1);
            var loaded = RunState.FromSerializable(save);
            loaded.Players[0].InitializeSeed("2");
            SetField(manager, "<State>k__BackingField", loaded);
            State("AdoptFromSave", save);
            Check("Continue rejects a loaded player whose RNG disagrees with the save",
                !Owns(loaded) && !(bool)State("ApplyRootSeedForCurrentRun") && Pair(expected));
            loaded = Load(save);
            Check("the matching Continue restores Act 2 and its root seed",
                Owns(loaded) && loaded.Rng.Seed == new RunRngSet("19").Seed && Notice() == "None");
            State("OnRunEnded", false, true, loaded);
            Check("the continued run can abandon both records", Gone() && !Owns(loaded));
        }

        void CheckMenuSelection()
        {
            File.Delete(history);
            var selected = SaveSnapshot(Start(), time);
            string original = File.ReadAllText(primary);
            Abandon(selected, cancelled: true);
            Check("cancelling a menu abandon preserves both records", Pair(original) && !File.Exists(history));

            var replacement = Start("22");
            string newer = File.ReadAllText(primary);
            File.WriteAllText(primary, original);
            File.WriteAllText(backup, original);
            SwitchProfile(1);
            Abandon(selected, () =>
            {
                File.WriteAllText(primary, newer);
                File.WriteAllText(backup, newer);
            });
            Check("replacing a save after the click cannot transfer history or deletion to another run",
                original != newer && Pair(newer) && (!File.Exists(history) || HistorySeeds(state, time)?[1] == "19"));

            File.Delete(history);
            var save = SaveSnapshot(replacement, time);
            string other = null;
            Abandon(save, () =>
            {
                SwitchProfile(2);
                Start();
                other = File.ReadAllText(Path.Combine(folder, "active_run2.json"));
            });
            Check("switching profiles after a click preserves both profiles and writes no history",
                Pair(newer) && Matches(Path.Combine(folder, "active_run2.json"), other) &&
                Matches(Path.Combine(folder, "active_run2.backup.json"), other) &&
                !Directory.EnumerateFiles(folder, "history_seeds*").Any());
            SwitchProfile(1);
            Abandon(save);
            Check("the selected profile can abandon its save and record its own seeds",
                Gone() && HistorySeeds(state, time)?[1] == "22");
        }

        void CheckAfterDeath()
        {
            File.Delete(history);
            var defeated = Start();
            string prior = File.ReadAllText(primary);
            var opening = SaveSnapshot(defeated, time);
            string legacy = Record110(primary);
            string otherInput = Record110(primary, "i9");
            State("OnRunEnded", false, false, defeated);
            Check("death releases the live run and keeps both records", !Owns(defeated) && Pair(prior));

            State("ClearDraft");
            SetField(manager, "_startTime", time + 1);
            var ordinary = GeneratedRun("1");
            bool armed = BeginTestRun(state, ordinary);
            var save = SaveSnapshot(ordinary, time + 1);
            var loaded = Load(save);
            Check("an ordinary Custom Run with the same seed can Continue without stitching",
                !armed && !Owns(loaded) && Notice() == "None" && Pair(prior));
            Abandon(save);
            Check("abandoning the ordinary run leaves the defeated run alone",
                Pair(prior) && Notice() == "None" && !File.Exists(history));

            State("OnRunEnded", false, false, Start());
            string restart = File.ReadAllText(primary);
            File.WriteAllText(primary, legacy);
            File.WriteAllText(backup, legacy);
            var resumed = Load(opening);
            string upgraded = File.ReadAllText(primary);
            Enter(resumed, 1);
            string advanced = File.ReadAllText(primary);
            string legacyAct2 = Record110(primary);
            Check("Continue upgrades both legacy copies and advances without assigning a run ID",
                Owns(resumed) && upgraded != legacy && advanced != upgraded && Pair(advanced) &&
                !ReadJson(primary).TryGetProperty("run_id", out _) &&
                ReadJson(primary).GetProperty("results")[1].GetString() == "Full");
            State("OnRunEnded", false, false, resumed);

            string oldPrimary = new JsonObject
            {
                ["schema"] = 1, ["mod_version"] = "1.0.3", ["game_version"] = "0.115.0",
                ["run_seed"] = "1", ["start_time"] = time, ["replay_trusted"] = true,
                ["act1"] = "1", ["act2"] = "19", ["act3"] = "1",
                ["fixed_first_act"] = false, ["reseeded_acts"] = 2
            }.ToJsonString();

            void ColdAbandon(SerializableRun selected, string label, string first, string? second,
                string expected = "None")
            {
                File.WriteAllText(primary, first);
                if (second == null) File.Delete(backup);
                else File.WriteAllText(backup, second);
                string scenario = $"ordinary menu abandon with {label} (seed {selected.SerializableRng.Seed})";
                CheckLegacyMenuAbandon(mod, folder, selected, scenario + " preserves files and skips history");
                Check(scenario + $" reports {expected}", Notice() == expected, Notice());
            }

            State("ClearDraft");
            SetField(manager, "_startTime", time + 1);
            var different = GeneratedRun("2");
            Check("the different-seed Custom Run is also unstitched", !BeginTestRun(state, different));
            foreach (var selected in new[] { save, SaveSnapshot(different, time + 1) })
            {
                ColdAbandon(selected, "only a 1.0.3 primary", oldPrimary, null);
                ColdAbandon(selected, "two 1.1.0 copies", legacy, legacy);
                ColdAbandon(selected, "a lagging 1.1.0 primary", legacy, legacyAct2);
                ColdAbandon(selected, "two upgraded copies", advanced, advanced);
                ColdAbandon(selected, "a lagging upgraded backup", advanced, upgraded);
                ColdAbandon(selected, "only the backup upgraded", legacy, advanced);
                ColdAbandon(selected, "only the primary upgraded", advanced, legacy);
            }

            var broken = JsonNode.Parse(legacy);
            broken["progress_checksum"] = new string('0', 64);
            ColdAbandon(save, "two different earlier run IDs", prior, restart, "WriteFailed");
            ColdAbandon(save, "a run ID only in the backup", legacy, prior, "WriteFailed");
            ColdAbandon(save, "a damaged legacy backup", advanced, broken.ToJsonString(), "WriteFailed");
            ColdAbandon(save, "conflicting legacy inputs", otherInput, advanced, "WriteFailed");
            ColdAbandon(SaveSnapshot(different, time), "a same-second legacy run", legacy, legacy, "WriteFailed");

            var damaged = JsonNode.Parse(prior);
            damaged["progress_checksum"] = new string('0', 64);
            string invalid = damaged.ToJsonString();
            ColdAbandon(save, "bad checksums on both identified copies", invalid, invalid, "WriteFailed");
        }

        void CheckMenuProgress()
        {
            File.Delete(history);
            var previous = Start();
            Enter(previous, 1);
            var selected = SaveSnapshot(previous, time);
            Start();
            string opening = File.ReadAllText(primary);
            Abandon(selected);
            Check("an old Act 2 menu cannot remove a same-second restart still in Act 1",
                Pair(opening) && !File.Exists(history) && Notice() == "WriteFailed");

            var current = Start();
            var drawn = RelicFactory.PullNextRelicFromFront(current.Players[0], RelicRarity.Common).Id;
            Enter(current, 1);
            var matching = SaveSnapshot(current, time);
            string expected = File.ReadAllText(primary);
            SwitchProfile(1);
            Abandon(selected);
            Check("a relic already drawn distinguishes two saves with identical Act 2 RNG",
                selected.Players[0].Rng.Seed == matching.Players[0].Rng.Seed &&
                selected.Players[0].RelicGrabBag.RelicIdLists[RelicRarity.Common].Contains(drawn) &&
                !matching.Players[0].RelicGrabBag.RelicIdLists[RelicRarity.Common].Contains(drawn) &&
                Pair(expected) && Notice() == "WriteFailed" && !File.Exists(history));

            void Reject(string reason, Action<SerializableRun> damage)
            {
                var save = SaveSnapshot(current, time);
                damage(save);
                Abandon(save);
                Check($"the menu rejects {reason} without recording or deleting the run",
                    Pair(expected) && !File.Exists(history));
            }
            Reject("missing players", save => save.Players = null);
            Reject("a missing player RNG", save => save.Players[0].Rng = null);
            Reject("a conflicting player RNG", save => save.Players[0].Rng = FakeSaveRun("1", time).Players[0].Rng);
            Reject("an incomplete room history", save => save.MapPointHistory.Add(null));
            Reject("a missing relic bag", save => save.Players[0].RelicGrabBag = null);
            Reject("a null relic ID", save => save.Players[0].RelicGrabBag.RelicIdLists[RelicRarity.Common].Add(null));
            Abandon(matching);
            Check("a matching Act 2 save permits history and deletion", Gone() && RecordedAct2() && Notice() == "None");
        }

        void CheckMissingRooms()
        {
            SerializableRun ThirdAct(string second)
            {
                var run = Start(second);
                for (int act = 0; act < 3; act++)
                {
                    if (act > 0) Enter(run, act);
                    run.AppendToMapPointHistory(MapPointType.Monster, RoomType.Monster, null);
                }
                var save = SaveSnapshot(run, time);
                save.MapPointHistory = run.MapPointHistory.Select(rooms => rooms.ToList()).ToList();
                return save;
            }

            File.Delete(history);
            var stale = ThirdAct("19");
            var loaded = RunState.FromSerializable(stale);
            var current = ThirdAct("22");
            string expected = File.ReadAllText(primary);
            stale.Acts[1].SerializableRooms = null;
            SwitchProfile(1);
            Abandon(stale);
            Check("the Act 3 menu cannot infer ownership from the same RNG without Act 2 rooms",
                stale.Players[0].Rng.Seed == current.Players[0].Rng.Seed && Pair(expected) && !File.Exists(history));
            SetField(manager, "<State>k__BackingField", loaded);
            State("AdoptFromSave", stale);
            Check("Continue cannot adopt an incomplete Act 3 save", !Owns(loaded) && Pair(expected));
            Check("the complete Act 3 save can still Continue", Owns(Load(current)) && Notice() == "None");
        }

        void CheckRestoredFiles()
        {
            File.Delete(history);
            var old = Start();
            string original = File.ReadAllText(primary);
            var current = Start();
            string newer = File.ReadAllText(primary);
            File.WriteAllText(backup, original);
            using (File.Open(backup, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Enter(current, 1);
                var saved = ReadJson(primary);
                Check("a locked backup lets the verified primary save Act 2 with a warning",
                    Notice() == "WriteFailed" && saved.GetProperty("results")[1].GetString() == "Full" &&
                    StringProp(saved, "run_id") == JsonNode.Parse(newer)["run_id"].GetValue<string>());
                newer = File.ReadAllText(primary);
            }
            Check("the transition never replaces or stages over a hidden backup",
                Matches(backup, original) && !File.Exists(backup + ".pending"));
            State("OnRunEnded", true, false, current);
            Check("victory cannot delete a restored copy from a different start",
                Matches(primary, newer) && Matches(backup, original));
            SwitchProfile(1);
            Abandon(SaveSnapshot(old, time));
            Check("the menu preserves two different starts with identical seed, mode and time",
                newer != original && Matches(primary, newer) && Matches(backup, original) && !File.Exists(history));

            File.WriteAllText(primary, original);
            var loaded = Load(SaveSnapshot(old, time));
            Check("Continue works again after restoring a consistent pair", Owns(loaded) && Pair(original));
        }

        void CheckInterruptedStart(string stale, long previousTime)
        {
            File.Delete(history);
            State("OnRunEnded", false, false, Start("22", previousTime));
            string old = File.ReadAllText(stale);
            RunState current;
            using (File.Open(stale, FileMode.Open, FileAccess.Read, FileShare.None)) current = Start();
            string label = $"{Path.GetFileName(stale)} from {previousTime}";
            var opening = SaveSnapshot(current, time);
            if (previousTime == time)
            {
                string sibling = stale == primary ? backup : primary;
                string newer = File.ReadAllText(sibling);
                var earlierPlan = ReadJson(stale);
                var currentPlan = ReadJson(sibling);
                Check($"an interrupted restart leaves two distinct plans with {label}",
                    StringProp(earlierPlan, "act2") == "22" && StringProp(currentPlan, "act2") == "19" &&
                    earlierPlan.GetProperty("run_id").GetGuid() != currentPlan.GetProperty("run_id").GetGuid());

                // The Act 1 save has no run ID or Act 2 RNG to distinguish these starts.
                var ambiguous = Load(opening);
                Check($"Continue refuses both same-second plans with {label}",
                    !Owns(ambiguous) && Notice() == "Mismatch" && !(bool)State("TryGetActSeedText", ambiguous, 1, null) &&
                    Matches(stale, old) && Matches(sibling, newer), Notice());
                SwitchProfile(1);
                Abandon(opening);
                Check($"menu abandon also preserves both same-second plans with {label}",
                    Matches(stale, old) && Matches(sibling, newer) && !File.Exists(history));
                return;
            }
            var run = Load(opening);
            Enter(run, 1);
            var save = SaveSnapshot(run, time);
            var resumed = Load(save);
            Check($"Continue restores Act 2 despite {label}",
                Owns(resumed) && resumed.Rng.Seed == new RunRngSet("19").Seed && Matches(stale, old));
            SwitchProfile(1);
            Abandon(save);
            Check($"menu history needs an unambiguous match and preserves {label}",
                Matches(stale, old) && RecordedAct2());
        }

        void CheckUnidentifiedPriorRun()
        {
            File.Delete(history);
            State("OnRunEnded", false, false, Start("22", time - 1));
            string prior = Record110(primary);
            File.WriteAllText(primary, prior);
            File.WriteAllText(backup, prior);
            RunState run;
            using (File.Open(primary, FileMode.Open, FileAccess.Read, FileShare.None)) run = Start();
            string newer = File.ReadAllText(backup);
            var save = SaveSnapshot(run, time);
            Check("a locked older primary without a run ID cannot authorize the new backup",
                ReadJson(backup).GetProperty("run_id").GetGuid() != Guid.Empty &&
                !Owns(Load(save)) && Notice() == "Mismatch" && Matches(primary, prior) && Matches(backup, newer));
            SwitchProfile(1);
            Abandon(save);
            Check("menu abandon preserves an older unidentified primary and the new backup",
                Matches(primary, prior) && Matches(backup, newer) && !File.Exists(history));
        }

        void CheckMissingCopy(string missing)
        {
            var run = Start();
            File.Delete(missing);
            Enter(run, 1);
            var loaded = Load(SaveSnapshot(run, time));
            Check($"Continue repairs {Path.GetFileName(missing)} from the surviving Act 2 record",
                Owns(loaded) && loaded.Rng.Seed == new RunRngSet("19").Seed && Pair(File.ReadAllText(primary)));
        }

        void CheckRestoredSave(string? content)
        {
            var save = SaveSnapshot(Start(), time);
            string original = File.ReadAllText(primary);
            foreach (var path in new[] { primary, backup })
                File.WriteAllText(path + ".pending", Stage(path, content).ToJsonString());
            Check($"Continue preserves both originals despite a {(content == null ? "1.1.0 deletion" : "damaged payload")}",
                Owns(Load(save)) && Pair(original) && !File.Exists(primary + ".pending") && !File.Exists(backup + ".pending"));
        }

        void CheckBlockedTransition()
        {
            if (!OperatingSystem.IsWindows()) return;
            var run = Start();
            string opening = File.ReadAllText(primary);
            using (File.OpenRead(primary))
            using (File.OpenRead(backup))
                Enter(run, 1);
            Check("a blocked transition keeps both originals and stages the new progress",
                Notice() == "WriteFailed" && Pair(opening) &&
                File.Exists(primary + ".pending") && File.Exists(backup + ".pending"));
            var loaded = Load(SaveSnapshot(run, time));
            Check("Continue verifies the staged Act 2 before replacing either original",
                Owns(loaded) && Notice() == "None" && loaded.Rng.Seed == new RunRngSet("19").Seed &&
                Pair(File.ReadAllText(primary)) && ReadJson(primary).GetProperty("results")[1].GetString() == "Full" &&
                !File.Exists(primary + ".pending") && !File.Exists(backup + ".pending"));
        }

        void CheckReadOnlyCopy(string path, string sibling)
        {
            File.Delete(history);
            var run = Start();
            string opening = File.ReadAllText(path);
            var attributes = File.GetAttributes(path);
            try
            {
                File.SetAttributes(path, attributes | FileAttributes.ReadOnly);
                Enter(run, 1);
            }
            finally { File.SetAttributes(path, attributes); }
            Check($"a read-only {Path.GetFileName(path)} still lets its sibling save Act 2",
                Matches(path, opening) && ReadJson(sibling).GetProperty("results")[1].GetString() == "Full");
            var save = SaveSnapshot(run, time);
            if (path == primary)
            {
                var loaded = Load(save);
                Check("Continue repairs a lagging primary from the matching backup",
                    Owns(loaded) && Pair(File.ReadAllText(backup)) && loaded.Rng.Seed == new RunRngSet("19").Seed);
            }
            else
            {
                SwitchProfile(1);
                Abandon(save);
                Check("the matching Act 2 record permits menu cleanup of a lagging backup",
                    Gone() && RecordedAct2() && Notice() == "None");
            }
        }

        try
        {
            data.SetValue(null, folder);
            SwitchProfile(1);
            State("LoadPersisted");
            CheckLiveOwner();
            CheckMenuSelection();
            CheckAfterDeath();
            CheckMenuProgress();
            CheckMissingRooms();
            CheckRestoredFiles();
            CheckInterruptedStart(primary, time - 1);
            CheckInterruptedStart(backup, time - 1);
            CheckInterruptedStart(primary, time);
            CheckInterruptedStart(backup, time);
            CheckUnidentifiedPriorRun();
            CheckMissingCopy(primary);
            CheckMissingCopy(backup);
            CheckRestoredSave(null);
            CheckRestoredSave("""{"run_seed":null}""");
            CheckBlockedTransition();
            CheckReadOnlyCopy(primary, backup);
            CheckReadOnlyCopy(backup, primary);
        }
        finally
        {
            State("OnProfileChanged", priorProfile ?? 1);
            State("ClearDraft");
            data.SetValue(null, priorDir);
            profile.SetValue(null, priorProfile);
            SetField(manager, "_startTime", priorTime);
            SetField(manager, "<State>k__BackingField", priorRun);
            SetField(manager, "<AscensionManager>k__BackingField", priorAscension);
        }
    }
}
