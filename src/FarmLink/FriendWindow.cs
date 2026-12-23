using System;
using System.Runtime.InteropServices;
using System.Threading;
using StardewValley;

namespace FarmLink;

/// <summary>Puts the friend's copy on its own screen without ever taking over from the window the host is using.</summary>
internal static class FriendWindow
{
    private const int ExtendedStyle = -20; // GWL_EXSTYLE
    private const long NeverActivate = 0x08000000L, ShowInTaskbar = 0x00040000L; // WS_EX_NOACTIVATE, WS_EX_APPWINDOW
    private const int ShowOnly = 4; // SW_SHOWNOACTIVATE
    private const uint OrderOnly = 0x0001 | 0x0002 | 0x0010; // SWP_NOSIZE, SWP_NOMOVE, SWP_NOACTIVATE
    private static readonly IntPtr ToTheFront = new(-1); // HWND_TOPMOST

    private static bool hasOwnScreen, isRevealed;

    [DllImport("user32", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLong(IntPtr window, int index);

    [DllImport("user32", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLong(IntPtr window, int index, IntPtr value);

    [DllImport("user32")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint what);

    [DllImport("user32")]
    private static extern bool ShowWindow(IntPtr window, int how);

    [DllImport("user32")]
    private static extern bool IsIconic(IntPtr window);

    private static IntPtr Window => GameRunner.instance.Window.Handle;

    /// <summary>Pick the screen: the one asked for, otherwise the first that isn't the main one.</summary>
    public static int ChooseDisplay(int? wanted)
    {
        int count = Sdl.DisplayCount();
        if (wanted is { } index && index >= 0 && index < count)
            return index;
        return count > 1 ? 1 : 0; // SDL always lists the main screen first
    }

    /// <summary>Move the window to its screen before it shows for the first time, so it never flashes up over the host's game.</summary>
    public static void Prepare(int display, bool windowed)
    {
        hasOwnScreen = display > 0 && !windowed; // 0 is the main screen, where the host plays
        Sdl.SetHint("SDL_WINDOW_NO_ACTIVATION_WHEN_SHOWN", "1");
        if (Sdl.GetDisplayBounds(display, out Sdl.Rect screen) != 0)
            return;
        Sdl.GetWindowSize(Window, out int width, out int height);
        Sdl.SetWindowPosition(Window, screen.X + (screen.Width - width) / 2, screen.Y + (screen.Height - height) / 2);
    }

    /// <summary>Make sure that not even a click brings this window to the front.</summary>
    public static void NeverTakeFocus()
    {
        IntPtr window = Sdl.WindowsHandle(Window);
        long style = GetWindowLong(window, ExtendedStyle).ToInt64();
        SetWindowLong(window, ExtendedStyle, new IntPtr(style | NeverActivate | ShowInTaskbar));
    }

    /// <summary>Come out in front of the cover, now that there is something to see (see Cover in the starter).</summary>
    public static void Reveal()
    {
        isRevealed = true;
        StayInFront();
        if (EventWaitHandle.TryOpenExisting(@"Local\FarmLink.FriendPlays", out EventWaitHandle? plays))
            using (plays)
                plays.Set();
    }

    /// <summary>Bring the game to the front of the friend's own screen. Called again every second.</summary>
    /// <remarks>
    /// Windows opens it behind the window that the host used last. If that one is on the friend's screen, the friend would see it instead of the game.
    /// The same goes for everything that comes up there later, such as a message for the host.
    /// </remarks>
    public static void StayInFront()
    {
        if (!isRevealed || !hasOwnScreen)
            return;

        IntPtr window = Sdl.WindowsHandle(Window);
        if (IsIconic(window))
            ShowWindow(window, ShowOnly);
        SetWindowPos(window, ToTheFront, 0, 0, 0, 0, OrderOnly);
    }
}
