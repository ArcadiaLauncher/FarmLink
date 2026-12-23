using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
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
    private const string OneWindow = @"Local\FarmLink.App", Later = "Comes after the step above.", Title = "FarmLink", ShortcutName = "FarmLink.lnk";
    private const int PagePort = 47990, WideColumn = 344, RowTop = 88, RowHeight = 31, Rows = 5;
    private static readonly TimeSpan PageLimit = TimeSpan.FromSeconds(60);

    private readonly int unit;
    private readonly Dictionary<string, Bitmap> pictures = new[] { "logo", "hills", "hills-far", "cloud1", "cloud2" }.ToDictionary(name => name, name => Resources.Picture(name + ".png"));
    private readonly Font text;
    private readonly WoodButton[] rowButtons = new WoodButton[Rows];
    private readonly WoodButton play, page, help, shortcut;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 2000 };
    private Row[] rows = [];
    private string busy = "", address = "";
    private bool isLooking;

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
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);

    public static void Run()
    {
        using Mutex only = new(true, OneWindow, out bool isFirst);
        if (!isFirst)
        {
            IntPtr open = FindWindow(null, Title);
            ShowWindow(open, 9); // SW_RESTORE
            SetForegroundWindow(open);
            return;
        }
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.Run(new App());
    }

    private App()
    {
        using (Graphics screen = Graphics.FromHwnd(IntPtr.Zero))
            this.unit = Math.Max(2, (int)Math.Round(2 * screen.DpiX / 96));
        while (this.unit > 1 && 306 * this.unit > Screen.PrimaryScreen.WorkingArea.Height - 40)
            this.unit--;
        this.text = Resources.PixelFont(10 * this.unit);

        this.Text = Title;
        using (Stream icon = Resources.Open("FarmLink.ico"))
            this.Icon = new Icon(icon);
        this.FormBorderStyle = FormBorderStyle.FixedSingle;
        this.MaximizeBox = false;
        this.StartPosition = FormStartPosition.CenterScreen;
        this.AutoScaleMode = AutoScaleMode.None;
        this.DoubleBuffered = true;
        this.ClientSize = new Size(this.unit * 368, this.unit * 306);

        this.play = this.AddButton("Play", 134, 268, 100, 26, this.Play);
        for (int i = 0; i < Rows; i++)
        {
            int number = i;
            this.rowButtons[i] = this.AddButton("", 268, RowTop + 6 + i * RowHeight, 76, 19, () => this.rows[number].Click?.Invoke());
            this.rowButtons[i].Visible = false;
        }
        this.page = this.AddButton("Stream page", 12, 272, 76, 19, () => this.OpenPage(SettingsPage));
        this.shortcut = this.AddButton("Add to desktop", 242, 272, 76, 19, AddShortcut);
        this.help = this.AddButton("Help", 322, 272, 34, 19, () => Open(Guide));
        this.ActiveControl = this.play;

        this.timer.Tick += (_, _) => this.Look();
        this.Activated += (_, _) => this.Look();
        this.Shown += (_, _) => this.Look();
        this.timer.Start();
    }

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
        if (this.isLooking || this.WindowState == FormWindowState.Minimized)
            return;
        this.isLooking = true;
        try
        {
            string screen = Screen.AllScreens.Length > 1 ? "Your friend's game will fill it." : "";
            (Row[] found, string home) = await Task.Run(() => (this.Check(screen), HomeAddress()));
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
            this.shortcut.Visible = !File.Exists(ShortcutPath);
            this.AccessibleDescription = string.Join(" ", found.Select(row => $"{row.Name}: {(row.IsReady ? "ready" : "not ready")}. {row.Detail}"));
            this.Invalidate();
        }
        finally { this.isLooking = false; }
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

    /// <summary>This PC's address inside the house, which Moonlight asks for if it doesn't find the PC by itself.</summary>
    private static string HomeAddress() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(network => network.OperationalStatus == OperationalStatus.Up)
        .Select(network => network.GetIPProperties())
        .Where(network => network.GatewayAddresses.Any(gateway => gateway.Address.AddressFamily == AddressFamily.InterNetwork))
        .SelectMany(network => network.UnicastAddresses)
        .FirstOrDefault(unicast => unicast.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString() ?? "";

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

    private static string ShortcutPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ShortcutName);

    public static void AddShortcut()
    {
        Type type = Type.GetTypeFromProgID("WScript.Shell");
        object shell = Activator.CreateInstance(type);
        object link = type.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, [ShortcutPath]);
        void Set(string name, string value) => link.GetType().InvokeMember(name, System.Reflection.BindingFlags.SetProperty, null, link, [value]);
        Set("TargetPath", Application.ExecutablePath);
        Set("WorkingDirectory", AppDomain.CurrentDomain.BaseDirectory);
        Set("Description", "Play Stardew Valley with a friend on Xbox");
        link.GetType().InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, link, null);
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
        int width = this.ClientSize.Width / this.unit;

        string[] sky = ["#2f6da3", "#4b93c4", "#74b8dc", "#a5d8ea", "#d5eeee"];
        for (int i = 0; i < sky.Length; i++)
            this.Fill(page, sky[i], 0, i * 15, width, 16);
        this.Draw(page, "cloud1", 18, 8);
        this.Draw(page, "cloud2", 304, 20);
        for (int x = 0; x < width; x += 256)
        {
            this.Draw(page, "hills-far", x, 22);
            this.Draw(page, "hills", x - 90, 50);
        }
        this.Fill(page, "#3f8f52", 0, 100, width, 206);
        this.Draw(page, "logo", (width - this.pictures["logo"].Width) / 2, 22);

        WoodButton.Frame(page, this.unit, 6, RowTop - 9, width - 12, Rows * RowHeight + 13);
        for (int i = 0; i < this.rows.Length; i++)
        {
            Row row = this.rows[i];
            int y = RowTop + i * RowHeight;
            if (i > 0)
            {
                this.Fill(page, "#d68f54", 14, y - 1, WideColumn - 4, 1);
                this.Fill(page, "#ffe0a0", 14, y, WideColumn - 4, 1);
            }
            this.Mark(page, row.IsReady, 18, y + 9);
            this.Write(page, row.Name, "#3b1a2c", 38, y + 6);
            this.Write(page, row.Detail, row.IsReady || row.Detail == Later ? "#6b3a28" : "#9c1f2e", 38, y + 18);
        }

        bool friendPlays = EventWaitHandle.TryOpenExisting(Cover.FriendPlays, out EventWaitHandle plays);
        plays?.Dispose();
        string status = this.busy != "" ? this.busy : friendPlays ? "Your friend is here!" : this.address != "" ? "This PC's address at home: " + this.address : "";
        using StringFormat centered = new(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center };
        using SolidBrush light = new(Color.White);
        page.DrawString(status, this.text, light, this.ClientSize.Width / 2f, 253 * this.unit, centered);
    }

    /// <summary>A leaf-green tick or an empty box.</summary>
    private void Mark(Graphics page, bool isReady, int x, int y)
    {
        this.Fill(page, "#853605", x, y, 13, 13);
        this.Fill(page, isReady ? "#c9ee5f" : "#ffe9b0", x + 1, y + 1, 11, 11);
        for (int i = 0; isReady && i < 7; i++)
            this.Fill(page, "#1b6b38", x + 3 + i, y + (i < 2 ? 6 + i : 9 - i + 1), 1, 2);
    }

    private void Fill(Graphics page, string color, int x, int y, int width, int height)
    {
        using SolidBrush brush = new(ColorTranslator.FromHtml(color));
        page.FillRectangle(brush, x * this.unit, y * this.unit, width * this.unit, height * this.unit);
    }

    private void Draw(Graphics page, string name, int x, int y) =>
        page.DrawImage(this.pictures[name], new Rectangle(x * this.unit, y * this.unit, this.pictures[name].Width * this.unit, this.pictures[name].Height * this.unit));

    private void Write(Graphics page, string words, string color, int x, int y)
    {
        using SolidBrush brush = new(ColorTranslator.FromHtml(color));
        page.DrawString(words, this.text, brush, x * this.unit, y * this.unit, StringFormat.GenericTypographic);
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
        page.DrawString(this.Text, this.Font, ink, this.Width / 2f, (this.Height / this.unit - 9) / 2 * this.unit + (this.isPressed ? this.unit : 0), centered);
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
