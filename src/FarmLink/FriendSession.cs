using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading;
using HarmonyLib;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Network;

namespace FarmLink;

/// <summary>Takes the friend from the title screen into the host's farm, and back in after a lost connection.</summary>
internal sealed class FriendSession
{
    private const string HostAddress = "127.0.0.1";
    private const int FarmPort = 24642; // where the game listens when a farm is open to others
    private static readonly TimeSpan HostKeepsPlace = TimeSpan.FromSeconds(90); // longer than the host needs to notice a crashed copy

    // Without a controller nobody plays here. The host can't end the day while the friend's farmer isn't in bed, so it leaves, and later the copy closes.
    internal static TimeSpan LeaveAfter = TimeSpan.FromMinutes(2), CloseAfter = TimeSpan.FromMinutes(10);

    private static bool ConnectionLost;

    private readonly IMonitor monitor;
    private readonly IDisplayEvents display;
    private readonly SavedState state = SavedState.Load();
    private WaitReason reason = WaitReason.FarmClosed;
    private DateTime nextStep, lastController = DateTime.UtcNow;
    private bool introSkipped, hasController, leavingBecauseAway;

    public FriendSession(IModHelper helper, Harmony harmony, IMonitor monitor)
    {
        this.monitor = monitor;
        harmony.Patch(AccessTools.Method(typeof(Multiplayer), nameof(Multiplayer.clientRemotelyDisconnected)), prefix: new HarmonyMethod(typeof(FriendSession), nameof(BeforeConnectionLost)));
        helper.Events.GameLoop.UpdateTicked += this.OnUpdateTicked;
        helper.Events.GameLoop.SaveLoaded += (_, _) => this.OnJoined();
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => this.OnReturnedToTitle();
        this.display = helper.Events.Display;
        this.display.Rendered += this.OnRendered;
    }

    /// <summary>Show the game as soon as its first screen says something to the friend.</summary>
    private void OnRendered(object? sender, RenderedEventArgs e)
    {
        if (TitleMenu.subMenu is not (WaitingMenu or JoinMenu))
            return;
        this.display.Rendered -= this.OnRendered;
        FriendWindow.Reveal();
    }

    private static void BeforeConnectionLost() => ConnectionLost = true;

    private void OnUpdateTicked(object? sender, UpdateTickedEventArgs e)
    {
        if (e.IsMultipleOf(30))
            this.WatchController();
        if (Context.IsWorldReady)
        {
            if (e.IsMultipleOf(600))
                this.RememberFarmer();
            return;
        }
        if (Game1.activeClickableMenu is not TitleMenu title)
            return;

        title.windowedButton.visible = title.muteMusicButton.visible = false; // the friend could make the game small by accident
        if (!this.introSkipped)
        {
            this.introSkipped = true;
            title.skipToTitleButtons();
        }
        switch (TitleMenu.subMenu)
        {
            case JoinMenu menu:
                this.WatchJoinMenu(menu);
                break;
            case WaitingMenu menu:
                this.WatchWaitingMenu(menu);
                break;
            default:
                this.Wait(this.reason);
                break;
        }
    }

    /// <summary>Show the waiting screen, and don't try to join again before the pause is over.</summary>
    private void Wait(WaitReason why, double pauseSeconds = 0)
    {
        this.reason = why;
        this.nextStep = DateTime.UtcNow.AddSeconds(pauseSeconds);
        TitleMenu.subMenu = new WaitingMenu(why, joinAgain: () => this.Wait(WaitReason.FarmClosed), Quit);
    }

    private static void Quit() => GameRunner.instance.Exit();

    private void WatchWaitingMenu(WaitingMenu menu)
    {
        if (this.reason == WaitReason.LeftFarm || (this.reason == WaitReason.Away && !this.hasController) || DateTime.UtcNow < this.nextStep)
            return;

        this.nextStep = DateTime.UtcNow.AddSeconds(1);
        if (!IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(listener => listener.Port == FarmPort))
        {
            menu.Reason = this.reason = WaitReason.FarmClosed;
            return;
        }

        Multiplayer multiplayer = (Multiplayer)AccessTools.Field(typeof(Game1), "multiplayer").GetValue(null)!;
        TitleMenu.subMenu = new JoinMenu(multiplayer.InitClient(new LidgrenClient(HostAddress)), Quit);
    }

    /// <summary>Pick the friend's farmer as soon as the host sends the list.</summary>
    private void WatchJoinMenu(JoinMenu menu)
    {
        this.reason = menu.Reason; // the game reconnects every 45 seconds while the farm is busy, and the text should stay the same
        if (menu.client.timedOut)
        {
            this.Wait(WaitReason.ConnectionLost);
            return;
        }
        if (menu.client.availableFarmhands is not { } farmers || menu.loading || menu.MenuSlots.Count != farmers.Count || DateTime.UtcNow < this.nextStep)
            return;

        this.nextStep = DateTime.UtcNow.AddSeconds(1);
        if (farmers.Count == 0)
        {
            this.Wait(WaitReason.NoFreeCabin, pauseSeconds: 5);
            return;
        }

        int choice = farmers.FindIndex(farmer => farmer.UniqueMultiplayerID == this.state.FarmerId);
        if (choice < 0 && DateTime.UtcNow - this.state.LastInFarm < HostKeepsPlace)
        {
            this.Wait(WaitReason.PlaceStillTaken, pauseSeconds: 3); // never start a second farmer just because the first is still marked as online
            return;
        }
        if (choice < 0 && farmers.All(farmer => !farmer.isCustomized.Value))
            choice = 0;
        if (choice < 0)
        {
            menu.ShowsList = true; // some farmers have an owner, so the friend picks with the controller; next time that one is remembered
            return;
        }

        this.monitor.Log($"Joining as {(farmers[choice].isCustomized.Value ? farmers[choice].Name : "a new farmer")}.", LogLevel.Info);
        menu.selected = choice;
        menu.loading = true;
        menu.timerToLoad = 1;
    }

    /// <summary>Whether the starter says that the stream has broken off. The friend's controller stays plugged in even then.</summary>
    private static bool NobodyWatches()
    {
        if (!EventWaitHandle.TryOpenExisting(@"Local\FarmLink.NobodyWatches", out EventWaitHandle? nobody))
            return false; // this copy wasn't started by a stream
        using (nobody)
            return nobody.WaitOne(0);
    }

    private void WatchController()
    {
        this.hasController = !NobodyWatches() && Enumerable.Range(0, 4).Any(slot => GamePad.GetState(slot).IsConnected);
        if (this.hasController)
            this.lastController = DateTime.UtcNow;

        TimeSpan away = DateTime.UtcNow - this.lastController;
        if (!Context.IsWorldReady && away > CloseAfter)
            Quit();
        else if (Context.IsWorldReady && away > LeaveAfter && !Game1.newDay && !this.leavingBecauseAway)
        {
            this.monitor.Log("There has been no controller or no stream for a while, so the friend's farmer leaves the farm until it's back.", LogLevel.Info);
            this.leavingBecauseAway = true;
            Game1.activeClickableMenu?.emergencyShutDown(); // puts an item in the hand back into the inventory
            Game1.ExitToTitle();
        }
    }

    private void OnJoined()
    {
        ConnectionLost = false;
        this.reason = WaitReason.FarmClosed;
        this.RememberFarmer();
    }

    private void RememberFarmer()
    {
        this.state.FarmerId = Game1.player.UniqueMultiplayerID;
        this.state.LastInFarm = DateTime.UtcNow;
        this.state.Save();
    }

    private void OnReturnedToTitle()
    {
        this.reason = ConnectionLost ? WaitReason.ConnectionLost : this.leavingBecauseAway ? WaitReason.Away : WaitReason.LeftFarm;
        ConnectionLost = this.leavingBecauseAway = false;
        this.state.LastInFarm = default; // the host knows we're gone, so our place is free
        this.state.Save();
    }
}
