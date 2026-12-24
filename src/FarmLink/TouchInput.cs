using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.Menus;

namespace FarmLink;

/// <summary>Fingers on a phone, as a mouse that only exists inside the friend's copy.</summary>
/// <remarks>
/// The stream itself only carries a controller, because its mouse and touch would act on the host's own pointer. So FarmLink's app
/// passes the fingers on through a pipe that belongs to this Windows user. Every line is a letter and a place, from 0 to 1 across the picture:
/// m move, t tap, d press, u let go, r right click, c done moving the map, and w with a number of steps to scroll.
/// Back go "0" (walking around), "1" (a menu) and "2" (a menu that shows the map), so the phone knows what a finger means.
/// </remarks>
internal static class TouchInput
{
    public const string PipeName = "FarmLink.Touch";
    private const int MostPhones = 4, LongestLine = 40, EdgeThatMovesMap = 140;

    private static readonly ConcurrentQueue<(char Kind, float X, float Y)> Fingers = new();
    private static readonly Queue<Action> Steps = new(); // one per tick, because the game compares each tick with the one before
    private static readonly HashSet<Stream> Phones = new();
    private static int screen = -1;

    /// <summary>What the game should see as the mouse's buttons and wheel.</summary>
    public static ButtonState Left { get; private set; }
    public static ButtonState Right { get; private set; }
    public static int Wheel { get; private set; }

    public static void Listen(string pipeName)
    {
        for (int i = 0; i < MostPhones; i++)
            _ = Task.Run(() => ListenForever(pipeName));
    }

    private static async Task ListenForever(string pipeName)
    {
        while (true)
        {
            try
            {
                await using NamedPipeServerStream pipe = new(pipeName, PipeDirection.InOut, MostPhones, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync();
                lock (Phones)
                    Phones.Add(pipe);
                try
                {
                    await pipe.WriteAsync(Encoding.ASCII.GetBytes($"{Volatile.Read(ref screen)}\n"));
                    using StreamReader lines = new(pipe, Encoding.ASCII, false, 256, leaveOpen: true);
                    while (await lines.ReadLineAsync() is { } line)
                        Read(line);
                }
                finally
                {
                    lock (Phones)
                        Phones.Remove(pipe);
                    Fingers.Enqueue(('x', 0, 0));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException)
            {
                await Task.Delay(1000);
            }
        }
    }

    private static void Read(string line)
    {
        string[] parts = line.Split(' ');
        if (line.Length > LongestLine || parts.Length != 3 || parts[0].Length != 1 || !"mtdurcw".Contains(parts[0][0]) || Fingers.Count > 500
            || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) || !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float y))
            return;
        Fingers.Enqueue(parts[0] == "w" ? ('w', Math.Clamp(x, -5, 5), 0) : (parts[0][0], Math.Clamp(x, 0, 1), Math.Clamp(y, 0, 1)));
    }

    /// <summary>Do the next thing. Runs once per tick, right before the game looks at the mouse.</summary>
    public static void Next()
    {
        int now = Screen();
        if (now != screen)
        {
            if (now == 0 && screen > 0)
                HidePointer();
            Volatile.Write(ref screen, now);
            Tell($"{now}\n");
        }
        while (Steps.Count == 0 && Fingers.TryDequeue(out (char Kind, float X, float Y) finger))
            Plan(finger.Kind, finger.X, finger.Y);
        if (Steps.TryDequeue(out Action? step))
            step();
    }

    private static void Plan(char kind, float x, float y)
    {
        static void Nothing() { }
        switch (kind)
        {
            case 'm':
                Move(x, y);
                return;
            case 'w':
                Steps.Enqueue(() => Wheel += (int)Math.Round(x) * 120);
                return;
            case 'x' or 'u' when Left == ButtonState.Released:
                return;
            case 'x':
                Steps.Enqueue(() => Left = ButtonState.Released);
                return;
            case 'u':
                Move(x, y);
                Steps.Enqueue(() => Left = ButtonState.Released);
                Steps.Enqueue(Nothing);
                Steps.Enqueue(OpenKeyboard);
                return;
            case 'c':
                Steps.Enqueue(LeaveEdge);
                return;
        }

        Move(x, y);
        Steps.Enqueue(Nothing); // menus only click on what the pointer was on in the tick before
        Steps.Enqueue(Nothing);
        if (kind == 'd')
            Steps.Enqueue(() => Left = ButtonState.Pressed);
        else if (kind == 'r')
            Click(right: true);
        else if (screen > 0 || Game1.eventUp || IsOnScreenButton(x, y))
        {
            Click(right: false);
            Steps.Enqueue(OpenKeyboard);
            if (screen == 2)
                Steps.Enqueue(LeaveEdge);
            else if (screen == 0)
                Steps.Enqueue(HidePointer);
        }
        else
            Steps.Enqueue(() =>
            {
                // An empty spot does nothing. A click there would use or eat what the farmer holds.
                if (Game1.isActionAtCurrentCursorTile || Game1.isInspectionAtCurrentCursorTile || Game1.isSpeechAtCurrentCursorTile)
                    Click(right: true);
                Steps.Enqueue(HidePointer);
            });
    }

    private static void Click(bool right)
    {
        Steps.Enqueue(() => (Left, Right) = right ? (Left, ButtonState.Pressed) : (ButtonState.Pressed, Right));
        Steps.Enqueue(() => (Left, Right) = right ? (Left, ButtonState.Released) : (ButtonState.Released, Right));
        Steps.Enqueue(() => { });
    }

    /// <summary>A text box that was tapped would wait for a real keyboard. The game has one on the screen, but opens it only for controllers.</summary>
    private static void OpenKeyboard()
    {
        if (Game1.textEntry == null && Game1.keyboardDispatcher?.Subscriber is TextBox { Selected: true } box
            && new Microsoft.Xna.Framework.Rectangle(box.X, box.Y, box.Width, box.Height).Contains(Game1.getMouseX(ui_scale: true), Game1.getMouseY(ui_scale: true)))
            Game1.showTextEntry(box);
    }

    private static void Move(float x, float y)
    {
        Microsoft.Xna.Framework.Rectangle window = Game1.game1.Window.ClientBounds;
        Mouse.SetPosition((int)(x * (window.Width - 1)), (int)(y * (window.Height - 1)));
    }

    /// <summary>At the edge, the map would go on moving after the finger is gone.</summary>
    private static void LeaveEdge()
    {
        Microsoft.Xna.Framework.Rectangle window = Game1.game1.Window.ClientBounds;
        MouseState mouse = Mouse.GetState();
        Mouse.SetPosition(Math.Clamp(mouse.X, EdgeThatMovesMap, Math.Max(EdgeThatMovesMap, window.Width - EdgeThatMovesMap)), Math.Clamp(mouse.Y, EdgeThatMovesMap, Math.Max(EdgeThatMovesMap, window.Height - EdgeThatMovesMap)));
    }

    /// <summary>Back to the controller: while the pointer is visible, tools go where it is and not where the farmer looks.</summary>
    private static void HidePointer()
    {
        if (Game1.activeClickableMenu != null)
            return;
        Game1.timerUntilMouseFade = 0; // the game counts this down after every move, and shows the pointer until then
        Game1.mouseCursorTransparency = 0;
        Game1.lastCursorMotionWasMouse = false;
    }

    /// <summary>What a finger means right now. Fishing is a menu for the game, but it's played with the buttons.</summary>
    private static int Screen() => Game1.textEntry != null ? 1 : Game1.activeClickableMenu switch
    {
        null or BobberBar => 0,
        CarpenterMenu or PurchaseAnimalsMenu or AnimalQueryMenu => 2,
        _ => 1,
    };

    private static bool IsOnScreenButton(float x, float y)
    {
        Microsoft.Xna.Framework.Rectangle view = Game1.game1.Window.ClientBounds;
        float scale = Game1.options.uiScale;
        int atX = (int)(x * view.Width / scale), atY = (int)(y * view.Height / scale);
        return Game1.onScreenMenus.Any(menu => menu.isWithinBounds(atX, atY));
    }

    private static void Tell(string line)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(line);
        Stream[] phones;
        lock (Phones)
            phones = Phones.ToArray();
        foreach (Stream phone in phones)
            _ = Send(phone, bytes);
    }

    private static async Task Send(Stream phone, byte[] bytes)
    {
        try { await phone.WriteAsync(bytes); }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException) { } // it's gone
    }
}
