using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FarmLink.Starter;

/// <summary>Keeps a window with an address out of screenshots, recordings and streams. The person at the PC still sees it.</summary>
internal static class Screenshots
{
    private const uint Everywhere = 0, OnlyOnThisScreen = 0x11; // WDA_NONE, WDA_EXCLUDEFROMCAPTURE

    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr window, uint where);

    /// <summary>False if this Windows is too old for it (before version 2004).</summary>
    public static bool Forbid(Form window) => SetWindowDisplayAffinity(window.Handle, OnlyOnThisScreen);

    public static void Allow(Form window) => SetWindowDisplayAffinity(window.Handle, Everywhere);
}
