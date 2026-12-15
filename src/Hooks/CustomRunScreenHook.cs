using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using StitchtheSpire2.UI;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.Hooks;

/// <summary>
/// Attaches the per-act seed box to the Custom Run screen only.
///
/// The screen is resolved by name so a game build without
/// NCustomRunScreen degrades to "no panel" instead of failing to compile or
/// load. The patch callbacks live in <see cref="SeedPanel"/>; this component is
/// the installation and health metadata around them.
/// </summary>
internal sealed class CustomRunScreenHook : ModHook
{
    private const string ScreenType =
        "MegaCrit.Sts2.Core.Nodes.Screens.CustomRun.NCustomRunScreen";

    public override string Component => "custom run screen";

    protected override IEnumerable<HookBinding> CreateBindings()
    {
        yield return Binding(
            "NCustomRunScreen._Ready",
            critical: true,
            "_Ready",
            nameof(SeedPanel.OnReady));

        yield return Binding(
            "NCustomRunScreen.InitializeSingleplayer",
            critical: true,
            "InitializeSingleplayer",
            nameof(SeedPanel.OnSingleplayerInitialized));

        yield return Binding(
            "NCustomRunScreen.InitializeMultiplayerAsHost",
            critical: false,
            "InitializeMultiplayerAsHost",
            nameof(SeedPanel.OnMultiplayerInitialized));

        yield return Binding(
            "NCustomRunScreen.InitializeMultiplayerAsClient",
            critical: false,
            "InitializeMultiplayerAsClient",
            nameof(SeedPanel.OnMultiplayerInitialized));

        yield return Binding(
            "NCustomRunScreen.GameModeChanged",
            critical: true,
            "GameModeChanged",
            nameof(SeedPanel.OnModeChanged));

        yield return Binding(
            "NCustomRunScreen.UpdateGameModeDropdownOptionsAndVisibility",
            critical: false,
            "UpdateGameModeDropdownOptionsAndVisibility",
            nameof(SeedPanel.OnFocusRefresh));
    }

    private static HookBinding Binding(
        string id,
        bool critical,
        string screenMethod,
        string patchMethod) => new()
    {
        Id = id,
        PatchType = typeof(SeedPanel),
        Critical = critical,
        ResolveTarget = () => ScreenMethod(screenMethod),
        Apply = HookPatch.Postfix(typeof(SeedPanel), patchMethod)
    };

    private static MethodBase? ScreenMethod(string name) =>
        AccessTools.TypeByName(ScreenType) is Type screen
            ? HookPatch.FindAny(screen, name)
            : null;
}
