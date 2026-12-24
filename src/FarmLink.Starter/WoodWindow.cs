using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace FarmLink.Starter;

/// <summary>A small window with a wooden frame. All sizes are in pixels of the pictures, as in <see cref="App"/>.</summary>
internal abstract class WoodWindow : Form
{
    protected readonly int Unit;
    protected readonly Font Letters, Bold;
    private readonly int width, height;

    protected WoodWindow(int unit, string title, int width, int height)
    {
        (this.Unit, this.width, this.height) = (unit, width, height);
        this.Letters = Resources.PixelFont(10 * unit);
        this.Bold = Resources.PixelFont(10 * unit, FontStyle.Bold);
        this.Text = title;
        this.FormBorderStyle = FormBorderStyle.FixedDialog;
        this.MaximizeBox = this.MinimizeBox = this.ShowInTaskbar = false;
        this.StartPosition = FormStartPosition.CenterParent;
        this.AutoScaleMode = AutoScaleMode.None;
        this.DoubleBuffered = true;
        this.ClientSize = new Size(unit * width, unit * height);
    }

    protected WoodButton AddButton(string label, int x, int y, int width, Action click)
    {
        WoodButton button = new(this.Unit) { Text = label, Font = this.Letters, Bounds = new(x * this.Unit, y * this.Unit, width * this.Unit, 21 * this.Unit) };
        button.Click += (_, _) =>
        {
            try { click(); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "FarmLink", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        };
        this.Controls.Add(button);
        return button;
    }

    protected void AddDone(int x, int y, int width)
    {
        WoodButton done = this.AddButton("Done", x, y, width, this.Close);
        done.DialogResult = DialogResult.OK;
        this.AcceptButton = this.CancelButton = done;
        this.ActiveControl = done;
    }

    /// <summary>Put something into the clipboard and say so.</summary>
    protected void Copy(string what)
    {
        Clipboard.SetDataObject(what, true, 10, 100); // another program may be using the clipboard right now
        string title = this.Text;
        this.Text = "Copied! Paste it into a message to your friend.";
        Timer later = new() { Interval = 4000 };
        later.Tick += (_, _) =>
        {
            later.Dispose();
            this.Text = title;
        };
        later.Start();
    }

    protected abstract void Draw(Graphics page);

    protected void Write(Graphics page, string words, int x, int y, bool isBold = false, bool isRed = false)
    {
        using SolidBrush ink = new(ColorTranslator.FromHtml(isRed ? "#9c1f2e" : "#3b1a2c"));
        page.DrawString(words, isBold ? this.Bold : this.Letters, ink, x * this.Unit, y * this.Unit, StringFormat.GenericTypographic);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics page = e.Graphics;
        page.InterpolationMode = InterpolationMode.NearestNeighbor;
        page.PixelOffsetMode = PixelOffsetMode.Half;
        page.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
        WoodButton.Frame(page, this.Unit, 0, 0, this.width, this.height);
        this.Draw(page);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            this.Letters.Dispose();
            this.Bold.Dispose();
        }
        base.Dispose(disposing);
    }
}
