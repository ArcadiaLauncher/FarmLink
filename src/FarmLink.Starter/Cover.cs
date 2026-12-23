using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace FarmLink.Starter;

/// <summary>Fills the friend's screen whenever the game isn't there, so the friend never sees what else is open on the host's PC.</summary>
/// <remarks>
/// The streaming program starts this next to the friend's copy, not as a part of it, because it stays a moment longer than the game: until the stream has ended.
/// While the friend plays, it waits right behind the game's window.
/// </remarks>
internal sealed class Cover : Form
{
    /// <summary>A signal that exists as long as the friend's starter runs, and is set once the game has drawn something worth seeing. The mod uses the same name.</summary>
    public const string FriendPlays = @"Local\FarmLink.FriendPlays";

    private const int NeverActivate = 0x08000000, NotInAltTab = 0x80, OnTop = 0x8; // WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW, WS_EX_TOPMOST
    private const uint OnlyOrder = 0x0001 | 0x0002 | 0x0010; // SWP_NOSIZE, SWP_NOMOVE, SWP_NOACTIVATE
    private static readonly TimeSpan StarterMayBeLate = TimeSpan.FromSeconds(15), StreamMayStillRun = TimeSpan.FromSeconds(3);
    private static readonly Color Night = Color.FromArgb(18, 24, 48), Lamp = Color.FromArgb(255, 236, 200), Dim = Color.FromArgb(70, 78, 110);

    private readonly System.Windows.Forms.Timer timer = new() { Interval = 100 };
    private readonly Stopwatch withoutGame = Stopwatch.StartNew();
    private bool hasPlayed, isBehind;
    private int step;

    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint what);

    private Cover(Rectangle screen)
    {
        this.FormBorderStyle = FormBorderStyle.None;
        this.StartPosition = FormStartPosition.Manual;
        this.Bounds = screen;
        this.BackColor = Night;
        this.DoubleBuffered = true;
        this.Text = "FarmLink";
        this.timer.Tick += (_, _) => this.OnTick();
        this.timer.Start();
    }

    /// <summary>Show the cover until the friend has stopped playing.</summary>
    /// <param name="display">The number of the friend's screen, or a negative one for the first that isn't the main screen. The same choice as in the mod's FriendWindow.</param>
    public static void Run(int display)
    {
        Screen[] screens = Screen.AllScreens.OrderByDescending(screen => screen.Primary).ToArray(); // the game has them in this order too
        Screen friends = display >= 0 && display < screens.Length ? screens[display] : screens[Math.Min(1, screens.Length - 1)];
        if (!friends.Primary) // never cover the screen that the host plays on
            Application.Run(new Cover(friends.Bounds));
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams window = base.CreateParams;
            window.ExStyle |= NeverActivate | NotInAltTab | OnTop;
            return window;
        }
    }

    private void OnTick()
    {
        if (EventWaitHandle.TryOpenExisting(FriendPlays, out EventWaitHandle plays))
        {
            this.hasPlayed = true;
            this.withoutGame.Restart();
            if (!this.isBehind && plays.WaitOne(0))
                this.GoBehindGame();
            plays.Dispose();
        }
        else if (this.withoutGame.Elapsed > (this.hasPlayed ? StreamMayStillRun : StarterMayBeLate))
            this.Close();

        this.step++;
        if (!this.isBehind)
            this.Invalidate();
    }

    /// <summary>Wait right behind the game, which stays in front of everything else on this screen.</summary>
    private void GoBehindGame()
    {
        IntPtr game = Process.GetProcessesByName("StardewModdingAPI").Select(process => process.MainWindowHandle).FirstOrDefault(this.IsOnThisScreen);
        if (game == IntPtr.Zero)
            return; // try again in a moment

        this.isBehind = SetWindowPos(this.Handle, game, 0, 0, 0, 0, OnlyOrder);
        this.Invalidate(); // for the text at the end
    }

    private bool IsOnThisScreen(IntPtr window) => window != IntPtr.Zero && Screen.FromHandle(window).DeviceName == Screen.FromControl(this).DeviceName;

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics page = e.Graphics;
        page.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        page.SmoothingMode = SmoothingMode.AntiAlias;
        float unit = this.ClientSize.Height / 1080f; // big enough to read on a TV across the room
        using Font big = new("Segoe UI Semibold", 56 * unit, GraphicsUnit.Pixel);
        using SolidBrush light = new(Lamp), dim = new(Dim);
        using StringFormat centered = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        page.DrawString(this.isBehind ? "See you next time!" : "Starting Stardew Valley", big, light, this.ClientRectangle, centered);

        for (int i = 0; i < 3 && !this.isBehind; i++)
            page.FillEllipse(i == this.step / 4 % 3 ? light : dim, this.ClientSize.Width / 2f + (i - 1) * 44 * unit - 9 * unit, this.ClientSize.Height / 2f + 74 * unit, 18 * unit, 18 * unit);
    }
}
