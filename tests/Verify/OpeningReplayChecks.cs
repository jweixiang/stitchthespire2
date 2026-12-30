using System.Reflection;
using System.Text.Json;
using HarmonyLib;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

partial class Program
{
    static Func<RoomSet, RoomSet>? openingComparison;
    static int openingComputations;
    static readonly List<string> replayLog = new();

    static void CountOpeningCompute() => openingComputations++;
    static void CaptureReplayLog(string __0) => replayLog.Add(__0);

    static void InspectOpeningRooms(ref RoomSet __1)
    {
        if (openingComparison != null) __1 = openingComparison(__1);
    }

    static void OpeningReplayChecks(Assembly mod, string dir)
    {
        const long time = 88075;
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var replay = mod.GetType("StitchtheSpire2.Core.ActRoomReplay");
        var compute = AccessTools.Method(replay, "Compute");
        var compare = AccessTools.Method(replay, "SameRooms");
        var log = AccessTools.Method(mod.GetType("StitchtheSpire2.Core.ModLog"), "Write");
        var patch = new Harmony("stitch.verify.opening");
        var data = AccessTools.Property(state, "DataDirectoryOverride");
        var profile = AccessTools.Property(state, "ProfileIdOverride");
        var panel = AccessTools.Property(state, "PanelExpanded");
        var drafts = (string[])AccessTools.Field(state, "DraftSeeds").GetValue(null);
        var oldDrafts = drafts.ToArray();
        var oldDir = data.GetValue(null);
        var oldProfile = profile.GetValue(null);
        int oldSlot = (int)AccessTools.Field(state, "_profileId").GetValue(null);
        var oldPanel = panel.GetValue(null);
        var manager = RunManager.Instance;
        var oldRun = manager.DebugOnlyGetState();
        var oldAscension = manager.AscensionManager;
        var oldTime = AccessTools.Field(typeof(RunManager), "_startTime").GetValue(manager);
        object State(string name, params object[] args) => AccessTools.Method(state, name).Invoke(null, args);
        bool Trusted() => (bool)AccessTools.Property(replay, "Trusted").GetValue(null);

        try
        {
            patch.Patch(compute, prefix: new HarmonyMethod(typeof(Program), nameof(CountOpeningCompute)));
            patch.Patch(compare, prefix: new HarmonyMethod(typeof(Program), nameof(InspectOpeningRooms)));
            patch.Patch(log, prefix: new HarmonyMethod(typeof(Program), nameof(CaptureReplayLog)));
            profile.SetValue(null, 1);
            panel.SetValue(null, true);
            new[] { "1", "i9", "22" }.CopyTo(drafts, 0);
            SetField(manager, "_startTime", time);
            var target = GeneratedRun("19");
            var different = target.Acts[1].GetRoomsDebug();
            foreach (string scenario in new[] { "match", "mismatch", "exception" })
            {
                bool trusted = scenario == "match";
                string folder = Directory.CreateDirectory(Path.Combine(dir, "opening", scenario)).FullName;
                data.SetValue(null, folder);
                string[] paths = [Path.Combine(folder, "active_run1.json"), Path.Combine(folder, "active_run1.backup.json")];

                var run = GeneratedRun("1");
                var save = SaveSnapshot(run, time);
                var liveRooms = run.Acts.Select(act => act.GetRoomsDebug()).ToArray();
                var roomIds = liveRooms.Select(RoomSig).ToArray();
                var playerBag = run.Players[0].RelicGrabBag;
                string bagIds = BagSig(playerBag), streams = AncientRngState(run);
                int comparisons = 0;
                bool unpublished = true;
                openingComparison = rooms =>
                {
                    unpublished &= !Trusted() && !paths.Any(File.Exists);
                    if (++comparisons != 2) return rooms;
                    if (scenario == "exception") throw new InvalidOperationException("injected opening comparison failure");
                    return trusted ? rooms : different;
                };

                openingComputations = 0;
                replayLog.Clear();
                bool armed = BeginTestRun(state, run);
                Check($"opening generates all three acts in one pass ({scenario})",
                    run.Acts.Count == 3 && openingComputations == 1, $"Compute calls: {openingComputations}");
                Check($"opening preserves live rooms, the player's relic bag and random streams ({scenario})",
                    run.Acts.Select(act => act.GetRoomsDebug()).SequenceEqual(liveRooms, ReferenceEqualityComparer.Instance) &&
                    liveRooms.Select(RoomSig).SequenceEqual(roomIds) &&
                    ReferenceEquals(run.Players[0].RelicGrabBag, playerBag) && BagSig(playerBag) == bagIds &&
                    AncientRngState(run) == streams);
                Check($"opening check runs before trust or publication ({scenario})",
                    armed && unpublished && comparisons == (trusted ? run.Acts.Count : 2));
                string json = File.ReadAllText(paths[0]);
                var record = JsonSerializer.Deserialize<JsonElement>(json);
                Check($"opening writes the final verdict to both copies ({scenario})",
                    Trusted() == trusted && json == File.ReadAllText(paths[1]) &&
                    record.GetProperty("replay_trusted").GetBoolean() == trusted &&
                    record.GetProperty("reseeded_acts").GetInt32() == 0 && StringProp(record, "act2") == "19");

                State("OnProfileChanged", 1);
                var loaded = RunState.FromSerializable(save);
                SetField(manager, "<State>k__BackingField", loaded);
                int beforeLoad = comparisons;
                openingComputations = 0;
                AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks.SavedRunHook"), "AfterSavedRunLoaded")
                    .Invoke(null, [save]);
                openingComparison = null;
                bool restored = openingComputations == 0 && paths.All(path => File.ReadAllText(path) == json);
                AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks.ActTransitionHook"), "BeforeSetAct")
                    .Invoke(null, [manager, 1]);
                var expected = trusted ? target : run;
                Check($"the acceptance log reports the opening verdict and only installed rooms ({scenario})",
                    replayLog.Count(line => line.Contains("opening room replay verified")) == (trusted ? 1 : 0) &&
                    replayLog.Count(line => line.Contains("room replay failed")) == (trusted ? 0 : 1) &&
                    replayLog.Count(line => line.Contains("act 2 rooms ready")) == (trusted ? 1 : 0));
                Check($"Continue uses the checked verdict without replaying the opening ({scenario})",
                    restored && comparisons == beforeLoad && Trusted() == trusted && (bool)State("IsStitchedRun", loaded) &&
                    State("ResultFor", 1).ToString() == (trusted ? "Full" : "MapOnly") &&
                    loaded.Rng.Seed == expected.Rng.Seed && loaded.Players[0].PlayerRng.Seed == expected.Players[0].PlayerRng.Seed &&
                    RoomSig(loaded.Acts[1].GetRoomsDebug()) == RoomSig(expected.Acts[1].GetRoomsDebug()));
            }
        }
        finally
        {
            openingComparison = null;
            patch.Unpatch(compute, HarmonyPatchType.Prefix, patch.Id);
            patch.Unpatch(compare, HarmonyPatchType.Prefix, patch.Id);
            patch.Unpatch(log, HarmonyPatchType.Prefix, patch.Id);
            replayLog.Clear();
            State("OnProfileChanged", oldSlot);
            oldDrafts.CopyTo(drafts, 0);
            panel.SetValue(null, oldPanel);
            data.SetValue(null, oldDir);
            profile.SetValue(null, oldProfile);
            SetField(manager, "_startTime", oldTime);
            SetField(manager, "<State>k__BackingField", oldRun);
            SetField(manager, "<AscensionManager>k__BackingField", oldAscension);
        }
    }
}
