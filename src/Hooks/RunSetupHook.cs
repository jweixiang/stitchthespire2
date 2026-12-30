using System;
using System.Collections.Generic;
using HarmonyLib;
using MegaCrit.Sts2.Core.Helpers;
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
/// Capture the Custom Run fields at confirmation, before the screen fades.
/// After the game generates the rooms, check them and save the final verdict.
/// A collapsed or ordinary run leaves the previous record alone.
///
/// A multiplayer run drops any in-memory singleplayer ownership, so it can
/// never stitch and its end can never delete the singleplayer record.
/// </summary>
internal static class RunSetupHook
{
    internal static IEnumerable<HookBinding> Bindings()
    {
        yield return new("NCustomRunScreen.BeginRun", critical: true,
            static () => AccessTools.Method(typeof(NCustomRunScreen), nameof(NCustomRunScreen.BeginRun)),
            prefix: static () => CaptureFirstAct);

        // Optional: without it the lobby may keep a stale ACT1 seed, but the
        // run itself still works (BeginConfirmedRun logs the mismatch).
        yield return new("StartRunLobby.BeginRunForAllPlayersIfAllReady", critical: false,
            static () => AccessTools.Method(typeof(StartRunLobby), "BeginRunForAllPlayersIfAllReady", []),
            prefix: static () => ForceDraftAct1Seed);

        yield return new("RunManager.SetUpNewSingleplayer", critical: true,
            static () => AccessTools.Method(typeof(RunManager), nameof(RunManager.SetUpNewSingleplayer),
                [typeof(RunState), typeof(bool), typeof(DateTimeOffset?)]),
            postfix: static () => AfterSingleplayerSetup);

        yield return new("RunManager.SetUpNewMultiplayer", critical: false,
            static () => AccessTools.Method(typeof(RunManager), nameof(RunManager.SetUpNewMultiplayer),
                [typeof(RunState), typeof(StartRunLobby), typeof(bool), typeof(DateTimeOffset?)]),
            postfix: static () => AfterMultiplayerSetup);
    }

    private static void ForceDraftAct1Seed(StartRunLobby __instance)
    {
        // A mod that is disabled (startup guard or a late root-seed failure) must
        // not keep injecting a seed the per-act box can no longer honour.
        if (!ModHealth.Usable)
        {
            return;
        }

        if (!StitchState.PanelExpanded || !StitchState.SupportsLobby(__instance))
        {
            return;
        }
        if (NGame.Instance?.DebugSeedOverride != null)
        {
            // The dev console owns the seed in that session; leave it alone.
            return;
        }

        string draft = StitchState.DraftSeeds[0];
        // Only null asks the lobby to roll a seed. Whitespace would canonicalize to "".
        string? seed = string.IsNullOrWhiteSpace(draft) ? null : SeedHelper.CanonicalizeSeed(draft);
        if (!string.Equals(__instance.Seed, seed, StringComparison.Ordinal))
        {
            ModLog.Info($"[StitchtheSpire2] applying ACT1 seed '{seed ?? "random"}' to the Custom Run lobby");
            __instance.SetSeed(seed);
        }
    }

    // Each lobby owns its modifier list. The game passes the same instance
    // through the fade-out to RunState, even when the list is empty.
    private static (IReadOnlyList<ModifierModel> Modifiers, StitchState.RunSelection Selection)? _confirmed;

    private static void CaptureFirstAct(NCustomRunScreen __instance, string __0,
        List<ActModel> __1, IReadOnlyList<ModifierModel> __2)
    {
        _confirmed = null;
        StartRunLobby lobby = __instance.Lobby;
        if (!ModHealth.Usable || !StitchState.SupportsLobby(lobby) || __1.Count == 0 ||
            !StitchState.PanelExpanded || !StitchState.HasStitchSeeds) return;

        ActModel first = __1[0];
        bool fixedFirst = lobby.Act1 is "overgrowth" or "underdocks" ||
            (!first.IsDefault && !SaveManager.Instance.Progress.DiscoveredActs.Contains(first.Id));
        if (StitchState.CaptureSelection(__0, lobby.GameMode, fixedFirst) is { } selection)
            _confirmed = (__2, selection);
    }

    private static void AfterSingleplayerSetup()
    {
        var confirmed = _confirmed;
        _confirmed = null;
        RunState? run = RunManager.Instance.DebugOnlyGetState();
        if (run == null) return;

        StitchState.BeginConfirmedRun(run, confirmed is { } start &&
            ReferenceEquals(start.Modifiers, run.Modifiers) ? start.Selection : null);
    }

    private static void AfterMultiplayerSetup()
    {
        _confirmed = null;
        StitchState.OnMultiplayerRunStarted();
    }
}
