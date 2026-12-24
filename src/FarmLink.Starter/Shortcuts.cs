using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace FarmLink.Starter;

/// <summary>FarmLink's icons on the desktop and in the Start menu.</summary>
internal static class Shortcuts
{
    public static string Desktop => Path.Combine(Place(Environment.SpecialFolder.DesktopDirectory), "FarmLink.lnk");

    /// <summary>The search in the taskbar looks for the start of each word, so the name has it both as one word and as two.</summary>
    public static string StartMenu => Path.Combine(Place(Environment.SpecialFolder.Programs), "FarmLink (Farm Link).lnk");

    /// <summary>The tests keep their icons in a folder of their own.</summary>
    private static string Place(Environment.SpecialFolder folder) => StreamSetup.IsTest ? StreamSetup.Folder : Environment.GetFolderPath(folder);

    public static void Add(string file)
    {
        object link = Link(file);
        void Set(string name, string value) => link.GetType().InvokeMember(name, BindingFlags.SetProperty, null, link, [value]);
        Set("TargetPath", Application.ExecutablePath);
        Set("WorkingDirectory", AppDomain.CurrentDomain.BaseDirectory);
        Set("Description", "Play Stardew Valley with a friend on Xbox");
        link.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
    }

    /// <summary>Whether the icon is there and opens this copy of FarmLink, not one that was moved or deleted.</summary>
    public static bool IsRight(string file) => File.Exists(file)
        && string.Equals((string)Link(file).GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, Link(file), null), Application.ExecutablePath, StringComparison.OrdinalIgnoreCase);

    private static object Link(string file)
    {
        Type type = Type.GetTypeFromProgID("WScript.Shell");
        return type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, Activator.CreateInstance(type), [file]);
    }
}
