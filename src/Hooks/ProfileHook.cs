using System.Collections.Generic;
using HarmonyLib;
using MegaCrit.Sts2.Core.Saves;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.Hooks;

/// <summary>
/// Records which save profile is active so the active-run record is written as
/// active_runN.json. Mods load before the profile is initialized, so the first
/// update happens when the game calls InitProfileId.
///
/// Switching between save profiles (存档1 / 存档2) must not let the previous
/// profile's in-memory run keep stitching. No file is touched: each profile has
/// its own active_runN.json, and the next load reads the matching one. This is a
/// prefix so even code called from inside SwitchProfileId sees the new profile.
///
/// The official ProfileIdChanged event fires after SwitchProfileId has already
/// written the profile file, so it is not a safe replacement here.
/// </summary>
internal static class ProfileHook
{
    internal static IEnumerable<HookBinding> Bindings()
    {
        yield return new("SaveManager.InitProfileId", critical: true,
            static () => AccessTools.Method(typeof(SaveManager), nameof(SaveManager.InitProfileId), [typeof(int?)]),
            postfix: static () => AfterProfileInitialized);

        yield return new("SaveManager.SwitchProfileId", critical: true,
            static () => AccessTools.Method(typeof(SaveManager), nameof(SaveManager.SwitchProfileId), [typeof(int)]),
            prefix: static () => BeforeProfileSwitch);
    }

    private static void AfterProfileInitialized()
    {
        StitchState.OnProfileChanged(SaveManager.Instance.CurrentProfileId);
    }

    private static void BeforeProfileSwitch(int __0)
    {
        StitchState.OnProfileChanged(__0);
    }
}
