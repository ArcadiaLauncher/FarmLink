using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace FarmLink.Patches;

/// <summary>Cuts the friend's copy off from the real mouse and keyboard, which belong to the host.</summary>
/// <remarks>
/// When you play with a controller, the game moves the real mouse pointer to whatever is selected. In the friend's copy
/// that would drag the host's pointer around, so the pointer there only exists inside the game. Fingers on a phone can move and click it too.
/// </remarks>
internal static class PrivateInput
{
    private static readonly AccessTools.FieldRef<GameWindow, MouseState> MouseOf = AccessTools.FieldRefAccess<GameWindow, MouseState>("MouseState");
    private static readonly AccessTools.FieldRef<GameWindow> MainWindow = AccessTools.StaticFieldRefAccess<GameWindow>(AccessTools.Field(typeof(Mouse), "PrimaryWindow"));

    public static void Apply(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(Mouse), "PlatformGetState"), prefix: new HarmonyMethod(typeof(PrivateInput), nameof(BeforeReadMouse)));
        harmony.Patch(AccessTools.Method(typeof(Mouse), "PlatformSetPosition"), prefix: new HarmonyMethod(typeof(PrivateInput), nameof(BeforeMoveMouse)));
        harmony.Patch(AccessTools.Method(typeof(Keyboard), "PlatformGetState"), prefix: new HarmonyMethod(typeof(PrivateInput), nameof(BeforeReadKeyboard)));
    }

    private static bool BeforeReadMouse(GameWindow window, ref MouseState __result)
    {
        MouseState place = MouseOf(window);
        __result = new MouseState(place.X, place.Y, TouchInput.Wheel, TouchInput.Left, ButtonState.Released, TouchInput.Right, ButtonState.Released, ButtonState.Released);
        return false;
    }

    private static bool BeforeMoveMouse(int x, int y)
    {
        MouseOf(MainWindow()) = new MouseState(x, y, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
        return false;
    }

    private static bool BeforeReadKeyboard(ref KeyboardState __result)
    {
        __result = default;
        return false;
    }
}
