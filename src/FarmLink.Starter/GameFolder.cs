using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FarmLink.Starter;

/// <summary>Finds Stardew Valley, and puts FarmLink into it if somebody opened it from another folder, such as Downloads or right out of the zip file.</summary>
internal static class GameFolder
{
    private const string GameFile = "Stardew Valley.dll", TestSwitch = "--game=", GogId = "1453375253";
    private static readonly string[] ModFiles = ["FarmLink.dll", "manifest.json"]; // they are also inside this program
    private static readonly Version FirstWithUpdates = new(0, 8, 0);

    /// <summary>Whether this copy is already where it belongs, in the game's Mods folder.</summary>
    public static bool IsInside => IsGame(Path.GetDirectoryName(Program.GamePath)!) || File.Exists(Program.GamePath);

    public static bool IsGame(string folder) => File.Exists(Path.Combine(folder, GameFile));

    /// <summary>The game's folder from Steam or GOG, or nothing if it's somewhere else.</summary>
    public static string? Find()
    {
        if (Environment.GetCommandLineArgs().FirstOrDefault(arg => arg.StartsWith(TestSwitch)) is { } test)
            return test.Substring(TestSwitch.Length);
        try { return Places().Select(Path.GetFullPath).FirstOrDefault(IsGame); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException) { return null; }
    }

    private static IEnumerable<string> Places()
    {
        using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
        {
            if (key?.GetValue("SteamPath") is string steam)
            {
                yield return InSteam(steam);
                string list = Path.Combine(steam, "steamapps", "libraryfolders.vdf"); // Steam's folders on other drives
                foreach (Match folder in Regex.Matches(File.Exists(list) ? File.ReadAllText(list) : "", "\"path\"\\s+\"([^\"]+)\""))
                    yield return InSteam(folder.Groups[1].Value.Replace(@"\\", @"\"));
            }
        }
        using RegistryKey machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
        using RegistryKey? gog = machine.OpenSubKey(@"SOFTWARE\GOG.com\Games\" + GogId);
        if (gog?.GetValue("path") is string path)
            yield return path;
    }

    private static string InSteam(string folder) => Path.Combine(folder, "steamapps", "common", "Stardew Valley");

    /// <summary>Put FarmLink into the game's Mods folder and return the program there. One that is already there stays if it can update itself.</summary>
    public static string Put(string game)
    {
        string mods = Path.Combine(game, "Mods"), home = Path.Combine(mods, "FarmLink"), app = Path.Combine(home, "FarmLink.exe");
        if (File.Exists(app) && ModFiles.All(name => File.Exists(Path.Combine(home, name))) && Version.TryParse(FileVersionInfo.GetVersionInfo(app).FileVersion, out Version there) && there >= FirstWithUpdates)
            return app;
        if (Directory.Exists(mods) && Directory.GetFiles(mods, "manifest.json", SearchOption.AllDirectories).FirstOrDefault(file => Path.GetDirectoryName(file) != home && File.ReadAllText(file).Contains(Removal.ModId)) is { } other)
            throw new InvalidOperationException($"There is already a FarmLink in another folder. Delete that one first, then try again:\n\n{Path.GetDirectoryName(other)}");
        Directory.CreateDirectory(home);
        foreach (string name in ModFiles)
        {
            using Stream from = Resources.Open("mod/" + name);
            using FileStream to = File.Create(Path.Combine(home, name));
            from.CopyTo(to);
        }
        File.WriteAllBytes(app, File.ReadAllBytes(Application.ExecutablePath)); // last: with it, everything is there
        return app;
    }
}

/// <summary>The first thing that somebody sees: where FarmLink goes, and one button.</summary>
internal sealed class WelcomeWindow : WoodWindow
{
    private const int PageWidth = 300, PageHeight = 172;
    private readonly WoodButton install, other;
    private readonly WoodCheck icon;
    private string? game = GameFolder.Find();

    public WelcomeWindow(int unit) : base(unit, "Install FarmLink", PageWidth, PageHeight)
    {
        this.ShowInTaskbar = true;
        this.StartPosition = FormStartPosition.CenterScreen;
        using (Stream picture = Resources.Open("FarmLink.ico"))
            this.Icon = new Icon(picture);
        this.icon = new(unit) { Text = "Put an icon on the desktop", Font = this.Letters, Checked = true, Bounds = new(14 * unit, 116 * unit, 170 * unit, 17 * unit) };
        this.Controls.Add(this.icon);
        this.install = this.AddButton("Install", 14, 141, 90, this.Install);
        this.other = this.AddButton("Other folder", 112, 141, 90, this.Choose);
        this.CancelButton = this.AddButton("Cancel", 210, 141, 76, this.Close);
        this.Use(this.game);
    }

    private void Use(string? folder)
    {
        this.game = folder;
        this.install.Enabled = folder != null;
        this.AccessibleDescription = folder == null ? "Stardew Valley wasn't found. Choose its folder." : "Stardew Valley is in " + folder;
        this.ActiveControl = folder != null ? this.install : this.other;
        this.Invalidate();
    }

    private void Choose()
    {
        using FolderBrowserDialog dialog = new() { Description = "Choose the folder of Stardew Valley. In Steam: right-click the game, Manage, Browse local files.", ShowNewFolderButton = false, SelectedPath = this.game ?? "" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        if (GameFolder.IsGame(dialog.SelectedPath))
            this.Use(dialog.SelectedPath);
        else
            MessageBox.Show(this, "Stardew Valley isn't in this folder.\n\nIn Steam, right-click the game, then choose Manage and Browse local files. That is the right folder.", "FarmLink", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private void Install()
    {
        string app;
        try { app = GameFolder.Put(this.game!); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new InvalidOperationException("FarmLink couldn't be copied into the game. Close Stardew Valley and try again.\n\n" + ex.Message); }
        string test = string.Concat(Environment.GetCommandLineArgs().Where(arg => arg.StartsWith(StreamSetup.FolderSwitch)).Select(arg => $" \"{arg}\""));
        if (this.icon.Checked)
            Process.Start(new ProcessStartInfo(app, "shortcut" + test) { UseShellExecute = false })?.Dispose();
        Process.Start(new ProcessStartInfo(app, "app" + test) { UseShellExecute = false })?.Dispose();
        this.Close();
    }

    protected override void Draw(Graphics page)
    {
        this.Write(page, "Welcome to FarmLink!", 14, 14, isBold: true);
        if (this.game == null)
        {
            Words.Write(page, this.Unit, "FarmLink couldn't find Stardew Valley. Click \"Other folder\" and choose the game's folder.", this.Letters, "#3b1a2c", 14, 32, PageWidth - 28);
            return;
        }
        Words.Write(page, this.Unit, "It goes into the Mods folder of your Stardew Valley here:", this.Letters, "#3b1a2c", 14, 32, PageWidth - 28);
        Words.Write(page, this.Unit, this.game.Replace(@"\", @"\ ").Trim().Replace(@"\ ", @" \ "), this.Letters, "#6b3a28", 14, 54, PageWidth - 28);
        this.Write(page, "Your farms and your other mods stay as they are.", 14, 98);
    }
}
