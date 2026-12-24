using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FarmLink.Starter;

/// <summary>FarmLink's window: shows what is still missing, helps with it, and opens the farm.</summary>
/// <remarks>
/// All sizes are in pixels of the pictures. Each of them is two or more real pixels, depending on the screen's scaling.
/// The panel shows one thing at a time: the next step of the setup, then the ways in which a friend can join, or what is needed rarely.
/// </remarks>
internal sealed class App : Form
{
    private const string Guide = "https://farmlinkstardew.vercel.app", SettingsPage = "https://localhost:47990", PinPage = SettingsPage + "/pin"; // Sunshine's own pages
    private const string OpenAgain = "FarmLink.OpenAgain", AskRemove = "FarmLink.Remove";
    private const int PagePort = 47990, PageWidth = 368, PageHeight = 404, Ground = 124, PanelTop = 117, PanelHeight = 222, NoteTop = 342;
    private const int Rows = 5, Steps = 2, FriendTop = 152, FriendHeight = 58, RareTop = 130, RareHeight = 28; // the first two rows are the setup, the others are the ways to join
    private static readonly string[] Seasons = ["winter", "spring", "summer", "fall"], RowPictures = ["screens", "home", "pad", "phone", "letter"];
    private static readonly int ShownAgain = RegisterWindowMessage(OpenAgain), AskedToRemove = RegisterWindowMessage(AskRemove);
    private static readonly TimeSpan PageLimit = TimeSpan.FromSeconds(60), ScreenLimit = TimeSpan.FromSeconds(20), UpdateLimit = TimeSpan.FromSeconds(6);

    public static readonly string Title = StreamSetup.IsTest ? "FarmLink (test)" : "FarmLink"; // a test leaves the window of the real one alone

    private readonly int unit;
    private readonly Dictionary<string, Bitmap> pictures = new[] { "logo", "slot", "frame", "note", "tick", "farm-lit" }.Concat(RowPictures).Concat(new[] { "farm-", "soil-", "edge-" }.Select(kind => kind + Season)).ToDictionary(name => name, name => Resources.Picture(name + ".png"));
    private readonly Font text, bold, big;
    private readonly WoodCheck starts, waits;
    private readonly WoodButton[] rowButtons = new WoodButton[Rows];
    private readonly WoodButton play, more, page, again, shortcut, show;
    private readonly WoodButton[] rare; // the buttons behind "More", in their order
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 2000 };
    private Row[] rows = [];
    private string busy = "", address = "";
    private readonly NotifyIcon tray;
    private RingWindow? ring;
    private DateTime ringUntil; // while a game fills the screen, the question waits until then
    private bool playsForFriend, isLeaving, hasSaidWaiting;
    private bool isMore, isLooking, isRemoving, wasJustOpened = true, hasLooked, isUpdating, isReplacing, hasInvited, updateFailed;
    private string news = ""; // about updates
    private DateTime newsUntil;
    private int shownStep = Rows; // so that the first look also moves the focus
    private DateTime hideAt; // until then, the address is on the screen

    /// <summary>One thing that has to be ready.</summary>
    private sealed class Row(string name, string detail, bool isReady, string button = "", Action? click = null)
    {
        public readonly string Name = name, Detail = detail, Button = button;
        public readonly bool IsReady = isReady;
        public readonly Action? Click = click;
    }

    [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string? kind, string title);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int process);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, int message, IntPtr a, IntPtr b);

    private static string Season => Seasons[DateTime.Now.Month % 12 / 3];

    /// <summary>Open the window, or only the question whether FarmLink should be removed or installed.</summary>
    public static void Run(bool remove, bool isNew, string[] args)
    {
        bool isUpdated = !remove && !isNew && Updater.Finish(args);
        using Mutex only = new(true, @"Local\" + Title + (isNew ? ".Install" : ""), out bool isFirst);
        bool onlyWaits = !remove && !isNew && args.Contains(Updater.WaitSwitch);
        if (!isFirst)
        {
            if (onlyWaits)
                return;
            IntPtr open = FindWindow(null, Title);
            AllowSetForegroundWindow(-1); // any program, because a window that waits next to the clock shows itself
            if (IsWindowVisible(open))
            {
                ShowWindow(open, 9); // SW_RESTORE
                SetForegroundWindow(open);
            }
            PostMessage(open, remove ? AskedToRemove : ShownAgain, IntPtr.Zero, IntPtr.Zero);
            return;
        }
        if (onlyWaits && !(Outside.IsOn && Mailbox.HasLink))
            return; // nobody could ask
        Mailbox.IsAsleep = onlyWaits;
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.Run(remove ? new RemoveWindow(ChooseUnit()) { ShowInTaskbar = true, StartPosition = FormStartPosition.CenterScreen }
            : isNew ? new WelcomeWindow(ChooseUnit()) : new App(isUpdated, args));
    }

    private static int ChooseUnit()
    {
        int unit;
        using (Graphics screen = Graphics.FromHwnd(IntPtr.Zero))
            unit = Math.Max(2, (int)Math.Round(2 * screen.DpiX / 96));
        while (unit > 1 && PageHeight * unit > Screen.PrimaryScreen.WorkingArea.Height - 40)
            unit--;
        return unit;
    }

    private App(bool isUpdated, string[] args)
    {
        this.wasJustOpened = !args.Contains(Updater.QuietSwitch) && !Mailbox.IsAsleep;
        if (args.Contains(Updater.MinimizedSwitch))
            this.WindowState = FormWindowState.Minimized;
        if (isUpdated)
            this.Tell($"FarmLink is now version {Updater.Current}.");
        this.unit = ChooseUnit();
        this.text = Resources.PixelFont(10 * this.unit);
        this.bold = Resources.PixelFont(10 * this.unit, FontStyle.Bold);

        this.Text = Title;
        using (Stream icon = Resources.Open("FarmLink.ico"))
            this.Icon = new Icon(icon);
        this.FormBorderStyle = FormBorderStyle.FixedSingle;
        this.MaximizeBox = false;
        this.StartPosition = FormStartPosition.CenterScreen;
        this.AutoScaleMode = AutoScaleMode.None;
        this.DoubleBuffered = true;
        this.ClientSize = new Size(this.unit * PageWidth, this.unit * PageHeight);

        this.big = Resources.PixelFont(20 * this.unit, FontStyle.Bold);
        this.play = this.AddButton("Play", 114, 363, 140, 31, this.Play);
        this.play.Font = this.big;
        this.AddButton("Help", 10, 367, 80, 23, () => Open(Guide + "/#help"));
        this.more = this.AddButton("More", 278, 367, 80, 23, () =>
        {
            this.isMore = !this.isMore;
            this.Arrange(); // at once, because looking takes a moment
        });
        for (int i = 0; i < Rows; i++)
        {
            int number = i;
            Action click = () => this.rows[number].Click?.Invoke();
            this.rowButtons[i] = i < Steps ? this.AddButton("", 109, 280, 150, 27, click) : this.AddButton("", 254, FriendTop + 16 + (i - Steps) * FriendHeight, 94, 25, click);
            this.rowButtons[i].Visible = false;
        }
        WoodButton AddRare(string label, int number, Action click) => this.AddButton(label, 254, RareTop + number * RareHeight, 94, 21, click);
        this.rare =
        [
            AddRare("Check", 0, this.CheckEverything),
            this.show = AddRare("Show", 1, this.ShowAddress),
            this.page = AddRare("Stream page", 2, () => this.OpenPage(SettingsPage)),
            this.again = AddRare("Set up again", 3, this.SetUp),
            this.shortcut = AddRare("Add to desktop", 4, () => Shortcuts.Add(Shortcuts.Desktop)),
            AddRare("Remove", 5, this.Remove),
        ];
        this.rare[0].AccessibleName = "Check everything";
        this.rare[5].AccessibleName = "Remove FarmLink from this PC";
        this.starts = new(this.unit) { Text = "Open the game with FarmLink", Font = this.text, Checked = !File.Exists(StaysClosed), Bounds = new(20 * this.unit, 304 * this.unit, 176 * this.unit, 17 * this.unit) };
        this.starts.CheckedChanged += (_, _) =>
        {
            if (this.starts.Checked)
                File.Delete(StaysClosed);
            else
                File.WriteAllText(StaysClosed, "While this file is here, FarmLink doesn't open the game by itself.");
        };
        this.Controls.Add(this.starts);
        this.waits = new(this.unit) { Text = "Wait for my friend", Font = this.text, Checked = Autostart.IsOn, AutoCheck = false, Bounds = new(202 * this.unit, 304 * this.unit, 146 * this.unit, 17 * this.unit) };
        this.waits.Click += (_, _) => this.ChangeWaiting();
        this.Controls.Add(this.waits);

        ContextMenuStrip menu = new();
        menu.Items.Add(new ToolStripMenuItem("Open FarmLink", null, (_, _) => this.WakeUp(false)) { Font = new Font(menu.Font, FontStyle.Bold) });
        menu.Items.Add("Exit until the next start", null, (_, _) =>
        {
            this.isLeaving = true;
            this.Close();
        });
        this.tray = new() { Icon = this.Icon, Text = "FarmLink waits for your friend", ContextMenuStrip = menu, Visible = Mailbox.IsAsleep };
        this.tray.MouseClick += (_, mouse) =>
        {
            if (mouse.Button == MouseButtons.Left)
                this.WakeUp(false);
        };
        this.tray.BalloonTipClicked += (_, _) =>
        {
            if (this.ringUntil > DateTime.UtcNow)
                this.WakeUp(true);
        };
        Mailbox.Rang += () =>
        {
            if (this.IsHandleCreated)
                this.BeginInvoke((Action)this.Ring);
        };
        this.Arrange();
        this.ActiveControl = this.play;

        this.timer.Tick += async (_, _) =>
        {
            this.Look();
            if (this.ringUntil > DateTime.UtcNow && !Autostart.IsScreenBusy)
                this.ShowRing();
            if (!this.wasJustOpened) // else it's done before the game opens
                await this.KeepUpToDate();
        };
        this.Activated += (_, _) => this.Look();
        this.Shown += (_, _) => this.Look();
        this.timer.Start();
        Outside.Start();
        if (!Mailbox.IsAsleep)
            TurnScreen(true);
        try
        {
            if (!Shortcuts.IsRight(Shortcuts.StartMenu))
                Shortcuts.Add(Shortcuts.StartMenu); // so that the search in the taskbar finds FarmLink
            Removal.AddToWindowsList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException or System.Reflection.TargetInvocationException or System.Security.SecurityException) { } // everything else works without it
    }

    /// <summary>A second click on FarmLink's icon only shows this window again, and counts as opening it.</summary>
    protected override void WndProc(ref Message m)
    {
        if (Mailbox.IsAsleep && (m.Msg == ShownAgain || m.Msg == AskedToRemove))
            this.WakeUp(false);
        else if (m.Msg == ShownAgain)
        {
            this.wasJustOpened = true;
            this.Look();
        }
        if (m.Msg == AskedToRemove)
            this.BeginInvoke((Action)this.Remove);
        base.WndProc(ref m);
    }

    // ----- waiting for the friend, next to the clock

    /// <summary>While FarmLink only waits, there is no window.</summary>
    protected override void SetVisibleCore(bool value)
    {
        if (value && Mailbox.IsAsleep)
        {
            value = false;
            if (!this.IsHandleCreated)
                this.CreateHandle(); // for the messages of a second start
        }
        base.SetVisibleCore(value);
    }

    /// <summary>Close the window and every way into this PC, and wait for the friend's question.</summary>
    private void Sleep()
    {
        Mailbox.IsAsleep = true;
        this.hasInvited = this.isMore = this.playsForFriend = false;
        this.Hide();
        this.tray.Visible = true;
        Outside.LookNow();
        TurnScreen(false);
        if (this.hasSaidWaiting)
            return;
        this.hasSaidWaiting = true;
        this.tray.ShowBalloonTip(8000, "FarmLink waits here", "It tells you when your friend wants to play. Until then, nobody can get in.", ToolTipIcon.None);
    }

    /// <summary>Show the window and open the ways in, as if FarmLink had just been started.</summary>
    /// <param name="plays">Whether the farm opens too, because the friend waits for it.</param>
    private void WakeUp(bool plays)
    {
        this.ringUntil = default;
        this.ring?.Close();
        if (!Mailbox.IsAsleep)
            return;
        Mailbox.WakeUp();
        Outside.LookNow();
        TurnScreen(true);
        this.tray.Visible = false;
        this.playsForFriend = plays;
        this.wasJustOpened = true;
        this.Show();
        this.WindowState = FormWindowState.Normal;
        this.Activate();
        this.Look();
    }

    private void Ring()
    {
        if (!Mailbox.IsAsleep) // the farm's ways are open already
            return;
        this.ringUntil = DateTime.UtcNow.AddMinutes(3);
        if (Autostart.IsScreenBusy)
            this.tray.ShowBalloonTip(20_000, "Your friend wants to play", "Click here to open the farm.", ToolTipIcon.None);
        else
            this.ShowRing();
    }

    private void ShowRing()
    {
        this.ringUntil = default;
        this.ring?.Close();
        this.ring = new RingWindow(this.unit, () => this.WakeUp(true)) { Icon = this.Icon };
        this.ring.Show();
    }

    private void ChangeWaiting()
    {
        if (this.waits.Checked)
            Autostart.IsOn = false;
        else if (!Outside.IsOn || !Mailbox.HasLink)
            MessageBox.Show(this, "Your friend asks on their own page, so they need the link first.\n\nClick \"Back\", turn on \"In another house\" and send your friend the link from \"Invite\".", Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
        else if (!Tunnel.IsAdded)
            MessageBox.Show(this, "Your friend's question needs one more free download.\n\nClick \"Back\", then \"Invite\", then \"Get it\".", Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
        else if (MessageBox.Show(this, "FarmLink then starts with Windows and waits next to the clock. It also goes there when you close this window.\n\nWhile it waits, nobody can get into this PC. Your friend can only ask to play. You get a message, and one click opens the farm.",
                Title, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) == DialogResult.OK)
            Autostart.IsOn = true;
        this.waits.Checked = Autostart.IsOn;
    }

    private void CheckEverything()
    {
        using CheckWindow window = new(this.unit);
        window.ShowDialog(this);
    }

    /// <summary>Somebody without a second monitor may have a screen that isn't there. Windows takes a moment for it.</summary>
    private static Task TurnScreen(bool isOn) => Task.Run(() =>
    {
        try { ExtraScreen.Turn(isOn); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception) { } // the check shows that it's missing
    });

    /// <summary>Add the screen, and let Sunshine use it if everything else is there already.</summary>
    private void AddScreen()
    {
        if (MessageBox.Show(this, "FarmLink can add a screen that isn't there. Your friend's game fills it, and you keep your monitor for yourself.\n\nIt gets the Virtual Display Driver (0.2 MB), a free program by other people, from its own page. Windows asks for permission.\n\n"
                + "- The screen is only on while FarmLink is open.\n- \"Remove\" takes it away again.\n- Some online games with strict cheat protection may not like such drivers.", Title, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK)
            return;
        this.Wait("Adding the extra screen...", async () =>
        {
            if (!await ExtraScreen.Add(this.Progress))
                return;
            for (Stopwatch waiting = Stopwatch.StartNew(); !ExtraScreen.HasSecond && waiting.Elapsed < ScreenLimit;)
                await Task.Delay(500);
            if (!ExtraScreen.HasSecond)
                throw new InvalidOperationException("The extra screen is there, but Windows doesn't show it yet. Restart the PC.");
            if (Installer.MissingNames == "" && StreamSetup.IsDone)
                await this.RunSetup(newLogin: false);
        });
    }

    private static string StaysClosed => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "game-stays-closed.txt");

    private WoodButton AddButton(string label, int x, int y, int width, int height, Action click)
    {
        WoodButton button = new(this.unit) { Text = label, Font = this.text, Bounds = new Rectangle(x * this.unit, y * this.unit, width * this.unit, height * this.unit) };
        button.Click += (_, _) =>
        {
            try { click(); }
            catch (Exception ex) { this.Say(ex.Message); }
            this.Look();
        };
        this.Controls.Add(button);
        return button;
    }

    // ----- what is ready

    private async void Look()
    {
        if (this.isLooking || this.isRemoving || Mailbox.IsAsleep || (this.hasLooked && this.WindowState == FormWindowState.Minimized))
            return;
        this.isLooking = this.hasLooked = true;
        try
        {
            bool hasScreen = ExtraScreen.HasSecond;
            (Row[] found, string home) = await Task.Run(() =>
            {
                string here = Router.Network().Home;
                Row[] steps = this.Check(hasScreen);
                return (steps.Append(this.CheckPhone(here)).Append(this.CheckOutside(steps[Steps - 1].IsReady)).ToArray(), here);
            });
            if (this.IsDisposed)
                return;
            this.rows = found;
            this.address = home;
            for (int i = 0; i < Rows; i++)
            {
                this.rowButtons[i].Text = found[i].Button;
                this.rowButtons[i].AccessibleName = $"{found[i].Button}: {found[i].Name}";
                this.rowButtons[i].Enabled = this.busy == "";
            }
            bool hasGame = File.Exists(Program.GamePath);
            this.play.Enabled = hasGame && this.busy == "";
            this.page.Enabled = this.again.Enabled = StreamSetup.IsInstalled && this.busy == "";
            if (this.IsShowing && DateTime.UtcNow > this.hideAt)
            {
                this.hideAt = default;
                Screenshots.Allow(this);
            }
            this.Arrange();
            if (this.wasJustOpened && this.busy == "")
            {
                Task update = this.KeepUpToDate();
                await Task.WhenAny(update, Task.Delay(UpdateLimit)); // a slow network doesn't keep the farm closed
                if (this.isReplacing)
                    await update; // but once the files change, it's a matter of a moment
                if (this.IsDisposed)
                    return;
                bool isReady = hasGame && StreamSetup.IsInstalled && StreamSetup.IsRunning && StreamSetup.IsDone; // while the streaming isn't set up, the game would only be in the way
                bool opens = (this.starts.Checked || this.playsForFriend) && isReady && !await Task.Run(() => Program.IsHostPlaying);
                if (this.isReplacing)
                    await update;
                if (this.IsDisposed)
                    return;
                this.wasJustOpened = this.playsForFriend = false; // from here on, a new version doesn't open the game again
                if (opens)
                    this.Play();
            }
        }
        finally { this.isLooking = false; }
    }

    /// <summary>The step of the setup that comes next, or -1 when a friend can join.</summary>
    private int Next => Array.FindIndex(this.rows, row => !row.IsReady) is var first && first < Steps ? first : -1;

    /// <summary>Show the buttons that belong to the panel's page.</summary>
    private void Arrange()
    {
        int next = this.Next;
        for (int i = 0; i < Rows; i++)
            this.rowButtons[i].Visible = !this.isMore && i < this.rows.Length && this.rows[i].Button != "" && (next >= 0 ? i == next : i >= Steps);
        foreach (WoodButton button in this.rare)
            button.Visible = this.isMore;
        this.starts.Visible = this.waits.Visible = this.isMore;
        this.show.Visible = this.isMore && this.address != "" && !this.IsShowing;
        this.shortcut.Visible = this.isMore && !File.Exists(Shortcuts.Desktop);
        this.more.Text = this.isMore ? "Back" : "More";
        if (this.rows.Length > 0 && !this.isMore && this.shownStep != next)
        {
            this.shownStep = next;
            this.ActiveControl = next >= 0 && this.rowButtons[next].Visible ? this.rowButtons[next] : this.play; // Enter does what comes next
        }
        this.AccessibleDescription = this.rows.Length == 0 ? "" : next >= 0 ? $"Step {next + 1} of {Steps}: {this.rows[next].Name}. {this.rows[next].Detail}"
            : string.Join(" ", this.rows.Skip(Steps).Select(row => $"{row.Name}: {row.Detail}"));
        this.Invalidate();
    }

    // ----- new versions

    private bool HasNews => DateTime.UtcNow < this.newsUntil;

    private void Tell(string text) => (this.news, this.newsUntil) = (text, DateTime.UtcNow.AddSeconds(30));

    /// <summary>A restart would get in the way of an open question, a friend who plays, or an invite, whose link ends with this program.</summary>
    private bool MayRestart => this.busy == "" && !this.isRemoving && !this.hasInvited && !FriendPlays && IsWindowEnabled(this.Handle);

    /// <summary>Look for a new version now and then, and change to it as soon as nobody is playing.</summary>
    private async Task KeepUpToDate()
    {
        if (this.isUpdating || this.updateFailed || !(Updater.IsDue || Updater.Waiting != null))
            return;
        this.isUpdating = true;
        try
        {
            if (Updater.IsDue)
                await Task.Run(Updater.Look);
            if (Updater.Waiting == null || this.IsDisposed || !this.MayRestart || await Task.Run(() => Program.IsAnyGameOpen) || !this.MayRestart)
                return;
            bool isFirst = this.wasJustOpened; // then the new version opens the game, as this one would have
            this.isReplacing = true;
            this.busy = "Updating FarmLink...";
            this.Invalidate();
            if (await Task.Run(() => Program.WhileNoGameIsOpen(Updater.Install)))
            {
                Updater.OpenNew(new[] { isFirst ? "" : Updater.QuietSwitch, Mailbox.IsAsleep ? Updater.WaitSwitch : isFirst || ActiveForm == this ? "" : Updater.MinimizedSwitch }.Where(part => part != "").ToArray());
                this.Close(); // without a question, because isReplacing is still set
                return;
            }
        }
        catch (Exception)
        {
            this.updateFailed = true; // the next start tries again
            this.Tell($"Version {Updater.Waiting} is on the website.");
        }
        finally { this.isUpdating = false; }
        this.isReplacing = false;
        this.busy = "";
    }

    private Row[] Check(bool hasScreen)
    {
        string missing = Installer.MissingNames;
        bool isReady = missing == "" && StreamSetup.IsRunning && StreamSetup.IsDone && StreamSetup.HasLogin;
        string[] xboxes = isReady ? StreamSetup.Devices.Where(name => !name.Equals(StreamSetup.PhoneName, StringComparison.OrdinalIgnoreCase)).ToArray() : [];
        bool isWaiting = isReady && !FriendPlays && StreamLogin.IsXboxWaiting;
        return
        [
            new("Connect a second monitor", "Your friend's game fills it, and you play on the main one. A TV works too. FarmLink sees it as soon as it's on.", hasScreen, !hasScreen && ExtraScreen.IsOffered ? "I have only one" : "", this.AddScreen),
            new("Get everything ready", missing != "" ? $"FarmLink gets {missing} ({Installer.MissingMegabytes} MB) from their own pages and sets them up. They're free. When Windows asks for permission, choose Yes."
                : "One click sets up the streaming. It takes about a minute. When Windows asks for permission, choose Yes.", isReady, missing != "" ? "Install" : "Set up", this.SetUp),
            new("On an Xbox", isWaiting ? "An Xbox is waiting. Type the PIN that it shows." : xboxes.Length > 0 ? "Connected: " + string.Join(", ", xboxes) : "Choose this PC in Moonlight. Then type the PIN that it shows.",
                xboxes.Length > 0, xboxes.Length > 0 && !isWaiting ? "Add another" : "Type the PIN", this.ConnectXbox),
        ];
    }

    /// <summary>Playing in a phone's browser. Once it's set up, it runs as long as this window is open.</summary>
    private Row CheckPhone(string home)
    {
        const string Name = "On a phone";
        if (!PhonePlay.IsAdded)
            return new(Name, "In its browser, with touch controls. Needs a free download.", false, "Get it", this.GetPhone);
        if (!PhonePlay.IsAllowed)
            return new(Name, "One more click. When Windows asks for permission, choose Yes.", false, "Allow", () => this.Wait("Asking Windows...", this.AllowPhone));
        try { PhonePlay.Start(FriendPlays); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception) { return new(Name, "It didn't start.", false, "Why?", () => this.Say(ex.Message)); }
        return new(Name, home == "" ? "This PC has no network." : "Scan the code with the phone's camera.", home != "", "Show code", () =>
        {
            using PhoneWindow window = new(this.unit, $"http://{home}:{PhonePlay.Port}{PhoneDoor.LinkEnd}", StreamLogin.IsOurs ? null : () => this.OpenPage(PinPage));
            window.ShowDialog(this);
        });
    }

    /// <summary>Playing from another house. The router is only mentioned if it doesn't open the way by itself.</summary>
    private Row CheckOutside(bool isReady)
    {
        const string Name = "In another house";
        if (!isReady || !Outside.IsKnown)
            return new(Name, "One moment...", false);
        if (!Outside.IsOn)
            return new(Name, "One click, then you can send your friend a link.", false, "Turn on", this.TurnOnOutside);
        return new(Name, "Your friend's link never changes. Leave FarmLink open while they play.", true, "Invite", () =>
        {
            this.hasInvited = true;
            using InviteWindow window = new(this.unit, () => Open(Guide + "/#far"));
            window.ShowDialog(this);
        });
    }

    // ----- what the buttons do

    private void Play() => this.Wait("Opening your farm...", async () =>
    {
        using Process starter = Process.Start(new ProcessStartInfo(Application.ExecutablePath, "host") { UseShellExecute = false })!;
        await Task.Run(() => starter.WaitForExit()); // it shows its own message if something goes wrong
    });

    /// <summary>Install what is missing and set up the streaming, all in one go.</summary>
    private void SetUp()
    {
        if (StreamSetup.HasSunshine && StreamSetup.HasOtherSettings && MessageBox.Show(this, "Sunshine gets new settings for Stardew Valley, and other games disappear from its list.\n\nA copy of the old settings stays in Sunshine's config folder, with names that end in .before-farmlink.",
                Title, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK)
            return;
        this.Wait("Getting everything ready...", async () =>
        {
            try
            {
                if (Installer.MissingNames != "")
                    await Installer.Prepare(this.Progress);
                await this.RunSetup(newLogin: !StreamSetup.HasLogin);
            }
            finally { Installer.CleanUp(); }
        });
    }

    private void Progress(string text)
    {
        this.busy = text;
        this.Invalidate();
    }

    /// <summary>The part of the setup for which Windows asks for permission.</summary>
    private async Task RunSetup(bool newLogin)
    {
        if (FriendPlays)
            throw new InvalidOperationException("Your friend is playing, and this would end their game. Try again when they have stopped.");
        this.Progress("Setting up. This takes about a minute...");
        Program.SetModSetting("FriendSoundOutput", HostSound.Exists(StreamSetup.SteamSpeakers) ? StreamSetup.SteamSpeakers : "");
        string arguments = $"install \"{Installer.FromSwitch}{Installer.Folder}\"" + (newLogin ? $" {StreamLogin.PasswordSwitch}{StreamLogin.Renew()}" : "") + StreamSetup.TestSwitches;
        int result = -1;
        try
        {
            using Process setup = Process.Start(new ProcessStartInfo(Application.ExecutablePath, arguments) { UseShellExecute = true, Verb = StreamSetup.IsTest ? "" : "runas" })!;
            result = await Task.Run(() => { setup.WaitForExit(); return setup.ExitCode; });
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return; } // the user clicked No
        finally
        {
            if (newLogin && result != 0)
                StreamLogin.Forget(); // Sunshine may not have got it
        }
        if (result != 0)
            this.Say(Installer.Explain(result));
    }

    /// <summary>Type an Xbox's PIN right here. Somebody who made a login for Sunshine before can keep it and use Sunshine's page.</summary>
    private void ConnectXbox()
    {
        if (StreamLogin.IsOurs)
        {
            this.ShowPinWindow();
            return;
        }
        DialogResult answer = MessageBox.Show(ActiveForm ?? this, "FarmLink can take the PIN right here, so you don't need Sunshine's page any more.\n\nFor that, Sunshine gets a new login that FarmLink keeps. Your old login stops working. Connected devices stay.\n\n"
            + "Yes: change the login (Windows asks for permission)\nNo: open Sunshine's page as before", Title, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        if (answer == DialogResult.No)
            this.OpenPage(PinPage);
        if (answer == DialogResult.Yes)
            this.Wait("Setting up...", async () =>
            {
                await this.RunSetup(newLogin: true);
                if (StreamLogin.IsOurs)
                    this.ShowPinWindow();
            });
    }

    private void ShowPinWindow()
    {
        using PinWindow window = new(this.unit);
        window.ShowDialog(ActiveForm ?? this);
    }

    /// <summary>Ask, take FarmLink off this PC and close.</summary>
    private void Remove()
    {
        if (this.isRemoving || this.busy != "")
            return;
        this.isRemoving = true;
        using (RemoveWindow window = new(this.unit))
            if (window.ShowDialog(this) == DialogResult.OK)
            {
                this.Close();
                return;
            }
        this.isRemoving = false;
    }

    private void TurnOnOutside()
    {
        if (MessageBox.Show(this, "Your friend can then play from their own home.\n\n- While FarmLink is open, the internet can reach the friend's game on this PC. Closing FarmLink ends that.\n- Nobody gets in without an invite from you, and a new Xbox or phone also needs a PIN that you type here.\n- If you share the internet with your family, ask first.",
                Title, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) == DialogResult.OK)
            Outside.IsOn = true;
    }

    /// <summary>Show this PC's address for a moment. Screenshots and streams don't get it.</summary>
    private void ShowAddress()
    {
        if (!Screenshots.Forbid(this) && MessageBox.Show(this, "This version of Windows can't keep the address out of screenshots and streams. Show it anyway?", Title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.No)
        {
            Screenshots.Allow(this);
            return;
        }
        this.hideAt = DateTime.UtcNow.AddSeconds(20);
    }

    private bool IsShowing => this.hideAt != default;

    private void GetPhone()
    {
        if (MessageBox.Show(this, "FarmLink gets Moonlight Web (15 MB) from its own page. It's a free program by other people that sends the game to a phone's browser.\n\nThen Windows asks for permission, so that phones in your home can reach this PC. Choose Yes.",
                Title, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) == DialogResult.OK)
            this.Wait("Getting Moonlight Web...", async () =>
            {
                await PhonePlay.Get(percent => this.Progress($"Getting Moonlight Web: {percent}%"));
                Outside.PhoneWasAdded();
                this.Progress("Asking Windows...");
                await this.AllowPhone();
            });
    }

    private async Task AllowPhone()
    {
        try
        {
            using Process allow = Process.Start(new ProcessStartInfo(Application.ExecutablePath, "allow-phone") { UseShellExecute = true, Verb = "runas" })!;
            if (await Task.Run(() => { allow.WaitForExit(); return allow.ExitCode; }) != 0)
                this.Say("Windows' firewall didn't accept the new rule, so phones can't reach this PC.");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { } // the user clicked No
    }

    /// <summary>The phone's page comes from this program, so closing it in the middle of a game deserves a question.</summary>
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.CloseReason == CloseReason.UserClosing && !this.isReplacing && (PhonePlay.IsRunning || Outside.IsOpenForXbox) && FriendPlays
            && MessageBox.Show(this, "Your friend is playing. If they use a phone or are in another house, closing FarmLink ends their game.\n\nClose it anyway?", Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.No)
            e.Cancel = true;
        if (e.Cancel)
            return;
        if (e.CloseReason == CloseReason.UserClosing && !this.isReplacing && !this.isRemoving && !this.isLeaving && !Mailbox.IsAsleep && Autostart.IsOn && Outside.IsOn && Mailbox.HasLink)
        {
            e.Cancel = true;
            this.Sleep();
            return;
        }
        this.timer.Stop();
        this.tray.Dispose();
        this.Hide();
        if (!this.isReplacing)
            TurnScreen(false).Wait(ScreenLimit);
        Outside.Stop();
    }

    private static bool FriendPlays
    {
        get
        {
            bool plays = EventWaitHandle.TryOpenExisting(Cover.FriendPlays, out EventWaitHandle handle);
            handle?.Dispose();
            return plays;
        }
    }

    /// <summary>Open one of Sunshine's pages in the normal browser, once it answers. After a restart that takes up to half a minute.</summary>
    private void OpenPage(string address)
    {
        this.Wait("Waiting for the page...", async () =>
        {
            if (!await Task.Run(PageAnswers))
            {
                this.Say("The streaming program doesn't answer. Click \"More\", then \"Set up again\", or restart the PC.");
                return;
            }
            string first = File.Exists(SeenWarning) ? "" : "Your browser shows a warning first, such as \"Privacy error\". That's normal, because the page is on your own PC.\n\n1. Click \"Advanced\" (or \"Help me understand\").\n2. Click the link that ends with \"localhost (unsafe)\".\n\n";
            if (StreamLogin.IsOurs)
            {
                Clipboard.SetDataObject(StreamLogin.Password!, true, 10, 100);
                first += $"The user name is {StreamLogin.User}. Its password is in your clipboard now, so just paste it.";
            }
            if (first != "")
                MessageBox.Show(this, first.Trim(), Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            File.WriteAllText(SeenWarning, "");
            Open(address);
        });
    }

    private static string SeenWarning => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "page-warning-seen.txt");

    private static bool PageAnswers()
    {
        for (Stopwatch waiting = Stopwatch.StartNew(); waiting.Elapsed < PageLimit; Thread.Sleep(500))
        {
            try
            {
                using TcpClient client = new("127.0.0.1", PagePort);
                return true;
            }
            catch (SocketException) { }
        }
        return false;
    }

    private static void Open(string address) => Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose();

    private void Say(string message) => MessageBox.Show(this, message, Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);

    private async void Wait(string label, Func<Task> work)
    {
        if (this.busy != "")
            return;
        this.busy = label;
        this.play.Enabled = false;
        foreach (WoodButton button in this.rowButtons)
            button.Enabled = false;
        this.Invalidate();
        try { await work(); }
        catch (Exception ex) { this.Say(ex.Message); }
        this.busy = "";
        this.Look();
    }

    // ----- how it looks

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics page = e.Graphics;
        page.InterpolationMode = InterpolationMode.NearestNeighbor;
        page.PixelOffsetMode = PixelOffsetMode.Half;
        page.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;

        for (int x = 0; x < PageWidth; x += 64)
        {
            for (int y = Ground; y < PageHeight; y += 64)
                this.Draw(page, "soil-" + Season, x, y);
            this.Draw(page, "edge-" + Season, x, Ground + 7);
        }
        this.Draw(page, "farm-" + Season, 0, 0);
        if (DateTime.Now.Hour is >= 19 or < 6)
        {
            using SolidBrush dusk = new(Color.FromArgb(150, 10, 16, 66));
            page.FillRectangle(dusk, this.ClientRectangle);
            this.Draw(page, "farm-lit", 0, 0);
        }
        this.Draw(page, "logo", (PageWidth - this.pictures["logo"].Width) / 2, 5);

        this.Stretch(page, "frame", 7, 6, PanelTop, PageWidth - 12, PanelHeight);
        if (this.isMore)
            this.DrawRare(page);
        else if (this.rows.Length > 0 && this.Next is >= 0 and int next)
            this.DrawStep(page, next);
        else if (this.rows.Length > 0)
            this.DrawFriends(page);

        string status = this.busy != "" ? this.busy : FriendPlays ? "Your friend is here!" : this.HasNews ? this.news : "";
        if (status == "")
            return;
        this.Stretch(page, "note", 4, 64, NoteTop, PageWidth - 128, 16);
        Words.Write(page, this.unit, status, this.text, Ink, 64, NoteTop + 3, PageWidth - 128, isCentered: true);
    }

    private const string Ink = "#3b1a2c", SoftInk = "#6b3a28";

    /// <summary>The setup: all steps as small pictures, and the next one in words.</summary>
    private void DrawStep(Graphics page, int next)
    {
        const int Slot = 22, Gap = 18, Top = 133, Left = (PageWidth - Steps * Slot - (Steps - 1) * Gap) / 2;
        for (int i = 0; i < Steps; i++)
        {
            int x = Left + i * (Slot + Gap);
            if (i > 0)
                this.Fill(page, i <= next ? "#1b6b38" : "#d68f54", x - Gap + 3, Top + 10, Gap - 6, 2);
            if (i == next)
                this.Fill(page, "#a3121f", x - 2, Top - 2, Slot + 4, Slot + 4);
            this.DrawSlot(page, i, x, Top, this.rows[i].IsReady);
        }
        Words.Write(page, this.unit, $"Step {next + 1} of {Steps}", this.text, SoftInk, 24, 168, PageWidth - 48, isCentered: true);
        Words.Write(page, this.unit, this.rows[next].Name, this.big, Ink, 14, 183, PageWidth - 28, isCentered: true);
        Words.Write(page, this.unit, this.rows[next].Detail, this.text, Ink, 44, 213, PageWidth - 88, isCentered: true);
        if (next < Steps - 1)
            Words.Write(page, this.unit, "The next step comes by itself.", this.text, SoftInk, 24, 318, PageWidth - 48, isCentered: true);
    }

    /// <summary>The setup is done, so this is only about the friend.</summary>
    private void DrawFriends(Graphics page)
    {
        Words.Write(page, this.unit, "How does your friend play?", this.bold, Ink, 24, 133, PageWidth - 48, isCentered: true);
        for (int i = Steps; i < Rows; i++)
        {
            int y = FriendTop + (i - Steps) * FriendHeight;
            this.DrawLine(page, y);
            this.DrawSlot(page, i, 20, y + 17, this.rows[i].IsReady);
            Words.Write(page, this.unit, this.rows[i].Name, this.bold, Ink, 54, y + 9, 190);
            Words.Write(page, this.unit, this.rows[i].Detail, this.text, SoftInk, 54, y + 24, 192);
        }
    }

    private void DrawRare(Graphics page)
    {
        string[] about =
        [
            "Is everything ready?", this.address == "" ? "This PC has no network" : "This PC's address: " + (this.IsShowing ? this.address : "hidden"),
            "Login and devices", "If the streaming stops working", this.shortcut.Visible ? "An icon for FarmLink" : "FarmLink is on your desktop", "Take FarmLink off this PC",
        ];
        for (int i = 0; i < about.Length; i++)
        {
            if (i > 0)
                this.DrawLine(page, RareTop - 4 + i * RareHeight);
            Words.Write(page, this.unit, about[i], this.text, Ink, 20, RareTop + 5 + i * RareHeight, 230);
        }
        this.DrawLine(page, RareTop - 4 + about.Length * RareHeight);
    }

    private void DrawSlot(Graphics page, int number, int x, int y, bool isReady)
    {
        Bitmap picture = this.pictures[RowPictures[number]];
        this.Stretch(page, "slot", 1, x, y, 22, 22);
        this.Draw(page, RowPictures[number], x + 11 - picture.Width / 2, y + 11 - picture.Height / 2);
        if (isReady)
            this.Draw(page, "tick", x + 15, y + 13);
    }

    private void DrawLine(Graphics page, int y)
    {
        this.Fill(page, "#d68f54", 14, y - 1, PageWidth - 28, 1);
        this.Fill(page, "#ffe0a0", 14, y, PageWidth - 28, 1);
    }

    /// <summary>Draw a frame of any size: its corners stay as they are, the rest gets longer.</summary>
    private void Stretch(Graphics page, string name, int edge, int x, int y, int width, int height)
    {
        Bitmap frame = this.pictures[name];
        int[] from = [0, edge, frame.Width - edge, frame.Width], across = [x, x + edge, x + width - edge, x + width], down = [y, y + edge, y + height - edge, y + height];
        for (int row = 0; row < 3; row++)
            for (int column = 0; column < 3; column++)
                page.DrawImage(frame,
                    Rectangle.FromLTRB(across[column] * this.unit, down[row] * this.unit, across[column + 1] * this.unit, down[row + 1] * this.unit),
                    Rectangle.FromLTRB(from[column], from[row], from[column + 1], from[row + 1]), GraphicsUnit.Pixel);
    }

    private void Fill(Graphics page, string color, int x, int y, int width, int height)
    {
        using SolidBrush brush = new(ColorTranslator.FromHtml(color));
        page.FillRectangle(brush, x * this.unit, y * this.unit, width * this.unit, height * this.unit);
    }

    private void Draw(Graphics page, string name, int x, int y) =>
        page.DrawImage(this.pictures[name], new Rectangle(x * this.unit, y * this.unit, this.pictures[name].Width * this.unit, this.pictures[name].Height * this.unit));
}

/// <summary>A button that looks like a wooden sign. It's a normal Windows button for the keyboard and for screen readers.</summary>
internal sealed class WoodButton : Button
{
    private readonly int unit;
    private bool isHovered, isPressed;

    public WoodButton(int unit)
    {
        this.unit = unit;
        this.SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);
        this.Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { this.isHovered = true; base.OnMouseEnter(e); this.Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { this.isHovered = false; base.OnMouseLeave(e); this.Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { this.isPressed = true; base.OnMouseDown(e); this.Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { this.isPressed = false; base.OnMouseUp(e); this.Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics page = e.Graphics;
        page.PixelOffsetMode = PixelOffsetMode.Half;
        page.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
        Frame(page, this.unit, 0, 0, this.Width / this.unit, this.Height / this.unit, !this.Enabled ? "#d9a877" : this.isPressed ? "#e89a4a" : this.isHovered || this.Focused ? "#ffe9b0" : "#ffc576");
        using StringFormat centered = new(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center };
        using SolidBrush ink = new(ColorTranslator.FromHtml(this.Enabled ? "#3b1a2c" : "#7d5a44"));
        page.DrawString(this.Text, this.Font, ink, this.Width / 2f, (this.Height - (int)this.Font.Size) / 2 / this.unit * this.unit + (this.isPressed ? this.unit : 0), centered);
    }

    /// <summary>The wooden frame around everything: dark, orange, bright and dark lines, and paper inside.</summary>
    public static void Frame(Graphics page, int unit, int x, int y, int width, int height, string paper = "#fdbc6e")
    {
        string[] lines = ["#5b2b2a", "#dc7b05", "#fa9305", "#b14e05", paper];
        for (int i = 0; i < lines.Length; i++)
        {
            using SolidBrush brush = new(ColorTranslator.FromHtml(lines[i]));
            page.FillRectangle(brush, (x + i) * unit, (y + i) * unit, (width - 2 * i) * unit, (height - 2 * i) * unit);
        }
    }
}

/// <summary>A tick box on a small wooden sign. It's a normal Windows tick box for the keyboard and for screen readers.</summary>
internal sealed class WoodCheck : CheckBox
{
    private readonly int unit;

    public WoodCheck(int unit)
    {
        this.unit = unit;
        this.SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);
        this.Cursor = Cursors.Hand;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics page = e.Graphics;
        page.PixelOffsetMode = PixelOffsetMode.Half;
        page.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
        void Fill(string color, int x, int y, int width, int height)
        {
            using SolidBrush brush = new(ColorTranslator.FromHtml(color));
            page.FillRectangle(brush, x * this.unit, y * this.unit, width * this.unit, height * this.unit);
        }
        int width = this.Width / this.unit, height = this.Height / this.unit;
        Fill("#8a5a3c", 0, 0, width, height);
        Fill(this.Focused ? "#ffd257" : "#ffeecb", 1, 1, width - 2, height - 2);
        Fill("#853605", 4, 3, 11, 11);
        Fill(this.Checked ? "#c9ee5f" : "#ffffff", 5, 4, 9, 9);
        for (int i = 0; this.Checked && i < 7; i++)
            Fill("#1b6b38", 6 + i, 3 + (i < 2 ? 5 + i : 8 - i), 1, 3);
        using SolidBrush ink = new(ColorTranslator.FromHtml("#3b1a2c"));
        page.DrawString(this.Text, this.Font, ink, 20 * this.unit, 4 * this.unit, StringFormat.GenericTypographic);
    }
}
