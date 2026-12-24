using System.IO;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Menus;

namespace FarmLink;

/// <summary>Opens the host's farm for the friend as soon as the game has started.</summary>
internal sealed class HostSession
{
    private const int SettleTicks = 10; // the title screen applies the window settings and language in its first ticks

    private readonly IMonitor monitor;
    private readonly SavedState state = SavedState.Load();
    private int titleTicks;
    private bool offersCabin;

    public HostSession(IModHelper helper, IMonitor monitor)
    {
        this.monitor = monitor;
        helper.Events.GameLoop.UpdateTicked += this.OnUpdateTicked;
        helper.Events.GameLoop.SaveLoaded += (_, _) => this.OnFarmOpened();
        helper.Events.Player.Warped += (_, e) => this.offersCabin |= e.IsLocalPlayer && e.NewLocation is Farm && IsHosting() && FriendCabin.IsMissing;
        helper.Events.GameLoop.OneSecondUpdateTicked += (_, _) => this.OfferCabin();
        helper.Events.GameLoop.Saved += (_, _) => this.RememberFarm(); // a new farm has no save until its first night
    }

    private void OnUpdateTicked(object? sender, UpdateTickedEventArgs e)
    {
        if (this.titleTicks > SettleTicks || Game1.activeClickableMenu is not TitleMenu title || ++this.titleTicks <= SettleTicks)
            return;

        title.skipToTitleButtons();
        if (this.state.LastFarm is { } farm && File.Exists(Path.Combine(Program.GetSavesFolder(), farm, farm)))
        {
            this.monitor.Log($"Opening {farm}.", LogLevel.Info);
            Game1.multiplayerMode = Game1.multiplayerServer;
            SaveGame.Load(farm);
            Game1.exitActiveMenu();
        }
        else
            TitleMenu.subMenu = new CoopMenu(tooManyFarms: false, splitScreen: false, initialTab: CoopMenu.Tab.HOST_TAB);
    }

    private void OnFarmOpened()
    {
        if (!IsHosting())
            return;

        Game1.options.enableServer = true;
        this.RememberFarm();
        if (FriendCabin.IsMissing)
            Game1.addHUDMessage(new HUDMessage("Your friend needs a cabin. Go outside to put one up.", HUDMessage.newQuest_type));
    }

    /// <summary>Ask about a cabin each time the host comes out onto the farm, until there is one.</summary>
    private void OfferCabin()
    {
        if (!this.offersCabin || !Context.IsPlayerFree || Game1.fadeToBlackAlpha > 0) // a question stops the fading, and the farm would stay black behind it
            return;
        this.offersCabin = false;
        if (Game1.currentLocation is Farm farm && IsHosting() && FriendCabin.IsMissing)
            FriendCabin.Offer(farm);
    }

    private void RememberFarm()
    {
        if (!IsHosting())
            return;
        this.state.LastFarm = $"{SaveGame.FilterFileName(Game1.GetSaveGameName())}_{Game1.uniqueIDForThisGame}";
        this.state.Save();
    }

    private static bool IsHosting() => Context.IsMainPlayer && Game1.multiplayerMode == Game1.multiplayerServer;
}
