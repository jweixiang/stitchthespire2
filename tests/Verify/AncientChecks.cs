using System.Reflection;
using System.Text.Json;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Unlocks;

partial class Program
{
    static readonly JsonSerializerOptions AncientRngOptions = new() { IncludeFields = true };

    static void ThrowOnAncientTargetReplay(string __2)
    {
        if (!FailTargetReplay(__2)) throw new InvalidOperationException("injected target room replay failure");
    }

    static string AncientRngState(RunState run) =>
        JsonSerializer.Serialize(new
        {
            run.Rng.Seed,
            Run = run.Rng.ToSerializable(),
            Player = run.Players[0].PlayerRng.ToSerializable()
        }, AncientRngOptions);

    static void AncientChecks(Assembly mod, string dir)
    {
        const long time = 88003;
        object Call(string type, string method, params object[] args) =>
            AccessTools.Method(mod.GetType("StitchtheSpire2." + type), method).Invoke(null, args);
        object State(string method, params object[] args) => Call("Core.StitchState", method, args);
        var policies = mod.GetType("StitchtheSpire2.Core.StreamPolicy");
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var originalPolicy = AccessTools.Property(state, "PreferredPolicy").GetValue(null);
        var originalOption = AccessTools.Property(state, "PreferUniqueAncients").GetValue(null);
        void Enter(RunState run, int index)
        {
            Call("Hooks.ActTransitionHook", "BeforeSetAct", RunManager.Instance, index);
            SetField(run, "_currentActIndex", index);
        }
        void EnterWithFailedTarget(RunState run)
        {
            var compute = AccessTools.Method(mod.GetType("StitchtheSpire2.Core.ActRoomReplay"), "Compute");
            var fault = new Harmony("stitch.verify.ancientfallback");
            try
            {
                fault.Patch(compute, prefix: new HarmonyMethod(typeof(Program), nameof(ThrowOnAncientTargetReplay)));
                Enter(run, 2);
            }
            finally { fault.Unpatch(compute, HarmonyPatchType.Prefix, fault.Id); }
        }
        RunState Reload(RunState run)
        {
            var saved = SaveSnapshot(run, time);
            State("OnProfileChanged", 1);
            var loaded = RunState.FromSerializable(saved);
            SetField(RunManager.Instance, "<State>k__BackingField", loaded);
            Call("Hooks.SavedRunHook", "AfterSavedRunLoaded", saved);
            return loaded;
        }

        try
        {
            AncientSweep(mod, 0);
            AncientSweep(mod, 10);
            SetField(RunManager.Instance, "_startTime", time);
            string seedTwoReplacement = null;
            foreach (var (first, third, policy) in new[] {
                ("1", "2", "Resume"), ("2", "", "Resume"), ("2", "2", "Resume"), ("2", "2", "Reset"),
                ("2", "19", "Resume") })
            {
                bool fallback = third == "19";
                string label = $"{policy} {first}/4/{(third == "" ? "blank" : third)}";
                string baseline = null, rng = null, bag = null;
                foreach (bool enabled in new[] { false, true })
                {
                    SetTestOptions(state, Enum.Parse(policies, policy), enabled);
                    State("SetDraftSeed", 0, first);
                    State("SetDraftSeed", 1, "4");
                    State("SetDraftSeed", 2, third);
                    var run = GeneratedRun(first);
                    BeginTestRun(state, run);
                    if (fallback)
                    {
                        run.Rng.Shuffle.NextInt();
                        run.Players[0].PlayerRng.Shops.NextInt();
                    }
                    string openingRng = fallback ? AncientRngState(run) : null;
                    string openingBag = fallback ? BagSig(run.Players[0].RelicGrabBag) : null;
                    string openingRooms = fallback ? RoomSig(run.Acts[2].GetRoomsDebug()) : null;
                    Enter(run, 1);
                    SetTestOptions(state, Enum.Parse(policies, policy), !enabled);
                    run = Reload(run);
                    var previous = run.Act.GetRoomsDebug().Ancient;
                    if (fallback) EnterWithFailedTarget(run);
                    else Enter(run, 2);
                    var rooms = run.Act.GetRoomsDebug();
                    if (fallback)
                    {
                        Check($"{label} target failure restores the opening streams and relic order (avoid {enabled})",
                            State("ResultFor", 2).ToString() == "MapOnly" &&
                            AncientRngState(run) == openingRng && BagSig(run.Players[0].RelicGrabBag) == openingBag &&
                            (enabled || RoomSig(rooms) == openingRooms));
                    }
                    if (!enabled)
                    {
                        baseline = RoomSig(rooms);
                        rng = AncientRngState(run);
                        bag = BagSig(run.Players[0].RelicGrabBag);
                        Check($"{label} keeps both DARVs when disabled at run start",
                            previous.Id.Entry == "DARV" && rooms.Ancient.Id == previous.Id,
                            $"{previous.Id} / {rooms.Ancient.Id}");
                    }
                    else
                    {
                        var replacement = rooms.Ancient;
                        var comparable = RoomSet.FromSave(rooms.ToSave());
                        comparable.Ancient = previous;
                        seedTwoReplacement ??= replacement.Id.ToString();
                        Check($"{label} replaces only the second DARV after Act 2 Continue",
                            previous.Id.Entry == "DARV" && replacement.Id != previous.Id &&
                            RoomSig(comparable) == baseline && replacement.Id.ToString() == seedTwoReplacement &&
                            AncientRngState(run) == rng && BagSig(run.Players[0].RelicGrabBag) == bag,
                            replacement.Id.ToString());
                    }
                    if (enabled || fallback)
                    {
                        string selected = RoomSig(rooms);
                        run = Reload(run);
                        Check(fallback ? $"{label} retains the selected Ancient through Act 3 Continue (avoid {enabled})" :
                            $"{label} retains the replacement through Act 3 Continue",
                            (bool)State("IsStitchedRun", run) && RoomSig(run.Act.GetRoomsDebug()) == selected &&
                            (!fallback || (State("ResultFor", 2).ToString() == "MapOnly" &&
                                AncientRngState(run) == openingRng && BagSig(run.Players[0].RelicGrabBag) == openingBag)));
                    }
                    State("OnRunEnded", true, false, run);
                }
            }
        }
        finally
        {
            SetTestOptions(state, originalPolicy, (bool)originalOption);
            State("ClearDraft");
            SetField(RunManager.Instance, "_startTime", 0L);
            SetField(RunManager.Instance, "<State>k__BackingField", null);
        }
        Check("Ancient checks clear both active records", !File.Exists(Path.Combine(dir, "active_run1.json")) &&
            !File.Exists(Path.Combine(dir, "active_run1.backup.json")));
    }

    static void AncientSweep(Assembly mod, int ascension)
    {
        var run = GeneratedRun("1", ascension);
        var selection = mod.GetType("StitchtheSpire2.Core.AncientSelection");
        var avoid = AccessTools.Method(selection, "AvoidRepeat");
        var compute = AccessTools.Method(mod.GetType("StitchtheSpire2.Core.ActRoomReplay"), "TryCompute");
        var result = compute.ReturnType;
        var roomsProperty = result.GetProperty("Rooms");
        var subsetProperty = result.GetProperty("SharedAncientSubset");
        var seeds = Enumerable.Range(2, 100).Select(n => n.ToString()).ToArray();
        object Replay(int act, string seed) => compute.Invoke(null, new object[] { run, act, seed });
        RoomSet Rooms(object replay) => (RoomSet)roomsProperty.GetValue(replay);
        var second = seeds.ToDictionary(seed => seed, seed => Rooms(Replay(1, seed)));
        var third = seeds.ToDictionary(seed => seed, seed => Replay(2, seed));
        var native = run.Acts[2].GetUnlockedAncients(run.UnlockState).Select(a => a.Id).ToHashSet();
        var previous = second["4"].Ancient;
        run.Acts[1].SetRooms(second["4"]);
        var custom = run.Acts[2].GetRoomsDebug();
        custom.Ancient = previous;
        custom.Boss = second["4"].Boss;
        string customSig = RoomSig(custom);
        avoid.Invoke(null, new object[] { run, 2, "1", null });
        Check("a modified opening room set is left untouched", RoomSig(custom) == customSig);
        Check("no eligible Ancient leaves the selector without a replacement",
            AccessTools.Method(selection, "Pick").Invoke(null, new object[]
            {
                new[] { previous }, new HashSet<string> { previous.Id.ToString() }, "2", 2
            }) == null);

        int total = 0, before = 0, after = 0, changedOther = 0, invalid = 0;
        string rng = AncientRngState(run);
        foreach (string a in seeds)
        {
            run.Acts[1].SetRooms(second[a]);
            var prior = second[a].Ancient.Id;
            foreach (string b in seeds)
            {
                if (a == b) continue;
                total++;
                object replay = third[b];
                var rooms = Rooms(replay);
                var original = rooms.Ancient;
                string signature = RoomSig(rooms);
                if (prior == original.Id) before++;
                avoid.Invoke(null, new object[] { run, 2, b, replay });
                var chosen = rooms.Ancient;
                if (prior == chosen.Id) after++;
                if (chosen.Id != original.Id)
                {
                    var subset = (List<AncientEventModel>)subsetProperty.GetValue(replay);
                    if (prior != original.Id || !subset.Any(x => x.Id == original.Id) ||
                        !(native.Contains(chosen.Id) || subset.Any(x => x.Id == chosen.Id)))
                        invalid++;
                    rooms.Ancient = original;
                }
                if (RoomSig(rooms) != signature) changedOther++;
            }
        }
        Check($"A{ascension} ordered seed pairs 2..101 avoid all repeated Ancients",
            total == 9900 && before > 0 && after == 0, $"{total} pairs, off {before}, on {after}");
        Check("only a repeated shared Ancient changes to a legal candidate", invalid == 0);
        Check("selection keeps all other rooms, bosses and RNG states",
            changedOther == 0 && AncientRngState(run) == rng);

        var locked = GeneratedRun("1", ascension, unlocks: UnlockState.none);
        locked.Acts[1].SetRooms(second["4"]);
        var fullReplay = third["2"];
        string originalRooms = RoomSig(Rooms(fullReplay));
        avoid.Invoke(null, new object[] { locked, 2, "2", fullReplay });
        Check("a locked shared Ancient cannot trigger replacement on a new profile",
            !locked.UnlockState.SharedAncients.Any(a => a.Id == previous.Id) &&
            RoomSig(Rooms(fullReplay)) == originalRooms);
    }
}
