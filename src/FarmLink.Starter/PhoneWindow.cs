using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FarmLink.Starter;

/// <summary>Shows how to open the game on a phone in the house: a code for its camera, and the way to the PIN. Screenshots and streams don't show this window.</summary>
internal sealed class PhoneWindow : WoodWindow
{
    private const int Dot = 4, Quiet = 4, TextLeft = 172;
    private readonly string[] steps;

    private readonly bool[,] code;
    private string warning = "Screenshots don't show this window.";

    public PhoneWindow(int unit, string link, Action? typePin) : base(unit, "Play on a phone", 344, 206)
    {
        this.code = QrCode.Make(link);
        this.steps = ["Connect the phone to your Wi-Fi.", "Point its camera at the code and open the link.", typePin == null ? "Tap \"Play\" on the phone." : "The phone shows a number. Click \"Type the PIN\" and enter it."];
        this.AccessibleDescription = "Point the phone's camera at the code, or copy the link.";
        this.AddButton("Copy link", 12, 172, 72, () => this.Copy(link));
        if (typePin != null)
            this.AddButton("Type the PIN", TextLeft, 172, 84, typePin);
        this.AddDone(262, 172, 70);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!Screenshots.Forbid(this))
            this.warning = "Don't show this code in a stream!"; // this Windows is too old to hide it
        this.Invalidate();
    }

    protected override void Draw(Graphics page)
    {
        int size = this.code.GetLength(0);
        const int Left = 12, Top = 14;
        page.FillRectangle(Brushes.White, Left * this.Unit, Top * this.Unit, (size + 2 * Quiet) * Dot * this.Unit, (size + 2 * Quiet) * Dot * this.Unit);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                if (this.code[x, y])
                    page.FillRectangle(Brushes.Black, (Left + (x + Quiet) * Dot) * this.Unit, (Top + (y + Quiet) * Dot) * this.Unit, Dot * this.Unit, Dot * this.Unit);
        for (int i = 0, y = 18; i < this.steps.Length; i++)
        {
            this.Write(page, $"{i + 1}.", TextLeft, y, isBold: true);
            y += 14 * Words.Write(page, this.Unit, this.steps[i], this.Letters, "#3b1a2c", TextLeft + 14, y, 142) + 8;
        }
        Words.Write(page, this.Unit, this.warning, this.Letters, "#9c1f2e", TextLeft, 138, 158);
    }
}
