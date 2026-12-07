using System;
using MegaCrit.Sts2.Core.Logging;

namespace StitchtheSpire2.Core;

/// <summary>
/// Thin logging facade for the mod's core (state, replay, health) code.
///
/// The game's <see cref="Log"/> and Godot's <c>GD.PushWarning</c> both touch the
/// engine from their static initializers, so they cannot be called by the
/// offline verification harness, which loads this assembly outside Godot. The
/// harness sets <see cref="Available"/> to false before calling any core code;
/// in game it stays true and every line still reaches the normal game log.
/// </summary>
internal static class ModLog
{
    public static bool Available { get; set; } = true;

    public static void Info(string message)
    {
        if (!Available)
        {
            return;
        }

        try
        {
            Log.Info(message);
        }
        catch
        {
            // Logging must never take the game down.
        }
    }

    public static void Warn(string message)
    {
        if (!Available)
        {
            return;
        }

        try
        {
            Log.Warn(message);
        }
        catch
        {
            // Logging must never take the game down.
        }
    }

    public static void Error(string message)
    {
        if (!Available)
        {
            return;
        }

        try
        {
            Log.Error(message);
        }
        catch
        {
            // Logging must never take the game down.
        }
    }
}
