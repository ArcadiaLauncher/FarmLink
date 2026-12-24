using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace FarmLink.Starter;

/// <summary>Takes FarmLink off this PC, and puts it into Windows' list of apps so that people find that.</summary>
/// <remarks>Only deletes what FarmLink made, file by file: somebody may have put FarmLink.exe right into their Downloads folder.</remarks>
internal static class Removal
{
    public const string ModId = "\"FarmLink.CrossPlay\"";
    private static readonly string[] Always = ["FarmLink.old.exe", "game-stays-closed.txt", "friends-from-outside.txt", "page-warning-seen.txt", "no-updates.txt", StreamLogin.FileName, Mailbox.FileName, PhonePlay.ZipName, PhonePlay.ZipName + ".part", .. Updater.Leftovers], WithTheMod = ["FarmLink.dll", "FarmLink.pdb", "config.json", "manifest.json"];

    private static string Home => AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
    private static string Exe => Assembly.GetExecutingAssembly().Location;

    /// <summary>The friend's own game settings, and SMAPI's folder with FarmLink's log. The tests use a folder of their own.</summary>
    private static string GameData => StreamSetup.IsTest ? Path.Combine(StreamSetup.Folder, "game data") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StardewValley");

    /// <summary>Whether this program is in the mod's own folder, and not in another one such as Downloads.</summary>
    public static bool IsModFolder => Path.Combine(Home, "manifest.json") is var manifest && File.Exists(manifest) && File.ReadAllText(manifest).Contains(ModId);

    // ----- Windows' list of apps

    private static string Entry => @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + App.Title;
    private static string Command => $"\"{Exe}\" uninstall";

    public static void AddToWindowsList()
    {
        using RegistryKey entry = Registry.CurrentUser.CreateSubKey(Entry);
        entry.SetValue("DisplayName", App.Title);
        entry.SetValue("DisplayVersion", Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
        entry.SetValue("Publisher", "FarmLink");
        entry.SetValue("DisplayIcon", Exe);
        entry.SetValue("InstallLocation", Home);
        entry.SetValue("UninstallString", Command);
        entry.SetValue("NoModify", 1);
        entry.SetValue("NoRepair", 1);
    }

    private static void LeaveWindowsList()
    {
        using RegistryKey? entry = Registry.CurrentUser.OpenSubKey(Entry);
        if (string.Equals(entry?.GetValue("UninstallString") as string, Command, StringComparison.OrdinalIgnoreCase)) // not the entry of another copy
            Registry.CurrentUser.DeleteSubKeyTree(Entry, throwOnMissingSubKey: false);
    }

    // ----- removing

    /// <summary>Remove everything but this program itself, which <see cref="DeleteMyself"/> does at the very end. Returns the files that had to stay, or null if the user didn't give Windows' permission.</summary>
    public static async Task<string[]?> Run()
    {
        if (await Task.Run(() => Program.IsAnyGameOpen))
            throw new InvalidOperationException("Stardew Valley is still open.\n\nSave and close it first, then try again.");

        // first what needs Windows' permission: without it, everything stays as it is
        if (StreamSetup.IsThere || PhonePlay.HasRules || ExtraScreen.IsAdded)
        {
            ProcessStartInfo settings = new(Exe, "remove-setup" + (StreamSetup.IsTest ? $" \"{StreamSetup.FolderSwitch}{StreamSetup.Folder}\"" : "")) { UseShellExecute = true, Verb = StreamSetup.IsTest ? "" : "runas" };
            try
            {
                using Process giveBack = Process.Start(settings)!;
                if (await Task.Run(() => { giveBack.WaitForExit(); return giveBack.ExitCode; }) != 0)
                    throw new InvalidOperationException("The streaming program didn't get its old settings back, so FarmLink is still here.\n\n" + StreamSetup.LastNote);
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return null; } // the user clicked No
        }
        return await Task.Run(() =>
        {
            Outside.Stop();
            Tunnel.Keep(false);
            PhonePlay.Stop();
            foreach (string icon in new[] { Shortcuts.Desktop, Shortcuts.StartMenu })
                Try(() => { if (Shortcuts.IsRight(icon)) File.Delete(icon); });
            Try(LeaveWindowsList);
            Try(() => Autostart.IsOn = false);
            DeleteFiles();
            return Directory.GetFileSystemEntries(Home).Where(path => !path.Equals(Exe, StringComparison.OrdinalIgnoreCase)).Select(Path.GetFileName).ToArray();
        });
    }

    private static void DeleteFiles()
    {
        string friend = Path.Combine(GameData, "FarmLink", "friend"), farms = Path.Combine(friend, "Saves");
        if (!Directory.Exists(farms) || !Directory.EnumerateFileSystemEntries(farms).Any()) // the friend only joins yours, but a farm is never deleted
            DeleteFolder(friend);
        DeleteIfEmpty(Path.GetDirectoryName(friend)!);
        Try(() => File.Delete(Path.Combine(GameData, "ErrorLogs", "FarmLink-starter.txt")));

        if (new[] { "web-server.exe", "cloudflared.exe", @"server\invite-key.txt" }.Any(name => File.Exists(Path.Combine(PhonePlay.Folder, name))))
            DeleteFolder(PhonePlay.Folder);
        DeleteFolder(Installer.Folder);
        foreach (string name in IsModFolder ? Always.Concat(WithTheMod).ToArray() : Always)
            Try(() => File.Delete(Path.Combine(Home, name)));
    }

    private static void DeleteFolder(string folder) => Try(() =>
    {
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
    });

    private static void DeleteIfEmpty(string folder)
    {
        if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
            Try(() => Directory.Delete(folder));
    }

    /// <summary>A program that was just closed can hold its files for another moment. What still doesn't go stays, and the window says so.</summary>
    private static void Try(Action delete)
    {
        for (int i = 0; i < 10; i++)
        {
            try
            {
                delete();
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException or TargetInvocationException or System.Security.SecurityException) { Thread.Sleep(300); }
        }
    }

    /// <summary>Windows can't delete a program that is running, so its command line waits for the end of this one. The folder only goes if it's empty.</summary>
    public static void DeleteMyself()
    {
        const string Wait = "for /l %i in (1,1,60) do (if exist \"%FARMLINK_EXE%\" (del /f /q \"%FARMLINK_EXE%\" & if exist \"%FARMLINK_EXE%\" ping -n 2 127.0.0.1))";
        ProcessStartInfo later = new(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/d /c \"({Wait} & rmdir \"%FARMLINK_HOME%\") >nul 2>&1\"")
            { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory };
        later.EnvironmentVariables["FARMLINK_EXE"] = Exe;
        later.EnvironmentVariables["FARMLINK_HOME"] = Home;
        Process.Start(later)?.Dispose();
    }
}
