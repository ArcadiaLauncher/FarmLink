using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FarmLink.Starter;

/// <summary>What a friend in another house needs: a link for a phone, or an address for an Xbox. Neither of them is shown, only copied.</summary>
internal sealed class InviteWindow : WoodWindow
{
    private const int PageWidth = 344, PageHeight = 242, RowHeight = 56;

    private readonly WoodButton link, xbox;
    private readonly Timer timer = new() { Interval = 500 };
    private readonly Action showHelp;
    private int percent = -1;
    private (string Phone, string Xbox) says;

    public InviteWindow(int unit, Action typePin, Action showHelp) : base(unit, "Invite a friend", PageWidth, PageHeight)
    {
        this.showHelp = showHelp;
        this.link = this.AddButton("Copy link", 246, 26, 84, this.UseLink);
        this.xbox = this.AddButton("Copy address", 246, 26 + RowHeight, 84, this.UseXbox);
        this.AddButton("Turn off", 14, 206, 72, () =>
        {
            Outside.IsOn = false;
            this.Close();
        });
        this.AddButton("New link", 92, 206, 72, this.RenewLink);
        this.AddButton("Type the PIN", 246, 26 + 2 * RowHeight, 84, typePin);
        this.AddDone(246, 206, 84);
        this.timer.Tick += (_, _) => this.Look();
        this.timer.Start();
        this.Look();
    }

    private static string Link => Tunnel.Address == "" ? "" : Tunnel.Address + PhoneDoor.LinkEnd;

    private void Look()
    {
        bool hasPhone = PhonePlay.IsAdded, isLoading = this.percent >= 0;
        (string Phone, string Xbox) now = (
            !hasPhone ? "First click \"Get it\" at \"On a phone\" in FarmLink."
                : isLoading ? $"Downloading: {this.percent}%"
                : !Tunnel.IsAdded ? "Needs one more free download."
                : Link == "" ? "Making the link. A few seconds..."
                : "Copy the link and send it to your friend. It's new each time you open FarmLink.",
            Outside.IsOpenForXbox ? "Copy the address and send it to your friend, who adds it in Moonlight."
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
        (string Name, string Text)[] rows = [("On a phone", this.says.Phone), ("On an Xbox", this.says.Xbox), ("The first time", "Your friend sees a number and tells it to you. Type it here.")];
        for (int i = 0; i < rows.Length; i++)
        {
            int y = 14 + i * RowHeight;
            using (SolidBrush dark = new(ColorTranslator.FromHtml("#d68f54")), light = new(ColorTranslator.FromHtml("#ffe0a0")))
            {
                page.FillRectangle(dark, 10 * this.Unit, (y + RowHeight - 7) * this.Unit, (PageWidth - 20) * this.Unit, this.Unit);
                page.FillRectangle(light, 10 * this.Unit, (y + RowHeight - 6) * this.Unit, (PageWidth - 20) * this.Unit, this.Unit);
            }
            this.Write(page, rows[i].Name, 16, y, isBold: true);
            Words.Write(page, this.Unit, rows[i].Text, this.Letters, "#3b1a2c", 16, y + 15, 220);
        }
        this.Write(page, "Only for your friend. Streams don't see an address here.", 16, 185);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            this.timer.Dispose();
        base.Dispose(disposing);
    }
}
