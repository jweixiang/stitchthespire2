using System.Collections.Generic;
using MegaCrit.Sts2.Core.Nodes;
using StitchtheSpire2.Core;

namespace StitchtheSpire2.Hooks;

/// <summary>
/// Empties the session seed mirror (run_seeds.json) when the game closes.
///
/// The mirror is deliberately session state: it exists so the player can see
/// what ACT1/ACT2/ACT3 contain while the game is running, and it must not
/// survive into the next launch. NGame.Quit is the normal path for the window's
/// close button, Alt+F4 and the main menu's Quit button. A crash or a killed
/// process is covered by the startup clear in StitchState.LoadPersisted.
///
/// A missing hook only leaves stale text in the mirror until the next launch,
/// so this is optional.
/// </summary>
internal sealed class QuitHook : ModHook
{
    public override string Component => "quit";

    protected override IEnumerable<HookBinding> CreateBindings()
    {
        yield return new HookBinding
        {
            Id = "NGame.Quit",
            PatchType = typeof(QuitHook),
            Critical = false,
            ResolveTarget = () => HookPatch.Find(typeof(NGame), nameof(NGame.Quit)),
            Apply = HookPatch.Prefix(typeof(QuitHook), nameof(OnQuit))
        };
    }

    private static void OnQuit()
    {
        StitchState.ClearDraftForExit();
    }
}
