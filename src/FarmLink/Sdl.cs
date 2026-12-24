using System;
using System.Runtime.InteropServices;

namespace FarmLink;

/// <summary>Direct calls into SDL, the library the game uses for its window and controllers.</summary>
internal static class Sdl
{
    private const string Library = "SDL2";
    private const CallingConvention C = CallingConvention.Cdecl;

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect { public int X, Y, Width, Height; }

    [DllImport(Library, EntryPoint = "SDL_PumpEvents", CallingConvention = C)]
    public static extern void PumpEvents();

    [DllImport(Library, EntryPoint = "SDL_SetHint", CallingConvention = C)]
    public static extern int SetHint([MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);

    [DllImport(Library, EntryPoint = "SDL_GetNumVideoDisplays", CallingConvention = C)]
    public static extern int DisplayCount();

    [DllImport(Library, EntryPoint = "SDL_GetDisplayBounds", CallingConvention = C)]
    public static extern int GetDisplayBounds(int index, out Rect bounds);

    [DllImport(Library, EntryPoint = "SDL_SetWindowPosition", CallingConvention = C)]
    public static extern void SetWindowPosition(IntPtr window, int x, int y);

    [DllImport(Library, EntryPoint = "SDL_GetWindowSize", CallingConvention = C)]
    public static extern void GetWindowSize(IntPtr window, out int width, out int height);

    [DllImport(Library, EntryPoint = "SDL_GameControllerGetJoystick", CallingConvention = C)]
    public static extern IntPtr JoystickOf(IntPtr controller);

    [DllImport(Library, EntryPoint = "SDL_GameControllerGetAxis", CallingConvention = C)]
    private static extern short AxisOf(IntPtr controller, int axis);

    [DllImport(Library, EntryPoint = "SDL_GameControllerGetButton", CallingConvention = C)]
    private static extern byte ButtonOf(IntPtr controller, int button);

    [DllImport(Library, EntryPoint = "SDL_JoystickGetVendor", CallingConvention = C)]
    public static extern ushort Vendor(IntPtr joystick);

    [DllImport(Library, EntryPoint = "SDL_JoystickGetProduct", CallingConvention = C)]
    public static extern ushort Product(IntPtr joystick);

    [DllImport(Library, EntryPoint = "SDL_JoystickName", CallingConvention = C)]
    private static extern IntPtr JoystickName(IntPtr joystick);

    [DllImport(Library, EntryPoint = "SDL_JoystickPath", CallingConvention = C)]
    private static extern IntPtr JoystickPath(IntPtr joystick);

    [DllImport(Library, EntryPoint = "SDL_GetWindowWMInfo", CallingConvention = C)]
    private static extern int GetWindowInfo(IntPtr window, byte[] info);

    /// <summary>Whether somebody holds a button, a trigger or a stick right now. Sticks at rest are never exactly in the middle.</summary>
    public static bool IsUsed(IntPtr controller)
    {
        for (int button = 0; button < 15; button++)
            if (ButtonOf(controller, button) != 0)
                return true;
        for (int axis = 0; axis < 6; axis++)
            if (Math.Abs((int)AxisOf(controller, axis)) > 6000)
                return true;
        return false;
    }

    public static string NameOf(IntPtr joystick) => Marshal.PtrToStringUTF8(JoystickName(joystick)) ?? "unnamed controller";

    public static string PathOf(IntPtr joystick) => Marshal.PtrToStringUTF8(JoystickPath(joystick)) ?? "";

    /// <summary>Get the Windows handle of an SDL window.</summary>
    public static IntPtr WindowsHandle(IntPtr window)
    {
        byte[] info = new byte[128]; // SDL_SysWMinfo: version (3 bytes), subsystem (at 4), then the handle (at 8)
        info[0] = 2;
        return GetWindowInfo(window, info) == 1 ? new IntPtr(BitConverter.ToInt64(info, 8)) : IntPtr.Zero;
    }
}
