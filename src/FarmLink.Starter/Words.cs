using System;
using System.Collections.Generic;
using System.Drawing;

namespace FarmLink.Starter;

/// <summary>Text that is too long for one line. The pixel font needs whole pixels and more room between the lines than Windows gives it.</summary>
internal static class Words
{
    private const int LineHeight = 14;

    /// <summary>Write into a column. All sizes are in pixels of the pictures, as in <see cref="App"/>.</summary>
    /// <returns>How many lines it took.</returns>
    public static int Write(Graphics page, int unit, string words, Font font, string color, int x, int y, int width, bool isCentered = false)
    {
        using SolidBrush ink = new(ColorTranslator.FromHtml(color));
        List<string> lines = [""];
        foreach (string word in words.Split(' '))
        {
            string longer = lines[lines.Count - 1] == "" ? word : lines[lines.Count - 1] + " " + word;
            if (lines[lines.Count - 1] != "" && WidthOf(page, longer, font) > width * unit)
                lines.Add(word);
            else
                lines[lines.Count - 1] = longer;
        }
        for (int i = 0; i < lines.Count; i++)
        {
            int left = isCentered ? (int)Math.Round((width * unit - WidthOf(page, lines[i], font)) / 2 / unit) : 0;
            page.DrawString(lines[i], font, ink, (x + left) * unit, (y + i * LineHeight) * unit, StringFormat.GenericTypographic);
        }
        return lines.Count;
    }

    private static float WidthOf(Graphics page, string words, Font font) => page.MeasureString(words, font, int.MaxValue, StringFormat.GenericTypographic).Width;
}
