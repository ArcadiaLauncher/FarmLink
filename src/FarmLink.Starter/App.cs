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
/// <remarks>All sizes are in pixels of the pictures. Each of them is two or more real pixels, depending on the screen's scaling.</remarks>
internal sealed class App : Form
{
    private const string Guide = "https://farmlinkstardew.vercel.app", SettingsPage = "https://localhost:47990", PinPage = SettingsPage + "/pin";
    private const string Later = "Comes after the step above.", OpenAgain = "FarmLink.OpenAgain", AskRemove = "FarmLink.Remove";
    private const int PagePort = 47990, PageWidth = 368, PageHeight = 392, Ground = 124, RowTop = 126, RowHeight = 27, Rows = 7, NoteTop = 321;
    private static readonly string[] Seasons = ["winter", "spring", "summer", "fall"], RowPictures = ["home", "screens", "router", "key", "pad", "phone", "letter"];
    private static readonly int ShownAgain = RegisterWindowMessage(OpenAgain), AskedToRemove = RegisterWindowMessage(AskRemove);
    private static readonly TimeSpan PageLimit = TimeSpan.FromSeconds(60), UpdateLimit = TimeSpan.FromSeconds(6);

    public static readonly string Title = StreamSetup.IsTest ? "FarmLink (test)" : "FarmLink"; // a test leaves the window of the real one alone

    private readonly int unit;
    private readonly Dictionary<string, Bitmap> pictures = new[] { "logo", "slot", "frame", "note", "tick", "farm-lit" }.Concat(RowPictures).Concat(new[] { "farm-", "soil-", "edge-" }.Select(kind => kind + Season)).ToDictionary(name => name, name => Resources.Picture(name + ".png"));
    private readonly Font text, bold;
    private readonly WoodCheck starts;
    private readonly WoodButton[] rowButtons = new WoodButton[Rows];
    private readonly WoodButton play, page, site, help, shortcut, show;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 2000 };
    private Row[] rows = [];
    private string busy = "", address = "";
    private bool isLooking, isRemoving, wasJustOpened = true, hasLooked, isUpdating, isReplacing, hasInvited, updateFailed;
    private string news = ""; // about updates
    private DateTime newsUntil;
    private DateTime hideAt; // until then, the address is on the screen

    /// <summary>One thing that has to be ready.</summary>
    private sealed class Row(string name, string detail, bool isReady, string button = "", Action? click = null, bool isExtra = false)
    {
        public readonly string Name = name, Detail = detail, Button = button;
        public readonly bool IsReady = isReady, IsExtra = isExtra; // nobody has to have an extra
        public readonly Action? Click = click;
    }

    [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string? kind, string title);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, int message, IntPtr a, IntPtr b);

    private static string Season => Seasons[DateTime.Now.Month % 12 / 3];

    /// <summary>Open the window, or only the question whether FarmLink should be removed.</summary>
    public static void Run(bool remove, string[] args)
    {
        bool isUpdated = !remove && Updater.Finish(args);
        using Mutex only = new(true, @"Local\" + Title, out bool isFirst);
        if (!isFirst)
        {
            IntPtr open = FindWindow(null, Title);
            ShowWindow(open, 9); // SW_RESTORE
            SetForegroundWindow(open);
            PostMessage(open, remove ? AskedToRemove : ShownAgain, IntPtr.Zero, IntPtr.Zero);
            return;
        }
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.Run(remove ? new RemoveWindow(ChooseUnit()) { ShowInTaskbar = true, StartPosition = FormStartPosition.CenterScreen } : new App(isUpdated, args));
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
        this.wasJustOpened = !args.Contains(Updater.QuietSwitch);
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

        this.play = this.AddButton("Play", 124, 339, 120, 27, this.Play);
        this.play.Font = Resources.PixelFont(20 * this.unit, FontStyle.Bold);
        for (int i = 0; i < Rows; i++)
        {
            int number = i;
            this.rowButtons[i] = this.AddButton("", 272, RowTop + 4 + i * RowHeight, 78, 19, () => this.rows[number].Click?.Invoke());
            this.rowButtons[i].Visible = false;
        }
        this.page = this.AddButton("Stream page", 8, 343, 80, 19, () => this.OpenPage(SettingsPage));
        this.shortcut = this.AddButton("Add to desktop", 8, 367, 80, 19, () => Shortcuts.Add(Shortcuts.Desktop));
        this.site = this.AddButton("Website", 280, 343, 80, 19, () => Open(Guide));
        this.help = this.AddButton("Help", 280, 367, 33, 19, () => Open(Guide + "/#help"));
        this.AddButton("Remove", 316, 367, 44, 19, this.Remove).AccessibleName = "Remove FarmLink from this PC";
        this.show = this.AddButton("Show", 243, NoteTop + 1, 48, 14, this.ShowAddress);
        this.show.Visible = false;
        this.starts = new(this.unit) { Text = "Open the game with FarmLink", Font = this.text, Checked = !File.Exists(StaysClosed), Bounds = new(96 * this.unit, 370 * this.unit, 176 * this.unit, 17 * this.unit) };
        this.starts.CheckedChanged += (_, _) =>
        {
            if (this.starts.Checked)
                File.Delete(StaysClosed);
            else
                File.WriteAllText(StaysClosed, "While this file is here, FarmLink doesn't open the game by itself.");
        };
        this.Controls.Add(this.starts);
        this.ActiveControl = this.play;

        this.timer.Tick += async (_, _) =>
        {
            this.Look();
            if (!this.wasJustOpened) // else it's done before the game opens
                await this.KeepUpToDate();
        };
        this.Activated += (_, _) => this.Look();
        this.Shown += (_, _) => this.Look();
        this.timer.Start();
        Outside.Start();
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
        if (m.Msg == ShownAgain)
        {
            this.wasJustOpened = true;
            this.Look();
        }
        if (m.Msg == AskedToRemove)
            this.BeginInvoke((Action)this.Remove);
        base.WndProc(ref m);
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
        if (this.isLooking || this.isRemoving || (this.hasLooked && this.WindowState == FormWindowState.Minimized))
            return;
        this.isLooking = this.hasLooked = true;
        try
        {
            string screen = Screen.AllScreens.Length > 1 ? "Your friend's game will fill it." : "";
            (Row[] found, string home) = await Task.Run(() =>
            {
                string here = Router.Network().Home;
                Row[] steps = this.Check(screen);
                return (steps.Append(this.CheckPhone(here)).Append(this.CheckOutside(steps[3].IsReady)).ToArray(), here);
            });
            if (this.IsDisposed)
                return;
            this.rows = found;
            this.address = home;
            for (int i = 0; i < Rows; i++)
            {
                this.rowButtons[i].Text = found[i].Button;
                this.rowButtons[i].AccessibleName = $"{found[i].Button}: {found[i].Name}";
                this.rowButtons[i].Visible = found[i].Button != "";
                this.rowButtons[i].Enabled = this.busy == "";
            }
            this.play.Enabled = found[0].IsReady && this.busy == "";
            this.page.Enabled = StreamSetup.IsInstalled;
            if (this.IsShowing && DateTime.UtcNow > this.hideAt)
            {
                this.hideAt = default;
                Screenshots.Allow(this);
            }
            this.show.Visible = this.busy == "" && !FriendPlays && home != "" && !this.IsShowing && !this.HasNews;
            this.shortcut.Visible = !File.Exists(Shortcuts.Desktop);
            this.AccessibleDescription = string.Join(" ", found.Select(row => $"{row.Name}: {(row.IsReady ? "ready" : "not ready")}. {row.Detail}"));
            this.Invalidate();
            if (this.wasJustOpened && this.busy == "")
            {
                Task update = this.KeepUpToDate();
                await Task.WhenAny(update, Task.Delay(UpdateLimit)); // a slow network doesn't keep the farm closed
                if (this.isReplacing)
                    await update; // but once the files change, it's a matter of a moment
                if (this.IsDisposed)
                    return;
                bool isReady = found[0].IsReady && found[2].IsReady; // while the streaming isn't set up, the game would only be in the way
                bool opens = this.starts.Checked && isReady && !await Task.Run(() => Program.IsHostPlaying);
                if (this.isReplacing)
                    await update;
                if (this.IsDisposed)
                    return;
                this.wasJustOpened = false; // from here on, a new version doesn't open the game again
                if (opens)
                    this.Play();
            }
        }
        finally { this.isLooking = false; }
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
                Updater.OpenNew(new[] { isFirst ? "" : Updater.QuietSwitch, isFirst || ActiveForm == this ? "" : Updater.MinimizedSwitch }.Where(part => part != "").ToArray());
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

    private Row[] Check(string screen)
    {
        bool hasGame = File.Exists(Program.GamePath), installed = StreamSetup.IsInstalled, running = installed && StreamSetup.IsRunning, done = running && StreamSetup.IsDone;
        bool login = done && StreamSetup.HasLogin;
        string[] devices = login ? StreamSetup.Devices : [];
        return
        [
            hasGame ? new("Stardew Valley and SMAPI", "Found.", true) : new("Stardew Valley and SMAPI", "Put this folder into the game's Mods folder.", false, "Show me how", () => Open(Guide + "/#pc")),
            screen != "" ? new("Second monitor", screen, true) : new("Second monitor", "Connect one and switch it on.", false),
            !installed ? new("Streaming", "Install Sunshine and ViGEmBus first.", false, "Show me how", () => Open(Guide + "/#pc"))
                : done ? new("Streaming", "Set up.", true, "Set up again", this.SetUp)
                : new("Streaming", "One click. Windows asks for permission.", false, "Set up", this.SetUp),
            login ? new("Stream login", "Made.", true)
                : done ? new("Stream login", "Choose a name and password on the page.", false, "Open the page", () => this.OpenPage(SettingsPage))
                : new("Stream login", Later, false),
            devices.Length > 0 ? new("Friend's Xbox", "Connected: " + string.Join(", ", devices), true, "Add another", () => this.OpenPage(PinPage))
                : login ? new("Friend's Xbox", "Moonlight on the Xbox shows a PIN.", false, "Type the PIN", () => this.OpenPage(PinPage))
                : new("Friend's Xbox", Later, false),
        ];
    }

    /// <summary>Playing in a phone's browser. Once it's set up, it runs as long as this window is open.</summary>
    private Row CheckPhone(string home)
    {
        const string Name = "Play on a phone";
        if (!PhonePlay.IsAdded)
            return PhonePlay.FindZip() is { } zip ? new(Name, "Downloaded. One more click.", false, "Add it", () => this.AddPhone(zip), isExtra: true)
                : new(Name, "Extra: touch controls in its browser.", false, "Get it", this.GetPhone, isExtra: true);
        if (!PhonePlay.IsAllowed)
            return new(Name, "One click. Windows asks for permission.", false, "Allow", () => this.Wait("Asking Windows...", this.AllowPhone), isExtra: true);
        try { PhonePlay.Start(FriendPlays); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception) { return new(Name, "It didn't start.", false, "Why?", () => this.Say(ex.Message), isExtra: true); }
        return new(Name, home == "" ? "This PC has no network." : "Ready for phones in your home.", home != "", "Show code", () =>
        {
            using PhoneWindow window = new(this.unit, $"http://{home}:{PhonePlay.Port}{PhoneDoor.LinkEnd}", () => this.OpenPage(PinPage));
            window.ShowDialog(this);
        }, isExtra: true);
    }

    /// <summary>Playing from another house. The router is only mentioned if it doesn't open the way by itself.</summary>
    private Row CheckOutside(bool isReady)
    {
        const string Name = "Friend in another house";
        if (!isReady)
            return new(Name, Later, false, isExtra: true);
        if (!Outside.IsKnown)
            return new(Name, "One moment...", false, isExtra: true);
        if (!Outside.IsOn)
            return new(Name, "Extra: one click, then send an invite.", false, "Turn on", this.TurnOnOutside, isExtra: true);
        return new(Name, "On, as long as FarmLink is open.", true, "Invite", () =>
        {
            this.hasInvited = true;
            using InviteWindow window = new(this.unit, () => this.OpenPage(PinPage), () => Open(Guide + "/#far"));
            window.ShowDialog(this);
        }, isExtra: true);
    }

    // ----- what the buttons do

    private void Play() => this.Wait("Opening your farm...", async () =>
    {
        using Process starter = Process.Start(new ProcessStartInfo(Application.ExecutablePath, "host") { UseShellExecute = false })!;
        await Task.Run(() => starter.WaitForExit()); // it shows its own message if something goes wrong
    });

    private void SetUp()
    {
        if (StreamSetup.HasOtherSettings && MessageBox.Show(this, "Sunshine gets new settings for Stardew Valley, and other games disappear from its list.\n\nA copy of the old settings stays in Sunshine's config folder, with names that end in .before-farmlink.",
                Title, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK)
            return;
        this.Wait("Setting up. This takes about a minute...", async () =>
        {
            Program.SetModSetting("FriendSoundOutput", HostSound.Exists(StreamSetup.SteamSpeakers) ? StreamSetup.SteamSpeakers : "");
            int result;
            try
            {
                using Process setup = Process.Start(new ProcessStartInfo(Application.ExecutablePath, "setup") { UseShellExecute = true, Verb = "runas" })!;
                result = await Task.Run(() => { setup.WaitForExit(); return setup.ExitCode; });
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return; } // the user clicked No
            if (result != 0)
                this.Say("The setup didn't work.\n\n" + StreamSetup.LastNote);
        });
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
        if (MessageBox.Show(this, "Your friend can then play from their own home. While FarmLink is open, the internet can reach the friend's game on this PC. Closing FarmLink ends that.\n\nNobody gets in without an invite from you: a new Xbox or phone also needs a PIN that you type here.\n\nIf you share the internet with your family, ask first.",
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
        if (MessageBox.Show(this, "Your browser downloads Moonlight Web (15 MB). It's a free program by other people that sends the game to a phone's browser. FarmLink adds the touch controls.\n\nWhen the download is done, come back here and click \"Add it\".",
                Title, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) == DialogResult.OK)
            Open(PhonePlay.Download);
    }

    private void AddPhone(string zip) => this.Wait("Adding it. Windows asks for permission...", async () =>
    {
        await Task.Run(() => PhonePlay.Add(zip));
        Outside.PhoneWasAdded();
        await this.AllowPhone();
    });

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
        this.timer.Stop();
        this.Hide();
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
                this.Say("The streaming program doesn't answer. Click \"Set up again\", or restart the PC.");
                return;
            }
            if (!StreamSetup.HasLogin || !File.Exists(SeenWarning))
            {
                MessageBox.Show(this, "Your browser will show a warning first, such as \"Privacy error\". That's normal here: the page is on your own PC, and nobody on the internet has checked it.\n\nClick \"Advanced\" (or \"Help me understand\"), then the link that ends with \"localhost (unsafe)\"."
                    + (StreamSetup.HasLogin ? "" : "\n\nThen choose a user name and a password, and write them down."), Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                if (StreamSetup.HasLogin)
                    File.WriteAllText(SeenWarning, "");
            }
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

        this.Stretch(page, "frame", 7, 6, RowTop - 9, PageWidth - 12, Rows * RowHeight + 17);
        int next = Array.FindIndex(this.rows, row => !row.IsReady && !row.IsExtra);
        for (int i = 0; i < this.rows.Length; i++)
        {
            Row row = this.rows[i];
            int y = RowTop + i * RowHeight;
            if (i > 0)
            {
                this.Fill(page, "#d68f54", 14, y - 1, PageWidth - 28, 1);
                this.Fill(page, "#ffe0a0", 14, y, PageWidth - 28, 1);
            }
            Bitmap picture = this.pictures[RowPictures[i]];
            this.Stretch(page, "slot", 1, 17, y + 2, 22, 22);
            this.Draw(page, RowPictures[i], 28 - picture.Width / 2, y + 13 - picture.Height / 2);
            if (row.IsReady)
                this.Draw(page, "tick", 32, y + 15);
            else if (i == next)
                this.Bang(page, 34, y);
            this.Write(page, row.Name, this.bold, "#3b1a2c", 50, y + 4);
            this.Write(page, row.Detail, this.text, row.IsReady || row.IsExtra || row.Detail == Later ? "#6b3a28" : "#9c1f2e", 50, y + 15);
        }

        string status = this.busy != "" ? this.busy : FriendPlays ? "Your friend is here!" : this.HasNews ? this.news : this.address == "" ? "" : this.IsShowing ? "This PC's address: " + this.address : "This PC's address: hidden";
        if (status == "")
            return;
        this.Stretch(page, "note", 4, 74, NoteTop, PageWidth - 148, 16);
        using StringFormat centered = new(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center };
        using SolidBrush ink = new(ColorTranslator.FromHtml("#3b1a2c"));
        page.DrawString(status, this.text, ink, (this.ClientSize.Width - (this.show.Visible ? 50 * this.unit : 0)) / 2f, (NoteTop + 3) * this.unit, centered);
    }

    /// <summary>The golden sign with an exclamation mark: this comes next.</summary>
    private void Bang(Graphics page, int x, int y)
    {
        this.Fill(page, "#5b2b2a", x, y + 1, 9, 12);
        this.Fill(page, "#dc7b05", x + 1, y + 2, 7, 10);
        this.Fill(page, "#ffd257", x + 2, y + 3, 5, 8);
        this.Fill(page, "#a3121f", x + 4, y + 4, 1, 4);
        this.Fill(page, "#a3121f", x + 4, y + 9, 1, 1);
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

    private void Write(Graphics page, string words, Font font, string color, int x, int y)
    {
        using SolidBrush brush = new(ColorTranslator.FromHtml(color));
        page.DrawString(words, font, brush, x * this.unit, y * this.unit, StringFormat.GenericTypographic);
    }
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
