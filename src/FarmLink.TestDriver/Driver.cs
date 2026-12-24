using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using FarmLink.Patches;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Locations;
using StardewValley.Menus;

namespace FarmLink.TestDriver;

/// <summary>Takes commands from tools/test.py over a connection that only this PC can reach. One JSON object per line, one answer per line.</summary>
internal sealed class Driver : Mod
{
    private const string FarmLinkId = "FarmLink.CrossPlay";

    private sealed record Command(JsonObject Input, TaskCompletionSource<JsonNode?> Answer);
    private sealed record Press(TaskCompletionSource<long> Shown) { public bool Processed; }

    private static Driver Instance = null!;

    private readonly ConcurrentQueue<Command> commands = new();
    private readonly List<(long Tick, Action Run)> later = new();
    private readonly Stopwatch measuring = Stopwatch.StartNew();
    private int pointerMoves;
    private long ticks, measuredTicks, measuredFrames, lastTick;
    private double longestGap;
    private TimeSpan measuredWork;
    private long lastCollection, sectionStart;
    private double updateTime, drawTime, showTime;
    private int lastClock;
    private readonly List<string> hiccups = new();
    private readonly Dictionary<string, VirtualPad> pads = new();
    private Role role;
    private volatile Press? press;
    private Command? screenshot;

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Bounds { public int Left, Top, Right, Bottom; }

    [DllImport("user32")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
    [DllImport("user32")] private static extern bool GetWindowRect(IntPtr window, out Bounds bounds);
    [DllImport("soft_oal", CallingConvention = CallingConvention.Cdecl)] private static extern void alListenerf(int what, float value);

    public override void Entry(IModHelper helper)
    {
        string[] args = Environment.GetCommandLineArgs();
        if (args.FirstOrDefault(arg => arg.StartsWith("--testdriver-port=")) is not { } portArgument)
            return;

        Instance = this;
        this.role = LaunchOptions.Parse(args)!.Role;
        Harmony harmony = new(this.ModManifest.UniqueID);
        if (this.role == Role.Host)
        {
            KeepRunning.AlwaysActive(harmony); // so the results don't depend on the window that the person at this PC is using
            if (!args.Contains("--testdriver-steam"))
                NoSteam.Apply(); // a test shouldn't show up as "playing" on Steam
        }
        harmony.Patch(AccessTools.Method(typeof(Game), "EndDraw"), prefix: new HarmonyMethod(typeof(Driver), nameof(BeforeFrameIsShown)));
        harmony.Patch(AccessTools.Method(typeof(Game), "DoUpdate"), prefix: new HarmonyMethod(typeof(Driver), nameof(BeforeSection)), postfix: new HarmonyMethod(typeof(Driver), nameof(AfterUpdate)));
        harmony.Patch(AccessTools.Method(typeof(Game), "DoDraw"), prefix: new HarmonyMethod(typeof(Driver), nameof(BeforeSection)));
        harmony.Patch(AccessTools.Method(typeof(Game), "EndDraw"), postfix: new HarmonyMethod(typeof(Driver), nameof(AfterFrameIsShown)));
        harmony.Patch(AccessTools.Method(typeof(Mouse), "PlatformSetPosition"), prefix: new HarmonyMethod(typeof(Driver), nameof(BeforePointerMoves)));
        foreach (string part in new[] { "StardewValley.SDKs.Steam.SteamHelper:Update", "StardewValley.Network.GameServer:receiveMessages", "StardewValley.Network.GameServer:sendMessages" })
            harmony.Patch(AccessTools.Method(part), prefix: new HarmonyMethod(typeof(Driver), nameof(BeforePart)), postfix: new HarmonyMethod(typeof(Driver), nameof(AfterPart)));

        helper.Events.Specialized.UnvalidatedUpdateTicked += (_, _) => this.OnTick(mute: !args.Contains("--testdriver-sound"));

        int port = int.Parse(portArgument.Split('=')[1]);
        new Thread(() => this.Listen(port)) { IsBackground = true, Name = "FarmLink test driver" }.Start();
    }

    private static void BeforeSection() => Instance.sectionStart = Stopwatch.GetTimestamp();
    private static void AfterUpdate() => Instance.updateTime = Milliseconds(Instance.sectionStart, Stopwatch.GetTimestamp());
    private static void AfterFrameIsShown() => Instance.showTime = Milliseconds(Instance.sectionStart, Stopwatch.GetTimestamp());

    private static void BeforePart(out long __state) => __state = Stopwatch.GetTimestamp();
    private static void AfterPart(MethodBase __originalMethod, long __state)
    {
        if (Milliseconds(__state, Stopwatch.GetTimestamp()) is > 20 and double time)
            Instance.hiccups.Add($"{__originalMethod.DeclaringType!.Name}.{__originalMethod.Name} took {time:0} ms");
    }

    private static double Milliseconds(long from, long to) => (to - from) * 1000d / Stopwatch.Frequency;

    private void Listen(int port)
    {
        TcpListener listener = new(IPAddress.Loopback, port);
        listener.Start();
        while (true)
        {
            TcpClient client = listener.AcceptTcpClient();
            new Thread(() => this.Serve(client)) { IsBackground = true }.Start();
        }
    }

    private void Serve(TcpClient client)
    {
        using StreamReader reader = new(client.GetStream());
        using StreamWriter writer = new(client.GetStream()) { AutoFlush = true };
        try
        {
            while (reader.ReadLine() is { } line)
            {
                Command command = new(JsonNode.Parse(line)!.AsObject(), new(TaskCreationOptions.RunContinuationsAsynchronously));
                this.commands.Enqueue(command);
                JsonObject answer = new();
                try { answer["ok"] = command.Answer.Task.GetAwaiter().GetResult(); }
                catch (Exception ex) { answer["error"] = ex.ToString(); }
                writer.WriteLine(answer.ToJsonString());
            }
        }
        catch (IOException) { } // the test script went away
    }

    private void OnTick(bool mute)
    {
        long now = Stopwatch.GetTimestamp();
        double gap = this.lastTick != 0 ? Milliseconds(this.lastTick, now) : 0;
        this.longestGap = Math.Max(this.longestGap, gap);
        this.lastTick = now;
        if (gap > 25)
        {
            GCMemoryInfo memory = GC.GetGCMemoryInfo(GCKind.Any);
            double pause = memory.Index != this.lastCollection ? memory.PauseDurations.ToArray().Sum(p => p.TotalMilliseconds) : 0;
            this.hiccups.Add($"{DateTime.Now:HH:mm:ss.fff}, tick {this.ticks}: {gap:0} ms, of which the last update {this.updateTime:0}, this update {Milliseconds(this.sectionStart, now):0}, drawing {this.drawTime:0}, showing the picture {this.showTime:0}, cleaning up memory {pause:0}"
                + (Game1.timeOfDay != this.lastClock ? $", as the game's clock went from {this.lastClock} to {Game1.timeOfDay}" : ""));
        }
        this.lastClock = Game1.timeOfDay;
        this.lastCollection = GC.GetGCMemoryInfo(GCKind.Any).Index;
        this.ticks++;
        this.measuredTicks++;

        if (mute && SoundOutput.Current() != null)
            alListenerf(0x100A, 0f);
        if (this.press is { Processed: false } waiting && Game1.oldPadState.ThumbSticks.Right.X > 0.5f)
            waiting.Processed = true; // the game's own code has handled it in this tick

        foreach ((long tick, Action run) in this.later.Where(p => p.Tick <= this.ticks).ToArray())
        {
            this.later.Remove((tick, run));
            run();
        }
        while (this.commands.TryDequeue(out Command? command))
        {
            try { this.Run(command); }
            catch (Exception ex) { command.Answer.SetException(ex); }
        }
    }

    private void Run(Command command)
    {
        JsonObject input = command.Input;
        string text = (string?)input["text"] ?? "", padName = (string?)input["pad"] ?? "stream";
        switch ((string?)input["do"])
        {
            case "screenshot":
                this.screenshot = command;
                return;
            case "when shown": // the moment at which the finished picture shows the next stick movement, which comes from outside
                Press coming = new(new(TaskCreationOptions.RunContinuationsAsynchronously));
                this.press = coming;
                Task.Run(async () =>
                {
                    try { command.Answer.SetResult(await coming.Shown.Task.WaitAsync(TimeSpan.FromSeconds(3))); }
                    catch (Exception ex) { command.Answer.SetException(ex); }
                });
                return;
            case "latency":
                Task.Run(async () =>
                {
                    try { command.Answer.SetResult(await this.MeasureLatency((int)input["samples"]!)); }
                    catch (Exception ex) { command.Answer.SetException(ex); }
                });
                return;
            case "state": command.Answer.SetResult(this.State()); return;
            case "speed": command.Answer.SetResult(this.Speed()); return;
            case "plug":
                if (this.pads.TryGetValue(padName, out VirtualPad? before))
                    before.Unplug(); // otherwise it would stay plugged in, and nothing could remove it any more
                this.pads[padName] = new VirtualPad(Convert.ToUInt16(text.Split(':')[0], 16), Convert.ToUInt16(text.Split(':')[1], 16), $"Test controller ({padName})");
                break;
            case "unplug":
                this.pads[padName].Unplug();
                this.pads.Remove(padName);
                break;
            case "pad":
                this.pads[padName].Set(input["set"]!.AsObject().Select(p => KeyValuePair.Create(p.Key, (double)p.Value!)));
                break;
            case "tap":
                VirtualPad pad = this.pads[padName];
                pad.Set(new[] { KeyValuePair.Create(text, 1d) });
                this.later.Add((this.ticks + 5, () => pad.Set(new[] { KeyValuePair.Create(text, 0d) })));
                break;
            case "new farm": NewFarm(text, (int)input["cabins"]!); break;
            case "finish farmer": this.FinishFarmer(text); break;
            case "go to bed": Game1.player.setTileLocation(Utility.PointToVector2(((FarmHouse)Game1.currentLocation).GetPlayerBedSpot())); break;
            case "sleep": Game1.currentLocation.answerDialogueAction("Sleep_Yes", Array.Empty<string>()); break;
            case "busy": Game1.newDaySync.create(); break; // what a night does; nobody can join until it's over
            case "not busy": Game1.newDaySync.destroy(); break;
            case "away limits": // in seconds
                FriendSession.LeaveAfter = TimeSpan.FromSeconds((double)input["leave"]!);
                FriendSession.CloseAfter = TimeSpan.FromSeconds((double)input["close"]!);
                break;
            case "show reason": ((WaitingMenu)TitleMenu.subMenu).Reason = Enum.Parse<WaitReason>(text); break;
            case "answer": // the same as a click on that answer
                DialogueBox question = (DialogueBox)Game1.activeClickableMenu;
                question.selectedResponse = Array.FindIndex(question.responses, response => response.responseKey == text);
                question.receiveLeftClick(0, 0);
                break;
            case "cabins": command.Answer.SetResult(Cabins()); return;
            case "close menu": Game1.exitActiveMenu(); break;
            case "step aside": Game1.player.setTileLocation(new Vector2(5, 9)); break; // away from the bed and the furniture
            case "go to": Game1.warpFarmer(text, (int)input["x"]!, (int)input["y"]!, 2); break;
            case "season": Game1.season = Enum.Parse<Season>(text); Game1.setGraphicsForSeason(); break;
            case "to title": Game1.ExitToTitle(null); break;
            case "quit": GameRunner.instance.Exit(); break;
            case "patch off": Unpatch(text); break;
            case "patch on": this.Repatch(text); break;
            case "sound to": command.Answer.SetResult(SoundOutput.Use(text)); return;
            case "rumble": Rumble.rumble(0.8f, 300f); break;
            case "things to touch": command.Answer.SetResult(ThingsToTouch()); return;
            case "window event": // what Windows says when somebody clicks on this window (12) or on another one (13)
                byte[] told = new byte[56];
                BitConverter.GetBytes(0x200u).CopyTo(told, 0);
                BitConverter.GetBytes(WindowNumber(Game1.game1.Window.Handle)).CopyTo(told, 8);
                told[12] = (byte)(int)input["number"]!;
                PushEvent(told);
                break;
            case "farmer screen": Game1.activeClickableMenu = new CharacterCustomization(CharacterCustomization.Source.NewFarmhand); break;
            case "give": Game1.player.addItemToInventory(ItemRegistry.Create(text, (int)input["amount"]!)); break;
            case "chest": // next to the farmer
                Vector2 tile = Game1.player.Tile + new Vector2(1, 0);
                Game1.currentLocation.objects[tile] = new StardewValley.Objects.Chest(playerChest: true, tile);
                break;
            case "money": Game1.player.Money = (int)input["amount"]!; break;
            default: throw new ArgumentException("Unknown command.");
        }
        command.Answer.SetResult(true);
    }

    [DllImport("SDL2", EntryPoint = "SDL_PushEvent", CallingConvention = CallingConvention.Cdecl)] private static extern int PushEvent(byte[] told);
    [DllImport("SDL2", EntryPoint = "SDL_GetWindowID", CallingConvention = CallingConvention.Cdecl)] private static extern uint WindowNumber(IntPtr window);

    /// <summary>Where things are in the game's window, from 0 to 1, and what fingers have done with them.</summary>
    private static JsonObject ThingsToTouch()
    {
        Rectangle window = Game1.game1.Window.ClientBounds;
        JsonArray Place(float x, float y, float scale) => new(x * scale / window.Width, y * scale / window.Height);
        JsonArray Middle(Rectangle part) => Place(part.Center.X, part.Center.Y, Game1.options.uiScale);
        JsonArray Middles(IEnumerable<ClickableComponent> parts) => new(parts.Select(part => (JsonNode)Middle(part.bounds)).ToArray());
        TextBox? name = Game1.activeClickableMenu is CharacterCustomization farmer ? (TextBox)AccessTools.Field(typeof(CharacterCustomization), "nameBox").GetValue(farmer)! : null;
        TextEntryMenu? keyboard = Game1.textEntry;
        GameMenu? menu = Game1.activeClickableMenu as GameMenu;
        IClickableMenu? page = menu?.GetCurrentPage();
        Vector2 chest = Game1.GlobalToLocal(Game1.viewport, (Game1.player.Tile + new Vector2(1, 0)) * 64 + new Vector2(32, 32)), far = chest + new Vector2(-32, 128);
        return new JsonObject
        {
            ["nameBox"] = name == null ? null : Middle(new Rectangle(name.X, name.Y, name.Width, name.Height)),
            ["name"] = name?.Text,
            ["letters"] = keyboard == null ? null : new JsonObject(keyboard.keys.GroupBy(key => key.name).Select(key => KeyValuePair.Create(key.Key, (JsonNode?)Middle(key.First().bounds)))),
            ["keyboardOk"] = keyboard == null ? null : Middle(keyboard.okButton.bounds),
            ["tabs"] = menu == null ? null : Middles(menu.tabs),
            ["tab"] = menu?.currentTab,
            ["slots"] = page is InventoryPage bag ? Middles(bag.inventory.inventory) : null,
            ["bag"] = new JsonArray(Game1.player.Items.Select(item => (JsonNode?)(item == null ? null : $"{item.Name} {item.Stack}")).ToArray()),
            ["held"] = Game1.player.CursorSlotItem is { } held ? $"{held.Name} {held.Stack}" : null,
            ["scrolled"] = (page as OptionsPage)?.currentItemIndex,
            ["scrollBar"] = page is OptionsPage ? Middle(((ClickableTextureComponent)AccessTools.Field(typeof(OptionsPage), "scrollBar").GetValue(page)!).bounds) : null,
            ["toolbar"] = Game1.onScreenMenus.OfType<Toolbar>().FirstOrDefault() is { } bar ? Middles(bar.buttons) : null,
            ["tool"] = Game1.player.CurrentToolIndex,
            ["chest"] = Place(chest.X, chest.Y, Game1.options.zoomLevel),
            ["floor"] = Place(far.X, far.Y, Game1.options.zoomLevel),
            ["pointerShown"] = Game1.wasMouseVisibleThisFrame,
        };
    }

    private JsonObject State()
    {
        GetCursorPos(out Point cursor);
        GetWindowThreadProcessId(GetForegroundWindow(), out int front);
        IntPtr window = Sdl.WindowsHandle(GameRunner.instance.Window.Handle);
        GetWindowRect(window, out Bounds bounds);
        IClickableMenu? menu = Game1.activeClickableMenu;
        return new JsonObject
        {
            ["pid"] = Environment.ProcessId,
            ["tick"] = this.ticks,
            ["menu"] = menu?.GetType().Name,
            ["subMenu"] = menu is TitleMenu ? TitleMenu.subMenu?.GetType().Name : null,
            ["waiting"] = menu is not TitleMenu ? null : TitleMenu.subMenu switch
            {
                WaitingMenu waiting => waiting.Reason.ToString(),
                JoinMenu { ShowsList: false } joining => joining.Reason.ToString(),
                _ => null,
            },
            ["typing"] = Game1.textEntry != null,
            ["selected"] = menu?.currentlySnappedComponent?.myID,
            ["inWorld"] = Context.IsWorldReady,
            ["canMove"] = Context.CanPlayerMove,
            ["multiplayer"] = Game1.multiplayerMode,
            ["copies"] = GameRunner.instance.gameInstances.Count,
            ["me"] = Game1.player is { } me ? Describe(me) : null,
            ["online"] = Context.IsWorldReady ? new JsonArray(Game1.getOnlineFarmers().Select(farmer => (JsonNode)Describe(farmer)).ToArray()) : null,
            ["day"] = Context.IsWorldReady ? Game1.Date.TotalDays : null,
            ["time"] = Game1.timeOfDay,
            ["farm"] = Context.IsWorldReady ? Game1.player!.farmName.Value : null,
            ["pads"] = Enumerable.Range(0, 4).Count(slot => GamePad.GetState(slot).IsConnected),
            ["padSays"] = string.Join(" | ", Enumerable.Range(0, 4).Select(GamePad.GetState).Where(pad => pad.IsConnected).Select(pad => $"{pad.ThumbSticks.Left.X:0.0} {pad.ThumbSticks.Left.Y:0.0} {pad.Buttons}")),
            ["everyPad"] = PadFilter.Describe(),
            ["plugged"] = new JsonArray(this.pads.Keys.Select(name => (JsonNode)name!).ToArray()),
            ["rumbles"] = this.pads.Values.Sum(pad => pad.Rumbles),
            ["gamepadMode"] = Game1.options?.gamepadMode.ToString(),
            ["vsync"] = Game1.graphics.SynchronizeWithVerticalRetrace,
            ["active"] = GameRunner.instance.IsActive,
            ["inFront"] = front == Environment.ProcessId,
            ["window"] = new JsonArray(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom),
            ["windowHandle"] = window.ToInt64(),
            ["realPointer"] = new JsonArray(cursor.X, cursor.Y),
            ["gamePointer"] = new JsonArray(Game1.getMouseXRaw(), Game1.getMouseYRaw()),
            ["pointerMoves"] = this.pointerMoves,
            ["controllerMode"] = Game1.options?.gamepadControls,
            ["sound"] = SoundOutput.Current(),
            ["menuSize"] = Game1.options?.desiredUIScale,
            ["dataFolder"] = Program.GetAppDataFolder(),
        };
    }

    private static JsonObject Describe(Farmer farmer) => new()
    {
        ["id"] = farmer.UniqueMultiplayerID.ToString(),
        ["name"] = farmer.Name,
        ["x"] = farmer.Position.X,
        ["y"] = farmer.Position.Y,
        ["location"] = farmer.currentLocation?.NameOrUniqueName,
        ["money"] = farmer.Money,
    };

    /// <summary>How the game ran since the last time this was asked.</summary>
    private JsonObject Speed()
    {
        double seconds = this.measuring.Elapsed.TotalSeconds;
        JsonObject result = new()
        {
            ["seconds"] = Math.Round(seconds, 2),
            ["updatesPerSecond"] = Math.Round(this.measuredTicks / seconds, 1),
            ["framesPerSecond"] = Math.Round(this.measuredFrames / seconds, 1),
            ["longestGapMs"] = Math.Round(this.longestGap, 1),
            ["processorCores"] = Math.Round((Process.GetCurrentProcess().TotalProcessorTime - this.measuredWork).TotalSeconds / seconds, 2),
        };
        result["hiccups"] = new JsonArray(this.hiccups.Select(text => (JsonNode)text!).ToArray());
        this.hiccups.Clear();
        this.measuredWork = Process.GetCurrentProcess().TotalProcessorTime;
        this.measuring.Restart();
        (this.measuredTicks, this.measuredFrames, this.longestGap) = (0, 0, 0);
        return result;
    }

    /// <summary>Move a stick at random moments and time how long it takes until the finished picture with the result is handed to the screen.</summary>
    private async Task<JsonNode> MeasureLatency(int samples)
    {
        Random random = new(1);
        JsonArray milliseconds = new();
        for (int i = 0; i < samples; i++)
        {
            await Task.Delay(random.Next(60, 90));
            SpinWait.SpinUntil(() => false, TimeSpan.FromMilliseconds(random.NextDouble() * 16)); // any moment within a frame
            Press current = new(new(TaskCreationOptions.RunContinuationsAsynchronously));
            this.press = current;
            long start = Stopwatch.GetTimestamp();
            this.pads["stream"].Set(new[] { KeyValuePair.Create("rightx", 1d) });
            long shown = await current.Shown.Task.WaitAsync(TimeSpan.FromSeconds(3));
            milliseconds.Add(Math.Round(Milliseconds(start, shown), 2));
            this.press = null;
            this.pads["stream"].Set(new[] { KeyValuePair.Create("rightx", 0d) });
        }
        return milliseconds;
    }

    /// <summary>Counts every time the game wants to move the Windows pointer, also when FarmLink stops it.</summary>
    private static void BeforePointerMoves() => Instance.pointerMoves++;

    private static void BeforeFrameIsShown()
    {
        Driver driver = Instance;
        driver.measuredFrames++;
        driver.drawTime = Milliseconds(driver.sectionStart, Stopwatch.GetTimestamp());
        BeforeSection();
        if (driver.press is { Processed: true } press)
            press.Shown.TrySetResult(Stopwatch.GetTimestamp());
        if (driver.screenshot is not { } command)
            return;

        driver.screenshot = null;
        try
        {
            GraphicsDevice device = Game1.graphics.GraphicsDevice;
            int width = device.PresentationParameters.BackBufferWidth, height = device.PresentationParameters.BackBufferHeight;
            Color[] pixels = new Color[width * height];
            device.GetBackBufferData(pixels);
            for (int i = 0; i < pixels.Length; i++)
                pixels[i].A = 255;
            using Texture2D picture = new(device, width, height);
            picture.SetData(pixels);
            using FileStream file = File.Create((string)command.Input["text"]!);
            picture.SaveAsPng(file, width, height);
            command.Answer.SetResult(new JsonArray(width, height));
        }
        catch (Exception ex) { command.Answer.SetException(ex); }
    }

    /// <summary>Where the cabins are, whether somebody can move in, and what else is on the farm.</summary>
    private static JsonObject Cabins()
    {
        Farm farm = Game1.getFarm();
        var house = farm.GetMainFarmHouseEntry();
        return new JsonObject
        {
            ["house"] = new JsonArray(house.X, house.Y),
            ["cabins"] = new JsonArray(farm.buildings.Where(building => building.isCabin).Select(cabin => (JsonNode)new JsonArray(cabin.tileX.Value, cabin.tileY.Value, cabin.daysOfConstructionLeft.Value)).ToArray()),
            ["farmhands"] = Game1.getAllFarmhands().Count(),
            ["things"] = farm.objects.Count() + farm.resourceClumps.Count + farm.terrainFeatures.Values.Count(thing => thing is not StardewValley.TerrainFeatures.Grass),
            ["isBright"] = Game1.fadeToBlackAlpha <= 0,
            ["question"] = Game1.activeClickableMenu is DialogueBox { isQuestion: true } box ? box.getCurrentString() : null,
        };
    }

    /// <summary>Do what the "new farm" screen does when you press OK.</summary>
    private static void NewFarm(string farmer, int cabins)
    {
        TitleMenu title = (TitleMenu)Game1.activeClickableMenu;
        Game1.resetPlayer();
        Game1.player.Name = Game1.player.displayName = farmer;
        Game1.player.farmName.Value = "FarmLinkTest";
        Game1.player.favoriteThing.Value = "Tests";
        Game1.player.isCustomized.Value = true;
        Game1.whichFarm = 0;
        Game1.startingCabins = cabins;
        Game1.cabinsSeparate = false;
        Game1.multiplayerMode = Game1.multiplayerServer;
        title.createdNewCharacter(skipIntro: true);
    }

    /// <summary>Fill in the two text boxes of the "new farmer" screen and press OK once the screen has taken them over.</summary>
    private void FinishFarmer(string name)
    {
        CharacterCustomization menu = (CharacterCustomization)Game1.activeClickableMenu;
        foreach (string box in new[] { "nameBox", "favThingBox" })
            ((TextBox)AccessTools.Field(typeof(CharacterCustomization), box).GetValue(menu)!).Text = name;
        this.later.Add((this.ticks + 10, () => menu.receiveLeftClick(menu.okButton.bounds.Center.X, menu.okButton.bounds.Center.Y)));
    }

    /// <summary>Switch part of FarmLink off, to prove that a test notices when it's missing.</summary>
    private static void Unpatch(string part)
    {
        Harmony harmony = new(FarmLinkId);
        foreach (var method in Harmony.GetAllPatchedMethods().ToArray())
        {
            foreach (Patch patch in Harmony.GetPatchInfo(method).Prefixes.Where(patch => patch.PatchMethod.DeclaringType?.Name == part).ToArray())
                harmony.Unpatch(method, patch.PatchMethod);
        }
        if (part == nameof(KeepRunning))
        {
            // Windows only says something when the focus changes, so tell the game now what it would have heard
            object platform = AccessTools.Field(typeof(Game), "Platform").GetValue(GameRunner.instance)!;
            AccessTools.PropertySetter(platform.GetType().BaseType, "IsActive").Invoke(platform, new object[] { false });
        }
    }

    private void Repatch(string part)
    {
        Harmony harmony = new(FarmLinkId);
        switch (part)
        {
            case nameof(PadFilter): PadFilter.Apply(harmony, this.role, new ModConfig().StreamControllerIds, this.Monitor); break;
            case nameof(KeepRunning): KeepRunning.AlwaysActive(harmony); break;
            case nameof(FreshInput): FreshInput.Apply(harmony); break;
            default: throw new ArgumentException("Can't switch that back on.");
        }
    }
}
