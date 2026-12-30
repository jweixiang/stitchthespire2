using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

partial class Program
{
    static void VisitRecoveryChecks(Assembly mod, string dir)
    {
        try { RunVisitRecoveryChecks(mod, dir); }
        catch (Exception e) { Check("visit recovery setup and cleanup", false, e.GetBaseException().ToString()); }
    }

    static void RunVisitRecoveryChecks(Assembly mod, string dir)
    {
        const long time = 88913;
        var manager = RunManager.Instance;
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var policies = mod.GetType("StitchtheSpire2.Core.StreamPolicy");
        var data = AccessTools.Property(state, "DataDirectoryOverride");
        var profile = AccessTools.Property(state, "ProfileIdOverride");
        object State(string name, params object[] args) => AccessTools.Method(state, name).Invoke(null, args);
        object Get(string name) => AccessTools.Property(state, name).GetValue(null);
        void Hook(string type, string method, params object[] args) =>
            AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks." + type), method).Invoke(null, args);
        string Result(int act) => State("ResultFor", act).ToString();
        bool Active(RunState run) => (bool)State("IsStitchedRun", run);
        var originalData = data.GetValue(null);
        var originalProfile = profile.GetValue(null);
        var originalPolicy = Get("PreferredPolicy");
        var originalAncients = Get("PreferUniqueAncients");
        var originalPanel = Get("PanelExpanded");
        var originalDraft = ((string[])AccessTools.Field(state, "DraftSeeds").GetValue(null)).ToArray();
        var originalTime = AccessTools.Field(typeof(RunManager), "_startTime").GetValue(manager);
        var originalRun = manager.DebugOnlyGetState();
        var originalAscension = AccessTools.Field(typeof(RunManager), "<AscensionManager>k__BackingField").GetValue(manager);
        var folder = Directory.CreateDirectory(Path.Combine(dir, $"visits-{Guid.NewGuid():N}")).FullName;
        string primary = Path.Combine(folder, "active_run1.json");
        string backup = Path.Combine(folder, "active_run1.backup.json");
        string history = Path.Combine(folder, "history_seeds1.json");

        void Scenario(string label, Action scenario)
        {
            try
            {
                State("OnProfileChanged", 1);
                File.Delete(history);
                scenario();
                Check(label, true);
            }
            catch (Exception ex) { Check(label, false, ex.GetBaseException().ToString()); }
        }
        static void Require(bool condition, string detail)
        {
            if (!condition) throw new InvalidOperationException(detail);
        }
        static string Rooms(RunState run, int act) => RoomSig(run.Acts[act].GetRoomsDebug());
        static void AddPoint(RunState run) =>
            run.AppendToMapPointHistory(MapPointType.Monster, RoomType.Monster, null);
        static SerializableRun Save(RunState run, params int[] rooms)
        {
            var save = SaveSnapshot(run, time);
            save.MapPointHistory = run.MapPointHistory.Select(points => points.ToList()).ToList();
            var counts = save.MapPointHistory.Select(points => points.Count).ToArray();
            Require(counts.SequenceEqual(rooms), $"room counts [{string.Join(",", counts)}], expected [{string.Join(",", rooms)}]");
            return save;
        }
        RunState Start(string policy = "Resume", string second = "19", string third = "", bool fixedFirst = false)
        {
            SetTestOptions(state, Enum.Parse(policies, policy), false);
            State("SetDraftSeed", 0, "1");
            State("SetDraftSeed", 1, second);
            State("SetDraftSeed", 2, third);
            var run = GeneratedRun("1");
            Require(BeginTestRun(state, run, fixedFirst) && Get("ActivePolicy").ToString() == policy, "run did not start");
            run.Rng.Shuffle.NextInt();
            AddPoint(run);
            return run;
        }
        void Enter(RunState run, int act)
        {
            Require(act == run.CurrentActIndex + 1, "expected a normal act transition");
            Hook("ActTransitionHook", "BeforeSetAct", manager, act);
            SetField(run, "_currentActIndex", act);
            AddPoint(run);
        }
        RunState Load(SerializableRun save, bool live = false, bool expectActive = true)
        {
            if (!live) State("OnProfileChanged", 1);
            var run = RunState.FromSerializable(save);
            SetField(manager, "<State>k__BackingField", run);
            Hook("SavedRunHook", "AfterSavedRunLoaded", save);
            Require(Active(run) == expectActive, $"Continue in Act {save.CurrentActIndex + 1}, notice {Get("Notice")}");
            return run;
        }
        SerializableRun WhileReadOnly(string path, Func<SerializableRun> action)
        {
            if (path == null) return action();
            string before = File.ReadAllText(path);
            var attributes = File.GetAttributes(path);
            try
            {
                File.SetAttributes(path, attributes | FileAttributes.ReadOnly);
                var result = action();
                Require(File.ReadAllText(path) == before && File.ReadAllText(primary) != File.ReadAllText(backup),
                    $"expected different copies with {Path.GetFileName(path)} read-only");
                return result;
            }
            finally { File.SetAttributes(path, attributes); }
        }
        void VerifyAct(RunState run, string outcome, string seed, string rooms, int draws)
        {
            int act = run.CurrentActIndex;
            var fresh = new RunRngSet(seed);
            for (int i = 0; i < draws; i++) fresh.Shuffle.NextInt();
            var shuffle = run.Rng.Shuffle.ToSerializable();
            Require(Active(run) && Result(act) == outcome && run.Rng.Seed == fresh.Seed && Rooms(run, act) == rooms,
                $"Act {act + 1} expected {outcome} on {seed}, got {Result(act)} with root {run.Rng.Seed}");
            Require(shuffle.counter == draws && new MegaCrit.Sts2.Core.Random.Rng(shuffle).NextInt() == fresh.Shuffle.NextInt(),
                $"Act {act + 1} expected shuffle {draws} on {seed}, got {shuffle.counter}");
        }
        void Abandon(SerializableRun save, bool live)
        {
            SetField(manager, "<State>k__BackingField", null);
            if (!live) State("OnProfileChanged", 1);
            object[] args = [new ReadSaveResult<SerializableRun>(save), null];
            Hook("SavedRunHook", "BeforeSavedRunAbandoned", args);
            Hook("RunHistoryHook", "AfterRunHistoryCreated", save);
            Hook("SavedRunHook", "AfterSavedRunAbandoned", args[1], true);
        }
        void VerifyAbandoned(SerializableRun save, string second, string third)
        {
            Require(!Directory.EnumerateFiles(folder, "active_run*").Any(), "menu left an active record or pending write");
            var entry = ReadJson(history).GetProperty("entries").GetProperty(time.ToString());
            Require(StringProp(entry, "act2") == second && StringProp(entry, "act3") == third &&
                entry.GetProperty("results")[1].GetString() == (save.CurrentActIndex == 0 ? "Unplayed" : "Full") &&
                entry.GetProperty("results")[2].GetString() == (save.CurrentActIndex == 2 ? "Full" : "Unplayed"),
                "wrong menu history");
        }
        void RejectOldSave(SerializableRun old, bool live, bool abandon, bool split = false)
        {
            string expected = File.ReadAllText(primary), mirror = File.ReadAllText(backup);
            Require((expected != mirror) == split, "unexpected agreement between the two records before rejecting the old save");
            if (abandon) Abandon(old, live);
            else Load(old, live, expectActive: false);
            Require(File.Exists(primary) && File.Exists(backup), "a conflicting save deleted a record");
            Require(File.ReadAllText(primary) == expected && File.ReadAllText(backup) == mirror &&
                !File.Exists(history) && !Directory.EnumerateFiles(folder, "*.pending*").Any(),
                "the old save changed the replacement or wrote history");
        }

        try
        {
            data.SetValue(null, folder);
            profile.SetValue(null, 1);
            State("SetPanelExpanded", true);
            SetField(manager, "_startTime", time);
            string originalThird = Rooms(GeneratedRun("1"), 2);
            string nineteen = Rooms(GeneratedRun("19"), 1);
            var control22 = GeneratedRun("22");
            string twentyTwo = Rooms(control22, 1), third22 = Rooms(control22, 2);
            string[] sides = OperatingSystem.IsWindows() ? [primary, backup] : [];

            static SerializableRun Undated(RunState run)
            {
                var save = SaveSnapshot(run, 0L);
                save.MapPointHistory = run.MapPointHistory.Select(points => points.ToList()).ToList();
                return save;
            }
            Scenario("an undated Act 2 save recovers after an interrupted transition without touching a dated backup", () =>
            {
                Start(third: "22");
                string dated = File.ReadAllText(backup);
                SetField(manager, "_startTime", 0L);
                try
                {
                    var run = Start();
                    Enter(run, 1);
                    var first = Undated(run);
                    Enter(run, 2);
                    run = Load(first);
                    VerifyAct(run, "Full", "19", nineteen, 0);
                    Require(Result(2) == "Unplayed", "the game has no Act 3 save yet");
                    Enter(run, 2);
                    VerifyAct(run, "RunSeed", "1", originalThird, 1);
                    Abandon(first, live: false);
                    Require(!File.Exists(primary) && File.ReadAllText(backup) == dated && !File.Exists(history),
                        "an undated menu must only delete its own primary");
                }
                finally { SetField(manager, "_startTime", time); }
            });
            Scenario("an undated primary cannot claim another run's identical player RNG with incompatible rooms", () =>
            {
                SetField(manager, "_startTime", 0L);
                try
                {
                    var earlier = Start(third: "1");
                    Enter(earlier, 1);
                    Enter(earlier, 2);
                    var old = Undated(earlier);
                    var later = Start(second: "22", third: "1");
                    Enter(later, 1);
                    Enter(later, 2);
                    string expected = File.ReadAllText(primary);
                    Load(old, expectActive: false);
                    Require(File.ReadAllText(primary) == expected && !File.Exists(history),
                        "the undated record changed despite conflicting Act 2 rooms");
                    Load(Undated(later));
                }
                finally { SetField(manager, "_startTime", time); }
            });

            Scenario("a rollback from Act 3 requires the saved Act 2 rooms when the departure recorded them", () =>
            {
                var run = Start();
                Enter(run, 1);
                var complete = Save(run, 1, 1);
                var partial = Save(run, 1, 1);
                var loaded = RunState.FromSerializable(complete);
                partial.Acts[1].SerializableRooms = null;
                Enter(run, 2);
                RejectOldSave(partial, live: false, abandon: true);
                string expected = File.ReadAllText(primary);
                SetField(manager, "<State>k__BackingField", loaded);
                State("AdoptFromSave", partial);
                Require(!Active(loaded) && File.ReadAllText(primary) == expected && File.ReadAllText(backup) == expected,
                    "Continue rewound the record without the Act 2 rooms");
                VerifyAct(Load(complete), "Full", "19", nineteen, 0);
            });

            foreach (string held in sides)
            {
                string side = Path.GetFileName(held);
                foreach (string invalid in new[] { @"\uD800", @"\uDFFF" })
                {
                    Scenario($"a damaged {invalid} checksum in read-only {side} does not block normal transitions", () =>
                    {
                        var run = Start(third: "22");
                        var first = Save(run, 1);
                        string hash = StringProp(ReadJson(held), "progress_checksum");
                        File.WriteAllText(held, File.ReadAllText(held).Replace(hash, invalid));
                        var last = WhileReadOnly(held, () =>
                        {
                            run = Load(first);
                            Enter(run, 1);
                            Enter(run, 2);
                            return Save(run, 1, 1, 1);
                        });
                        VerifyAct(Load(last), "Full", "22", third22, 0);
                        Require(File.ReadAllText(primary) == File.ReadAllText(backup), "the unlocked file was not repaired");
                    });
                }

                Scenario($"an outdated 1.1.0 {side} cannot override the other copy's departure", () =>
                {
                    var run = Start();
                    var first = Save(run, 1);
                    string old = Record110(primary);
                    File.WriteAllText(primary, old);
                    File.WriteAllText(backup, old);
                    AddPoint(run);
                    var conflict = Save(run, 2);
                    var second = WhileReadOnly(held, () =>
                    {
                        run = Load(first);
                        Enter(run, 1);
                        return Save(run, 1, 1);
                    });
                    RejectOldSave(conflict, live: false, abandon: false, split: true);
                    VerifyAct(Load(second), "Full", "19", nineteen, 0);
                });

                foreach (var (legacy, split) in new[] { (false, false), (true, false), (true, true) })
                Scenario(split ? $"an interrupted 1.1.0 write leaves only {side} ahead during a second Act 2 entry" :
                    $"reloading Act 1 replaces the old shuffle in read-only {side} once unlocked (v1.1.0: {legacy})", () =>
                {
                    var run = Start();
                    var first = Save(run, 1);
                    string earlier = split ? Record110(primary) : null;
                    Enter(run, 1);
                    if (legacy)
                    {
                        string original = Record110(primary);
                        File.WriteAllText(held, original);
                        File.WriteAllText(held == primary ? backup : primary, earlier ?? original);
                    }
                    var second = WhileReadOnly(held, () =>
                    {
                        run = Load(first);
                        Require(Result(1) == "Unplayed" && Result(2) == "Unplayed", "the game is still in Act 1");
                        run.Rng.Shuffle.NextInt();
                        Enter(run, 1);
                        Require(Get("Notice").ToString() == "WriteFailed", "the stale copy should be read-only");
                        return Save(run, 1, 1);
                    });
                    run = Load(second);
                    VerifyAct(run, "Full", "19", nineteen, 0);
                    Require(File.ReadAllText(primary) == File.ReadAllText(backup), "the stale copy was not repaired");
                    Enter(run, 2);
                    VerifyAct(run, "RunSeed", "1", originalThird, 2);
                });

                Scenario($"Continue keeps Act 3 on repeated loads while {side} still holds Act 1", () =>
                {
                    var run = Start(third: "1");
                    var third = WhileReadOnly(held, () =>
                    {
                        Enter(run, 1);
                        Enter(run, 2);
                        var saved = Save(run, 1, 1, 1);
                        for (int attempt = 0; attempt < 2; attempt++)
                        {
                            VerifyAct(Load(saved), "Full", "1", originalThird, 1);
                            Require(Get("Notice").ToString() == "WriteFailed", "the stale copy should be read-only");
                        }
                        return saved;
                    });
                    VerifyAct(Load(third), "Full", "1", originalThird, 1);
                    Require(File.ReadAllText(primary) == File.ReadAllText(backup), "both files must agree after repair");
                });
            }

            foreach (bool live in new[] { false, true })
            foreach (bool abandon in new[] { false, true })
            {
                string menu = live ? "live" : "cold";
                string action = abandon ? "menu" : "Continue";

                Scenario($"{menu} {action} and history reject the wrong Act 1 player seed", () =>
                {
                    var run = Start(third: "22");
                    var correct = Save(run, 1);
                    var wrong = Save(run, 1);
                    wrong.Players[0].Rng.Seed++;
                    Require(correct.Players[0].Rng.Seed != wrong.Players[0].Rng.Seed,
                        "the control must keep the actual player seed");
                    State("RecordHistorySeeds", wrong);
                    Require(!File.Exists(history), "live history accepted the wrong player seed");
                    RejectOldSave(wrong, live, abandon);
                    State("OnProfileChanged", 1);
                    SetField(manager, "<State>k__BackingField", null);
                    State("RecordHistorySeeds", wrong);
                    Require(!File.Exists(history), "disk history accepted the wrong player seed");
                    if (abandon)
                    {
                        Abandon(correct, false);
                        VerifyAbandoned(correct, "19", "22");
                    }
                    else
                    {
                        run = Load(correct);
                        Enter(run, 1);
                        VerifyAct(run, "Full", "19", nineteen, 0);
                    }
                });

                Scenario($"{menu} {action} rejects an Act 1 save with more rooms than the recorded departure", () =>
                {
                    var earlier = Start(third: "1");
                    AddPoint(earlier);
                    var old = Save(earlier, 2);
                    var run = Start(third: "22");
                    var openingSave = Save(run, 1);
                    Enter(run, 1);
                    Require(old.StartTime == openingSave.StartTime &&
                        old.Players[0].Rng.Seed == openingSave.Players[0].Rng.Seed,
                        "the two Act 1 saves must have the same time and player seed");
                    RejectOldSave(old, live, abandon);
                    if (abandon)
                    {
                        Abandon(openingSave, false);
                        VerifyAbandoned(openingSave, "19", "22");
                    }
                    else
                    {
                        run = Load(openingSave);
                        Require(Result(1) == "Unplayed" && Result(2) == "Unplayed" &&
                            File.ReadAllText(primary) == File.ReadAllText(backup), "failed to restore the opening");
                        Enter(run, 1);
                        VerifyAct(run, "Full", "19", nineteen, 0);
                    }
                });

                foreach (int act in new[] { 0, 1 })
                foreach (string held in sides.Prepend(null))
                {
                    string copies = held == null ? "both current" : $"{Path.GetFileName(held)} behind";
                    Scenario($"{menu} {action} rejects a relic absent before Act {act + 1} departure ({copies})", () =>
                    {
                        var earlier = Start(third: "1");
                        if (act == 1) Enter(earlier, 1);
                        var drawn = RelicFactory.PullNextRelicFromFront(earlier.Players[0], RelicRarity.Common).Id;
                        var old = act == 0 ? Save(earlier, 1) : Save(earlier, 1, 1);
                        var run = Start(third: "22");
                        if (act == 1) Enter(run, 1);
                        var current = WhileReadOnly(held, () =>
                        {
                            var save = act == 0 ? Save(run, 1) : Save(run, 1, 1);
                            RelicFactory.PullNextRelicFromFront(run.Players[0], RelicRarity.Rare);
                            Enter(run, act + 1);
                            return save;
                        });
                        Require(current.Players[0].RelicGrabBag.RelicIdLists[RelicRarity.Common].Contains(drawn) &&
                            !old.Players[0].RelicGrabBag.RelicIdLists[RelicRarity.Common].Contains(drawn),
                            "the old run must have drawn a relic the replacement kept");
                        RejectOldSave(old, live, abandon, held != null);
                        if (abandon)
                        {
                            Abandon(current, false);
                            VerifyAbandoned(current, "19", "22");
                        }
                        else
                        {
                            run = Load(current);
                            Require(Result(act + 1) == "Unplayed" && File.ReadAllText(primary) == File.ReadAllText(backup),
                                "a valid save before the later draw must still load and repair both records");
                            Enter(run, act + 1);
                            VerifyAct(run, "Full", act == 0 ? "19" : "22", act == 0 ? nineteen : third22, 0);
                        }
                    });
                }

                foreach (string policy in new[] { "Resume", "Continue", "Reset" })
                {
                    Scenario($"{policy} {menu} {action} rejects extra Act 1 rooms on a first Act 2 visit", () =>
                    {
                        var earlier = Start(policy, third: "1");
                        AddPoint(earlier);
                        Enter(earlier, 1);
                        var old = Save(earlier, 2, 1);
                        var run = Start(policy, third: "22");
                        Enter(run, 1);
                        var current = Save(run, 1, 1);
                        Require(old.StartTime == current.StartTime && old.Players[0].Rng.Seed == current.Players[0].Rng.Seed &&
                            BagSig(earlier.Players[0].RelicGrabBag) == BagSig(run.Players[0].RelicGrabBag) &&
                            Rooms(earlier, 1) == Rooms(run, 1), "only the Act 1 room counts should distinguish these visits");
                        RejectOldSave(old, live, abandon);
                        if (abandon)
                        {
                            Abandon(current, live);
                            VerifyAbandoned(current, "19", "22");
                        }
                        else
                        {
                            run = Load(current, live);
                            VerifyAct(run, "Full", "19", nineteen, 0);
                            Require(Result(2) == "Unplayed", "the save is still in Act 2");
                            Enter(run, 2);
                            VerifyAct(run, "Full", "22", third22, 0);
                        }
                    });
                }

                foreach (string held in sides.Prepend(null))
                {
                    string copies = held == null ? "both current" : $"{Path.GetFileName(held)} behind";
                    foreach (int act in new[] { 0, 1, 2 })
                    {
                        Scenario($"{menu} {action} uses the Act {act + 1} save after the mod recorded Act 3 ({copies})", () =>
                        {
                            var run = Start(third: "1");
                            var first = Save(run, 1);
                            Enter(run, 1);
                            var second = Save(run, 1, 1);
                            var third = WhileReadOnly(held, () =>
                            {
                                Enter(run, 2);
                                return Save(run, 1, 1, 1);
                            });
                            var saved = act == 0 ? first : act == 1 ? second : third;
                            if (abandon)
                            {
                                Abandon(saved, live);
                                VerifyAbandoned(saved, "19", "1");
                                return;
                            }

                            run = Load(saved, live);
                            Require(Result(1) == (act == 0 ? "Unplayed" : "Full") &&
                                Result(2) == (act < 2 ? "Unplayed" : "Full") &&
                                File.ReadAllText(primary) == File.ReadAllText(backup) && !File.Exists(history),
                                "the saved act and the recovered copies disagree");
                            if (act == 0) Enter(run, 1);
                            if (act < 2)
                            {
                                VerifyAct(run, "Full", "19", nineteen, 0);
                                Enter(run, 2);
                            }
                            VerifyAct(run, "Full", "1", originalThird, 1);
                        });
                    }
                }

                Scenario($"{menu} {action} rejects a rollback to different Act 2 rooms with the same seeds", () =>
                {
                    var earlier = Start(fixedFirst: true);
                    Enter(earlier, 1);
                    var old = Save(earlier, 1, 1);
                    var run = Start();
                    Enter(run, 1);
                    var current = Save(run, 1, 1);
                    Require(old.StartTime == current.StartTime && old.Players[0].Rng.Seed == current.Players[0].Rng.Seed &&
                        BagSig(earlier.Players[0].RelicGrabBag) == BagSig(run.Players[0].RelicGrabBag) &&
                        RoomSig(RoomSet.FromSave(old.Acts[1].SerializableRooms)) != RoomSig(RoomSet.FromSave(current.Acts[1].SerializableRooms)),
                        "the fixed and random openings must produce different Act 2 rooms with matching RNG seeds and relics");
                    Enter(run, 2);
                    RejectOldSave(old, live, abandon);
                    if (abandon)
                    {
                        Abandon(current, false);
                        VerifyAbandoned(current, "19", "1");
                    }
                    else
                    {
                        run = Load(current);
                        VerifyAct(run, "Full", "19", nineteen, 0);
                        Require(Result(2) == "Unplayed", "the matching save should rewind Act 3");
                        Enter(run, 2);
                        VerifyAct(run, "RunSeed", "1", originalThird, 1);
                    }
                });

                Scenario($"{menu} {action} distinguishes same-second Act 3 saves by Act 2 rooms alone", () =>
                {
                    RunState Third(string seed, string rooms)
                    {
                        var run = Start(second: seed, third: "1");
                        Enter(run, 1);
                        VerifyAct(run, "Full", seed, rooms, 0);
                        Enter(run, 2);
                        VerifyAct(run, "Full", "1", originalThird, 1);
                        return run;
                    }
                    var first = Third("19", nineteen);
                    var old = Save(first, 1, 1, 1);
                    var replacement = Third("22", twentyTwo);
                    var current = Save(replacement, 1, 1, 1);
                    Require(old.StartTime == current.StartTime && AncientRngState(first) == AncientRngState(replacement) &&
                        BagSig(first.Players[0].RelicGrabBag) == BagSig(replacement.Players[0].RelicGrabBag) &&
                        nineteen != twentyTwo && RoomSig(RoomSet.FromSave(old.Acts[1].SerializableRooms)) == nineteen &&
                        RoomSig(RoomSet.FromSave(current.Acts[1].SerializableRooms)) == twentyTwo,
                        "the saves must agree on RNGs and relics and have different Act 2 rooms");
                    RejectOldSave(old, live, abandon);
                    if (abandon)
                    {
                        Abandon(current, false);
                        VerifyAbandoned(current, "22", "1");
                    }
                    else
                    {
                        var loaded = Load(current);
                        VerifyAct(loaded, "Full", "1", originalThird, 1);
                        Require(Result(1) == "Full" && Rooms(loaded, 1) == twentyTwo, "wrong Act 2 rooms after Continue");
                    }
                });
            }
        }
        finally
        {
            try
            {
                State("OnProfileChanged", 1);
                SetTestOptions(state, originalPolicy, (bool)originalAncients);
                State("SetPanelExpanded", originalPanel);
                for (int i = 0; i < originalDraft.Length; i++) State("SetDraftSeed", i, originalDraft[i]);
            }
            finally
            {
                data.SetValue(null, originalData);
                profile.SetValue(null, originalProfile);
                SetField(manager, "_startTime", originalTime);
                SetField(manager, "<State>k__BackingField", originalRun);
                SetField(manager, "<AscensionManager>k__BackingField", originalAscension);
                foreach (string file in Directory.EnumerateFiles(folder)) File.Delete(file);
                Directory.Delete(folder);
            }
        }
    }
}
