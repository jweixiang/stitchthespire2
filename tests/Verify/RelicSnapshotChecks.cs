using System.Reflection;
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
    static void RelicSnapshotChecks(Assembly mod, string dir)
    {
        const long time = 88007;
        string primary = Path.Combine(dir, "active_run1.json");
        string backup = Path.Combine(dir, "active_run1.backup.json");
        var state = mod.GetType("StitchtheSpire2.Core.StitchState");
        object State(string name, params object[] args) => AccessTools.Method(state, name).Invoke(null, args);
        object Get(string name) => AccessTools.Property(state, name).GetValue(null);
        string Notice() => Get("Notice").ToString();
        bool Active(RunState run) => (bool)State("IsStitchedRun", run);
        void Enter(RunState run, int index)
        {
            AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks.ActTransitionHook"), "BeforeSetAct")
                .Invoke(null, new object[] { RunManager.Instance, index });
            SetField(run, "_currentActIndex", index);
        }
        RunState Load(SerializableRun saved)
        {
            State("OnProfileChanged", 1);
            var run = RunState.FromSerializable(saved);
            SetField(RunManager.Instance, "<State>k__BackingField", run);
            AccessTools.Method(mod.GetType("StitchtheSpire2.Hooks.SavedRunHook"), "AfterSavedRunLoaded")
                .Invoke(null, new object[] { saved });
            return run;
        }

        try
        {
            SetField(RunManager.Instance, "_startTime", time);
            State("ClearDraft");
            State("SetPanelExpanded", true);
            SetTestOptions(state, Enum.Parse(mod.GetType("StitchtheSpire2.Core.StreamPolicy"), "Resume"), false);
            State("SetDraftSeed", 0, "1");
            State("SetDraftSeed", 1, "19");
            State("SetDraftSeed", 2, "1");
            var reference = GeneratedRun("1");
            string opening = BagSig(reference.Players[0].RelicGrabBag);
            var first = RelicFactory.PullNextRelicFromFront(reference.Players[0], RelicRarity.Common).Id;
            var run = GeneratedRun("1");
            BeginTestRun(state, run);
            Enter(run, 1);
            var saved = SaveSnapshot(run, time);
            string good = File.ReadAllText(backup);

            void Damage(string label, Action<JsonObject> change)
            {
                var file = JsonNode.Parse(good);
                change(file["run_seed_snapshot"]["relic_order"].AsObject());
                string broken = file.ToJsonString();
                File.WriteAllText(primary, broken);
                File.Delete(backup);
                var loaded = Load(saved);
                Check($"Reject {label} without a backup", !Active(loaded) && Notice() == "Corrupt" &&
                    File.ReadAllText(primary) == broken && !File.Exists(backup));

                File.WriteAllText(backup, good);
                loaded = Load(saved);
                bool recovered = Active(loaded) && Notice() == "RecoveredCorrupt" &&
                    File.ReadAllText(primary) == good && File.ReadAllText(backup) == good;
                Enter(loaded, 2);
                Check($"Recover {label} and draw the opening seed's first common relic",
                    recovered && State("ResultFor", 2).ToString() == "Full" &&
                    BagSig(loaded.Players[0].RelicGrabBag) == opening &&
                    RelicFactory.PullNextRelicFromFront(loaded.Players[0], RelicRarity.Common).Id == first);
            }

            RelicRarity[] rarities = [RelicRarity.Common, RelicRarity.Uncommon, RelicRarity.Rare, RelicRarity.Shop];
            foreach (var rarity in rarities)
            {
                Damage($"missing {rarity} queue", order => order.Remove(rarity.ToString()));
            }
            Damage("missing queues", order => order.Clear());
            Damage("empty Common with relics left", order => order["Common"].AsArray().Clear());
            Damage("fragment of Common", order => order["Common"] = new JsonArray(order["Common"][1].DeepClone()));
            Damage("one missing Common relic", order => order["Common"].AsArray().RemoveAt(0));
            Damage("a replaced Common relic", order => order["Common"][0] = "RELIC.UNKNOWN");

            foreach (var rarity in rarities)
            {
                run = GeneratedRun("1");
                BeginTestRun(state, run);
                var bag = run.Players[0].RelicGrabBag;
                var depleted = bag.ToSerializable();
                depleted.RelicIdLists[rarity].Clear();
                bag.LoadFromSerializable(depleted);
                string expected = BagSig(bag);
                Enter(run, 1);
                run = Load(SaveSnapshot(run, time));
                Enter(run, 2);
                Check($"An exhausted {rarity} queue survives Continue", Active(run) && Notice() == "None" &&
                    State("ResultFor", 2).ToString() == "Full" && BagSig(run.Players[0].RelicGrabBag) == expected);
            }

            run = GeneratedRun("1");
            // Apply the real exclusion without serializing the modifier's engine state.
            ModelDb.Modifier<DeadlyEvents>().ToMutable().OnRunCreated(run);
            BeginTestRun(state, run);
            var earlier = SaveSnapshot(run, time);
            RelicFactory.PullNextRelicFromFront(run.Players[0], RelicRarity.Common);
            string expectedBag = BagSig(run.Players[0].RelicGrabBag);
            Enter(run, 1);
            string ahead = File.ReadAllText(primary);
            run = Load(SaveSnapshot(run, time));
            Enter(run, 2);
            Check("Deadly Events and earlier draws stay excluded on return to seed 1",
                Active(run) && Notice() == "None" && State("ResultFor", 2).ToString() == "Full" &&
                BagSig(run.Players[0].RelicGrabBag) == expectedBag && !BagContains(expectedBag, "RELIC.JUZU_BRACELET"));
            File.WriteAllText(primary, ahead);
            File.WriteAllText(backup, ahead);
            run = Load(earlier);
            Check("An earlier Act 1 save can have more relics than the later snapshot",
                Active(run) && Notice() == "None" && Get("OpeningSnapshot") == null);

            State("OnProfileChanged", 1);
            SetField(RunManager.Instance, "<State>k__BackingField", null);
            var common = saved.Players[0].RelicGrabBag.RelicIdLists[RelicRarity.Common];
            common.Add(common[0]);
            common.Add(ModelId.Deserialize("RELIC.UNKNOWN"));
            File.WriteAllText(primary, good);
            File.Delete(backup);
            State("AdoptFromSave", saved);
            Check("Extra copies and unknown relics in the game save leave the snapshot usable",
                Notice() == "None" && Get("OpeningSnapshot") != null);
        }
        finally
        {
            ClearTestRun(mod, dir);
            State("ClearDraft");
            SetField(RunManager.Instance, "_startTime", 0L);
            SetField(RunManager.Instance, "<State>k__BackingField", null);
        }
    }
}
