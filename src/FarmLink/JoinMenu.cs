using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Network;

namespace FarmLink;

/// <summary>The game's menu for joining a farm. It looks like the waiting screen, unless the friend has to pick a farmer from the game's list.</summary>
internal sealed class JoinMenu : FarmhandMenu
{
    private readonly Action quit;
    private TimeSpan age;

    /// <summary>Whether the friend picks a farmer from the list.</summary>
    public bool ShowsList { get; set; }

    /// <summary>The host's game sends a message instead of the farmers during nights, festivals and weddings.</summary>
    public WaitReason Reason => this.client.connectionMessage != null ? WaitReason.FarmBusy : WaitReason.Joining;

    public JoinMenu(Client client, Action quit) : base(client) => this.quit = quit;

    public override bool readyToClose() => this.ShowsList && base.readyToClose();

    public override void receiveGamePadButton(Buttons button)
    {
        if (this.ShowsList)
            base.receiveGamePadButton(button);
        else if (button == Buttons.B && this.age >= WaitingMenu.IgnoreButtonsFor)
            this.quit();
    }

    public override void update(GameTime time)
    {
        this.age += time.ElapsedGameTime;
        if (!this.ShowsList)
            Game1.setMousePosition(-200, -200);
        base.update(time);
    }

    public override void draw(SpriteBatch b)
    {
        if (this.ShowsList)
        {
            base.draw(b);
            return;
        }
        WaitingPanel.Draw(b, this.Reason);
        this.drawn = true; // the game connects after the first picture
    }
}
