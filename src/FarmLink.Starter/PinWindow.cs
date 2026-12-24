using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FarmLink.Starter;

/// <summary>Takes the number that an Xbox shows, and connects the Xbox as soon as all four digits are there.</summary>
internal sealed class PinWindow : WoodWindow
{
    private const int PageWidth = 260, PageHeight = 134;
    private readonly TextBox number;
    private readonly Timer timer = new() { Interval = 2000 };
    private string says = "One moment...";
    private bool isBusy;

    public PinWindow(int unit) : base(unit, "Connect an Xbox", PageWidth, PageHeight)
    {
        this.number = new()
        {
            Font = Resources.PixelFont(20 * unit, FontStyle.Bold), MaxLength = 4, TextAlign = HorizontalAlignment.Center, BorderStyle = BorderStyle.FixedSingle, AccessibleName = "The number on the Xbox",
            BackColor = ColorTranslator.FromHtml("#ffeecb"), ForeColor = ColorTranslator.FromHtml("#3b1a2c"), Bounds = new(90 * unit, 64 * unit, 80 * unit, 26 * unit),
        };
        this.number.KeyPress += (_, key) => key.Handled = !char.IsControl(key.KeyChar) && key.KeyChar is < '0' or > '9';
        this.number.TextChanged += (_, _) => this.Connect();
        this.Controls.Add(this.number);
        this.CancelButton = this.AddButton("Close", 90, 104, 80, this.Close);
        this.ActiveControl = this.number;
        this.timer.Tick += (_, _) => this.Look();
        this.timer.Start();
        this.Look();
    }

    private async void Look()
    {
        if (this.isBusy)
            return;
        bool waits = await Task.Run(() => StreamLogin.IsXboxWaiting);
        if (!this.isBusy && !this.IsDisposed && (waits || !this.says.StartsWith("That")))
            this.Tell(waits ? "Your friend's Xbox shows a number. Type it here." : "On the Xbox, open Moonlight and choose \"Stardew Valley PC\". It shows a number.");
    }

    private async void Connect()
    {
        string pin = this.number.Text;
        if (this.isBusy || pin.Length != 4 || !pin.All(digit => digit is >= '0' and <= '9'))
            return;
        this.isBusy = true;
        this.number.Enabled = false;
        this.Tell("Connecting...");
        bool isConnected = await Task.Run(() =>
        {
            try { return StreamLogin.ConnectXbox(pin); }
            catch (Exception ex) when (ex is System.Net.WebException or System.IO.IOException or InvalidOperationException) { return false; }
        });
        if (this.IsDisposed)
            return;
        this.timer.Stop();
        if (isConnected)
        {
            this.Tell("Connected! Your friend can start Stardew Valley in Moonlight.");
            return;
        }
        this.isBusy = false;
        this.number.Text = "";
        this.number.Enabled = true;
        this.number.Focus();
        this.Tell("That number didn't fit. On the Xbox, choose the PC again and type the new one.");
        this.timer.Start();
    }

    private void Tell(string text)
    {
        if (this.says == text)
            return;
        this.says = this.AccessibleDescription = text;
        this.Invalidate();
    }

    protected override void Draw(Graphics page) => Words.Write(page, this.Unit, this.says, this.Letters, "#3b1a2c", 16, 16, PageWidth - 32, isCentered: true);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            this.timer.Dispose();
            this.number.Font.Dispose();
        }
        base.Dispose(disposing);
    }
}
