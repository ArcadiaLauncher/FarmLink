using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewValley;

namespace FarmLink.Patches;

/// <summary>Keeps a copy at full speed while another window is in front.</summary>
/// <remarks>Without this, the game ignores controllers when its window isn't focused and waits an extra 20 ms every tick.</remarks>
internal static class KeepRunning
{
    [StructLayout(LayoutKind.Sequential)]
    private struct PowerThrottling { public uint Version, Controlled, Enabled; }

    private const int ProcessPowerThrottling = 4;
    private const uint SlowerProcessor = 0x1, CoarserTimer = 0x4;

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool SetProcessInformation(IntPtr process, int what, ref PowerThrottling value, int size);

    private static Action<bool> SetActive = null!;

    /// <summary>Make the game believe its window is always in front.</summary>
    /// <remarks>Changing the setter itself isn't enough: it's so small that the compiler copies it into the loop that hears about the focus.</remarks>
    public static void AlwaysActive(Harmony harmony)
    {
        Type platformType = AccessTools.TypeByName("Microsoft.Xna.Framework.GamePlatform");
        object platform = AccessTools.Field(typeof(Game), "Platform").GetValue(GameRunner.instance)!;
        SetActive = AccessTools.PropertySetter(platformType, "IsActive").CreateDelegate<Action<bool>>(platform);
        harmony.Patch(AccessTools.Method(typeof(Game), nameof(Game.Tick)), prefix: new HarmonyMethod(typeof(KeepRunning), nameof(BeforeTick)));
    }

    /// <summary>Remove the game's extra wait for windows that aren't in front, and keep Windows from slowing down a covered window.</summary>
    /// <returns>Whether Windows accepted.</returns>
    public static bool FullSpeedInBackground()
    {
        GameRunner.instance.InactiveSleepTime = TimeSpan.Zero;
        PowerThrottling never = new() { Version = 1, Controlled = SlowerProcessor | CoarserTimer, Enabled = 0 };
        return SetProcessInformation(Process.GetCurrentProcess().Handle, ProcessPowerThrottling, ref never, Marshal.SizeOf<PowerThrottling>());
    }

    /// <summary>Keep this copy off some of the PC's processors.</summary>
    public static void StayOff(int[] processors)
    {
        Process process = Process.GetCurrentProcess();
        long allowed = processors.Aggregate((long)process.ProcessorAffinity, (mask, number) => mask & ~(1L << number));
        if (allowed != 0)
            process.ProcessorAffinity = (IntPtr)allowed;
    }

    private static void BeforeTick()
    {
        if (!GameRunner.instance.IsActive)
            SetActive(true);
    }
}
