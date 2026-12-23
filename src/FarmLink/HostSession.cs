using System.IO;
using System.Linq;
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

    public HostSession(IModHelper helper, IMonitor monitor)
    {
        this.monitor = monitor;
        helper.Events.GameLoop.UpdateTicked += this.OnUpdateTicked;
        helper.Events.GameLoop.SaveLoaded += (_, _) => this.OnFarmOpened();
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
        if (!Game1.getAllFarmhands().Any())
            Game1.addHUDMessage(new HUDMessage("Your friend needs a cabin. Robin can build one.", HUDMessage.newQuest_type));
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
