using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FarmLink.Starter;

/// <summary>The one link for the friend, and whether a phone and an Xbox can get in right now.</summary>
internal sealed class InviteWindow : WoodWindow
{
    private const int PageWidth = 344, PageHeight = 242, RowHeight = 56;

    private readonly WoodButton link, phone, xbox;
    private readonly Timer timer = new() { Interval = 500 };
    private int percent = -1;
    private (string Link, string Phone, string Xbox) says;

    public InviteWindow(int unit, Action showHelp) : base(unit, "Invite a friend", PageWidth, PageHeight)
    {
        this.link = this.AddButton("Copy link", 246, 26, 84, this.UseLink);
        this.phone = this.AddButton("Get it", 246, 26 + RowHeight, 84, this.GetTunnel);
        this.xbox = this.AddButton("Show me how", 246, 26 + 2 * RowHeight, 84, showHelp);
        this.AddButton("Turn off", 14, 206, 72, () =>
        {
            Outside.IsOn = false;
            this.Close();
        });
        this.AddButton("New link", 92, 206, 72, this.RenewLink);
        this.AddDone(246, 206, 84);
        this.timer.Tick += (_, _) => this.Look();
        this.timer.Start();
        this.Look();
    }

    /// <summary>If the friend's page can't be updated, a phone can still use the way behind it.</summary>
    private static bool UsesDirectLink => Mailbox.HasLink && Mailbox.HasProblem && Tunnel.Address != "";

    private void Look()
    {
        bool hasPhone = PhonePlay.IsAdded, isLoading = this.percent >= 0;
        (string Link, string Phone, string Xbox) now = (
            UsesDirectLink ? "Your friend's page can't be updated right now. For a phone, this link works until you close FarmLink."
                : "Send it once: it never changes. The page shows your friend each step.",
            isLoading ? $"Downloading: {this.percent}%"
                : !Tunnel.IsAdded ? "One more free download. It also lets your friend ask to play and type an Xbox's number."
                : !hasPhone ? "First click \"Get it\" at \"On a phone\" in FarmLink."
                : Tunnel.Address == "" ? "The way is opening. A few seconds..."
                : "Ready! Your friend can play.",
            Outside.IsOpenForXbox ? StreamLogin.IsOurs && Tunnel.IsAdded ? "Ready! Your friend can play." : "Ready! The first time, they tell you a number. Click \"Type the PIN\" in FarmLink."
                : Outside.RouterHelps ? "The way is opening. A few seconds..."
                : "This one needs a few more steps.");
        this.phone.Visible = !Tunnel.IsAdded;
        this.phone.Enabled = !isLoading;
        this.xbox.Visible = !Outside.IsOpenForXbox && !Outside.RouterHelps;
        if (now == this.says)
            return;
        this.says = now;
        this.AccessibleDescription = $"{now.Link} For a phone: {now.Phone} For an Xbox: {now.Xbox}";
        this.Invalidate(true);
    }

    private void UseLink()
    {
        if (UsesDirectLink)
        {
            this.Copy(Tunnel.Address + PhoneDoor.LinkEnd);
            return;
        }
        if (!Mailbox.HasLink && MessageBox.Show(this, "Your friend gets one link that never changes.\n\nFor that, FarmLink leaves a note at ntfy.sh, a free mailbox on the internet, whenever something changes. It says whether FarmLink is open and where your friend finds it. "
                + "The note is locked: only somebody with the link can read it. ntfy.sh itself can't.\n\nWhoever has the link can join, so send it only to your friend.", "FarmLink", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK)
            return;
        this.Copy(Mailbox.Link);
        Outside.LookNow();
    }

    private async void GetTunnel()
    {
        if (MessageBox.Show(this, $"FarmLink downloads cloudflared ({Tunnel.Size}), a free program by Cloudflare. It makes a way to FarmLink that works everywhere and doesn't contain your address.\n\nThe phone's page and what your friend types then travel through Cloudflare, whose terms apply:\n{Tunnel.Terms}",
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

    private void RenewLink()
    {
        if (MessageBox.Show(this, "The old link stops working, also on phones that used it before. Your friend then needs the new one. Make it?", "FarmLink", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK)
        {
            if (Mailbox.HasLink)
                Mailbox.Renew();
            PhoneDoor.Renew();
            Outside.LookNow();
        }
    }

    protected override void Draw(Graphics page)
    {
        (string Name, string Text)[] rows = [("Your friend's link", this.says.Link), ("For a phone", this.says.Phone), ("For an Xbox", this.says.Xbox)];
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
        this.Write(page, "Whoever has the link can join. Send it only to your friend.", 16, 185);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            this.timer.Dispose();
        base.Dispose(disposing);
    }
}
