using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace FarmLink.TestDriver;

/// <summary>A controller that only exists inside this copy of the game. It takes the same path through SDL as a real one, including its focus rules.</summary>
internal sealed class VirtualPad
{
    private const string Library = "SDL2";
    private const CallingConvention C = CallingConvention.Cdecl;

    private static readonly string[] Buttons = { "a", "b", "x", "y", "back", "guide", "start", "leftstick", "rightstick", "leftshoulder", "rightshoulder", "up", "down", "left", "right" };
    private static readonly string[] Axes = { "leftx", "lefty", "rightx", "righty", "lefttrigger", "righttrigger" };

    [StructLayout(LayoutKind.Sequential)]
    private struct Description // SDL_VirtualJoystickDesc
    {
        public ushort Version, Type, Axes, Buttons, Hats, Vendor, Product, Padding;
        public uint ButtonMask, AxisMask;
        public IntPtr Name, UserData, Update, SetPlayerIndex, Rumble, RumbleTriggers, SetLed, SendEffect;
    }

    [UnmanagedFunctionPointer(C)]
    private delegate int RumbleCallback(IntPtr userData, ushort low, ushort high);

    [DllImport(Library, EntryPoint = "SDL_JoystickAttachVirtualEx", CallingConvention = C)]
    private static extern int Attach(ref Description description);

    [DllImport(Library, EntryPoint = "SDL_JoystickDetachVirtual", CallingConvention = C)]
    private static extern int DetachIndex(int index);

    [DllImport(Library, EntryPoint = "SDL_JoystickOpen", CallingConvention = C)]
    private static extern IntPtr Open(int index);

    [DllImport(Library, EntryPoint = "SDL_JoystickClose", CallingConvention = C)]
    private static extern void Close(IntPtr joystick);

    [DllImport(Library, EntryPoint = "SDL_NumJoysticks", CallingConvention = C)]
    private static extern int Count();

    [DllImport(Library, EntryPoint = "SDL_JoystickInstanceID", CallingConvention = C)]
    private static extern int InstanceOf(IntPtr joystick);

    [DllImport(Library, EntryPoint = "SDL_JoystickGetDeviceInstanceID", CallingConvention = C)]
    private static extern int InstanceAt(int index);

    [DllImport(Library, EntryPoint = "SDL_JoystickSetVirtualAxis", CallingConvention = C)]
    private static extern int SetAxis(IntPtr joystick, int axis, short value);

    [DllImport(Library, EntryPoint = "SDL_JoystickSetVirtualButton", CallingConvention = C)]
    private static extern int SetButton(IntPtr joystick, int button, byte value);

    [DllImport(Library, EntryPoint = "SDL_GetError", CallingConvention = C)]
    private static extern IntPtr GetError();

    private static readonly List<RumbleCallback> InUse = new(); // kept for good: SDL may still call one after its controller is gone, and calling a cleaned up one crashes the game
    private readonly RumbleCallback onRumble;
    private readonly IntPtr joystick;
    private readonly int instance;

    /// <summary>How often the game asked this controller to vibrate.</summary>
    public int Rumbles { get; private set; }

    public VirtualPad(ushort vendor, ushort product, string name)
    {
        this.onRumble = (_, low, high) =>
        {
            if (low > 0 || high > 0)
                this.Rumbles++;
            return 0;
        };
        InUse.Add(this.onRumble);
        Description description = new()
        {
            Version = 1,
            Type = 1, // a game controller
            Axes = (ushort)Axes.Length,
            Buttons = (ushort)Buttons.Length,
            Vendor = vendor,
            Product = product,
            ButtonMask = (1u << Buttons.Length) - 1,
            AxisMask = (1u << Axes.Length) - 1,
            Name = Marshal.StringToCoTaskMemUTF8(name),
            Rumble = Marshal.GetFunctionPointerForDelegate(this.onRumble),
        };
        int index = Attach(ref description);
        this.joystick = index >= 0 ? Open(index) : IntPtr.Zero;
        if (this.joystick == IntPtr.Zero)
            throw new InvalidOperationException("SDL refused the virtual controller: " + Marshal.PtrToStringUTF8(GetError()));
        this.instance = InstanceOf(this.joystick);
        this.Set(new Dictionary<string, double> { ["lefttrigger"] = -1, ["righttrigger"] = -1 }); // released
    }

    /// <summary>Hold or release buttons (1 or 0) and move sticks (-1 to 1).</summary>
    public void Set(IEnumerable<KeyValuePair<string, double>> controls)
    {
        foreach ((string control, double value) in controls)
        {
            int button = Array.IndexOf(Buttons, control), axis = Array.IndexOf(Axes, control);
            int result = button >= 0 ? SetButton(this.joystick, button, (byte)(value > 0 ? 1 : 0))
                : axis >= 0 ? SetAxis(this.joystick, axis, (short)Math.Round(value * 32767))
                : throw new ArgumentException($"There is no '{control}' on the controller.");
            if (result != 0)
                throw new InvalidOperationException("SDL refused the input: " + Marshal.PtrToStringUTF8(GetError()));
        }
    }

    public void Unplug()
    {
        for (int index = 0; index < Count(); index++)
        {
            if (InstanceAt(index) != this.instance)
                continue;
            DetachIndex(index);
            break;
        }
        Close(this.joystick);
    }
}
