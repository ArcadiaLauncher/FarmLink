using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FarmLink.Starter;

/// <summary>What a friend in another house needs: a link for a phone, or an address for an Xbox. Neither of them is shown, only copied.</summary>
internal sealed class InviteWindow : WoodWindow
{
    private const int PageWidth = 344, PageHeight = 206;

    private readonly WoodButton link, xbox;
    private readonly Timer timer = new() { Interval = 500 };
    private readonly Action showHelp;
    private int percent = -1;
    private (string Phone, string Xbox) says;

    public InviteWindow(int unit, Action typePin, Action showHelp) : base(unit, "Invite a friend", PageWidth, PageHeight)
    {
        this.showHelp = showHelp;
        this.link = this.AddButton("Copy link", 246, 28, 84, this.UseLink);
        this.xbox = this.AddButton("Copy address", 246, 88, 84, this.UseXbox);
        this.AddButton("Turn off", 14, 172, 72, () =>
        {
            Outside.IsOn = false;
            this.Close();
        });
        this.AddButton("New link", 92, 172, 72, this.RenewLink);
        this.AddButton("Type the PIN", 170, 172, 84, typePin);
        this.AddDone(260, 172, 70);
        this.timer.Tick += (_, _) => this.Look();
        this.timer.Start();
        this.Look();
    }

    private static string Link => Tunnel.Address == "" ? "" : Tunnel.Address + PhoneDoor.LinkEnd;

    private void Look()
    {
        bool hasPhone = PhonePlay.IsAdded, isLoading = this.percent >= 0;
        (string Phone, string Xbox) now = (
            !hasPhone ? "First add \"Play on a phone\" in the list."
                : isLoading ? $"Downloading: {this.percent}%"
                : !Tunnel.IsAdded ? "Needs one more free download."
                : Link == "" ? "Making the link. A few seconds..."
                : "Send this link. It's new each time you open FarmLink.",
            Outside.IsOpenForXbox ? "In Moonlight, your friend adds this address."
                : Outside.RouterHelps ? "One moment..."
                : "This one needs a few more steps.");
        this.link.Text = hasPhone && !Tunnel.IsAdded ? "Get the link" : "Copy link";
        this.link.Enabled = hasPhone && !isLoading && (!Tunnel.IsAdded || Link != "");
        this.xbox.Text = Outside.IsOpenForXbox || Outside.RouterHelps ? "Copy address" : "Show me how";
        this.xbox.Enabled = Outside.IsOpenForXbox || !Outside.RouterHelps;
        if (now == this.says)
            return;
        this.says = now;
        this.AccessibleDescription = $"On a phone: {now.Phone} On an Xbox: {now.Xbox}";
        this.Invalidate(true);
    }

    private async void UseLink()
    {
        if (Tunnel.IsAdded)
        {
            this.Copy(Link);
            return;
        }
        if (MessageBox.Show(this, $"FarmLink downloads cloudflared ({Tunnel.Size}), a free program by Cloudflare. It makes a link to the phone's page that works everywhere and doesn't contain your address.\n\nThe page then travels through Cloudflare, whose terms apply:\n{Tunnel.Terms}",
                "FarmLink", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK)
            return;
        this.percent = 0;
        try { await Tunnel.Add(done => this.percent = done); }
        catch (Exception ex) when (ex is System.Net.WebException or System.IO.IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            if (!this.IsDisposed)
                MessageBox.Show(this, "The download didn't work.\n\n" + ex.Message, "FarmLink", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        this.percent = -1;
    }

    private void UseXbox()
    {
        if (Outside.IsOpenForXbox)
            this.Copy(Outside.Address);
        else
            this.showHelp();
    }

    private void RenewLink()
    {
        if (MessageBox.Show(this, "Old links stop working, also on phones that used them before. Make a new one?", "FarmLink", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK)
            PhoneDoor.Renew();
    }

    protected override void Draw(Graphics page)
    {
        this.Write(page, "On a phone", 16, 26, isBold: true);
        this.Write(page, this.says.Phone, 16, 40);
        this.Write(page, "On an Xbox", 16, 86, isBold: true);
        this.Write(page, this.says.Xbox, 16, 100);
        this.Write(page, "Only send these to your friend. Your address isn't shown", 16, 134);
        this.Write(page, "here, so this window is safe in streams and screenshots.", 16, 146);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            this.timer.Dispose();
        base.Dispose(disposing);
    }
}
