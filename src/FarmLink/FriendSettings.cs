using System;
using System.IO;
using System.Xml;
using System.Xml.Linq;
using StardewValley;

namespace FarmLink;

/// <summary>The game settings of the friend's copy: made for a controller, a TV and as little delay as possible.</summary>
internal static class FriendSettings
{
    private const string FileName = "startup_preferences";

    /// <summary>Write the settings file before the game reads it, which it does as soon as it creates the title screen.</summary>
    /// <remarks>The first time it starts as a copy of the host's settings, so the language is right.</remarks>
    public static void WriteFile(string hostFolder, string friendFolder, int display, bool windowed, int firstMenuSize)
    {
        string path = Path.Combine(friendFolder, FileName);
        bool firstLaunch = !File.Exists(path);
        XDocument document = Read(firstLaunch ? Path.Combine(hostFolder, FileName) : path);
        XElement settings = document.Root!;

        settings.SetElementValue("displayIndex", display);
        settings.SetElementValue("windowMode", windowed ? StartupPreferences.windowed : StartupPreferences.windowed_borderless);
        settings.SetElementValue("gamepadMode", nameof(Options.GamepadModes.ForceOn));
        if (firstLaunch && !windowed) // a small window has no room for bigger menus
        {
            if (settings.Element("clientOptions") == null)
                settings.Add(new XElement("clientOptions"));
            settings.Element("clientOptions")!.SetElementValue("uiScale", Math.Clamp(firstMenuSize, 75, 150) / 100f);
        }

        Directory.CreateDirectory(friendFolder);
        document.Save(path);
    }

    /// <summary>Hold on to the settings the friend's copy depends on. The game loads a new set when it joins a farm.</summary>
    public static void Enforce()
    {
        if (Game1.options is not { } options)
            return;

        options.gamepadMode = Options.GamepadModes.ForceOn;
        options.vsyncEnabled = false; // waiting for the screen would only add delay; the stream takes its own pictures
        if (Game1.graphics.SynchronizeWithVerticalRetrace)
        {
            Game1.graphics.SynchronizeWithVerticalRetrace = false;
            Game1.graphics.ApplyChanges();
        }
    }

    private static XDocument Read(string path)
    {
        try
        {
            if (File.Exists(path))
                return XDocument.Load(path);
        }
        catch (Exception ex) when (ex is XmlException or IOException)
        {
            // damaged, or being written right now
        }
        return new XDocument(new XElement(nameof(StartupPreferences))); // the game fills in its own defaults
    }
}
