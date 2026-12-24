using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace FarmLink.Starter;

/// <summary>FarmLink's window, and what starts the host's or the friend's copy of the game.</summary>
/// <remarks>
///   FarmLink.exe           opens the window that shows what is ready and starts the rest. It also keeps FarmLink up to date.
///   FarmLink.exe app --wait  waits next to the clock until the friend wants to play. Windows starts it like this if somebody turned that on.
///   FarmLink.exe host      opens your copy, or brings it to the front if it's already open.
///   FarmLink.exe friend    opens the friend's copy and stays until it closes, so the streaming program knows when they stop playing.
///   FarmLink.exe cover     fills the friend's screen until the game is there, and again after it.
///   FarmLink.exe setup     gives the streaming program its settings. Needs administrator rights.
///   FarmLink.exe install --from=<folder>  installs Sunshine and ViGEmBus from there, then does the same. Needs administrator rights.
///   FarmLink.exe add-screen --from=<folder>  installs the driver for a screen that isn't there. Needs administrator rights.
///   FarmLink.exe add-phone --zip=<file>   unpacks Moonlight Web, for playing in a phone's browser.
///   FarmLink.exe allow-phone              lets phones at home reach it. Needs administrator rights.
///   FarmLink.exe uninstall                asks, and then takes FarmLink off this PC. Windows' list of apps uses this.
///   FarmLink.exe remove-setup             gives the streaming program its old settings back. Needs administrator rights.
///   FarmLink.exe shortcut  puts the window on the desktop and into the Start menu, where the search in the taskbar finds it.
/// Anything after 'host' or 'friend' is passed on to the game.
/// </remarks>
internal static class Program
{
    private const string GameExe = "StardewModdingAPI.exe", GameFolderSwitch = "--farmlink-game=";
    private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(90), WindowMayBeGone = TimeSpan.FromSeconds(10);

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);

    private static int Main(string[] args)
    {
        string role = args.FirstOrDefault() ?? "app";
        try
        {
            switch (role)
            {
                case "app":
                case "uninstall":
                    StreamSetup.UseTestFolder(args);
                    bool isNew = role == "app" && !GameFolder.IsInside && (!StreamSetup.IsTest || args.Any(arg => arg.StartsWith("--game=")));
                    Thread window = new(() => App.Run(role == "uninstall", isNew, args)); // not on this thread, because HostSound can't work next to a window's thread
                    window.SetApartmentState(ApartmentState.STA);
                    window.Start();
                    window.Join();
                    return 0;
                case "setup":
                    return StreamSetup.Run(args);
                case "install":
                    return Installer.Run(args);
                case "add-screen":
                    return ExtraScreen.Install(args);
                case "remove-setup":
                    StreamSetup.UseTestFolder(args);
                    ExtraScreen.Uninstall();
                    PhonePlay.Forget();
                    return StreamSetup.GiveBack();
                case "allow-phone":
                    return PhonePlay.Allow();
                case "add-phone":
                    return PhonePlay.AddFromCommand(args);
                case "shortcut":
                    StreamSetup.UseTestFolder(args);
                    Shortcuts.Add(Shortcuts.Desktop);
                    Shortcuts.Add(Shortcuts.StartMenu);
                    return 0;
            }
            if (role == "cover")
            {
                Cover.Run(int.TryParse(ModSetting("FriendDisplay"), out int display) ? display : -1);
                return 0;
            }
            if (role != "host" && role != "friend")
                throw new ArgumentException("Start this without anything, or with 'host', 'friend', 'cover', 'setup', 'install', 'add-screen', 'add-phone', 'allow-phone', 'shortcut', 'uninstall' or 'remove-setup'.");

            StreamSetup.UseTestFolder(args);
            using StreamWatch? watch = role == "friend" ? new StreamWatch() : null;
            using EventWaitHandle? plays = role == "friend" ? new EventWaitHandle(false, EventResetMode.ManualReset, Cover.FriendPlays) : null;
            if (role == "friend")
                KeepHostSound(); // first, because the streaming program changes the sound output soon after it starts this

            Process game = OpenGame(role, args.Skip(1).ToArray(), out bool wasOpen);
            if (wasOpen)
                plays?.Set(); // a new copy does this itself after its first picture
            if (role == "host")
                BringToFront(game);
            else
                WaitUntilClosed(game, watch!);
            return 0;
        }
        catch (Exception ex)
        {
            if (role is "friend" or "cover")
                Log(ex); // nobody sits at this screen
            else
                MessageBox.Show(ex.Message, "FarmLink", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
    }

    /// <summary>The game that this program belongs to. It's in Mods\FarmLink.</summary>
    public static string GamePath => Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", GameExe));

    private static string LogFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StardewValley", "ErrorLogs");

    private static void Log(Exception ex) => File.AppendAllText(Path.Combine(LogFolder, "FarmLink-starter.txt"), $"{DateTime.Now:s} {ex}\n");

    /// <summary>Keep the host's sound where it is if the mod's settings give the friend's copy an output of its own.</summary>
    private static void KeepHostSound()
    {
        try
        {
            if (ModSetting("FriendSoundOutput") is { Length: > 0 } output)
                HostSound.Protect(output);
        }
        catch (Exception ex) { Log(ex); } // the friend can still play
    }

    /// <summary>One of the mod's settings, which are in the same folder as this program. Empty if it isn't there.</summary>
    private static string ModSetting(string name)
    {
        string file = ModSettings;
        Match setting = Regex.Match(File.Exists(file) ? File.ReadAllText(file) : "", $"\"{name}\"\\s*:\\s*(?:\"([^\"]*)\"|(-?\\d+))");
        return setting.Groups[1].Value + setting.Groups[2].Value;
    }

    private static string ModSettings => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");

    /// <summary>Change one of the mod's settings that is a text. The mod adds all others when it starts.</summary>
    public static void SetModSetting(string name, string value)
    {
        string settings = File.Exists(ModSettings) ? File.ReadAllText(ModSettings) : "{\n}", line = $"\"{name}\": \"{value}\"";
        Regex old = new($"\"{name}\"\\s*:\\s*(\"[^\"]*\"|null)");
        bool isLast = !settings.Contains(":");
        File.WriteAllText(ModSettings, old.IsMatch(settings) ? old.Replace(settings, line, 1) : new Regex("\\{").Replace(settings, "{\n  " + line + (isLast ? "" : ","), 1));
    }

    /// <summary>Get this role's running copy, or start it.</summary>
    private static Process OpenGame(string role, string[] extra, out bool wasOpen)
    {
        wasOpen = false;

        // SMAPI crashes when two copies start in the same moment, so the second one waits until the first shows its window.
        using Mutex oneAtATime = new(false, @"Local\FarmLink.Starting");
        try { oneAtATime.WaitOne(); }
        catch (AbandonedMutexException) { } // another starter was stopped halfway, so it's our turn

        try
        {
            if (FindCopy(role) is { } open)
            {
                if (HasWindow(open))
                {
                    wasOpen = true;
                    return open;
                }
                open.Kill(); // a copy without a window has crashed
                open.WaitForExit();
            }
            if (role == "host" && IsNormalGameOpen())
                throw new InvalidOperationException("Stardew Valley is already open.\n\nSave and close it first, so your farm isn't open twice.");
            return Start(role, extra);
        }
        finally { oneAtATime.ReleaseMutex(); }
    }

    private static Process Start(string role, string[] extra)
    {
        string folder = extra.FirstOrDefault(arg => arg.StartsWith(GameFolderSwitch))?.Substring(GameFolderSwitch.Length)
            ?? Path.GetDirectoryName(GamePath)!;
        string exe = Path.Combine(folder, GameExe);
        if (!File.Exists(exe))
            throw new FileNotFoundException("SMAPI isn't in this folder:\n" + folder);

        // After a crash SMAPI asks for a key press in its console before it starts again. Its log of the crash stays.
        File.Delete(Path.Combine(folder, "smapi-internal", "StardewModdingAPI.crash.marker"));

        string[] arguments = new[] { "--no-terminal", "--farmlink-" + role }.Concat(extra.Where(arg => !arg.StartsWith(GameFolderSwitch) && !arg.StartsWith(StreamSetup.FolderSwitch))).ToArray();
        Process game = Process.Start(new ProcessStartInfo(exe, string.Join(" ", arguments.Select(Quote)))
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true, // closing a visible console would end the game without saving
            RedirectStandardInput = true,
        })!;
        game.StandardInput.Close(); // nobody can press a key in a hidden console, so a crashed game ends instead of waiting for one

        Stopwatch waiting = Stopwatch.StartNew();
        while (!HasWindow(game))
        {
            if (game.HasExited || waiting.Elapsed > StartLimit)
            {
                if (!game.HasExited)
                    game.Kill();
                throw new InvalidOperationException($"Stardew Valley didn't start.\n\nThe newest SMAPI file in this folder says why:\n{LogFolder}");
            }
            Thread.Sleep(100);
        }
        return game;
    }

    private static void WaitUntilClosed(Process game, StreamWatch watch)
    {
        Stopwatch withoutWindow = new();
        while (!game.WaitForExit(1000))
        {
            watch.Look();
            if (HasWindow(game))
                withoutWindow.Reset();
            else if (withoutWindow.Elapsed > WindowMayBeGone)
                game.Kill(); // it has crashed, and would stay like that forever
            else
                withoutWindow.Start();
        }
    }

    private static bool HasWindow(Process game)
    {
        game.Refresh();
        return !game.HasExited && game.MainWindowHandle != IntPtr.Zero;
    }

    private static void BringToFront(Process game)
    {
        const int Restore = 9; // SW_RESTORE
        if (IsIconic(game.MainWindowHandle))
            ShowWindow(game.MainWindowHandle, Restore);
        SetForegroundWindow(game.MainWindowHandle);
    }

    private static Process? FindCopy(string role) =>
        CommandLines().Where(copy => copy.Value.Contains("--farmlink-" + role)).Select(copy => TryGet(copy.Key)).FirstOrDefault(process => process != null);

    /// <summary>Whether any copy of the game is open that isn't the friend's.</summary>
    public static bool IsHostPlaying => FindCopy("host") != null || IsNormalGameOpen();

    /// <summary>Whether any copy is open, also the friend's. Every one of them uses the mod's files.</summary>
    public static bool IsAnyGameOpen => new[] { Path.GetFileNameWithoutExtension(GameExe), "Stardew Valley" }.Any(name => Process.GetProcessesByName(name).Length > 0);

    /// <summary>Do something with the mod's files while no copy of the game is open and none can start. Returns false if one is open.</summary>
    public static bool WhileNoGameIsOpen(Action work)
    {
        using Mutex oneAtATime = new(false, @"Local\FarmLink.Starting");
        try { oneAtATime.WaitOne(); }
        catch (AbandonedMutexException) { }
        try
        {
            if (IsAnyGameOpen)
                return false;
            work();
            return true;
        }
        finally { oneAtATime.ReleaseMutex(); }
    }

    private static bool IsNormalGameOpen() =>
        CommandLines().Values.Any(line => !line.Contains("--farmlink-")) || Process.GetProcessesByName("Stardew Valley").Length > 0;

    /// <summary>The process ids of all copies with SMAPI, and how they were started.</summary>
    private static Dictionary<int, string> CommandLines()
    {
        using ManagementObjectSearcher search = new($"SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name = '{GameExe}'");
        return search.Get().Cast<ManagementObject>().ToDictionary(process => Convert.ToInt32(process["ProcessId"]), process => (string?)process["CommandLine"] ?? "");
    }

    private static Process? TryGet(int id)
    {
        try { return Process.GetProcessById(id); }
        catch (ArgumentException) { return null; } // it closed a moment ago
    }

    /// <summary>Quote an argument the way Windows programs read it.</summary>
    private static string Quote(string argument) => argument.Contains(" ") ? "\"" + argument.TrimEnd('\\') + "\"" : argument;
}
