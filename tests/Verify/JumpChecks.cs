using System.Reflection;
using System.Text.Json.Nodes;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Entities.Rngs;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Runs;

partial class Program
{
    static void JumpChecks(Assembly mod, string dir)
    {
        const long time = 88010;
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var policies = mod.GetType("StitchtheSpire2.Core.StreamPolicy");
        object Call(string type, string method, params object[] args) =>
            AccessTools.Method(mod.GetType("StitchtheSpire2." + type), method).Invoke(null, args);
        object State(string method, params object[] args) => Call("Core.StitchState", method, args);
        object Get(string property) => AccessTools.Property(state, property).GetValue(null);
        string Result(int index) => State("ResultFor", index).ToString();
        void Enter(RunState run, int index)
        {
            Call("Hooks.ActTransitionHook", "BeforeSetAct", RunManager.Instance, index);
            run.CurrentActIndex = index;
        }
        RunState Reload(RunState run)
        {
            var saved = SaveSnapshot(run, time);
            State("OnProfileChanged", 1);
            var loaded = RunState.FromSerializable(saved);
            SetField(RunManager.Instance, "<State>k__BackingField", loaded);
            Call("Hooks.SavedRunHook", "AfterSavedRunLoaded", saved);
            Enter(loaded, loaded.CurrentActIndex);
            return loaded;
        }
        bool Active(RunState run) => (bool)State("IsStitchedRun", run) && Get("Notice").ToString() == "None";
        static string Rooms(RunState run, int index) => RoomSig(run.Acts[index].GetRoomsDebug());
        static string Bag(RunState run) => BagSig(run.Players[0].RelicGrabBag);
        static void Advance(RunState run)
        {
            foreach (var type in Enum.GetValues<RunRngType>()) run.Rng.GetRng(type).NextInt();
            foreach (var type in Enum.GetValues<PlayerRngType>()) run.Players[0].PlayerRng.GetRng(type).NextInt();
        }

        try
        {
            SetField(RunManager.Instance, "_startTime", time);
            State("SetPanelExpanded", true);
            foreach (var mode in new[] { GameMode.Standard, GameMode.Dread })
            foreach (var policy in new[] { "Resume", "Continue", "Reset" })
            {
                string label = $"{mode} {policy}";
                State("SetOptions", Enum.Parse(policies, policy), true);
                RunState Start(string opening, string second, string third)
                {
                    State("SetDraftSeed", 0, opening);
                    State("SetDraftSeed", 1, second);
                    State("SetDraftSeed", 2, third);
                    var run = GeneratedRun(opening, 10, mode: mode);
                    State("BeginRun", run);
                    Advance(run);
                    return run;
                }

                string thirdRooms = Rooms(GeneratedRun("2", 10, mode: mode), 2);
                var skip = Start("4", "19", "2");
                Enter(skip, 2);
                skip = Reload(skip);
                Check($"{label} a skipped Act 2 never contributes its Ancient",
                    Active(skip) && Result(1) == "Unplayed" && Result(2) == "Full" &&
                    Rooms(skip, 2) == thirdRooms);

                foreach (var third in new[] { "", "2" })
                {
                    var repeat = Start("2", "4", third);
                    Enter(repeat, 1);
                    Enter(repeat, 2);
                    repeat = Reload(repeat);
                    bool replaced = Active(repeat) && Rooms(repeat, 2) != thirdRooms;
                    Enter(repeat, 0);
                    repeat = Reload(repeat);
                    bool restored = Active(repeat) && Rooms(repeat, 2) == thirdRooms;
                    Enter(repeat, 2);
                    repeat = Reload(repeat);
                    Check($"{label} 2/4/{(third == "" ? "blank" : third)} undoes the old Ancient when skipping Act 2",
                        replaced && restored && Active(repeat) && Result(1) == "Unplayed" &&
                        Rooms(repeat, 2) == thirdRooms);
                }

                string secondRooms = Rooms(GeneratedRun("19", 10, mode: mode), 1);
                var same = Start("1", "19", "19");
                Enter(same, 2);
                Advance(same);
                var drawn = RelicFactory.PullNextRelicFromFront(same.Players[0], RelicRarity.Common).Id;
                same = Reload(same);
                string progress = AncientRngState(same), remaining = Bag(same);
                Enter(same, 1);
                same = Reload(same);
                Check($"{label} 1/19/19 first enters Act 2 from Act 3 with the selected stream policy",
                    Active(same) && Result(1) == "Full" && Result(2) == "Unplayed" &&
                    same.Players[0].PlayerRng.Seed == StringHelper.GetDeterministicHashCode("19") &&
                    Rooms(same, 1) == secondRooms && !BagContains(Bag(same), drawn.ToString()) &&
                    (policy == "Reset" ? same.Players[0].PlayerRng.Shops.ToSerializable().counter == 0 :
                        AncientRngState(same) == progress && Bag(same) == remaining));

                if (policy != "Resume") continue;
                foreach (var (second, jump) in new[] { ("", false), ("1", false), ("19", true) })
                {
                    var run = Start("1", second, "22");
                    if (!jump)
                    {
                        Enter(run, 1);
                        Advance(run);
                    }
                    string opening = AncientRngState(run), bag = Bag(run);
                    Enter(run, 2);
                    Advance(run);
                    run = Reload(run);
                    bool captured = Active(run) && Get("OpeningSnapshot") != null;
                    Enter(run, 0);
                    run = Reload(run);
                    Check($"{mode} 1/{second}/22 resumes the opening streams after the first switch in Act 3",
                        captured && Active(run) && Get("OpeningSnapshot") == null &&
                        AncientRngState(run) == opening && Bag(run) == bag);
                }

                foreach (var second in new[] { "19", "22" })
                {
                    var legacy = Start("1", second, "19");
                    Enter(legacy, 2);
                    Advance(legacy);
                    string before = AncientRngState(legacy);
                    // Early 1.1 records skipped both fields on a direct jump to Act 3.
                    foreach (var name in new[] { "active_run1.json", "active_run1.backup.json" })
                    {
                        string path = Path.Combine(dir, name);
                        var record = JsonNode.Parse(File.ReadAllText(path)).AsObject();
                        record.Remove("progress_checksum");
                        record.Remove("run_seed_snapshot");
                        File.WriteAllText(path, record.ToJsonString());
                    }
                    legacy = Reload(legacy);
                    bool adopted = Active(legacy) && Get("OpeningSnapshot") == null;
                    Enter(legacy, 1);
                    legacy = Reload(legacy);
                    Check($"{mode} early 1.1 jump to Act 3 can save and reload the skipped Act 2 on {second}",
                        adopted && Active(legacy) && Result(1) == "Full" && Result(2) == "Unplayed" &&
                        legacy.Players[0].PlayerRng.Seed == StringHelper.GetDeterministicHashCode(second) &&
                        (second != "19" || AncientRngState(legacy) == before));
                }
            }
        }
        finally
        {
            State("OnSavedRunAbandoned");
            State("ClearDraft");
            State("SetOptions", Enum.Parse(policies, "Resume"), false);
            SetField(RunManager.Instance, "_startTime", 0L);
            SetField(RunManager.Instance, "<State>k__BackingField", null);
        }
    }
}
