using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.Menus;

namespace FarmLink;

/// <summary>What the friend sees while there is no connection to the farm.</summary>
internal sealed class WaitingMenu : IClickableMenu
{
    public static readonly TimeSpan IgnoreButtonsFor = TimeSpan.FromSeconds(1); // so leaving the last screen doesn't also close the game

    private readonly Action joinAgain;
    private readonly Action quit;
    private TimeSpan age;

    public WaitReason Reason { get; set; }

    public WaitingMenu(WaitReason reason, Action joinAgain, Action quit)
    {
        this.Reason = reason;
        this.joinAgain = joinAgain;
        this.quit = quit;
    }

    /// <summary>Keep the title screen from closing this menu or drawing its own Back button on top.</summary>
    public override bool readyToClose() => false;

    public override void receiveGamePadButton(Buttons button)
    {
        if (this.age < IgnoreButtonsFor)
            return;
        if (button == Buttons.B)
            this.quit();
        else if (button == Buttons.A && this.Reason == WaitReason.LeftFarm)
            this.joinAgain();
    }

    public override void update(GameTime time)
    {
        this.age += time.ElapsedGameTime;
        Game1.setMousePosition(-200, -200); // nothing here needs the pointer
    }

    public override void draw(SpriteBatch b) => WaitingPanel.Draw(b, this.Reason);
}
