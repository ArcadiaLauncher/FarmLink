using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;

namespace FarmLink.Patches;

/// <summary>Gives every controller to exactly one copy: the streamed one to the friend, all others to the host.</summary>
/// <remarks>Windows shows every controller to both copies. Hiding also keeps the friend's Start button from opening split screen in the host's copy.</remarks>
internal static class PadFilter
{
    private static readonly List<int> MySlots = new();
    private static HashSet<string> StreamIds = new();
    private static IDictionary Gamepads = null!;
    private static AccessTools.FieldRef<object, IntPtr> DeviceOf = null!;
    private static IMonitor Monitor = null!;
    private static Role Role;
    private static bool Outdated = true;

    public static void Apply(Harmony harmony, Role role, IEnumerable<string> streamIds, IMonitor monitor)
    {
        Role = role;
        Monitor = monitor;
        StreamIds = new HashSet<string>(streamIds, StringComparer.OrdinalIgnoreCase);
        Gamepads = (IDictionary)AccessTools.Field(typeof(GamePad), "Gamepads").GetValue(null)!;
        DeviceOf = AccessTools.FieldRefAccess<IntPtr>(AccessTools.Inner(typeof(GamePad), "GamePadInfo"), "Device");

        foreach (string method in new[] { "PlatformGetState", "PlatformGetCapabilities", "PlatformSetVibration" })
            harmony.Patch(AccessTools.Method(typeof(GamePad), method), prefix: new HarmonyMethod(typeof(PadFilter), nameof(BeforeUseSlot)));
        foreach (string method in new[] { "AddDevice", "RemoveDevice" })
            harmony.Patch(AccessTools.Method(typeof(GamePad), method), postfix: new HarmonyMethod(typeof(PadFilter), nameof(AfterPadsChanged)));
    }

    private static void AfterPadsChanged() => Outdated = true;

    /// <summary>Turn "my first controller" into the engine's slot for it, or into a slot that is never filled.</summary>
    private static void BeforeUseSlot(ref int index)
    {
        if (Outdated)
            FindMySlots();
        if (Role == Role.Friend)
            index = index == 0 ? FriendsSlot() : -1;
        else
            index = index >= 0 && index < MySlots.Count ? MySlots[index] : -1;
    }

    /// <summary>The friend has one controller. SDL sometimes lists it twice when it's plugged in, and one of the two never moves, so follow the one that does.</summary>
    private static int FriendsSlot()
    {
        if (MySlots.Count > 1 && !Sdl.IsUsed(DeviceOf(Gamepads[MySlots[0]]!)))
        {
            int used = MySlots.FindIndex(slot => Sdl.IsUsed(DeviceOf(Gamepads[slot]!)));
            if (used > 0)
                (MySlots[0], MySlots[used]) = (MySlots[used], MySlots[0]);
        }
        return MySlots.Count > 0 ? MySlots[0] : -1;
    }

    /// <summary>All controllers that this copy knows, for the tests: the engine's slot, and whether somebody uses it right now.</summary>
    internal static string Describe() => string.Join(", ", Gamepads.Keys.Cast<int>().Select(slot => $"{slot}{(MySlots.FirstOrDefault(-1) == slot ? "*" : "")}={(Sdl.IsUsed(DeviceOf(Gamepads[slot]!)) ? "used" : "still")}"));

    private static void FindMySlots()
    {
        Outdated = false;
        MySlots.Clear();
        foreach (int slot in Gamepads.Keys.Cast<int>().OrderBy(slot => slot))
        {
            IntPtr joystick = Sdl.JoystickOf(DeviceOf(Gamepads[slot]!));
            string id = $"{Sdl.Vendor(joystick):X4}:{Sdl.Product(joystick):X4}";
            Role owner = StreamIds.Contains(id) ? Role.Friend : Role.Host;
            if (owner == Role)
                MySlots.Add(slot);
            Monitor.Log($"Controller '{Sdl.NameOf(joystick)}' ({id}, {Sdl.PathOf(joystick)}) belongs to the {owner} copy.", LogLevel.Debug);
        }
    }
}
