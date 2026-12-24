using System;
using System.IO;
using FarmLink.Patches;
using HarmonyLib;
using StardewModdingAPI;
using StardewValley;

namespace FarmLink;

/// <summary>Starts this copy of the game as the host's or the friend's.</summary>
internal sealed class ModEntry : Mod
{
    public override void Entry(IModHelper helper)
    {
        ModConfig config = helper.ReadConfig<ModConfig>(); // also creates config.json, so it's there to edit
        if (LaunchOptions.Parse(Environment.GetCommandLineArgs()) is not { } options)
            return;

        Harmony harmony = new(this.ModManifest.UniqueID);
        ConsoleInput.Apply();
        KeepRunning.StayOff(config.SkipProcessors);

        if (options.Role == Role.Host)
        {
            this.StartHost(helper, harmony, options, config);
            return;
        }

        try
        {
            this.StartFriend(helper, harmony, options, config);
        }
        catch (Exception ex)
        {
            // A copy that is only partly separated could move the host's mouse, so it's better not to run at all.
            this.Monitor.Log($"FarmLink doesn't work with this version of the game, so the friend's copy closes now.\n{ex}", LogLevel.Error);
            Environment.Exit(1);
        }
    }

    private void StartHost(IModHelper helper, Harmony harmony, LaunchOptions options, ModConfig config)
    {
        if (options.DataFolder != null)
            PrivateData.Apply(harmony, options.DataFolder);
        this.RunAtFullSpeed();
        PadFilter.Apply(harmony, Role.Host, config.StreamControllerIds, this.Monitor);

        if (config.OnlyThisPc)
            OnlyThisPc.Apply(harmony);
        _ = new HostSession(helper, this.Monitor);
    }

    private void StartFriend(IModHelper helper, Harmony harmony, LaunchOptions options, ModConfig config)
    {
        string hostFolder = Program.GetAppDataFolder();
        string folder = options.DataFolder ?? Path.Combine(hostFolder, "FarmLink", "friend");
        int display = FriendWindow.ChooseDisplay(options.Display ?? (config.FriendDisplay >= 0 ? config.FriendDisplay : null));
        FriendSettings.WriteFile(hostFolder, folder, display, options.Windowed, config.FriendMenuSize);
        PrivateData.Apply(harmony, folder);
        NoSteam.Apply();
        OnlyThisPc.Apply(harmony);

        KeepRunning.AlwaysActive(harmony);
        this.RunAtFullSpeed();
        PrivateInput.Apply(harmony);
        PadFilter.Apply(harmony, Role.Friend, config.StreamControllerIds, this.Monitor);
        FreshInput.Apply(harmony);
        TouchInput.Listen(TouchInput.PipeName + (options.DataFolder != null ? ".test" : "")); // the tests use a data folder of their own

        FriendWindow.Prepare(display, options.Windowed);
        helper.Events.GameLoop.GameLaunched += (_, _) =>
        {
            FriendWindow.NeverTakeFocus();
            if (config.FriendSoundOutput == "" || !this.UseSoundOutput(config.FriendSoundOutput))
                return;
            // Outputs come and go while a headset or a screen is switched on and off. The friend must go on hearing this copy, and the host must not start to.
            helper.Events.GameLoop.OneSecondUpdateTicked += (_, _) =>
            {
                if (!SoundOutput.IsOn(config.FriendSoundOutput) && SoundOutput.Use(config.FriendSoundOutput) is { } name)
                    this.Monitor.Log($"The sound had left its output and is back on {name}.", LogLevel.Debug);
            };
        };
        helper.Events.GameLoop.UpdateTicked += (_, _) => FriendSettings.Enforce();
        helper.Events.GameLoop.OneSecondUpdateTicked += (_, _) => FriendWindow.StayInFront();
        _ = new FriendSession(helper, harmony, this.Monitor);
    }

    private void RunAtFullSpeed()
    {
        if (!KeepRunning.FullSpeedInBackground())
            this.Monitor.Log("Windows may slow this copy down while its window is covered.", LogLevel.Warn);
    }

    private bool UseSoundOutput(string partOfName)
    {
        string? name = SoundOutput.Use(partOfName);
        if (name != null)
            this.Monitor.Log($"Sound goes to {name}.", LogLevel.Info);
        else
            this.Monitor.Log($"No sound output has '{partOfName}' in its name. Choose one of:\n  {string.Join("\n  ", SoundOutput.List())}", LogLevel.Warn);
        return name != null;
    }
}
