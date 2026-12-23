using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace FarmLink.Starter;

/// <summary>Shows how to open the game on a phone: a code for its camera, the address, and the way to the PIN.</summary>
internal sealed class PhoneWindow : Form
{
    private const int PageWidth = 340, PageHeight = 176, Dot = 4, Quiet = 4;
    private static readonly string[] Steps = ["1. Put the phone in this Wi-Fi.", "2. Point its camera at the code,", "    or type this in its browser:", "", "3. Choose a name and a password.", "4. It shows a number. Click", "    \"Type the PIN\" and type it there."];

    private readonly int unit;
    private readonly string address;
    private readonly bool[,] code;
    private readonly Font text, bold;

    public PhoneWindow(int unit, string address, Action typePin)
    {
        (this.unit, this.address, this.code) = (unit, address, QrCode.Make("http://" + address));
        this.text = Resources.PixelFont(10 * unit);
        this.bold = Resources.PixelFont(10 * unit, FontStyle.Bold);
        this.Text = "Play on a phone";
        this.FormBorderStyle = FormBorderStyle.FixedDialog;
        this.MaximizeBox = this.MinimizeBox = this.ShowInTaskbar = false;
        this.StartPosition = FormStartPosition.CenterParent;
        this.AutoScaleMode = AutoScaleMode.None;
        this.DoubleBuffered = true;
        this.ClientSize = new Size(unit * PageWidth, unit * PageHeight);
        this.AccessibleDescription = $"Open {address} in the phone's browser.";

        WoodButton pin = new(unit) { Text = "Type the PIN", Font = this.text, Bounds = new(164 * unit, 142 * unit, 84 * unit, 21 * unit) };
        pin.Click += (_, _) => typePin();
        WoodButton done = new(unit) { Text = "Done", Font = this.bold, Bounds = new(254 * unit, 142 * unit, 72 * unit, 21 * unit), DialogResult = DialogResult.OK };
        this.Controls.AddRange([pin, done]);
        this.AcceptButton = this.CancelButton = done;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics page = e.Graphics;
        page.InterpolationMode = InterpolationMode.NearestNeighbor;
        page.PixelOffsetMode = PixelOffsetMode.Half;
        page.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
        WoodButton.Frame(page, this.unit, 0, 0, PageWidth, PageHeight);

        int size = this.code.GetLength(0);
        const int Left = 14, Top = 22;
        page.FillRectangle(Brushes.White, Left * this.unit, Top * this.unit, (size + 2 * Quiet) * Dot * this.unit, (size + 2 * Quiet) * Dot * this.unit);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                if (this.code[x, y])
                    page.FillRectangle(Brushes.Black, (Left + (x + Quiet) * Dot) * this.unit, (Top + (y + Quiet) * Dot) * this.unit, Dot * this.unit, Dot * this.unit);

        using SolidBrush ink = new(ColorTranslator.FromHtml("#3b1a2c")), red = new(ColorTranslator.FromHtml("#9c1f2e"));
        for (int i = 0; i < Steps.Length; i++)
            page.DrawString(Steps[i], this.text, ink, 164 * this.unit, (22 + i * 16) * this.unit, StringFormat.GenericTypographic);
        page.DrawString(this.address, this.bold, red, 174 * this.unit, (22 + 3 * 16) * this.unit, StringFormat.GenericTypographic);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            this.text.Dispose();
            this.bold.Dispose();
        }
        base.Dispose(disposing);
    }
}
