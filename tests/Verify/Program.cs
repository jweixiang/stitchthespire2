using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Ascension;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.RelicPools;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.CustomRun;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Nodes.Screens.RunHistoryScreen;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;
using MegaCrit.Sts2.Core.Unlocks;

partial class Program
{
    const string ExpectedModVersion = "1.1.0";

    [ModuleInitializer]
    public static void Init()
    {
        string dataDir = Environment.GetEnvironmentVariable("STS2_DIR")
            ?? @"E:\Steam\steamapps\common\Slay the Spire 2\data_sts2_windows_x86_64";
        System.Runtime.Loader.AssemblyLoadContext.Default.Resolving += (ctx, name) =>
        {
            string p = System.IO.Path.Combine(dataDir, name.Name + ".dll");
            return System.IO.File.Exists(p) ? ctx.LoadFromAssemblyPath(p) : null;
        };
    }

    static void SetField(object obj, string name, object value)
    {
        var t = obj.GetType();
        FieldInfo f = null;
        while (t != null && f == null)
        {
            f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            t = t.BaseType;
        }
        if (f == null) throw new Exception($"field {name} not found on {obj.GetType()}");
        f.SetValue(obj, value);
    }

    static RunState FakeRun(string seed, bool isCustom)
    {
        var rs = (RunState)RuntimeHelpers.GetUninitializedObject(typeof(RunState));
        SetField(rs, "<Rng>k__BackingField", new RunRngSet(seed));
        SetField(rs, "_currentActIndex", 2);
        SetField(rs, "<GameMode>k__BackingField", GameMode.Standard);
        SetField(rs, "<IsCustomGame>k__BackingField", isCustom);
        return rs;
    }

    static SerializableRun FakeSaveRun(string seed, long startTime, bool isCustom = true,
        GameMode mode = GameMode.Standard)
    {
        return new SerializableRun
        {
            IsCustomGame = isCustom,
            GameMode = mode,
            StartTime = startTime,
            SerializableRng = new SerializableRunRngSet { Seed = seed }
        };
    }

    static int _failures;

    static void Check(string label, bool ok, string detail = "")
    {
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {label}{(detail.Length > 0 ? ": " + detail : "")}");
        if (!ok) _failures++;
    }

    static JsonElement ReadJson(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.Clone();
    }

    static string StringProp(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "<missing>";

    static string RoomSig(RoomSet rooms) =>
        string.Join("|",
            string.Join(",", rooms.events.Select(e => e.Id.ToString())),
            string.Join(",", rooms.normalEncounters.Select(e => e.Id.ToString())),
            string.Join(",", rooms.eliteEncounters.Select(e => e.Id.ToString())),
            rooms.Boss.Id.ToString(),
            rooms.HasAncient ? rooms.Ancient.Id.ToString() : "<none>",
            rooms.SecondBoss?.Id.ToString() ?? "-");

    /// <summary>
    /// Builds the rooms the game itself would generate for a seed, then checks
    /// that ActRoomReplay reproduces them. This catches a missed up_front
    /// consumer (for example the relic grab bags) without needing a real run.
    /// </summary>
    static void ReplayChecks(Assembly mod, string s1, string s2)
    {
        var replayType = mod.GetType("StitchtheSpire2.Core.ActRoomReplay");
        MethodInfo tryCompute = replayType?.GetMethod(
            "TryCompute",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        Check("ActRoomReplay.TryCompute exists", tryCompute != null);
        if (tryCompute == null) return;

        RunState state = RunState.CreateForTest(seed: s1, isCustomGame: true);
        state.SharedRelicGrabBag.Populate(
            ModelDb.RelicPool<SharedRelicPool>().GetUnlockedRelics(state.UnlockState),
            state.Rng.UpFront);
        foreach (var player in state.Players)
        {
            player.PopulateRelicGrabBagIfNecessary(state.Rng.UpFront);
        }

        SetField(RunManager.Instance, "<State>k__BackingField", state);
        SetField(RunManager.Instance, "<AscensionManager>k__BackingField",
            new AscensionManager(GameMode.Standard, 0));
        RunManager.Instance.GenerateRooms();

        RoomSet replayRooms(int act)
        {
            object result = tryCompute.Invoke(null, new object[] { state, act, s1 });
            return result?.GetType().GetProperty("Rooms")?.GetValue(result) as RoomSet;
        }

        for (int i = 0; i < state.Acts.Count; i++)
        {
            string reference = RoomSig(state.Acts[i].GetRoomsDebug());
            RoomSet replayed = replayRooms(i);
            Check($"replay matches vanilla rooms for act {i + 1}",
                replayed != null && RoomSig(replayed) == reference);
        }

        string act2a = replayRooms(1) is RoomSet a ? RoomSig(a) : "";
        string act2b = replayRooms(1) is RoomSet b ? RoomSig(b) : "";
        Check("replay is deterministic", act2a.Length > 0 && act2a == act2b);

        object other = tryCompute.Invoke(null, new object[] { state, 1, s2 });
        RoomSet otherRooms = other?.GetType().GetProperty("Rooms")?.GetValue(other) as RoomSet;
        Check("a different seed produces different act 2 rooms",
            otherRooms != null && RoomSig(otherRooms) != act2a);

        // Ascension 10 rolls the second boss from the same up_front stream, so
        // the replay must consume that draw at the same point too.
        RunState a10 = RunState.CreateForTest(seed: s1, isCustomGame: true, ascensionLevel: 10);
        a10.SharedRelicGrabBag.Populate(
            ModelDb.RelicPool<SharedRelicPool>().GetUnlockedRelics(a10.UnlockState),
            a10.Rng.UpFront);
        foreach (var player in a10.Players)
        {
            player.PopulateRelicGrabBagIfNecessary(a10.Rng.UpFront);
        }

        SetField(RunManager.Instance, "<State>k__BackingField", a10);
        SetField(RunManager.Instance, "<AscensionManager>k__BackingField",
            new AscensionManager(GameMode.Standard, 10));
        RunManager.Instance.GenerateRooms();

        int lastAct = a10.Acts.Count - 1;
        object a10Result = tryCompute.Invoke(null, new object[] { a10, lastAct, s1 });
        RoomSet a10Rooms = a10Result?.GetType().GetProperty("Rooms")?.GetValue(a10Result) as RoomSet;
        string a10Ref = RoomSig(a10.Acts[lastAct].GetRoomsDebug());
        string a10Rep = a10Rooms != null ? RoomSig(a10Rooms) : "<null>";
        Check("replay matches vanilla last-act rooms with Double Boss",
            a10Rooms != null && a10Rep == a10Ref,
            a10Rep == a10Ref ? "" : $"ref boss={a10.Acts[lastAct].BossEncounter.Id} second={a10.Acts[lastAct].SecondBossEncounter?.Id}; rep {a10Rep}");

        // Installing into a live act must produce the same rooms a fresh
        // vanilla run of that seed generated (this covers SetRooms/subset).
        var install = replayType?.GetMethod(
            "TryInstall",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            new[] { typeof(RunState), typeof(int), typeof(string), typeof(string).MakeByRefType() },
            null);
        Check("ActRoomReplay.TryInstall exists", install != null);
        if (install != null)
        {
            SetField(RunManager.Instance, "<State>k__BackingField", state);
            SetField(RunManager.Instance, "<AscensionManager>k__BackingField",
                new AscensionManager(GameMode.Standard, 0));
            object[] installArgs = { state, 1, s2, "" };
            bool installed = (bool)install.Invoke(null, installArgs);

            RunState reference = RunState.CreateForTest(seed: s2, isCustomGame: true);
            reference.SharedRelicGrabBag.Populate(
                ModelDb.RelicPool<SharedRelicPool>().GetUnlockedRelics(reference.UnlockState),
                reference.Rng.UpFront);
            foreach (var player in reference.Players)
            {
                player.PopulateRelicGrabBagIfNecessary(reference.Rng.UpFront);
            }

            SetField(RunManager.Instance, "<State>k__BackingField", reference);
            RunManager.Instance.GenerateRooms();

            Check("installing act 2 rooms matches a fresh seed-2 run",
                installed &&
                RoomSig(state.Acts[1].GetRoomsDebug()) == RoomSig(reference.Acts[1].GetRoomsDebug()));
        }

        // Do not leave this scratch run visible to the state tests below.
        SetField(RunManager.Instance, "<State>k__BackingField", null);
    }

    /// <summary>
    /// The relic queue: shops pull from the back of a player's grab bag and relic
    /// rewards from the front, and vanilla fills that one bag at run start. An act
    /// that only reseeds PlayerRng.Shops therefore keeps selling the previous
    /// act's leftovers, so a stitched act installs the bag the replay captured.
    /// </summary>
    static void RelicQueueChecks(Assembly mod, string s1, string s2)
    {
        var replayType = mod.GetType("StitchtheSpire2.Core.ActRoomReplay");
        var stitchType = mod.GetType("StitchtheSpire2.Core.RelicBagStitch");
        var resultType = mod.GetType("StitchtheSpire2.Core.ActRoomReplayResult");
        Check("ActRoomReplayResult and RelicBagStitch exist", resultType != null && stitchType != null);
        if (replayType == null || stitchType == null || resultType == null) return;

        var tryCompute = replayType.GetMethod("TryCompute",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        var installBags = stitchType.GetMethod("TryInstall",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            new[] { typeof(RunState), resultType, typeof(string).MakeByRefType() },
            null);
        Check("ActRoomReplay.TryCompute and RelicBagStitch.TryInstall exist",
            tryCompute != null && installBags != null);
        if (tryCompute == null || installBags == null) return;

        RunState state = FreshRunWithBags(s1);
        SetField(RunManager.Instance, "<State>k__BackingField", state);
        SetField(RunManager.Instance, "<AscensionManager>k__BackingField",
            new AscensionManager(GameMode.Standard, 0));

        RunState reference = FreshRunWithBags(s2);
        object act2 = tryCompute.Invoke(null, new object[] { state, 1, s2 });
        var playerBags = act2?.GetType().GetProperty("PlayerBags")?.GetValue(act2);
        RelicGrabBag replayed = (playerBags as System.Collections.IEnumerable)?
            .Cast<RelicGrabBag>().FirstOrDefault();
        Check("the replay captures the act's relic queue", replayed != null);
        if (replayed == null) return;

        string seed2Bag = BagSig(reference.Players[0].RelicGrabBag);
        Check("the replayed relic queue matches a fresh run of that seed",
            BagSig(replayed) == seed2Bag);

        object?[] installArgs = { state, act2, "" };
        int installed = (int)installBags.Invoke(null, installArgs);
        Check("installing the act's replay also installs its relic queue", installed > 0,
            "installed=" + installed + " reason=" + installArgs[2]);
        Check("a stitched act's relic queue is that seed's, not the previous act's",
            BagSig(state.Players[0].RelicGrabBag) == seed2Bag);

        // The reported bug: the Act 2 shop sold the continuation of Act 1's
        // queue. Its three slots must come from the act's seed instead.
        state.Players[0].InitializeSeed(s2);
        RunState shopReference = FreshRunWithBags(s2);
        string stock = ShopSig(state.Players[0]);
        Check("a stitched act's shop stock matches a fresh run of that seed",
            stock == ShopSig(shopReference.Players[0]));

        // A blank act after a stitched one goes back to the run seed, queue included.
        var remaining = state.Players[0].RelicGrabBag.ToSerializable().RelicIdLists.Values
            .SelectMany(ids => ids).Select(id => id.ToString()).ToHashSet();
        var consumed = reference.Players[0].RelicGrabBag.ToSerializable().RelicIdLists.Values
            .SelectMany(ids => ids).Select(id => id.ToString()).Except(remaining).ToArray();
        object act3 = tryCompute.Invoke(null, new object[] { state, 2, s1 })!;
        installBags.Invoke(null, new object[] { state, act3, "" });
        Check("a blank act restores the run seed order without returning consumed shop stock",
            stock.Split('|').All(consumed.Contains) &&
            BagSig(state.Players[0].RelicGrabBag) == BagSigWithout(FreshRunWithBags(s1).Players[0].RelicGrabBag, consumed));

        // The installed queue keeps vanilla's never-offer-a-relic-twice rule:
        // owned relics and relics already offered in this run are dropped.
        string ownedId = FirstNonStackableId(state);
        string offeredId = FirstIdExcept(state, ownedId);
        AddOwnedRelic(state.Players[0], ownedId);
        state.AppendToMapPointHistory(
            MegaCrit.Sts2.Core.Map.MapPointType.Monster,
            RoomType.Monster,
            null);
        state.CurrentMapPointHistoryEntry!.GetEntry(state.Players[0].NetId)
            .RelicChoices.Add(new MegaCrit.Sts2.Core.Runs.History.ModelChoiceHistoryEntry(
                ModelId.Deserialize(offeredId), false));

        installBags.Invoke(null, new object[] { state, act2, "" });
        string afterExclusions = BagSig(state.Players[0].RelicGrabBag);
        Check("an owned relic is not reinstalled into the act's queue",
            !BagContains(afterExclusions, ownedId));
        Check("a relic already offered this run is not reinstalled",
            !BagContains(afterExclusions, offeredId));
        Check("everything else in the act's queue is unchanged",
            afterExclusions == BagSigWithout(reference.Players[0].RelicGrabBag, consumed.Append(ownedId).Append(offeredId).ToArray()));

        installBags.Invoke(null, new object[] { state, act2, "" });
        Check("installing the relic queue twice is idempotent",
            BagSig(state.Players[0].RelicGrabBag) == afterExclusions);

        SetField(RunManager.Instance, "<State>k__BackingField", null);
    }

    static RunState FreshRunWithBags(string seed)
    {
        RunState run = RunState.CreateForTest(seed: seed, isCustomGame: true);
        run.SharedRelicGrabBag.Populate(
            ModelDb.RelicPool<SharedRelicPool>().GetUnlockedRelics(run.UnlockState),
            run.Rng.UpFront);
        foreach (var player in run.Players)
        {
            player.PopulateRelicGrabBagIfNecessary(run.Rng.UpFront);
        }
        return run;
    }

    static string BagSig(RelicGrabBag bag)
    {
        return string.Join(";", bag.ToSerializable().RelicIdLists
            .OrderBy(pair => pair.Key)
            .Select(pair => pair.Key + ":" + string.Join(",", pair.Value.Select(id => id.ToString()))));
    }

    static string BagSigWithout(RelicGrabBag bag, params string[] skip)
    {
        var skipped = new HashSet<string>(skip, StringComparer.Ordinal);
        return string.Join(";", bag.ToSerializable().RelicIdLists
            .OrderBy(pair => pair.Key)
            .Select(pair => pair.Key + ":" + string.Join(",", pair.Value
                .Select(id => id.ToString())
                .Where(id => !skipped.Contains(id)))));
    }

    static bool BagContains(string sig, string id)
    {
        return sig.Split(',', ';', ':').Contains(id);
    }

    static string FirstNonStackableId(RunState run)
    {
        return run.Players[0].RelicGrabBag.ToSerializable().RelicIdLists.Values
            .SelectMany(ids => ids)
            .Select(id => ModelDb.GetByIdOrNull<RelicModel>(id))
            .First(relic => relic != null && !relic.IsStackable)!
            .Id.ToString();
    }

    static string FirstIdExcept(RunState run, string skip)
    {
        return run.Players[0].RelicGrabBag.ToSerializable().RelicIdLists.Values
            .SelectMany(ids => ids)
            .Select(id => id.ToString())
            .First(id => id != skip);
    }

    /// <summary>Adds a relic to the player's inventory without touching the bag.</summary>
    static void AddOwnedRelic(Player player, string id)
    {
        var relics = (System.Collections.IList)player.GetType()
            .GetField("_relics", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(player)!;
        relics.Add(ModelDb.GetByIdOrNull<RelicModel>(ModelId.Deserialize(id))!);
    }

    /// <summary>
    /// The three relic slots a merchant would stock: two rarity rolls and the
    /// fixed shop-rarity slot, then a pull from the back of the player's queue.
    /// </summary>
    static string ShopSig(Player player)
    {
        var rng = player.PlayerRng.Shops;
        RelicRarity[] rarities =
        {
            RelicFactory.RollRarity(rng),
            RelicFactory.RollRarity(rng),
            RelicRarity.Shop
        };
        return string.Join("|", rarities.Select(rarity =>
            RelicFactory.PullNextRelicFromBack(player, rarity, relic => relic.IsAllowedInShops).Id.ToString()));
    }

    /// <summary>
    /// Finds the release build from this harness's location, so the check suite
    /// works from a checkout on any drive. STITCH_MOD_DLL overrides it.
    /// </summary>
    static string FindRepoRoot()
    {
        DirectoryInfo? dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "StitchtheSpire2.csproj")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName
            ?? throw new DirectoryNotFoundException(
                "StitchtheSpire2.csproj not found above " + AppContext.BaseDirectory);
    }

    static string FindModAssembly()
    {
        string? env = Environment.GetEnvironmentVariable("STITCH_MOD_DLL");
        if (!string.IsNullOrEmpty(env) && File.Exists(env))
        {
            return env;
        }

        string path = Path.Combine(FindRepoRoot(), "bin", "Release", "net9.0", "StitchtheSpire2.dll");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Build the mod first: dotnet build -c Release", path);
        }

        return path;
    }

    static string FindManifest()
    {
        string? env = Environment.GetEnvironmentVariable("STITCH_MANIFEST");
        if (!string.IsNullOrEmpty(env) && File.Exists(env))
        {
            return env;
        }

        string path = Path.Combine(FindRepoRoot(), "StitchtheSpire2.json");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("StitchtheSpire2.json not found in the repo root", path);
        }

        return path;
    }

    // GetRandomList's multiplayer flag skips the engine's discovery lookup.
    // This is the all-discovered selection path. Rooms still use one player.
    static RunState GeneratedRun(string seed, int ascension = 0, ActModel first = null, UnlockState unlocks = null,
        ModifierModel modifier = null, GameMode mode = GameMode.Standard)
    {
        var rng = new MegaCrit.Sts2.Core.Random.Rng(StringHelper.GetDeterministicHashCode(seed), "act_selection");
        unlocks ??= UnlockState.all;
        var acts = ActModel.GetRandomList(rng, unlocks, true).ToList();
        if (first != null) acts[0] = first;
        var run = RunState.CreateForTest(seed: seed, acts: acts, gameMode: mode, isCustomGame: true, ascensionLevel: ascension,
            modifiers: modifier == null ? null : new[] { modifier });
        // Creating a fresh low-progress inventory needs Godot's SaveManager.
        // Apply the unlock filter to the test player before bags and rooms roll.
        var player = run.Players[0];
        SetField(player, "<UnlockState>k__BackingField", unlocks);
        SetField(run, "<UnlockState>k__BackingField", unlocks);
        run.SharedRelicGrabBag.Populate(
            ModelDb.RelicPool<SharedRelicPool>().GetUnlockedRelics(run.UnlockState), run.Rng.UpFront);
        player.PopulateRelicGrabBagIfNecessary(run.Rng.UpFront);
        SetField(RunManager.Instance, "<State>k__BackingField", run);
        SetField(RunManager.Instance, "<AscensionManager>k__BackingField",
            new AscensionManager(mode, ascension));
        modifier?.OnRunCreated(run);
        RunManager.Instance.GenerateRooms();
        return run;
    }

    static bool FailTargetReplay(string __2) => __2 != "19" && __2 != "22";

    static ActModel failAfterSubset;
    static void ThrowAfterSubset(ActModel __instance)
    {
        if (ReferenceEquals(__instance, failAfterSubset))
            throw new InvalidOperationException("injected failure after room and subset writes");
    }

    static void TransitionChecks(Assembly mod, string record)
    {
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        var replay = mod.GetType("StitchtheSpire2.Core.ActRoomReplay");
        var hook = mod.GetType("StitchtheSpire2.Hooks.ActTransitionHook");
        object Call(Type type, string method, params object[] args) =>
            AccessTools.Method(type, method).Invoke(null, args);
        object State(string method, params object[] args) => Call(state, method, args);
        void Enter(int index) => Call(hook, "BeforeSetAct", RunManager.Instance, index);
        void Begin(RunState run, string act3 = "", bool fixedFirst = false)
        {
            State("SetDraftSeed", 1, "19");
            State("SetDraftSeed", 2, act3);
            State("BeginRunWithSelection", run, fixedFirst);
        }
        void Continue(RunState run)
        {
            SetField(run, "_currentActIndex", 1);
            State("OnProfileChanged", 1);
            State("AdoptFromSave", FakeSaveRun(run.Rng.StringSeed, 0L));
            State("ApplyRootSeedForCurrentRun");
        }
        string Sig(RunState run, int i) => RoomSig(run.Acts[i].GetRoomsDebug());
        string Computed(RunState run, int index, string seed)
        {
            object result = Call(replay, "TryCompute", run, index, seed);
            return result == null ? "<failed>" : RoomSig((RoomSet)result.GetType().GetProperty("Rooms").GetValue(result));
        }

        var one = GeneratedRun("1");
        var nineteen = GeneratedRun("19");
        Check("regression seeds roll different first regions", one.Acts[0].Id != nineteen.Acts[0].Id);
        Check("Underdocks to Overgrowth matches vanilla", Computed(nineteen, 1, "1") == Sig(one, 1));
        int crossRegion = 0;
        var differences = new List<int>();
        for (int i = 2; i <= 101; i++)
        {
            var target = GeneratedRun(i.ToString());
            if (target.Acts[0].Id != one.Acts[0].Id) crossRegion++;
            if (Enumerable.Range(1, 2).Any(act => Computed(one, act, i.ToString()) != Sig(target, act)))
                differences.Add(i);
        }
        Check("seeds 2..101 reproduce both later acts", crossRegion > 0 && differences.Count == 0,
            $"{crossRegion} cross-region, {differences.Count} mismatches [{string.Join(",", differences)}]");

        var early = GeneratedRun("1", unlocks: UnlockState.none);
        var earlyTarget = GeneratedRun("19", unlocks: UnlockState.none);
        Check("low unlocks exclude the locked first region",
            early.Acts[0].Id == earlyTarget.Acts[0].Id && Computed(early, 1, "19") == Sig(earlyTarget, 1));
        Check("Act 1 without an Ancient retains its rooms through a save and reload",
            !early.Acts[0].GetRoomsDebug().HasAncient &&
            Sig(early, 0) == Sig(RunState.FromSerializable(SaveSnapshot(early, 88066)), 0));

        var final = GeneratedRun("22", 10);
        var run = GeneratedRun("1", 10);
        Begin(run, "22");
        Check("startup check passes before cross-region stitching",
            (bool)Call(replay, "VerifyAgainstLiveRun", run));
        var player = run.Players[0];
        var odds = player.PlayerOdds.ToSerializable();
        odds.CardRarityOddsValue = 0.12f;
        odds.PotionRewardOddsValue = 0.70f;
        player.PlayerOdds.LoadFromSerializable(odds);
        Enter(1);
        Check("1 -> 19 installs vanilla rooms and Knowledge Demon",
            Sig(run, 1) == Sig(nineteen, 1) && run.Acts[1].BossEncounter.Id.Entry == "KNOWLEDGE_DEMON_BOSS",
            run.Acts[1].BossEncounter.Id.ToString());
        Check("live Act 1 stays untouched", Sig(run, 0) == Sig(one, 0));
        Check("card and potion odds survive new player streams",
            player.PlayerRng.Seed == nineteen.Players[0].PlayerRng.Seed &&
            player.PlayerOdds.ToSerializable().CardRarityOddsValue == 0.12f &&
            player.PlayerOdds.ToSerializable().PotionRewardOddsValue == 0.70f);
        State("SetRootSeed", run.Rng, one.Rng.Seed);
        Continue(run);
        Check("successful transition restores root on Continue", run.Rng.Seed == nineteen.Rng.Seed);
        Enter(2);
        Check("1 -> 19 -> 22 matches A10 rooms including both bosses",
            final.Acts[2].SecondBossEncounter != null && Sig(run, 2) == Sig(final, 2));

        var forced = GeneratedRun("19", first: one.Acts[0].CanonicalInstance);
        run = GeneratedRun("1");
        Begin(run, fixedFirst: true);
        State("OnProfileChanged", 1);
        State("AdoptFromSave", FakeSaveRun("1", 0L));
        Enter(1);
        Check("explicit region matching the natural roll survives Continue",
            Sig(run, 1) == Sig(forced, 1) && Sig(forced, 1) != Sig(nineteen, 1));
        Enter(2);
        Check("blank Act 3 restores the run seed and player streams",
            run.Rng.Seed == one.Rng.Seed && run.Players[0].PlayerRng.Seed == one.Players[0].PlayerRng.Seed);

        run = GeneratedRun("1");
        Begin(run);
        Call(replay, "SetTrustedForTest", false, "simulated mismatch");
        State("RefreshActiveRecord");
        Enter(1);
        run.Rng.Shuffle.NextInt(10);
        run.Rng.Shuffle.NextInt(10);
        Continue(run);
        Enter(2);
        Check("map-only Continue into blank Act 3 keeps the shuffle counter",
            run.Rng.Shuffle.ToSerializable().counter == 2 && run.Rng.Seed == one.Rng.Seed);

        run = GeneratedRun("1");
        Begin(run);
        var original = run.Acts[1].GetRoomsDebug();
        var subset = AccessTools.Field(typeof(ActModel), "_sharedAncientSubset");
        var originalSubset = subset.GetValue(run.Acts[1]);
        run.Rng.Shuffle.NextInt(10);
        run.Players[0].PlayerRng.Shops.NextInt(10);
        var fault = new Harmony("stitch.verify.rollback");
        var setter = AccessTools.Method(typeof(ActModel), "SetSharedAncientSubset");
        failAfterSubset = run.Acts[1];
        fault.Patch(setter, postfix: new HarmonyMethod(typeof(Program), nameof(ThrowAfterSubset)));
        try { Enter(1); }
        finally
        {
            failAfterSubset = null;
            fault.Unpatch(setter, HarmonyPatchType.All, fault.Id);
        }
        Check("failed install restores room and Ancient references",
            ReferenceEquals(run.Acts[1].GetRoomsDebug(), original) &&
            ReferenceEquals(subset.GetValue(run.Acts[1]), originalSubset));
        Check("failed install restores root, streams and relic queue",
            run.Rng.Seed == one.Rng.Seed && run.Rng.Shuffle.ToSerializable().counter == 1 &&
            run.Players[0].PlayerRng.Shops.ToSerializable().counter == 1 &&
            BagSig(run.Players[0].RelicGrabBag) == BagSig(one.Players[0].RelicGrabBag));
        Check("failed install keeps map seed and records actual transition",
            (bool)State("TryGetActSeedText", run, 1, null) && ReadJson(record).GetProperty("reseeded_acts").GetInt32() == 0);
        Continue(run);
        Enter(2);
        Check("failed install stays map-only after reload without rewinding streams",
            run.Rng.Seed == one.Rng.Seed && run.Rng.Shuffle.ToSerializable().counter == 1);

        // Make only the target computation fail. The run seed remains available
        // for restoring a blank or map-only act after a successful switch.
        var compute = AccessTools.Method(replay, "TryCompute");
        var previous = GeneratedRun("1");
        Begin(previous, "22");
        previous.Rng.Shuffle.NextInt(10);
        var openingShuffle = previous.Rng.Shuffle.ToSerializable();
        Enter(1);
        fault.Patch(compute, prefix: new HarmonyMethod(typeof(Program), nameof(FailTargetReplay)));
        try
        {
            Enter(2);
            Check("failed Act 3 replay after stitched Act 2 returns to the run seed",
                previous.Rng.Seed == one.Rng.Seed && Sig(previous, 2) == Sig(one, 2) &&
                previous.Players[0].PlayerRng.Seed == one.Players[0].PlayerRng.Seed &&
                previous.Rng.Shuffle.ToSerializable() == openingShuffle);
            run = GeneratedRun("1");
            Begin(run, "19");
            run.Rng.Shuffle.NextInt(10);
            Enter(1);
            Check("failed Act 2 computation leaves root, rooms and shuffle untouched",
                run.Rng.Seed == one.Rng.Seed && Sig(run, 1) == Sig(one, 1) &&
                run.Rng.Shuffle.ToSerializable().counter == 1);
        }
        finally
        {
            fault.Unpatch(compute, HarmonyPatchType.All, fault.Id);
        }
        Enter(2);
        Check("after map-only Act 2, another 19 still switches the actual streams",
            run.Rng.Seed == nineteen.Rng.Seed && run.Players[0].PlayerRng.Seed == nineteen.Players[0].PlayerRng.Seed &&
            run.Rng.Shuffle.ToSerializable().counter == 0 && Sig(run, 2) == Sig(nineteen, 2));

        run = GeneratedRun("1");
        run.Rng.Shuffle.NextInt(10);
        File.WriteAllText(record, JsonSerializer.Serialize(new
        {
            schema = 1, mod_version = "1.0.2", game_version = "0.115.0",
            run_seed = "1", act1 = "1", act2 = "19", act3 = "", replay_trusted = false
        }));
        Continue(run);
        Enter(2);
        Check("legacy 1.0.2 map-only record does not rewind a blank act",
            run.Rng.Shuffle.ToSerializable().counter == 1 && (bool)State("TryGetActSeedText", run, 1, null));

        foreach (var mode in new[] { GameMode.Blitz, GameMode.Daily, GameMode.None })
        {
            var other = RunState.CreateForTest(seed: "1", gameMode: mode, isCustomGame: true);
            SetField(RunManager.Instance, "<State>k__BackingField", other);
            var before = File.ReadAllText(record);
            Check($"{mode} custom run ignores per-act inputs", !(bool)State("BeginRun", other));
            State("AdoptFromSave", FakeSaveRun("1", 0L, mode: mode));
            Check($"{mode} rejects a matching Standard record",
                !(bool)State("TryGetActSeedText", other, 1, null) && File.ReadAllText(record) == before);
        }
        State("OnSavedRunAbandoned");
        State("ClearDraft");
        SetField(RunManager.Instance, "<State>k__BackingField", null);
    }

    static void Main()
    {
        string s1 = "0Q5FV4ZWQVAB", s2 = "0Q5FV6R6FFRV", s3 = "0Q5FVD34R7D2";
        string modPath = FindModAssembly();

        string dataDir = Path.Combine(Path.GetTempPath(), "stitch-verify-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        string draftPath = Path.Combine(dataDir, "run_seeds.json");
        string legacyActivePath = Path.Combine(dataDir, "active_run.json");
        string active1Path = Path.Combine(dataDir, "active_run1.json");
        string active2Path = Path.Combine(dataDir, "active_run2.json");

        var mod = Assembly.LoadFrom(modPath);

        // The harness runs outside Godot, where the game's Log/GD static
        // initializers touch the engine and crash. Route the mod's core logging
        // through its test switch before any core code is called.
        var modLogType = mod.GetType("StitchtheSpire2.Core.ModLog");
        var modLogAvailable = modLogType.GetProperty("Available",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        modLogAvailable.SetValue(null, false);

        // ---- 0. Exact room replay reproduces the game's own generated rooms ----
        var modelTypes = typeof(AbstractModel).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && typeof(AbstractModel).IsAssignableFrom(t) &&
                        t.GetConstructor(Type.EmptyTypes) != null)
            .ToArray();
        ModelDb.Init(modelTypes);
        var modStateProp = typeof(ModManager).GetProperty(
            "State", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
        modStateProp.SetValue(null, Enum.Parse(modStateProp.PropertyType, "Initialized"));
        ReplayChecks(mod, s1, s2);
        RelicQueueChecks(mod, s1, s2);
        var stitchType = mod.GetType("StitchtheSpire2.Core.StitchState");

        var dataOverride = stitchType.GetProperty("DataDirectoryOverride",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        var profileOverride = stitchType.GetProperty("ProfileIdOverride",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        var onProfileInitialized = stitchType.GetMethod("OnProfileInitialized",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        var loadPersisted = stitchType.GetMethod("LoadPersisted",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        var setDraft = stitchType.GetMethod("SetDraftSeed",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        var clearDraft = stitchType.GetMethod("ClearDraft",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        var clearForExit = stitchType.GetMethod("ClearDraftForExit",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        var tryText = stitchType.GetMethod("TryGetActSeedText",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        var tryHash = stitchType.GetMethod("TryGetActSeed",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        var beginRun = stitchType.GetMethod("BeginRun",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        var adopt = stitchType.GetMethod("AdoptFromSave",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        void AdoptStandard(string seed) => adopt.Invoke(null, new object[] { FakeSaveRun(seed, 0L) });
        var onEnded = stitchType.GetMethod("OnRunEnded",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        var onMultiplayerStarted = stitchType.GetMethod("OnMultiplayerRunStarted",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        var onSavedAbandoned = stitchType.GetMethod("OnSavedRunAbandoned",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        var recordHistorySeeds = stitchType.GetMethod("RecordHistorySeeds",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        var tryHistorySeeds = stitchType.GetMethod("TryGetHistorySeeds",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        var draftField = stitchType.GetField("DraftSeeds",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        var activeField = stitchType.GetField("ActiveSeeds",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        var setExpanded = stitchType.GetMethod("SetPanelExpanded",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        var panelExpanded = stitchType.GetProperty("PanelExpanded",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        dataOverride.SetValue(null, dataDir);
        profileOverride.SetValue(null, 1);

        TransitionChecks(mod, active1Path);
        OutcomeChecks(mod, dataDir);
        DreadChecks(mod, dataDir);
        StreamChecks(mod, dataDir);
        BacktrackChecks(mod, dataDir);
        JumpChecks(mod, dataDir);
        AncientChecks(mod, dataDir);
        RecordIdentityChecks(mod, dataDir);
        RelicSnapshotChecks(mod, dataDir);
        OccupiedFileChecks(mod, dataDir);
        QueuedWriteChecks(mod, dataDir);
        OrphanStageChecks(mod, dataDir);
        StagedHistoryChecks(mod, dataDir);
        PendingConflictChecks(mod, dataDir);
        SettingsRecoveryChecks(mod, dataDir);
        RecordRecoveryChecks(mod, dataDir);
        ProgressChecks(mod, dataDir);
        LegacyInputChecks(mod, dataDir);

        // SeedHash must produce the same base value RunRngSet does, including
        // the legacy "old..." seed format used by migrated saves.
        var seedHash = stitchType.GetMethod("SeedHash",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        var activeNow = (string[])activeField.GetValue(null);
        activeNow[1] = s2;
        Check("seed hash matches RunRngSet",
            (ulong)seedHash.Invoke(null, new object[] { 1 }) == new RunRngSet(s2).Seed);
        activeNow[1] = "oldabcde1234";
        Check("seed hash matches RunRngSet for old-prefixed seeds",
            (ulong)seedHash.Invoke(null, new object[] { 1 }) == new RunRngSet("oldabcde1234").Seed);
        activeNow[1] = "";

        // ---- 1. Startup clears the session draft mirror ----
        File.WriteAllText(draftPath, JsonSerializer.Serialize(new
        {
            version = 1,
            act1 = s1,
            act2 = s2,
            act3 = s3
        }));
        loadPersisted.Invoke(null, null);

        Check("startup creates the draft mirror", File.Exists(draftPath));
        JsonElement draft = ReadJson(draftPath);
        Check("startup empties act1", StringProp(draft, "act1") == "", StringProp(draft, "act1"));
        Check("startup empties act2", StringProp(draft, "act2") == "", StringProp(draft, "act2"));
        Check("startup empties act3", StringProp(draft, "act3") == "", StringProp(draft, "act3"));
        Check("startup writes draft schema 1",
            draft.TryGetProperty("version", out JsonElement draftSchema) && draftSchema.GetInt32() == 1,
            draft.TryGetProperty("version", out JsonElement draftSchemaProbe)
                ? draftSchemaProbe.ToString()
                : "<missing>");
        Check("startup keeps the note", StringProp(draft, "note").Length > 0);
        Check("startup writes no global active_run.json", !File.Exists(legacyActivePath));

        var drafts = (string[])draftField.GetValue(null);
        Check("in-memory draft starts empty",
            drafts[0] == "" && drafts[1] == "" && drafts[2] == "");

        // ---- 1b. Settings key compatibility ----
        string settingsPath = Path.Combine(dataDir, "settings.json");
        File.WriteAllText(settingsPath, "{\"panel_expanded\": false}");
        loadPersisted.Invoke(null, null);
        Check("settings use the snake_case key", !(bool)panelExpanded.GetValue(null));

        setExpanded.Invoke(null, new object[] { true });
        File.WriteAllText(settingsPath, "{\"PanelExpanded\": false}");
        loadPersisted.Invoke(null, null);
        Check("a legacy settings key still applies", !(bool)panelExpanded.GetValue(null));

        var policyType = mod.GetType("StitchtheSpire2.Core.StreamPolicy");
        object Policy(string name) => Enum.Parse(policyType, name);
        bool Preferences(string policy, bool unique) =>
            AccessTools.Property(stitchType, "PreferredPolicy").GetValue(null).ToString() == policy &&
            (bool)AccessTools.Property(stitchType, "PreferUniqueAncients").GetValue(null) == unique;
        Check("legacy settings use Resume and keep Ancient selection off for new runs", Preferences("Resume", false));
        var setOptions = AccessTools.Method(stitchType, "SetOptions");
        setOptions.Invoke(null, new object[] { Policy("Continue"), true });
        AccessTools.Method(stitchType, "PersistSettings").Invoke(null, null);
        setOptions.Invoke(null, new object[] { Policy("Reset"), false });
        loadPersisted.Invoke(null, null);
        Check("saved stream and Ancient settings survive startup with the panel collapsed",
            Preferences("Continue", true) && !(bool)panelExpanded.GetValue(null));
        File.WriteAllText(settingsPath, """{"stream_policy":"Unknown","avoid_repeat_ancients":1}""");
        loadPersisted.Invoke(null, null);
        Check("invalid option values keep the defaults", Preferences("Resume", false));

        // Leave a normal, expanded preference behind: later checks call
        // LoadPersisted again and expect the panel to be expanded.
        setExpanded.Invoke(null, new object[] { true });
        File.WriteAllText(settingsPath, "{\"panel_expanded\": true}");

        // ---- 2. Every edit rewrites the mirror immediately ----
        setDraft.Invoke(null, new object[] { 0, s1 });
        setDraft.Invoke(null, new object[] { 1, s2 });
        setDraft.Invoke(null, new object[] { 2, s3 });
        draft = ReadJson(draftPath);
        Check("typing act1 rewrites the file", StringProp(draft, "act1") == s1, StringProp(draft, "act1"));
        Check("typing act2 rewrites the file", StringProp(draft, "act2") == s2, StringProp(draft, "act2"));
        Check("typing act3 rewrites the file", StringProp(draft, "act3") == s3, StringProp(draft, "act3"));

        setDraft.Invoke(null, new object[] { 1, (string)null });
        draft = ReadJson(draftPath);
        Check("deleting act2 rewrites the file", StringProp(draft, "act2") == "");
        Check("act3 survives deleting act2", StringProp(draft, "act3") == s3);
        setDraft.Invoke(null, new object[] { 1, s2 });

        // ---- 3. Starting a run snapshots the draft once ----
        var custom = FakeRun(s1, true);
        bool armed = (bool)beginRun.Invoke(null, new object[] { custom });
        Check("custom run with act2/3 is armed", armed);
        Check("profile 1 uses active_run1.json", File.Exists(active1Path));

        JsonElement runFile = ReadJson(active1Path);
        Check("run record keeps act2", StringProp(runFile, "act2") == s2, StringProp(runFile, "act2"));
        Check("run record keeps act3", StringProp(runFile, "act3") == s3, StringProp(runFile, "act3"));

        // ---- 3c. Active record metadata ----
        Check("run record carries schema 1",
            runFile.TryGetProperty("schema", out JsonElement schemaElement) &&
            schemaElement.GetInt32() == 1,
            runFile.TryGetProperty("schema", out JsonElement schemaProbe) ? schemaProbe.ToString() : "<missing>");
        Check("run record carries the mod version",
            StringProp(runFile, "mod_version") == ExpectedModVersion, StringProp(runFile, "mod_version"));
        Check("run record carries a game version field",
            runFile.TryGetProperty("game_version", out _));

        object[] act2Args = { custom, 1, null };
        Check("custom act 2 seed", (bool)tryText.Invoke(null, act2Args) && (string)act2Args[2] == s2,
            (string)act2Args[2]);
        object[] act3Args = { custom, 2, null };
        Check("custom act 3 seed", (bool)tryText.Invoke(null, act3Args) && (string)act3Args[2] == s3,
            (string)act3Args[2]);

        // ---- 3b. The root seed follows the current act (G) ----
        var applyRoot = stitchType.GetMethod("ApplyRootSeed",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        Check("RunRngSet.Seed backing field found",
            typeof(RunRngSet).GetField("<Seed>k__BackingField",
                BindingFlags.Instance | BindingFlags.NonPublic) != null);

        Check("root seed follows act 2",
            (bool)applyRoot.Invoke(null, new object[] { custom, 1 }) &&
            custom.Rng.Seed == new RunRngSet(s2).Seed);
        Check("root seed follows act 3",
            (bool)applyRoot.Invoke(null, new object[] { custom, 2 }) &&
            custom.Rng.Seed == new RunRngSet(s3).Seed);

        var activeSeedsNow = (string[])activeField.GetValue(null);
        string savedAct3Seed = activeSeedsNow[2];
        activeSeedsNow[2] = "";
        Check("an act without its own seed restores the run seed",
            (bool)applyRoot.Invoke(null, new object[] { custom, 2 }) &&
            custom.Rng.Seed == new RunRngSet(s1).Seed);
        activeSeedsNow[2] = savedAct3Seed;

        // Move it forward again, then Act 1 must put the run seed back.
        applyRoot.Invoke(null, new object[] { custom, 2 });
        Check("root seed returns to the run seed for act 1",
            (bool)applyRoot.Invoke(null, new object[] { custom, 0 }) &&
            custom.Rng.Seed == new RunRngSet(s1).Seed,
            custom.Rng.Seed.ToString());
        Check("changing the root seed keeps the run seed string",
            custom.Rng.StringSeed == s1);

        setDraft.Invoke(null, new object[] { 2, "DRAFTACT3" });
        object[] act3AfterEdit = { custom, 2, null };
        Check("editing the draft does not change the started run",
            (bool)tryText.Invoke(null, act3AfterEdit) && (string)act3AfterEdit[2] == s3,
            (string)act3AfterEdit[2]);

        var hasStitchedBefore = stitchType.GetMethod("HasStitchedActBefore",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        activeSeedsNow[1] = s2;
        activeSeedsNow[2] = "";
        Check("HasStitchedActBefore detects stitched act 2 before act 3",
            (bool)hasStitchedBefore.Invoke(null, new object[] { custom, 2 }));
        activeSeedsNow[1] = "";
        activeSeedsNow[2] = s3;
        Check("HasStitchedActBefore is false when act 2 was unstitched",
            !(bool)hasStitchedBefore.Invoke(null, new object[] { custom, 1 }) &&
            !(bool)hasStitchedBefore.Invoke(null, new object[] { custom, 2 }));
        activeSeedsNow[1] = s2;

        // ---- 3d. Blank acts after a stitched one restore the run's streams ----
        var shouldRestore = stitchType.GetMethod("ShouldRestoreRunStreams",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        var noteReseeded = stitchType.GetMethod("RecordTransition",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        Check("streams are not restored before a stitched act reseeded them",
            !(bool)shouldRestore.Invoke(null, new object[] { 2 }));
        noteReseeded.Invoke(null, new object[] { 1, true, false, false });
        Check("a stitched act marks the streams for restore on the next blank act",
            (bool)shouldRestore.Invoke(null, new object[] { 2 }));
        Check("act 1 never asks for a stream restore",
            !(bool)shouldRestore.Invoke(null, new object[] { 0 }));

        // Continuing in a stitched Act 2 (CurrentActIndex == 1) with Act 3 blank
        // must remember that Act 2 already reseeded the streams.
        var act2Continue = FakeRun(s1, true);
        SetField(act2Continue, "_currentActIndex", 1);
        SetField(RunManager.Instance, "<State>k__BackingField", act2Continue);
        File.WriteAllText(active1Path, JsonSerializer.Serialize(new
        {
            schema = 1,
            mod_version = "1.0.0",
            game_version = "0.115.0",
            run_seed = s1,
            start_time = 0L,
            act1 = s1,
            act2 = s2,
            act3 = ""
        }));
        AdoptStandard(s1);
        Check("continuing in stitched act 2 marks streams for restore in blank act 3",
            (bool)shouldRestore.Invoke(null, new object[] { 2 }));
        SetField(act2Continue, "_currentActIndex", 0);
        AdoptStandard(s1);
        Check("continuing in act 1 does not mark streams for restore",
            !(bool)shouldRestore.Invoke(null, new object[] { 1 }));
        SetField(RunManager.Instance, "<State>k__BackingField", null);

        // Re-persist the 3-act run record for section 4's profile checks.
        setDraft.Invoke(null, new object[] { 1, s2 });
        setDraft.Invoke(null, new object[] { 2, s3 });
        beginRun.Invoke(null, new object[] { custom });

        // ---- 4. A run in save/profile 2 cannot overwrite save 1's record ----
        profileOverride.SetValue(null, 2);
        string p2seed = "P2SEED000001";
        string p2act2 = "P2ACT2SEED01";
        string p2act3 = "P2ACT3SEED01";
        setDraft.Invoke(null, new object[] { 1, p2act2 });
        setDraft.Invoke(null, new object[] { 2, p2act3 });
        var profile2Run = FakeRun(p2seed, true);
        Check("profile 2 run is armed", (bool)beginRun.Invoke(null, new object[] { profile2Run }));
        Check("profile 2 uses active_run2.json", File.Exists(active2Path));
        Check("profile 2 record keeps its own seeds",
            StringProp(ReadJson(active2Path), "act2") == p2act2,
            StringProp(ReadJson(active2Path), "act2"));
        Check("profile 1 record survives profile 2 starting a run",
            StringProp(ReadJson(active1Path), "act2") == s2,
            StringProp(ReadJson(active1Path), "act2"));

        // Back to profile 1: loading save 1 must restore from active_run1.json.
        profileOverride.SetValue(null, 1);
        setDraft.Invoke(null, new object[] { 1, s2 });
        setDraft.Invoke(null, new object[] { 2, "DRAFTACT3" });
        Array.Clear((string[])activeField.GetValue(null), 0, 3);
        AdoptStandard(s1);
        object[] loadedAct3 = { custom, 2, null };
        Check("save load restores act 3",
            (bool)tryText.Invoke(null, loadedAct3) && (string)loadedAct3[2] == s3,
            (string)loadedAct3[2]);
        Check("save load leaves the draft alone",
            ((string[])draftField.GetValue(null))[2] == "DRAFTACT3",
            ((string[])draftField.GetValue(null))[2]);

        // Loading save 2 must restore profile 2's record instead.
        profileOverride.SetValue(null, 2);
        Array.Clear((string[])activeField.GetValue(null), 0, 3);
        AdoptStandard(p2seed);
        object[] loadedP2 = { profile2Run, 2, null };
        Check("profile 2 save load restores its own act 3",
            (bool)tryText.Invoke(null, loadedP2) && (string)loadedP2[2] == p2act3,
            (string)loadedP2[2]);
        Check("profile 1 record still untouched",
            StringProp(ReadJson(active1Path), "act2") == s2);

        // ---- 4b. A global active_run.json is ignored ----
        profileOverride.SetValue(null, 1);
        File.Delete(active1Path);
        File.Delete(active2Path);
        File.WriteAllText(legacyActivePath, JsonSerializer.Serialize(new
        {
            run_seed = s1,
            start_time = 0L,
            act1 = s1,
            act2 = s2,
            act3 = s3
        }));
        Array.Clear((string[])activeField.GetValue(null), 0, 3);
        AdoptStandard(s1);
        Check("a global active_run.json is ignored",
            !(bool)tryText.Invoke(null, new object[] { custom, 2, null }));
        Check("a global record is not copied to a profile file", !File.Exists(active1Path));
        File.Delete(legacyActivePath);

        // InitProfileId must not import a global record either.
        File.WriteAllText(legacyActivePath, JsonSerializer.Serialize(new
        {
            run_seed = s1,
            act1 = s1,
            act2 = s2,
            act3 = s3
        }));
        onProfileInitialized.Invoke(null, new object[] { 1 });
        Check("profile init does not import a global record", !File.Exists(active1Path));
        File.Delete(legacyActivePath);

        // Re-arm a profile-1 record for the checks that follow.
        setDraft.Invoke(null, new object[] { 1, s2 });
        setDraft.Invoke(null, new object[] { 2, s3 });
        Check("profile 1 run re-armed before the next checks",
            (bool)beginRun.Invoke(null, new object[] { custom }));
        Check("profile 1 record exists again", File.Exists(active1Path));

        // The 1.0.0 build has no compatibility layer to carry around.
        var nonPublic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        Check("legacy seed-file type is gone",
            mod.GetType("StitchtheSpire2.Core.StitchLegacySeedFile") == null);
        Check("legacy directory override is gone",
            stitchType.GetProperty("LegacyDirectoryOverride", nonPublic) == null);
        Check("legacy migration methods are gone",
            stitchType.GetMethod("MigrateLegacyDirectory", nonPublic) == null &&
            stitchType.GetMethod("MigrateLegacyRunRecord", nonPublic) == null);

        setDraft.Invoke(null, new object[] { 1, s2 });
        setDraft.Invoke(null, new object[] { 2, s3 });

        // ---- 4c. Record version compatibility ----
        var modHealthType = mod.GetType("StitchtheSpire2.Core.ModHealth");
        var recordIssueProp = stitchType.GetProperty("RecordIssue",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        var gameVersionProp = modHealthType.GetProperty("GameVersion",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        var modVersionField = modHealthType.GetField("ModVersion",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        Check($"assembly reports mod version {ExpectedModVersion}",
            (string)modVersionField.GetValue(null) == ExpectedModVersion);

        gameVersionProp.SetValue(null, "0.115.0");

        var recordSchemaField = stitchType.GetField("RecordSchema",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        int recordSchema = (int)recordSchemaField.GetValue(null);
        Check("record schema is 1", recordSchema == 1, recordSchema.ToString());

        string schemaRunSeed = "SCHEMARUN0001";
        void WriteRunRecord(int schema, string modVersion, string gameVersion, bool? replayTrusted = null)
        {
            var record = new Dictionary<string, object?>
            {
                ["schema"] = schema,
                ["mod_version"] = modVersion,
                ["game_version"] = gameVersion,
                ["run_seed"] = schemaRunSeed,
                ["start_time"] = 0L,
                ["act1"] = schemaRunSeed,
                ["act2"] = s2,
                ["act3"] = s3
            };
            if (replayTrusted.HasValue)
            {
                record["replay_trusted"] = replayTrusted.Value;
            }

            File.WriteAllText(active1Path, JsonSerializer.Serialize(record));
            Array.Clear((string[])activeField.GetValue(null), 0, 3);
        }

        var schemaRun = FakeRun(schemaRunSeed, true);

        // A record without a schema is not 1.0.0's format: refuse it.
        WriteRunRecord(0, "1.0.0", "0.115.0");
        AdoptStandard(schemaRunSeed);
        Check("a record without a schema is refused",
            !(bool)tryText.Invoke(null, new object[] { schemaRun, 2, null }));
        Check("a schema-less record is reported to the panel",
            ((string)recordIssueProp.GetValue(null)).Length > 0);

        WriteRunRecord(99, "1.0.0", "0.115.0");
        AdoptStandard(schemaRunSeed);
        Check("a record from a newer schema is refused",
            !(bool)tryText.Invoke(null, new object[] { schemaRun, 2, null }));
        Check("a refused record is reported to the panel",
            ((string)recordIssueProp.GetValue(null)).Length > 0);

        WriteRunRecord(recordSchema, "2.0.0", "0.115.0");
        AdoptStandard(schemaRunSeed);
        Check("a record from a different mod major version is refused",
            !(bool)tryText.Invoke(null, new object[] { schemaRun, 2, null }));

        WriteRunRecord(recordSchema, "1.0.0", "0.116.0");
        AdoptStandard(schemaRunSeed);
        Check("a record from a newer supported game build is accepted",
            (bool)tryText.Invoke(null, new object[] { schemaRun, 2, null }));

        WriteRunRecord(recordSchema, "1.0.0", "0.114.9");
        AdoptStandard(schemaRunSeed);
        Check("a record from a game older than the minimum is refused",
            !(bool)tryText.Invoke(null, new object[] { schemaRun, 2, null }));
        Check("an unsupported-game record is reported to the panel",
            ((string)recordIssueProp.GetValue(null)).Length > 0);

        WriteRunRecord(recordSchema, "1.0.0", "0.115.0");
        AdoptStandard(schemaRunSeed);
        Check("a matching schema/version record is accepted",
            (bool)tryText.Invoke(null, new object[] { schemaRun, 2, null }));
        Check("accepting the record clears the visible issue",
            ((string)recordIssueProp.GetValue(null)).Length == 0);

        // Loading a vanilla custom save with no matching active_run file must
        // drop any prior in-memory ownership and refused-record issue.
        WriteRunRecord(99, "1.0.0", "0.115.0");
        AdoptStandard(schemaRunSeed);
        Check("refused record sets RecordIssue before loading vanilla save",
            ((string)recordIssueProp.GetValue(null)).Length > 0);
        AdoptStandard("UNMATCHED001");
        Check("loading an unmatched save clears RecordIssue",
            ((string)recordIssueProp.GetValue(null)).Length == 0);
        Check("loading an unmatched save clears prior active seeds",
            !(bool)tryText.Invoke(null, new object[] { schemaRun, 2, null }));

        // ---- 4d. A failed self-check keeps rooms and root seed vanilla ----
        var replayType = mod.GetType("StitchtheSpire2.Core.ActRoomReplay");
        var setTrusted = replayType.GetMethod("SetTrustedForTest",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        var trustedProp = replayType.GetProperty("Trusted",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        var tryInstall = replayType.GetMethod("TryInstall",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            new[] { typeof(RunState), typeof(int), typeof(string), typeof(string).MakeByRefType() },
            null);

        setTrusted.Invoke(null, new object[] { false, "unit-test" });
        Check("a failed self-check marks replay untrusted", !(bool)trustedProp.GetValue(null));

        var mapOnlyRun = FakeRun(s1, true);
        setDraft.Invoke(null, new object[] { 1, s2 });
        setDraft.Invoke(null, new object[] { 2, s3 });
        Check("a map-only run is still armed", (bool)beginRun.Invoke(null, new object[] { mapOnlyRun }));
        Check("a new run starts with a trusted replay verdict", (bool)trustedProp.GetValue(null));

        // The self-check runs after the run is armed, so a failure at that point
        // must keep the run map-only even though BeginRun reset the verdict.
        setTrusted.Invoke(null, new object[] { false, "unit-test" });
        Check("a failed self-check keeps the root seed on the run seed",
            !(bool)applyRoot.Invoke(null, new object[] { mapOnlyRun, 1 }) &&
            mapOnlyRun.Rng.Seed == new RunRngSet(s1).Seed);
        object[] installArgs = { mapOnlyRun, 1, s2, "" };
        Check("a failed self-check refuses to install rooms",
            !(bool)tryInstall.Invoke(null, installArgs) &&
            ((string)installArgs[3]).Length > 0);

        // Ending that run, continuing another save, or switching profiles must
        // clear the stale untrusted verdict from memory.
        onEnded.Invoke(null, new object[] { false, false, mapOnlyRun });
        Check("ending a map-only run resets replay trust", (bool)trustedProp.GetValue(null));

        setTrusted.Invoke(null, new object[] { false, "unit-test" });
        WriteRunRecord(recordSchema, "1.0.0", "0.115.0");
        AdoptStandard(schemaRunSeed);
        Check("adopting a valid save resets replay trust", (bool)trustedProp.GetValue(null));

        // A record written after a failed self-check must keep that verdict:
        // Continue stays map-only instead of trusting a replay already proved wrong.
        setTrusted.Invoke(null, new object[] { true, "" });
        WriteRunRecord(recordSchema, "1.0.0", "0.115.0", replayTrusted: false);
        AdoptStandard(schemaRunSeed);
        Check("a record saved after a failed self-check stays untrusted",
            !(bool)trustedProp.GetValue(null));
        Check("an untrusted record still arms the run for map-only stitching",
            (bool)tryText.Invoke(null, new object[] { schemaRun, 2, null }));
        setTrusted.Invoke(null, new object[] { true, "" });

        WriteRunRecord(99, "1.0.0", "0.115.0");
        AdoptStandard(schemaRunSeed);
        Check("refused record populates RecordIssue before abandon",
            ((string)recordIssueProp.GetValue(null)).Length > 0);
        setTrusted.Invoke(null, new object[] { false, "unit-test" });
        onSavedAbandoned.Invoke(null, null);
        Check("abandoning saved run clears RecordIssue",
            ((string)recordIssueProp.GetValue(null)).Length == 0);
        Check("abandoning saved run resets replay trust", (bool)trustedProp.GetValue(null));

        // Re-arm a profile-1 record for section 5 ("leaves the active record alone").
        setDraft.Invoke(null, new object[] { 1, s2 });
        setDraft.Invoke(null, new object[] { 2, s3 });
        Check("profile 1 run re-armed after abandon check",
            (bool)beginRun.Invoke(null, new object[] { custom }));

        // The record carries the replay verdict so Continue can restore it.
        var refreshRecord = stitchType.GetMethod("RefreshActiveRecord",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        JsonElement trustedRecord = ReadJson(active1Path);
        Check("the active-run record carries replay trust",
            trustedRecord.TryGetProperty("replay_trusted", out JsonElement trustedField) &&
            trustedField.ValueKind == JsonValueKind.True);

        setTrusted.Invoke(null, new object[] { false, "unit-test" });
        refreshRecord.Invoke(null, null);
        JsonElement untrustedRecord = ReadJson(active1Path);
        Check("a failed self-check is persisted to the active-run record",
            untrustedRecord.TryGetProperty("replay_trusted", out JsonElement untrustedField) &&
            untrustedField.ValueKind == JsonValueKind.False);

        setTrusted.Invoke(null, new object[] { true, "" });
        Check("replay is trusted again for later checks", (bool)trustedProp.GetValue(null));

        // ---- 4e. The mod's own UI strings follow the game language ----
        var l10nType = mod.GetType("StitchtheSpire2.Core.L10n");
        var setLanguage = l10nType.GetMethod("SetLanguageOverrideForTest",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        var actLabel = l10nType.GetMethod("ActLabel",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        var placeholder = l10nType.GetMethod("Placeholder",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        setLanguage.Invoke(null, new object[] { "eng" });
        Check("English act label",
            (string)actLabel.Invoke(null, new object[] { 0 }) == "ACT1");
        Check("English placeholders",
            (string)placeholder.Invoke(null, new object[] { 1 }) == "Optional");

        setLanguage.Invoke(null, new object[] { "zhs" });
        Check("Simplified Chinese act label",
            (string)actLabel.Invoke(null, new object[] { 0 }) == "第1幕");
        Check("Simplified Chinese placeholders",
            (string)placeholder.Invoke(null, new object[] { 1 }) == "可选");

        setLanguage.Invoke(null, new object[] { "zht" });
        Check("Traditional Chinese placeholders",
            (string)placeholder.Invoke(null, new object[] { 1 }) == "可選");

        foreach (var (locale, title, names, enabled) in new[]
        {
            ("eng", "Settings", "Reset each act|Continue on same seed|Continue and restore", "Avoid repeat Ancients · On"),
            ("zhs", "设置", "每幕重置|同种子延续|延续并恢复", "避免先古之民重复 · 开"),
            ("zht", "設定", "每幕重設|同種子延續|延續並恢復", "避免先古之民重複 · 開")
        })
        {
            setLanguage.Invoke(null, new object[] { locale });
            string labels = string.Join("|", Enum.GetValues(policyType).Cast<object>()
                .Select(value => AccessTools.Method(l10nType, "PolicyName").Invoke(null, new[] { value })));
            Check($"{locale} has localized settings and all three stream policies",
                (string)AccessTools.Property(l10nType, "OptionsTitle").GetValue(null) == title && labels == names &&
                (string)AccessTools.Method(l10nType, "AncientOption").Invoke(null, new object[] { true }) == enabled);
        }

        setLanguage.Invoke(null, new object[] { null });

        // ---- 5. Non-custom and collapsed runs stay vanilla ----
        var normal = FakeRun(s1, false);
        Check("normal run is not armed", !(bool)beginRun.Invoke(null, new object[] { normal }));
        object[] normalArgs = { normal, 1, null };
        Check("normal run is ignored", !(bool)tryText.Invoke(null, normalArgs));
        Check("normal run leaves the active record alone", File.Exists(active1Path));

        setExpanded.Invoke(null, new object[] { false });
        var collapsed = FakeRun("COLLAPSED001", true);
        Check("collapsed run is not armed", !(bool)beginRun.Invoke(null, new object[] { collapsed }));
        object[] collapsedArgs = { collapsed, 1, null };
        Check("collapsed run act 2 ignored", !(bool)tryText.Invoke(null, collapsedArgs));
        Check("collapsed run keeps the draft text",
            ((string[])draftField.GetValue(null))[1] == s2);
        Check("collapsed run leaves the active record alone", File.Exists(active1Path));
        Check("PanelExpanded off", !(bool)panelExpanded.GetValue(null));
        setExpanded.Invoke(null, new object[] { true });

        // ---- 6. Only victory/abandon removes that profile's active record ----
        var ended = FakeRun(s1, true);
        Check("run for the end test is armed", (bool)beginRun.Invoke(null, new object[] { ended }));
        Check("active record exists while the run is alive", File.Exists(active1Path));

        // Ordinary death: the record is left on disk, in-memory ownership ends.
        onEnded.Invoke(null, new object[] { false, false, ended });
        Check("ordinary death leaves the active record", File.Exists(active1Path));

        // Voluntary abandon: the record is removed.
        Check("run re-armed after death", (bool)beginRun.Invoke(null, new object[] { ended }));
        onEnded.Invoke(null, new object[] { false, true, ended });
        Check("abandon removes the active record", !File.Exists(active1Path));

        // Victory: the record is removed.
        Check("run re-armed after abandon", (bool)beginRun.Invoke(null, new object[] { ended }));
        onEnded.Invoke(null, new object[] { true, false, ended });
        Check("victory removes the active record", !File.Exists(active1Path));

        // Ending save 2 must not remove save 1's record.
        Check("profile 1 run re-armed", (bool)beginRun.Invoke(null, new object[] { ended }));
        Check("profile 1 record exists again", File.Exists(active1Path));
        profileOverride.SetValue(null, 2);
        setDraft.Invoke(null, new object[] { 1, p2act2 });
        setDraft.Invoke(null, new object[] { 2, p2act3 });
        var p2Ended = FakeRun(p2seed, true);
        Check("profile 2 run for the end test is armed",
            (bool)beginRun.Invoke(null, new object[] { p2Ended }));
        Check("profile 2 record exists", File.Exists(active2Path));
        onEnded.Invoke(null, new object[] { true, false, p2Ended });
        Check("profile 2 victory removes only its own record", !File.Exists(active2Path));
        Check("profile 1 record survives profile 2 victory", File.Exists(active1Path));
        profileOverride.SetValue(null, 1);

        // ---- 6b. Main-menu abandon of a saved run (OnEnded never runs) ----
        Check("profile 1 record is present before main-menu abandon", File.Exists(active1Path));
        onSavedAbandoned.Invoke(null, null);
        Check("main-menu abandon removes active_run1.json", !File.Exists(active1Path));

        // ---- 6c. Finished runs keep their per-act seeds for the history screen ----
        string history1Path = Path.Combine(dataDir, "history_seeds1.json");
        string history2Path = Path.Combine(dataDir, "history_seeds2.json");
        setDraft.Invoke(null, new object[] { 1, s2 });
        setDraft.Invoke(null, new object[] { 2, s3 });
        Check("profile 1 run re-armed for history recording",
            (bool)beginRun.Invoke(null, new object[] { FakeRun(s1, true) }));

        recordHistorySeeds.Invoke(null, new object[] { FakeSaveRun(s1, 777001L) });
        Check("finished-run history seeds are written", File.Exists(history1Path));
        JsonElement historyFile = ReadJson(history1Path);
        Check("history seed file uses schema 1",
            historyFile.TryGetProperty("schema", out JsonElement historySchema) &&
            historySchema.GetInt32() == 1,
            historyFile.TryGetProperty("schema", out JsonElement historySchemaProbe)
                ? historySchemaProbe.ToString()
                : "<missing>");
        Check("history seed file keeps act 1",
            StringProp(historyFile.GetProperty("entries").GetProperty("777001"), "act1") == s1,
            StringProp(historyFile.GetProperty("entries").GetProperty("777001"), "act1"));
        Check("history seed file keeps act 2",
            StringProp(historyFile.GetProperty("entries").GetProperty("777001"), "act2") == s2,
            StringProp(historyFile.GetProperty("entries").GetProperty("777001"), "act2"));
        Check("history seed file keeps act 3",
            StringProp(historyFile.GetProperty("entries").GetProperty("777001"), "act3") == s3,
            StringProp(historyFile.GetProperty("entries").GetProperty("777001"), "act3"));

        object[] historyLookup = { 777001L, null };
        Check("history lookup finds the finished run",
            (bool)tryHistorySeeds.Invoke(null, historyLookup) &&
            ((string[])historyLookup[1])[1] == s2,
            historyLookup[1] is string[] foundSeeds ? foundSeeds[1] : "<not found>");

        // A blank act runs on the run seed, so that is the seed the row shows.
        activeSeedsNow[2] = "";
        recordHistorySeeds.Invoke(null, new object[] { FakeSaveRun(s1, 777002L) });
        Check("a blank act is recorded with the run seed",
            StringProp(ReadJson(history1Path).GetProperty("entries").GetProperty("777002"), "act3") == s1,
            StringProp(ReadJson(history1Path).GetProperty("entries").GetProperty("777002"), "act3"));
        activeSeedsNow[2] = s3;

        // Normal runs never had per-act seeds; their history stays vanilla.
        recordHistorySeeds.Invoke(null, new object[] { FakeSaveRun(s1, 777003L, isCustom: false) });
        Check("a normal run is not recorded in history",
            !ReadJson(history1Path).GetProperty("entries").TryGetProperty("777003", out _));

        // Main-menu abandon writes a history entry after a restart, when there is
        // no in-memory run left: the per-profile active record is the source.
        File.WriteAllText(active1Path, JsonSerializer.Serialize(new
        {
            schema = 1,
            mod_version = "1.0.3",
            game_version = "0.115.0",
            run_seed = s1,
            start_time = 777004L,
            act1 = s1,
            act2 = s2,
            act3 = s3
        }));
        onMultiplayerStarted.Invoke(null, null);
        recordHistorySeeds.Invoke(null, new object[] { FakeSaveRun(s1, 777004L) });
        Check("main-menu abandon records the saved run's seeds",
            StringProp(ReadJson(history1Path).GetProperty("entries").GetProperty("777004"), "act2") == s2,
            StringProp(ReadJson(history1Path).GetProperty("entries").GetProperty("777004"), "act2"));

        // The history store is per profile, just like the history directory.
        profileOverride.SetValue(null, 2);
        File.WriteAllText(active2Path, JsonSerializer.Serialize(new
        {
            schema = 1,
            mod_version = "1.0.3",
            game_version = "0.115.0",
            run_seed = p2seed,
            start_time = 777005L,
            act1 = p2seed,
            act2 = p2act2,
            act3 = p2act3
        }));
        onMultiplayerStarted.Invoke(null, null);
        recordHistorySeeds.Invoke(null, new object[] { FakeSaveRun(p2seed, 777005L) });
        Check("profile 2 has its own history seed file", File.Exists(history2Path));
        Check("profile 2 history keeps its own act 2",
            StringProp(ReadJson(history2Path).GetProperty("entries").GetProperty("777005"), "act2") == p2act2,
            StringProp(ReadJson(history2Path).GetProperty("entries").GetProperty("777005"), "act2"));
        Check("profile 2 history does not touch profile 1",
            !ReadJson(history1Path).GetProperty("entries").TryGetProperty("777005", out _));
        profileOverride.SetValue(null, 1);

        object[] unknownHistory = { 999999L, null };
        Check("an unknown history start time is not found",
            !(bool)tryHistorySeeds.Invoke(null, unknownHistory));

        // ---- 7. Explicit clear (the exit hook's action) ----
        setDraft.Invoke(null, new object[] { 0, s1 });
        setDraft.Invoke(null, new object[] { 1, s2 });
        setDraft.Invoke(null, new object[] { 2, s3 });
        clearDraft.Invoke(null, null);
        draft = ReadJson(draftPath);
        Check("clear empties the mirror", StringProp(draft, "act1") == "" &&
            StringProp(draft, "act2") == "" && StringProp(draft, "act3") == "");

        // ---- 7b. A late TextChanged during teardown cannot refill the file ----
        setDraft.Invoke(null, new object[] { 0, s1 });
        setDraft.Invoke(null, new object[] { 1, s2 });
        setDraft.Invoke(null, new object[] { 2, s3 });
        clearForExit.Invoke(null, null);
        setDraft.Invoke(null, new object[] { 1, "LATECHANGE" });
        draft = ReadJson(draftPath);
        Check("exit clear ignores late field changes", StringProp(draft, "act2") == "",
            StringProp(draft, "act2"));
        Check("in-memory draft stays empty after exit", drafts[2] == "", drafts[2]);
        loadPersisted.Invoke(null, null);

        // ---- 7c. Ownership guard and the singleplayer-only multiplayer gate ----
        setDraft.Invoke(null, new object[] { 1, s2 });
        setDraft.Invoke(null, new object[] { 2, s3 });
        var owner = FakeRun("OWNERRUN0001", true);
        Check("owner run is armed", (bool)beginRun.Invoke(null, new object[] { owner }));
        Check("owner record exists", File.Exists(active1Path));

        // A run the mod did not arm must not delete the armed record.
        var stranger = FakeRun("STRANGERRUN1", true);
        onEnded.Invoke(null, new object[] { true, false, stranger });
        Check("unowned run end leaves the owner record", File.Exists(active1Path));

        // A multiplayer run clears in-memory ownership but leaves the file alone.
        Check("owner run re-armed", (bool)beginRun.Invoke(null, new object[] { owner }));
        onMultiplayerStarted.Invoke(null, null);
        object[] mpArgs = { owner, 1, null };
        Check("multiplayer start clears stitching", !(bool)tryText.Invoke(null, mpArgs));
        Check("multiplayer start leaves the owner record", File.Exists(active1Path));

        // The owner's own victory still removes it.
        Check("owner run re-armed after multiplayer",
            (bool)beginRun.Invoke(null, new object[] { owner }));
        onEnded.Invoke(null, new object[] { true, false, owner });
        Check("owner victory removes its record", !File.Exists(active1Path));

        // ---- 8. The hook catalog binds every seam the mod relies on ----
        var harmony = new Harmony("com.chop.stitchthespire2.verify");
        try
        {
            // Install through the mod's own component installer, so this test
            // exercises exactly the path ModEntry.Initialize() uses.
            var modEntry = mod.GetType("StitchtheSpire2.ModEntry");
            var installHooks = modEntry.GetMethod("InstallHooks",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            Check("ModEntry.InstallHooks found", installHooks != null);
            installHooks.Invoke(null, new object[] { harmony });

            var setUp = typeof(RunManager).GetMethod("SetUpNewSingleplayer");
            Check("SetUpNewSingleplayer patch bound", setUp != null &&
                (Harmony.GetPatchInfo(setUp)?.Postfixes.Count ?? 0) == 1);

            var setUpMp = typeof(RunManager).GetMethod("SetUpNewMultiplayer");
            Check("SetUpNewMultiplayer patch bound", setUpMp != null &&
                (Harmony.GetPatchInfo(setUpMp)?.Postfixes.Count ?? 0) == 1);

            var lobbyBegin = AccessTools.Method(typeof(StartRunLobby), "BeginRunForAllPlayersIfAllReady");
            Check("StartRunLobby.BeginRunForAllPlayersIfAllReady patch bound", lobbyBegin != null &&
                (Harmony.GetPatchInfo(lobbyBegin)?.Prefixes.Count ?? 0) == 1);

            var runEnded = typeof(RunManager).GetMethod("OnEnded");
            Check("OnEnded patch bound", runEnded != null &&
                (Harmony.GetPatchInfo(runEnded)?.Postfixes.Count ?? 0) == 1);

            var historyCreated = AccessTools.Method(typeof(RunHistoryUtilities), "CreateRunHistoryEntry");
            Check("RunHistoryUtilities.CreateRunHistoryEntry found", historyCreated != null);
            if (historyCreated != null)
            {
                Check("RunHistoryUtilities.CreateRunHistoryEntry patch bound",
                    (Harmony.GetPatchInfo(historyCreated)?.Postfixes.Count ?? 0) == 1);
            }

            var historyLoaded = AccessTools.Method(typeof(NMapPointHistory), "LoadHistory");
            Check("NMapPointHistory.LoadHistory found", historyLoaded != null);
            if (historyLoaded != null)
            {
                Check("NMapPointHistory.LoadHistory patch bound",
                    (Harmony.GetPatchInfo(historyLoaded)?.Postfixes.Count ?? 0) == 1);
            }

            var switchProfile = typeof(SaveManager).GetMethod("SwitchProfileId");
            Check("SwitchProfileId patch bound", switchProfile != null &&
                (Harmony.GetPatchInfo(switchProfile)?.Prefixes.Count ?? 0) == 1);

            var initProfile = typeof(SaveManager).GetMethod("InitProfileId");
            Check("InitProfileId patch bound", initProfile != null &&
                (Harmony.GetPatchInfo(initProfile)?.Postfixes.Count ?? 0) == 1);

            var mainMenuAbandon = typeof(NMainMenu).GetMethod("AbandonRun");
            Check("NMainMenu.AbandonRun patch bound", mainMenuAbandon != null &&
                (Harmony.GetPatchInfo(mainMenuAbandon)?.Postfixes.Count ?? 0) == 1);

            var loadRun = typeof(RunManager).GetMethod("InitializeSavedRun",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Check("InitializeSavedRun patch bound", loadRun != null &&
                (Harmony.GetPatchInfo(loadRun)?.Postfixes.Count ?? 0) == 1);

            var setAct = typeof(RunManager).GetMethod("SetActInternal",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Check("SetActInternal patch bound", setAct != null &&
                (Harmony.GetPatchInfo(setAct)?.Prefixes.Count ?? 0) == 1);

            var mapCtor = typeof(MegaCrit.Sts2.Core.Map.StandardActMap).GetConstructors()
                .FirstOrDefault(c => c.GetParameters().Length == 7 &&
                    c.GetParameters()[0].ParameterType.FullName == "MegaCrit.Sts2.Core.Random.Rng");
            Check("StandardActMap ctor patch bound", mapCtor != null &&
                (Harmony.GetPatchInfo(mapCtor)?.Prefixes.Count ?? 0) == 1);

            // The UI components patch the Custom Run screen too; the installer
            // above has already bound them, so only the resulting counts matter.
            var ready = AccessTools.Method(typeof(NCustomRunScreen), "_Ready");
            Check("NCustomRunScreen._Ready patch bound", ready != null &&
                (Harmony.GetPatchInfo(ready)?.Postfixes.Count ?? 0) == 1);

            var beginCustom = AccessTools.Method(typeof(NCustomRunScreen), "BeginRun");
            Check("Custom Run first-region capture bound",
                (Harmony.GetPatchInfo(beginCustom)?.Prefixes.Count ?? 0) == 1);
            var changeMode = AccessTools.Method(typeof(NCustomRunScreen), "GameModeChanged");
            Check("Custom Run game-mode change bound",
                (Harmony.GetPatchInfo(changeMode)?.Postfixes.Count ?? 0) == 1);

            var sp = AccessTools.Method(typeof(NCustomRunScreen), "InitializeSingleplayer");
            Check("NCustomRunScreen.InitializeSingleplayer patch bound", sp != null &&
                (Harmony.GetPatchInfo(sp)?.Postfixes.Count ?? 0) == 1);

            var mp = AccessTools.Method(typeof(NCustomRunScreen), "InitializeMultiplayerAsHost");
            Check("NCustomRunScreen.InitializeMultiplayerAsHost patch bound", mp != null &&
                (Harmony.GetPatchInfo(mp)?.Postfixes.Count ?? 0) == 1);

            var mpClient = AccessTools.Method(typeof(NCustomRunScreen), "InitializeMultiplayerAsClient");
            Check("NCustomRunScreen.InitializeMultiplayerAsClient found", mpClient != null);
            if (mpClient != null)
            {
                Check("NCustomRunScreen.InitializeMultiplayerAsClient patch bound",
                    (Harmony.GetPatchInfo(mpClient)?.Postfixes.Count ?? 0) == 1);
            }

            var focus = AccessTools.Method(typeof(NCustomRunScreen), "UpdateGameModeDropdownOptionsAndVisibility");
            Check("NCustomRunScreen.UpdateGameModeDropdownOptionsAndVisibility found", focus != null);
            if (focus != null)
            {
                Check("NCustomRunScreen.UpdateGameModeDropdownOptionsAndVisibility patch bound",
                    (Harmony.GetPatchInfo(focus)?.Postfixes.Count ?? 0) == 1);
            }

            var runReady = AccessTools.Method(typeof(NRun), "_Ready");
            Check("NRun._Ready found", runReady != null);
            if (runReady != null)
            {
                Check("NRun._Ready patch bound",
                    (Harmony.GetPatchInfo(runReady)?.Postfixes.Count ?? 0) == 1);
            }

            var quit = AccessTools.Method(typeof(NGame), nameof(NGame.Quit));
            Check("NGame.Quit found", quit != null);
            if (quit != null)
            {
                Check("NGame.Quit prefix bound",
                    (Harmony.GetPatchInfo(quit)?.Prefixes.Count ?? 0) == 1);
            }
        }
        catch (Exception e)
        {
            Check("hook installation", false, e.Message);
        }

        // ---- 9. The 1.0 startup guard accepts a fully patched install ----
        var buildRequirements = mod.GetType("StitchtheSpire2.ModEntry")
            .GetMethod("BuildRequirements", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        var evaluatePatches = modHealthType.GetMethod("EvaluatePatches",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        var healthState = modHealthType.GetProperty("State",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        var healthReset = modHealthType.GetMethod("ResetForTest",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        object requirements = buildRequirements.Invoke(null, null);
        evaluatePatches.Invoke(null, new object[] { requirements });
        Check("1.0 guard accepts a fully patched install",
            healthState.GetValue(null).ToString() == "Ok",
            healthState.GetValue(null).ToString());

        // A required requirement whose patch is not attached must disable the mod.
        var requirementType = mod.GetType("StitchtheSpire2.Core.PatchRequirement");
        var requirementListType = typeof(List<>).MakeGenericType(requirementType);
        var fakeRequirements = (IList)Activator.CreateInstance(requirementListType);
        var requirementCtor = requirementType.GetConstructors()[0];
        var wrongPatch = mod.GetType("StitchtheSpire2.Hooks.MapSeedHook");
        fakeRequirements.Add(requirementCtor.Invoke(new object[]
        {
            "fake required patch",
            typeof(RunManager).GetMethod("OnEnded"),
            wrongPatch,
            true
        }));
        evaluatePatches.Invoke(null, new object[] { fakeRequirements });
        Check("1.0 guard disables on a missing required patch",
            healthState.GetValue(null).ToString() == "Disabled",
            healthState.GetValue(null).ToString());
        healthReset.Invoke(null, null);

        // ---- 10. Reflection field checks in the startup guard ----
        var buildFieldRequirements = mod.GetType("StitchtheSpire2.ModEntry")
            .GetMethod("BuildFieldRequirements", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        var evaluateFields = modHealthType.GetMethod("EvaluateFields",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        object fieldRequirements = buildFieldRequirements.Invoke(null, null);
        evaluateFields.Invoke(null, new object[] { fieldRequirements });
        Check("1.0 guard accepts live reflected fields",
            healthState.GetValue(null).ToString() == "Ok",
            healthState.GetValue(null).ToString());

        var fieldRequirementType = mod.GetType("StitchtheSpire2.Core.FieldRequirement");
        var fieldListType = typeof(List<>).MakeGenericType(fieldRequirementType);
        var fieldCtor = fieldRequirementType.GetConstructors()[0];

        var missingCriticalFields = (IList)Activator.CreateInstance(fieldListType);
        missingCriticalFields.Add(fieldCtor.Invoke(new object[]
        {
            "missing critical field",
            null,
            typeof(ulong),
            true
        }));
        evaluateFields.Invoke(null, new object[] { missingCriticalFields });
        Check("1.0 guard disables on a missing critical field",
            healthState.GetValue(null).ToString() == "Disabled",
            healthState.GetValue(null).ToString());
        healthReset.Invoke(null, null);

        var missingOptionalFields = (IList)Activator.CreateInstance(fieldListType);
        missingOptionalFields.Add(fieldCtor.Invoke(new object[]
        {
            "missing optional field",
            null,
            typeof(long),
            false
        }));
        evaluateFields.Invoke(null, new object[] { missingOptionalFields });
        Check("1.0 guard degrades on a missing optional field",
            healthState.GetValue(null).ToString() == "Degraded",
            healthState.GetValue(null).ToString());
        healthReset.Invoke(null, null);

        // ---- 10b. The version gate accepts the minimum build and anything newer ----
        var compareGameVersion = modHealthType.GetMethod("CompareGameVersion",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        var checkGameVersion = modHealthType.GetMethod("CheckGameVersion",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        string VersionVerdict(string version)
        {
            object[] args = { version, null };
            object verdict = compareGameVersion.Invoke(null, args);
            return verdict + "|" + (string)args[1];
        }

        Check("the verified build passes the version gate",
            VersionVerdict("0.115.0").StartsWith("Ok|"));
        Check("a newer patch is accepted as unverified",
            VersionVerdict("0.115.7").StartsWith("Unverified|"));
        Check("a newer minor is accepted as unverified, not unsupported",
            VersionVerdict("0.116.0").StartsWith("Unverified|"));
        Check("a newer major is accepted as unverified",
            VersionVerdict("1.0.0").StartsWith("Unverified|"));
        Check("a build older than the minimum is unsupported",
            VersionVerdict("0.114.9").StartsWith("Unsupported|"));
        Check("an unreadable version skips the gate",
            VersionVerdict("UNKNOWN").StartsWith("Unknown|"));

        checkGameVersion.Invoke(null, new object[] { "0.116.0" });
        Check("a newer game build leaves the mod enabled",
            healthState.GetValue(null).ToString() == "Ok",
            healthState.GetValue(null).ToString());
        checkGameVersion.Invoke(null, new object[] { "0.114.9" });
        Check("a game build older than the minimum disables the mod",
            healthState.GetValue(null).ToString() == "Disabled",
            healthState.GetValue(null).ToString());
        healthReset.Invoke(null, null);


        // ---- 11. A disabled mod refuses to stitch anything ----
        var setEnabled = stitchType.GetMethod("SetEnabled",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        setDraft.Invoke(null, new object[] { 1, s2 });
        setDraft.Invoke(null, new object[] { 2, s3 });
        setEnabled.Invoke(null, new object[] { false });
        Check("a disabled mod refuses a new run",
            !(bool)beginRun.Invoke(null, new object[] { FakeRun("DISABLED0001", true) }));
        setEnabled.Invoke(null, new object[] { true });

        // A runtime disable must reach the UI, not only the log.
        bool healthChanged = false;
        Action healthHandler = () => healthChanged = true;
        var changedEvent = modHealthType.GetEvent("Changed",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        changedEvent.AddEventHandler(null, healthHandler);
        modHealthType.GetMethod("Disable",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Invoke(null, new object[] { "unit-test disable" });
        changedEvent.RemoveEventHandler(null, healthHandler);
        Check("disabling the mod notifies the UI",
            healthChanged && healthState.GetValue(null).ToString() == "Disabled");
        healthReset.Invoke(null, null);

        // ---- 12. The release manifest matches the code ----
        Check($"assembly version is {ExpectedModVersion}.0",
            mod.GetName().Version?.ToString() == ExpectedModVersion + ".0",
            mod.GetName().Version?.ToString() ?? "<null>");
        Check("assembly-derived mod version matches the assembly version",
            (string)modVersionField.GetValue(null) == mod.GetName().Version?.ToString(3),
            (string)modVersionField.GetValue(null));

        var manifestJson = ReadJson(FindManifest());
        Check("manifest version matches the assembly",
            StringProp(manifestJson, "version") == (string)modVersionField.GetValue(null),
            StringProp(manifestJson, "version"));
        Check("manifest no longer calls itself an early prototype",
            !StringProp(manifestJson, "description").ToLowerInvariant().Contains("early prototype"));
        Check("manifest declares the minimum supported game version",
            StringProp(manifestJson, "min_game_version") == "0.115.0",
            StringProp(manifestJson, "min_game_version"));
        Check("code's minimum game version matches the manifest",
            StringProp(manifestJson, "min_game_version") == (string)modHealthType
                .GetField("MinimumGameVersion",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .GetValue(null),
            StringProp(manifestJson, "min_game_version"));

        try { Directory.Delete(dataDir, recursive: true); } catch { }

        Console.WriteLine(_failures == 0 ? "ALL CHECKS PASSED" : $"{_failures} CHECK(S) FAILED");
        Environment.ExitCode = _failures == 0 ? 0 : 1;
    }
}
