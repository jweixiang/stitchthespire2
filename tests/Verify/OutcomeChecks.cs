using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Modifiers;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

partial class Program
{
    static bool FailRelicInstall(ref int __result)
    {
        __result = -1;
        return false;
    }

    static SerializableRun SaveSnapshot(RunState run, long time) => new()
    {
        IsCustomGame = run.IsCustomGame,
        GameMode = run.GameMode,
        Ascension = run.AscensionLevel,
        StartTime = time,
        CurrentActIndex = run.CurrentActIndex,
        Acts = run.Acts.Select(a => a.ToSave()).ToList(),
        Players = run.Players.Select(p => p.ToSerializable()).ToList(),
        Modifiers = run.Modifiers.Select(m => m.ToSerializable()).ToList(),
        SerializableOdds = run.Odds.ToSerializable(),
        SerializableSharedRelicGrabBag = run.SharedRelicGrabBag.ToSerializable(),
        SerializableRng = run.Rng.ToSerializable(),
        ExtraFields = run.ExtraFields.ToSerializable(),
        EventsSeen = new(),
        VisitedMapCoords = new(),
        MapPointHistory = new()
    };

    static void RemoveVisitFields(JsonObject record)
    {
        record.Remove("visit");
        record.Remove("before_backtrack");
        record.Remove("earlier_visits");
        record.Remove("superseded_progress");
        record.Remove("older_progress");
    }

    static void CheckUpgradeFrom105(string primary, string backup, SerializableRun saved, Func<SerializableRun, RunState> load)
    {
        // 1.0.5 had no policy, Ancient option or suspended opening streams.
        var previous = JsonNode.Parse(File.ReadAllText(primary)).AsObject();
        previous["mod_version"] = "1.0.5";
        previous.Remove("run_id");
        previous.Remove("stream_policy");
        previous.Remove("avoid_repeat_ancients");
        previous.Remove("run_seed_snapshot");
        previous.Remove("progress_checksum");
        previous.Remove("plan_checksum");
        RemoveVisitFields(previous);
        var expected = previous.DeepClone();
        expected["mod_version"] = ExpectedModVersion;
        expected["stream_policy"] = "Reset";
        expected["avoid_repeat_ancients"] = false;
        foreach (bool fromBackup in new[] { false, true })
        {
            File.Delete(fromBackup ? primary : backup);
            File.WriteAllText(fromBackup ? backup : primary, previous.ToJsonString());
            var loaded = load(saved);
            var upgraded = JsonNode.Parse(File.ReadAllText(primary)).AsObject();
            bool hasChecksum = upgraded["progress_checksum"]?.GetValue<string>().Length == 64;
            bool hasPlanChecksum = upgraded["plan_checksum"]?.GetValue<string>().Length == 64;
            upgraded.Remove("progress_checksum");
            upgraded.Remove("plan_checksum");
            Check($"1.0.5 {saved.GameMode} {(fromBackup ? "backup" : "primary")} resumes and upgrades both copies",
                loaded.Rng.Seed == new RunRngSet("19").Seed &&
                hasChecksum && hasPlanChecksum && JsonNode.DeepEquals(upgraded, expected) &&
                File.Exists(backup) && File.ReadAllText(backup) == File.ReadAllText(primary));
        }
    }

    static void OutcomeChecks(Assembly mod, string dir)
    {
        const long time = 88001;
        string primary = Path.Combine(dir, "active_run1.json");
        string backup = Path.Combine(dir, "active_run1.backup.json");
        string history = Path.Combine(dir, "history_seeds1.json");
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var replay = mod.GetType("StitchtheSpire2.Core.ActRoomReplay");
        var display = mod.GetType("StitchtheSpire2.UI.SeedDisplay");
        var historySeeds = mod.GetType("StitchtheSpire2.UI.RunHistorySeeds");
        var lang = mod.GetType("StitchtheSpire2.Core.L10n");
        var transition = mod.GetType("StitchtheSpire2.Hooks.ActTransitionHook");
        var loader = mod.GetType("StitchtheSpire2.Hooks.SavedRunHook");
        object Call(Type type, string name, params object[] args) =>
            AccessTools.Method(type, name).Invoke(null, args);
        object State(string name, params object[] args) => Call(state, name, args);
        string Notice() => AccessTools.Property(state, "Notice").GetValue(null).ToString();
        string Text(RunState run) => (string)Call(display, "Readout", run, run.CurrentActIndex);
        string RunHint(RunState run) => (string)Call(display, "ReadoutTooltip", run);
        string Tooltip(string seed, string[] inputs, int act) =>
            (string)Call(historySeeds, "SeedTooltip", seed, inputs, act);
        JsonElement History() => ReadJson(history).GetProperty("entries").GetProperty(time.ToString());
        void Begin(RunState run, string second = "19", string third = "22")
        {
            State("ClearDraft");
            State("SetDraftSeed", 1, second);
            State("SetDraftSeed", 2, third);
            BeginTestRun(state, run);
        }
        void Enter(RunState run, int index)
        {
            Call(transition, "BeforeSetAct", RunManager.Instance, index);
            SetField(run, "_currentActIndex", index);
        }
        RunState Load(SerializableRun save)
        {
            State("OnProfileChanged", 1);
            var loaded = RunState.FromSerializable(save);
            SetField(RunManager.Instance, "<State>k__BackingField", loaded);
            Call(loader, "AfterSavedRunLoaded", save);
            return loaded;
        }

        Call(lang, "SetLanguageOverrideForTest", "zhs");
        SetField(RunManager.Instance, "_startTime", time);
        const string juzu = "RELIC.JUZU_BRACELET";
        var target = GeneratedRun("48", modifier: ModelDb.Modifier<DeadlyEvents>().ToMutable());
        var run = GeneratedRun("1", modifier: ModelDb.Modifier<DeadlyEvents>().ToMutable());
        string shared = BagSig(run.SharedRelicGrabBag);
        Begin(run, "48", "");
        Check("Deadly Events removes Juzu before stitching and still passes room validation",
            !BagContains(BagSig(run.Players[0].RelicGrabBag), juzu) &&
            (bool)Call(replay, "VerifyAgainstLiveRun", run));
        Enter(run, 1);
        Check("1 -> 48 with Deadly Events matches the restricted queue and rooms",
            BagSig(run.Players[0].RelicGrabBag) == BagSig(target.Players[0].RelicGrabBag) &&
            RoomSig(run.Acts[1].GetRoomsDebug()) == RoomSig(target.Acts[1].GetRoomsDebug()) &&
            BagSig(run.SharedRelicGrabBag) == shared);
        Check("first common reward respects modifier removal",
            RelicFactory.PullNextRelicFromFront(run.Players[0], RelicRarity.Common).Id.ToString() != juzu);
        Enter(run, 2);
        Check("blank Act 3 also preserves modifier removal",
            !BagContains(BagSig(run.Players[0].RelicGrabBag), juzu));

        var final = GeneratedRun("22");
        run = GeneratedRun("1");
        Begin(run);
        Enter(run, 1);
        Check("full switch shows only the map seed and keeps a per-profile backup",
            Text(run) == "19" && State("ResultFor", 1).ToString() == "Full" &&
            File.ReadAllText(primary) == File.ReadAllText(backup));
        Check("trusted replay leaves the in-run tooltip clear", RunHint(run) == "");
        run.Rng.Shuffle.NextInt(10);
        run.Players[0].PlayerRng.Shops.NextInt(10);
        var saved = SaveSnapshot(run, time);
        var shuffle = run.Rng.Shuffle.NextInt();
        var shops = run.Players[0].PlayerRng.Shops.NextInt();
        string valid = File.ReadAllText(primary);
        CheckUpgradeFrom105(primary, backup, saved, Load);
        // Restore this run's actual backup. The upgrade fixture has a
        // different plan checksum and no run ID.
        File.WriteAllText(backup, valid);
        File.Delete(primary);
        var loaded = Load(saved);
        Check("missing primary recovers by seed and time, with a visible notice",
            Notice() == "RecoveredMissing" && Text(loaded) == "19 · 记录缺失·已恢复" &&
            File.Exists(primary) && loaded.Rng.Seed == run.Rng.Seed);
        Check("recovery leaves the exact saved shuffle and shop progress intact",
            loaded.Rng.Shuffle.NextInt() == shuffle && loaded.Players[0].PlayerRng.Shops.NextInt() == shops);
        Enter(loaded, 2);
        Check("recovered Act 3 still uses seed 22",
            loaded.Rng.Seed == final.Rng.Seed &&
            RoomSig(loaded.Acts[2].GetRoomsDebug()) == RoomSig(final.Acts[2].GetRoomsDebug()));
        File.WriteAllText(primary, "{");
        loaded = Load(saved);
        Check("damaged primary recovers and drops transitions ahead of the game save",
            Notice() == "RecoveredCorrupt" && loaded.Rng.Seed == run.Rng.Seed &&
            ReadJson(primary).GetProperty("results")[2].GetString() == "Unplayed");
        File.WriteAllText(primary, "{}");
        loaded = Load(saved);
        Check("valid JSON without run data also recovers from backup",
            Notice() == "RecoveredCorrupt" && loaded.Rng.Seed == run.Rng.Seed);
        var incomplete = JsonNode.Parse(valid);
        incomplete.AsObject().Remove("results");
        incomplete.AsObject().Remove("inputs");
        File.WriteAllText(primary, incomplete.ToJsonString());
        loaded = Load(saved);
        Check("a current record without results and inputs requires recovery",
            Notice() == "RecoveredCorrupt" && State("ResultFor", 1).ToString() == "Full");
        incomplete = JsonNode.Parse(valid);
        incomplete.AsObject().Remove("game_mode");
        File.WriteAllText(primary, incomplete.ToJsonString());
        loaded = Load(saved);
        Check("a current record without game_mode requires recovery",
            Notice() == "RecoveredCorrupt" && StringProp(ReadJson(primary), "game_mode") == "Standard");
        foreach (string key in new[] { "stream_policy", "avoid_repeat_ancients" })
        {
            var missingOption = JsonNode.Parse(File.ReadAllText(primary)).AsObject();
            missingOption.Remove(key);
            File.WriteAllText(primary, missingOption.ToJsonString());
            loaded = Load(saved);
            Check($"a missing {key} restores the saved preference from the backup",
                Notice() == "RecoveredCorrupt" && ReadJson(primary).TryGetProperty(key, out _));
        }
        // Missing fields must not acquire the defaults for a blank act or a
        // successful replay. Compare both files before another act writes them.
        foreach (string key in new[] { "act1", "act2", "act3", "fixed_first_act", "replay_trusted" })
        {
            var partial = JsonNode.Parse(valid).AsObject();
            partial.Remove(key);
            File.WriteAllText(backup, valid);
            File.WriteAllText(primary, partial.ToJsonString());
            loaded = Load(saved);
            Check($"a missing {key} cannot replace the complete backup",
                Notice() == "RecoveredCorrupt" && File.ReadAllText(primary) == valid &&
                File.ReadAllText(backup) == valid && loaded.Rng.Seed == run.Rng.Seed);
        }
        var futureAct = JsonNode.Parse(valid);
        futureAct["act3"] = "51";
        File.WriteAllText(backup, valid);
        File.WriteAllText(primary, futureAct.ToJsonString());
        loaded = Load(saved);
        Check("a changed future act is recovered from the original input and backup",
            Notice() == "RecoveredCorrupt" && File.ReadAllText(backup) == valid);
        Enter(loaded, 2);
        Check("the recovered future act still switches to 22", loaded.Rng.Seed == final.Rng.Seed);
        futureAct["act3"] = null;
        File.WriteAllText(primary, futureAct.ToJsonString());
        File.Delete(backup);
        loaded = Load(saved);
        Check("an incomplete active record without a backup stays untouched",
            Notice() == "Corrupt" && !(bool)State("IsStitchedRun", loaded) &&
            File.ReadAllText(primary) == futureAct.ToJsonString() && !File.Exists(backup));
        incomplete["mod_version"] = "1.0.4";
        incomplete.AsObject().Remove("run_id");
        RemoveVisitFields(incomplete.AsObject());
        incomplete.AsObject().Remove("plan_checksum");
        incomplete.AsObject().Remove("progress_checksum");
        incomplete.AsObject().Remove("stream_policy");
        incomplete.AsObject().Remove("avoid_repeat_ancients");
        incomplete.AsObject().Remove("run_seed_snapshot");
        File.WriteAllText(primary, incomplete.ToJsonString());
        File.Delete(backup);
        loaded = Load(saved);
        Check("1.0.4 Standard upgrades without a backup or lost seeds",
            Notice() == "None" && Text(loaded) == "19" && StringProp(ReadJson(primary), "game_mode") == "Standard" &&
            StringProp(ReadJson(primary), "act3") == "22");
        incomplete.AsObject().Remove("results");
        incomplete.AsObject().Remove("inputs");
        File.WriteAllText(primary, incomplete.ToJsonString());
        loaded = Load(saved);
        Check("a partial 1.0.4 record cannot pass as a legacy record",
            Notice() == "RecoveredCorrupt" && Text(loaded) == "19 · 记录损坏·已恢复");

        File.Delete(primary);
        File.Delete(backup);
        loaded = Load(saved);
        Check("no files with a switched player seed warns, preserves streams and stops stitching",
            Notice() == "Missing" && Text(loaded).Contains("缺失") &&
            !(bool)State("IsStitchedRun", loaded) && loaded.Rng.Shuffle.NextInt() == shuffle &&
            loaded.Players[0].PlayerRng.Shops.NextInt() == shops && !File.Exists(primary));
        var vanilla = Load(SaveSnapshot(GeneratedRun("1"), time));
        Check("ordinary Custom Continue without records stays silent",
            Notice() == "None" && Text(vanilla) == "");
        File.WriteAllText(primary, "null");
        loaded = Load(saved);
        Check("unreadable record without a backup warns without overwriting it",
            Notice() == "Corrupt" && Text(loaded).Contains("损坏") && File.ReadAllText(primary) == "null");
        var changed = JsonNode.Parse(valid);
        changed["start_time"] = time + 1;
        File.WriteAllText(backup, changed.ToJsonString());
        File.Delete(primary);
        loaded = Load(saved);
        Check("backup with same seed and wrong start time is ignored",
            Notice() == "Missing" && !(bool)State("IsStitchedRun", loaded) && !File.Exists(primary));
        File.WriteAllText(primary, changed.ToJsonString());
        File.WriteAllText(backup, valid);
        loaded = Load(saved);
        Check("mismatched primary is not bypassed by a matching backup",
            Notice() == "Mismatch" && !(bool)State("IsStitchedRun", loaded));
        changed["start_time"] = time;
        changed["schema"] = 99;
        File.WriteAllText(primary, changed.ToJsonString());
        loaded = Load(saved);
        Check("unsupported primary is not bypassed by a matching backup",
            Notice() == "Incompatible" && Text(loaded).Contains("不兼容"));
        changed["schema"] = 1;
        changed["mod_version"] = "1.2.0";
        File.WriteAllText(primary, changed.ToJsonString());
        loaded = Load(saved);
        Check("1.2.0 primary blocks adoption even with a matching current backup",
            Notice() == "Incompatible" && !(bool)State("IsStitchedRun", loaded) &&
            File.ReadAllText(primary) == changed.ToJsonString() && File.ReadAllText(backup) == valid);
        changed["stream_policy"] = "FuturePolicy";
        File.WriteAllText(primary, changed.ToJsonString());
        loaded = Load(saved);
        Check("an unknown future stream option cannot make an incompatible record look corrupt",
            Notice() == "Incompatible" && !(bool)State("IsStitchedRun", loaded) &&
            File.ReadAllText(primary) == changed.ToJsonString() && File.ReadAllText(backup) == valid);
        changed = JsonNode.Parse(valid);
        changed["act2"] = "20";
        File.WriteAllText(primary, changed.ToJsonString());
        loaded = Load(saved);
        Check("a valid-looking record with the wrong act seed cannot change the root",
            Notice() == "Mismatch" && loaded.Rng.Seed == new RunRngSet("1").Seed);
        State("RecordHistorySeeds", saved);
        Check("a refused act seed cannot leak into history", !File.Exists(history));
        AbandonFromMenu(mod, saved);
        Check("menu abandon preserves both copies when the primary has a conflicting act seed",
            Notice() == "WriteFailed" && File.ReadAllText(primary) == changed.ToJsonString() &&
            File.ReadAllText(backup) == valid);
        File.WriteAllText(primary, valid);
        AbandonFromMenu(mod, saved);
        Check("abandon clears backup and warning", !File.Exists(primary) && !File.Exists(backup) && Notice() == "None");

        run = GeneratedRun("1");
        Begin(run, "19", "");
        Call(replay, "Restore", false, "test");
        State("RefreshActiveRecord");
        Check("a failed opening check is visible on the in-run seed tooltip in Act 1",
            Text(run) == "1" && RunHint(run).Contains("只有地图") && RunHint(FakeRun("OTHER", true)) == "");
        var untrusted = JsonNode.Parse(File.ReadAllText(primary)).AsObject();
        untrusted.Remove("replay_trusted");
        File.WriteAllText(primary, untrusted.ToJsonString());
        run = Load(SaveSnapshot(run, time));
        Check("a lost replay verdict recovers the failed self-check before Act 2",
            Notice() == "RecoveredCorrupt" && !ReadJson(backup).GetProperty("replay_trusted").GetBoolean() &&
            File.ReadAllText(primary) == File.ReadAllText(backup));
        Check("the in-run tooltip preserves both backup recovery and the map-only warning",
            RunHint(run).Contains("已恢复") && RunHint(run).Contains("只有地图"));
        run = Load(SaveSnapshot(run, time));
        Check("Act 1 shows just the run seed when replay is unavailable", Text(run) == "1");
        Enter(run, 1);
        Check("map-only switch shows just the map seed", Text(run) == "19");
        saved = SaveSnapshot(run, time);
        loaded = Load(saved);
        foreach (var (locale, message) in new[] { ("eng", "only the map"), ("zht", "只有地圖"), ("zhs", "只有地图") })
        {
            Call(lang, "SetLanguageOverrideForTest", locale);
            Check($"the {locale} map-only tooltip survives Continue", RunHint(loaded).Contains(message));
        }
        State("SetDraftSeed", 0, "DIFFERENT");
        State("RecordHistorySeeds", saved);
        var entry = History();
        Check("map-only and unplayed results persist separately from effective map seeds",
            Text(loaded) == "19" && entry.GetProperty("results")[1].GetString() == "MapOnly" &&
            entry.GetProperty("results")[2].GetString() == "Unplayed" && StringProp(entry, "act3") == "1");
        Check("history retains blank ACT1 and ACT3 after restart and draft edits",
            entry.GetProperty("inputs").EnumerateArray().Select(e => e.GetString())
                .SequenceEqual(new[] { "", "19", "" }));
        run = GeneratedRun("1");
        Begin(run, "19", "1");
        var fault = new Harmony("stitch.verify.relicfailure");
        var install = AccessTools.Method(mod.GetType("StitchtheSpire2.Core.RelicBagStitch"), "TryInstall");
        var before = BagSig(run.Players[0].RelicGrabBag);
        fault.Patch(install, prefix: new HarmonyMethod(typeof(Program), nameof(FailRelicInstall)));
        try { Enter(run, 1); }
        finally { fault.Unpatch(install, HarmonyPatchType.All, fault.Id); }
        Check("relic failure keeps the previous bag and shows only the map seed",
            Text(run) == "19" && BagSig(run.Players[0].RelicGrabBag) == before);
        saved = SaveSnapshot(run, time);
        loaded = Load(saved);
        Check("relic fallback survives a real reload and still restores the act root",
            Text(loaded) == "19" && State("ResultFor", 1).ToString() == "RelicFallback" &&
            loaded.Rng.Seed == new RunRngSet("19").Seed);
        string[] inputs = { "", "i9", "1" };
        Check("history tooltip shows the seed and original input without the outcome",
            Tooltip("19", inputs, 1) == "19\n输入　i9");
        string[] spaced = [" ", "  i9　", "　"];
        Check("Simplified Chinese labels a whitespace-only field as blank",
            Tooltip("1", spaced, 0) == "1\n输入　留空" && Tooltip("19", spaced, 1) == "19\n输入　  i9　");
        Call(lang, "SetLanguageOverrideForTest", "zht");
        Check("Traditional Chinese labels a full-width space as blank",
            Tooltip("1", spaced, 2) == "1\n輸入　留空" && Tooltip("19", spaced, 1) == "19\n輸入　  i9　");
        Check("Traditional Chinese shows the seed and preserves blank inputs on hover",
            Text(loaded) == "19" && Tooltip("1", inputs, 0) == "1\n輸入　留空");
        Call(lang, "SetLanguageOverrideForTest", "eng");
        Check("English distinguishes a blank input from an unknown spelling",
            Tooltip("1", spaced, 0) == "1\nInput  Blank" && Tooltip("19", spaced, 1) == "19\nInput    i9　" &&
            Tooltip("1", new string[] { null, "", "" }, 0) == "1");
        Check("English shows the seed and preserves the original spelling on hover",
            Text(loaded) == "19" && Tooltip("19", inputs, 1) == "19\nInput  i9");
        Check("older history without inputs shows only the seed on hover", Tooltip("19", null, 1) == "19");
        Enter(loaded, 2);
        saved = SaveSnapshot(loaded, time);
        State("OnProfileChanged", 1);
        State("RecordHistorySeeds", saved);
        entry = History();
        Check("menu abandon keeps fallback and explicitly repeated run seed",
            entry.GetProperty("results")[1].GetString() == "RelicFallback" &&
            entry.GetProperty("inputs")[2].GetString() == "1" &&
            entry.GetProperty("results")[2].GetString() == "Full");
        run = GeneratedRun("1");
        Begin(run, "i9", "oI");
        Enter(run, 1);
        saved = SaveSnapshot(run, time);
        loaded = Load(saved);
        State("RecordHistorySeeds", saved);
        entry = History();
        Check("literal inputs survive Continue separately from canonical seeds",
            entry.GetProperty("inputs")[1].GetString() == "i9" &&
            entry.GetProperty("inputs")[2].GetString() == "oI" &&
            StringProp(entry, "act2") == "19" && StringProp(entry, "act3") == "01");
        var legacy = JsonNode.Parse(valid);
        legacy["mod_version"] = "1.0.3";
        legacy.AsObject().Remove("run_id");
        RemoveVisitFields(legacy.AsObject());
        legacy.AsObject().Remove("plan_checksum");
        legacy.AsObject().Remove("progress_checksum");
        legacy.AsObject().Remove("stream_policy");
        legacy.AsObject().Remove("avoid_repeat_ancients");
        legacy.AsObject().Remove("run_seed_snapshot");
        legacy.AsObject().Remove("game_mode");
        legacy.AsObject().Remove("inputs");
        legacy.AsObject().Remove("results");
        File.Delete(backup); // The preceding literal-input test started a separate run.
        File.WriteAllText(primary, legacy.ToJsonString());
        loaded = Load(saved);
        Check("1.0.3 restores its root without inventing an old relic result or ACT1 input",
            loaded.Rng.Seed == new RunRngSet("19").Seed && Text(loaded) == "19" &&
            State("ResultFor", 1).ToString() == "LegacyStitched" &&
            ReadJson(primary).GetProperty("inputs")[0].ValueKind == JsonValueKind.Null);
        State("OnRunEnded", false, true, loaded);
        Directory.CreateDirectory(primary);
        try
        {
            run = GeneratedRun("1");
            Begin(run);
            Check("failed writes warn without disabling the live run",
                Notice() == "WriteFailed" && Text(run).Contains("Save error") && (bool)State("IsStitchedRun", run));
        }
        finally { Directory.Delete(primary); }
        State("RefreshActiveRecord");
        Check("a successful retry clears the warning", Notice() == "None" && File.Exists(backup));
        State("OnRunEnded", false, true, run);
        State("ClearDraft");
        Call(lang, "SetLanguageOverrideForTest", (object)null);
        SetField(RunManager.Instance, "_startTime", 0L);
        SetField(RunManager.Instance, "<State>k__BackingField", null);
    }
}
