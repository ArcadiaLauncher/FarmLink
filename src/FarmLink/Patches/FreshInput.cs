using HarmonyLib;
using StardewValley;

namespace FarmLink.Patches;

/// <summary>Reads the controller at the last possible moment.</summary>
/// <remarks>
/// The engine reads controllers and then waits for the next tick, and SMAPI passes on what was read one tick earlier.
/// Together that adds up to two frames (about 30 ms) before the game sees a button. SMAPI calls InputState.Update right
/// before it looks at the input, and the game leaves that method empty, so it's the place to read everything again.
/// </remarks>
internal static class FreshInput
{
    public static void Apply(Harmony harmony) =>
        harmony.Patch(AccessTools.Method(typeof(InputState), nameof(InputState.Update)), prefix: new HarmonyMethod(typeof(FreshInput), nameof(BeforeInputIsUsed)));

    private static void BeforeInputIsUsed(InputState __instance)
    {
        Sdl.PumpEvents();
        TouchInput.Next();
        __instance.UpdateStates();
    }
}
