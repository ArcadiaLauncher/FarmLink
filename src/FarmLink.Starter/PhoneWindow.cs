using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FarmLink.Starter;

/// <summary>Shows how to open the game on a phone in the house: a code for its camera, and the way to the PIN. Screenshots and streams don't show this window.</summary>
internal sealed class PhoneWindow : WoodWindow
{
    private const int Dot = 4, Quiet = 4;
    private static readonly string[] Steps = ["1. Put the phone in this Wi-Fi.", "2. Point its camera at the code.", "3. Open the link that it shows.", "4. The phone shows a number. Click", "    \"Type the PIN\" and type it there.", "", "Screenshots don't show this window."];

    private readonly bool[,] code;

    public PhoneWindow(int unit, string link, Action typePin) : base(unit, "Play on a phone", 344, 176)
    {
        this.code = QrCode.Make(link);
        this.AccessibleDescription = "Point the phone's camera at the code, or copy the link.";
        this.AddButton("Copy link", 168, 142, 56, () => this.Copy(link));
        this.AddButton("Type the PIN", 228, 142, 64, typePin);
        this.AddDone(296, 142, 36);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!Screenshots.Forbid(this))
            Steps[Steps.Length - 1] = "Don't show this code in a stream!"; // this Windows is too old to hide it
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
        for (int i = 0; i < Steps.Length; i++)
            this.Write(page, Steps[i], 168, 18 + i * 16, isRed: i == Steps.Length - 1);
    }
}
