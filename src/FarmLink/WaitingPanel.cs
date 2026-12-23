using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.BellsAndWhistles;
using StardewValley.Menus;

namespace FarmLink;

/// <summary>Why the friend isn't in the farm.</summary>
internal enum WaitReason { FarmClosed, Joining, FarmBusy, ConnectionLost, PlaceStillTaken, NoFreeCabin, LeftFarm, Away }

/// <summary>Draws what the friend sees while they aren't in the farm. The text is sized for a TV across the room.</summary>
internal static class WaitingPanel
{
    private const int Padding = 64, LineGap = 12;

    public static void Draw(SpriteBatch b, WaitReason reason)
    {
        (string heading, string text) = reason switch
        {
            WaitReason.Joining => ("Joining the farm", "One moment..."),
            WaitReason.FarmBusy => ("The farm is busy", "You'll join automatically after the\nnight or the event is over."),
            WaitReason.ConnectionLost => ("Connection lost", "Getting you back into the farm..."),
            WaitReason.PlaceStillTaken => ("Getting your place back", "This can take half a minute."),
            WaitReason.NoFreeCabin => ("No free cabin", "Ask the host to build one at Robin's\nshop. You'll join automatically."),
            WaitReason.LeftFarm => ("You left the farm", "Your things are safe in your cabin."),
            WaitReason.Away => ("You were away", "Turn on your controller to\ngo back to the farm."),
            _ => ("Waiting for the farm", "You'll join automatically as soon\nas the host opens it."),
        };

        Vector2 textSize = Game1.dialogueFont.MeasureString(text);
        int headingHeight = SpriteText.getHeightOfString(heading);
        int boxWidth = (int)Math.Max(textSize.X, SpriteText.getWidthOfString(heading)) + Padding * 2;
        bool hasButtons = reason != WaitReason.Away; // their controller is off
        int boxHeight = Padding + headingHeight + LineGap * 2 + (int)textSize.Y + (hasButtons ? LineGap * 3 + 64 : 0) + Padding / 2;
        int left = (Game1.uiViewport.Width - boxWidth) / 2, top = (Game1.uiViewport.Height - boxHeight) / 2;
        int middle = left + boxWidth / 2;

        b.Draw(Game1.fadeToBlackRect, new Rectangle(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height), Color.Black * 0.4f);
        IClickableMenu.drawTextureBox(b, left, top, boxWidth, boxHeight, Color.White);
        int y = top + Padding * 3 / 4;
        SpriteText.drawStringHorizontallyCenteredAt(b, heading, middle, y);
        y += headingHeight + LineGap * 2;
        foreach (string line in text.Split('\n'))
        {
            Vector2 size = Game1.dialogueFont.MeasureString(line);
            Utility.drawTextWithShadow(b, line, Game1.dialogueFont, new Vector2(middle - size.X / 2, y), Game1.textColor);
            y += (int)size.Y;
        }
        y += LineGap * 2;

        if (reason == WaitReason.LeftFarm)
        {
            DrawPrompt(b, "A", "Join again", new Color(76, 140, 60), left + Padding, y);
            DrawPrompt(b, "B", "Quit", new Color(180, 50, 40), middle + Padding, y);
        }
        else if (hasButtons)
            DrawPrompt(b, "B", "Quit", new Color(180, 50, 40), middle - 72, y);
    }

    private static void DrawPrompt(SpriteBatch b, string button, string label, Color color, int x, int y)
    {
        const int Size = 56;
        IClickableMenu.drawTextureBox(b, Game1.mouseCursors, new Rectangle(403, 373, 9, 9), x, y, Size, Size, color, 4f, drawShadow: false);
        Vector2 letter = Game1.dialogueFont.MeasureString(button);
        b.DrawString(Game1.dialogueFont, button, new Vector2(x + (Size - letter.X) / 2, y + (Size - letter.Y) / 2 + 4), Color.White);
        Utility.drawTextWithShadow(b, label, Game1.dialogueFont, new Vector2(x + Size + 16, y + (Size - letter.Y) / 2 + 4), Game1.textColor);
    }
}
