using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using HarmonyLib;
using Microsoft.Xna.Framework.Audio;

namespace FarmLink;

/// <summary>Sends this copy's sound to a chosen output, so a stream carries only the friend's game.</summary>
internal static class SoundOutput
{
    private const string Library = "soft_oal";
    private const int AllOutputs = 0x1013, Connected = 0x313; // ALC_ALL_DEVICES_SPECIFIER, ALC_CONNECTED
    private static readonly int[] GameSettings = { 0x1992, 0, 0 }; // ALC_HRTF_SOFT off, the same as the game asks for

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate byte ReopenDevice(IntPtr device, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int[] settings);

    [DllImport(Library, EntryPoint = "alcGetString", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr GetString(IntPtr device, int what);

    [DllImport(Library, EntryPoint = "alcGetIntegerv", CallingConvention = CallingConvention.Cdecl)]
    private static extern void GetNumber(IntPtr device, int what, int size, out int value);

    [DllImport(Library, EntryPoint = "alcGetProcAddress", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr GetFunction(IntPtr device, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    /// <summary>The full names of all sound outputs.</summary>
    public static IReadOnlyList<string> List()
    {
        List<string> names = new();
        for (IntPtr at = GetString(IntPtr.Zero, AllOutputs); at != IntPtr.Zero && Marshal.ReadByte(at) != 0;)
        {
            string name = Marshal.PtrToStringUTF8(at)!;
            names.Add(name);
            at += System.Text.Encoding.UTF8.GetByteCount(name) + 1;
        }
        return names;
    }

    /// <summary>Move the game's sound to the first output whose name contains the text.</summary>
    /// <returns>The output's full name, or null if there is none or the switch failed.</returns>
    public static string? Use(string partOfName)
    {
        string? name = List().FirstOrDefault(p => p.Contains(partOfName, StringComparison.OrdinalIgnoreCase));
        IntPtr device = CurrentDevice();
        if (name == null || device == IntPtr.Zero)
            return null;

        IntPtr function = GetFunction(device, "alcReopenDeviceSOFT");
        return function != IntPtr.Zero && Marshal.GetDelegateForFunctionPointer<ReopenDevice>(function)(device, name, GameSettings) != 0 ? name : null;
    }

    /// <summary>The name of the output the game uses right now.</summary>
    public static string? Current() => CurrentDevice() is var device && device != IntPtr.Zero ? Marshal.PtrToStringUTF8(GetString(device, AllOutputs)) : null;

    /// <summary>Whether the game plays there right now. An output that was unplugged, or that Windows set up again, stays silent until the game opens it once more.</summary>
    public static bool IsOn(string partOfName)
    {
        IntPtr device = CurrentDevice();
        if (device == IntPtr.Zero)
            return true; // this PC has no sound at all
        GetNumber(device, Connected, 1, out int connected);
        return connected != 0 && Current()!.Contains(partOfName, StringComparison.OrdinalIgnoreCase);
    }

    private static IntPtr CurrentDevice()
    {
        Type controller = AccessTools.TypeByName("Microsoft.Xna.Framework.Audio.OpenALSoundController");
        object? instance = AccessTools.Field(controller, "_instance").GetValue(null);
        return instance == null ? IntPtr.Zero : (IntPtr)AccessTools.Field(controller, "_device").GetValue(instance)!;
    }
}
