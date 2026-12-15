using System;
using System.Collections.Generic;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.CustomRun;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Runs;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.Hooks;

/// <summary>
/// Run creation seams.
///
/// The Custom Run lobby chooses its seed when the local player readies up, not
/// when the screen opens. Reopening the screen re-creates the lobby with a null
/// seed, and a programmatic <c>LineEdit.Text</c> assignment does not emit
/// <c>text_changed</c>, so the screen's own handler never runs. For an expanded
/// singleplayer Custom Run, force the ACT1 field into the lobby so the run
/// always uses the seed the box shows.
///
/// Once the run exists, snapshot the Custom Run fields into the active-run
/// record. Act 1's actual seed comes from the run itself (it may have been
/// randomized by the game); ACT2/ACT3 are taken from the draft. The record is
/// only written when the panel is expanded and ACT2/ACT3 call for stitching, so
/// a collapsed or normal run never clobbers it.
///
/// A multiplayer run drops any in-memory singleplayer ownership, so it can
/// never stitch and its end can never delete the singleplayer record.
/// </summary>
internal sealed class RunSetupHook : ModHook
{
    public override string Component => "run setup";

    protected override IEnumerable<HookBinding> CreateBindings()
    {
        yield return new HookBinding
        {
            Id = "NCustomRunScreen.BeginRun",
            PatchType = typeof(RunSetupHook),
            Critical = true,
            ResolveTarget = () => HookPatch.FindAny(typeof(NCustomRunScreen), "BeginRun"),
            Apply = HookPatch.Prefix(typeof(RunSetupHook), nameof(CaptureFirstAct))
        };

        // Optional: without it the lobby may keep a stale ACT1 seed, but the
        // run itself still works (BeginRun logs the mismatch).
        yield return new HookBinding
        {
            Id = "StartRunLobby.BeginRunForAllPlayersIfAllReady",
            PatchType = typeof(RunSetupHook),
            Critical = false,
            ResolveTarget = () => HookPatch.Find(
                typeof(StartRunLobby),
                "BeginRunForAllPlayersIfAllReady"),
            Apply = HookPatch.Prefix(typeof(RunSetupHook), nameof(ForceDraftAct1Seed))
        };

        yield return new HookBinding
        {
            Id = "RunManager.SetUpNewSingleplayer",
            PatchType = typeof(RunSetupHook),
            Critical = true,
            ResolveTarget = () => HookPatch.Find(
                typeof(RunManager),
                nameof(RunManager.SetUpNewSingleplayer),
                typeof(RunState),
                typeof(bool),
                typeof(DateTimeOffset?)),
            Apply = HookPatch.Postfix(typeof(RunSetupHook), nameof(AfterSingleplayerSetup))
        };

        yield return new HookBinding
        {
            Id = "RunManager.SetUpNewMultiplayer",
            PatchType = typeof(RunSetupHook),
            Critical = false,
            ResolveTarget = () => HookPatch.Find(
                typeof(RunManager),
                nameof(RunManager.SetUpNewMultiplayer),
                typeof(RunState),
                typeof(StartRunLobby),
                typeof(bool),
                typeof(DateTimeOffset?)),
            Apply = HookPatch.Postfix(typeof(RunSetupHook), nameof(AfterMultiplayerSetup))
        };
    }

    private static void ForceDraftAct1Seed(StartRunLobby __instance)
    {
        // A mod that is disabled (startup guard or a late root-seed failure) must
        // not keep injecting a seed the per-act box can no longer honour.
        if (!ModHealth.Usable)
        {
            return;
        }

        if (!__instance.IsCustom || __instance.GameMode != GameMode.Standard || !StitchState.PanelExpanded)
        {
            return;
        }
        if (__instance.NetService.Type != NetGameType.Singleplayer)
        {
            return;
        }
        if (NGame.Instance?.DebugSeedOverride != null)
        {
            // The dev console owns the seed in that session; leave it alone.
            return;
        }

        string draft = StitchState.DraftSeeds[0];
        if (string.IsNullOrWhiteSpace(draft))
        {
            return;
        }

        string seed = SeedHelper.CanonicalizeSeed(draft);
        if (!string.Equals(__instance.Seed, seed, StringComparison.Ordinal))
        {
            ModLog.Info($"[StitchtheSpire2] applying ACT1 seed '{seed}' to the Custom Run lobby");
            __instance.SetSeed(seed);
        }
    }

    // The lobby knows whether a selection was forced, even if the seed would
    // have rolled that same act. Capture it before the game records discovery.
    private static string? _fixedFirstActSeed;

    private static void CaptureFirstAct(NCustomRunScreen __instance, string __0, List<ActModel> __1)
    {
        _fixedFirstActSeed = null;
        StartRunLobby lobby = __instance.Lobby;
        if (!ModHealth.Usable || !StitchState.PanelExpanded || !StitchState.HasStitchSeeds ||
            lobby.GameMode != GameMode.Standard ||
            lobby.NetService.Type != NetGameType.Singleplayer || __1.Count == 0)
        {
            return;
        }

        ActModel first = __1[0];
        if (lobby.Act1 is "overgrowth" or "underdocks" ||
            (!first.IsDefault && !SaveManager.Instance.Progress.DiscoveredActs.Contains(first.Id)))
        {
            _fixedFirstActSeed = __0;
        }
    }

    private static void AfterSingleplayerSetup()
    {
        RunState? run = RunManager.Instance.DebugOnlyGetState();
        if (run == null)
        {
            return;
        }

        bool fixedFirstAct = _fixedFirstActSeed == run.Rng.StringSeed;
        _fixedFirstActSeed = null;
        if (StitchState.BeginRunWithSelection(run, fixedFirstAct))
        {
            // The live acts were generated by vanilla from this run's own seed,
            // so replaying it must reproduce them. That proves the replay is
            // valid before any act uses it.
            ActRoomReplay.VerifyAgainstLiveRun(run);

            // BeginRun wrote the record before this check ran; write it again so a
            // failed self-check travels with the save into Continue.
            StitchState.RefreshActiveRecord();
        }
    }

    private static void AfterMultiplayerSetup()
    {
        StitchState.OnMultiplayerRunStarted();
    }
}
