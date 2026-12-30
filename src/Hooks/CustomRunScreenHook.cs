using System;
using System.Collections.Generic;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Screens.CustomRun;
using StitchtheSpire2.UI;

namespace StitchtheSpire2.Hooks;

/// <summary>
/// Attaches the per-act seed box to the Custom Run screen only.
/// </summary>
internal static class CustomRunScreenHook
{
    internal static IEnumerable<HookBinding> Bindings()
    {
        yield return Binding("_Ready", true, static () => SeedPanel.OnReady);
        yield return Binding(nameof(NCustomRunScreen.InitializeSingleplayer), true,
            static () => SeedPanel.OnSingleplayerInitialized, static () => SeedPanel.BeforeLobby);
        yield return Binding(nameof(NCustomRunScreen.InitializeMultiplayerAsHost), false,
            static () => SeedPanel.OnMultiplayerInitialized, static () => SeedPanel.BeforeLobby);
        yield return Binding(nameof(NCustomRunScreen.InitializeMultiplayerAsClient), false,
            static () => SeedPanel.OnMultiplayerInitialized, static () => SeedPanel.BeforeLobby);
        yield return Binding("GameModeChanged", true, static () => SeedPanel.OnModeChanged);
        yield return Binding("UpdateGameModeDropdownOptionsAndVisibility", false, static () => SeedPanel.OnFocusRefresh);
    }

    private static HookBinding Binding(string name, bool critical, Func<Delegate> postfix, Func<Delegate>? prefix = null) =>
        new("NCustomRunScreen." + name, critical, () => AccessTools.Method(typeof(NCustomRunScreen), name),
            prefix: prefix, postfix: postfix);
}
