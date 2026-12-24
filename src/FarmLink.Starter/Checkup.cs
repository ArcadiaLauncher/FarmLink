using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FarmLink.Starter;

/// <summary>Looks at everything that playing together needs, and says in plain words what to do about the rest.</summary>
internal static class Checkup
{
    public enum Result { Fine, Hint, Problem }

    public sealed class Finding(string name, Result result, string text)
    {
        public readonly string Name = name, Text = text;
        public readonly Result Result = result;
    }

    /// <summary>Look at everything. Takes a moment, so not on the window's thread. No text has an address or a name in it.</summary>
    public static Finding[] Run(bool hasScreen) => [Game(), FriendScreen(hasScreen), Stream(), Picture(), Controller(), Sound(), Network(), OtherHouse()];

    private static Finding Fine(string name, string text) => new(name, Result.Fine, text);
    private static Finding Hint(string name, string text) => new(name, Result.Hint, text);
    private static Finding Problem(string name, string text) => new(name, Result.Problem, text);

    private static Finding Game()
    {
        const string Name = "The game";
        string mod = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "FarmLink.dll");
        if (!File.Exists(Program.GamePath))
            return Problem(Name, "SMAPI is missing. Click \"Set up again\" at \"More\".");
        if (!File.Exists(mod))
            return Problem(Name, "The mod is missing. Get FarmLink again from the website.");
        if (!StreamSetup.IsTest && AssemblyName.GetAssemblyName(mod).Version != Assembly.GetExecutingAssembly().GetName().Version)
            return Problem(Name, "The mod has another version than this window. Get FarmLink again from the website.");
        return Fine(Name, "SMAPI and the mod are there.");
    }

    private static Finding FriendScreen(bool hasScreen)
    {
        const string Name = "Your friend's screen";
        if (!hasScreen)
            return Problem(Name, "Windows sees only one screen. Switch the second one on, or connect a TV.");
        return StreamSetup.KnowsFriendScreen == false ? Problem(Name, "The streaming looks for another monitor. Click \"Set up again\" at \"More\".") : Fine(Name, "The second screen is on.");
    }

    private static Finding Stream()
    {
        const string Name = "The streaming";
        return !StreamSetup.HasSunshine ? Problem(Name, "Sunshine is missing. Click \"Install\" in FarmLink.")
            : !StreamSetup.IsRunning ? Problem(Name, "Sunshine isn't running. Click \"Set up again\" at \"More\", or restart the PC.")
            : !StreamSetup.IsDone ? Problem(Name, "Sunshine has other settings. Click \"Set up again\" at \"More\".")
            : !StreamSetup.HasLogin ? Problem(Name, "Sunshine has no login yet. Click \"Set up\" in FarmLink.")
            : Fine(Name, "Sunshine runs with FarmLink's settings.");
    }

    private static Finding Picture() => StreamSetup.Encoder switch
    {
        "software" => Hint("The picture", "The processor makes the video, which is slow. Update the graphics card's driver."),
        "" => Hint("The picture", "Known after the first stream."),
        _ => Fine("The picture", "The graphics card makes the video."),
    };

    private static Finding Controller() => StreamSetup.HasControllers ? Fine("The controller", "ViGEmBus is there.") : Problem("The controller", "ViGEmBus is missing. Click \"Install\" in FarmLink.");

    private static Finding Sound() => HostSound.Exists(StreamSetup.SteamSpeakers) ? Fine("The sound", "Your friend's game has a sound output of its own.")
        : Hint("The sound", "Comes with the first stream. After it, click \"Set up again\" at \"More\".");

    private static Finding Network()
    {
        const string Name = "The network";
        NetworkInterface[] used = NetworkInterface.GetAllNetworkInterfaces().Where(network => network.OperationalStatus == OperationalStatus.Up && network.NetworkInterfaceType != NetworkInterfaceType.Loopback).ToArray();
        NetworkInterface? main = used.FirstOrDefault(network => network.GetIPProperties().GatewayAddresses.Any(gateway => gateway.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork));
        if (main == null)
            return Problem(Name, "This PC has no internet.");
        if (used.Any(IsVpn))
            return Hint(Name, "A VPN is on. If your friend can't connect, turn it off.");
        return main.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? Hint(Name, "This PC uses Wi-Fi. A cable makes the stream smoother.") : Fine(Name, "This PC is connected with a cable.");
    }

    private static bool IsVpn(NetworkInterface network) => network.NetworkInterfaceType == NetworkInterfaceType.Ppp
        || new[] { "VPN", "WireGuard", "Wintun", "TAP-Windows", "ZeroTier" }.Any(word => network.Description.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0);

    private static Finding OtherHouse()
    {
        const string Name = "Another house";
        if (!Outside.IsOn)
            return Hint(Name, "Off. Only friends in your home can play.");
        if (Mailbox.HasLink && Mailbox.HasProblem)
            return Problem(Name, "Your friend's page can't be updated right now. FarmLink tries again by itself.");
        string phone = !PhonePlay.IsAdded || !Tunnel.IsAdded ? "" : Tunnel.Address != "" ? "Phones can join" : "The way for phones is still opening";
        if (Outside.IsOpenForXbox)
            return Fine(Name, phone == "" ? "An Xbox can join." : phone + ", and so can an Xbox.");
        return Outside.RouterHelps ? Hint(Name, "The way is still opening. Check again in a moment.")
            : Hint(Name, (phone == "" ? "" : phone + ". ") + "An Xbox needs more steps: \"Invite\", then \"Show me how\".");
    }
}

/// <summary>Shows what <see cref="Checkup"/> found.</summary>
internal sealed class CheckWindow : WoodWindow
{
    private const int PageWidth = 372, RowHeight = 31, Start = 34, PageHeight = Start + 8 * RowHeight + 36;
    private readonly Bitmap tick = Resources.Picture("tick.png");
    private readonly WoodButton copy, again;
    private Checkup.Finding[] found = [];

    public CheckWindow(int unit) : base(unit, "Check everything", PageWidth, PageHeight)
    {
        this.again = this.AddButton("Check again", 14, PageHeight - 31, 92, this.Look);
        this.copy = this.AddButton("Copy for help", 112, PageHeight - 31, 104, () => Clipboard.SetDataObject(
            $"FarmLink {Updater.Current}\r\n" + string.Join("\r\n", this.found.Select(one => $"[{one.Result}] {one.Name}: {one.Text}")), true, 10, 100));
        this.AddDone(PageWidth - 98, PageHeight - 31, 84);
        this.Look();
    }

    private async void Look()
    {
        this.found = [];
        this.again.Enabled = this.copy.Enabled = false;
        this.Invalidate();
        bool hasScreen = ExtraScreen.HasSecond;
        Checkup.Finding[] now = await Task.Run(() => Checkup.Run(hasScreen));
        if (this.IsDisposed)
            return;
        this.found = now;
        this.again.Enabled = this.copy.Enabled = true;
        this.AccessibleDescription = string.Join(" ", now.Select(one => $"{one.Name}: {one.Text}"));
        this.Invalidate();
    }

    protected override void Draw(Graphics page)
    {
        int problems = this.found.Count(one => one.Result == Checkup.Result.Problem);
        this.Write(page, this.found.Length == 0 ? "Looking..." : problems == 0 ? "Everything is ready!" : problems == 1 ? "One thing needs your help." : $"{problems} things need your help.", 16, 14, isBold: true);
        for (int i = 0; i < this.found.Length; i++)
        {
            int y = Start + i * RowHeight;
            using (SolidBrush dark = new(ColorTranslator.FromHtml("#d68f54")), light = new(ColorTranslator.FromHtml("#ffe0a0")))
            {
                page.FillRectangle(dark, 10 * this.Unit, (y - 2) * this.Unit, (PageWidth - 20) * this.Unit, this.Unit);
                page.FillRectangle(light, 10 * this.Unit, (y - 1) * this.Unit, (PageWidth - 20) * this.Unit, this.Unit);
            }
            Checkup.Finding one = this.found[i];
            if (one.Result == Checkup.Result.Fine)
                page.DrawImage(this.tick, new Rectangle(16 * this.Unit, (y + 3) * this.Unit, this.tick.Width * this.Unit, this.tick.Height * this.Unit));
            else
                this.Write(page, one.Result == Checkup.Result.Problem ? "!" : "i", 20, y + 2, isBold: true, isRed: one.Result == Checkup.Result.Problem);
            this.Write(page, one.Name, 34, y + 2, isBold: true, isRed: one.Result == Checkup.Result.Problem);
            Words.Write(page, this.Unit, one.Text, this.Letters, "#3b1a2c", 146, y + 2, PageWidth - 146 - 14);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            this.tick.Dispose();
        base.Dispose(disposing);
    }
}
