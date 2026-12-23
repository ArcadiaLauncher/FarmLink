using System;

namespace FarmLink;

/// <summary>Which of the two copies of the game this is.</summary>
internal enum Role { Host, Friend }

/// <summary>The FarmLink switches this copy of the game was started with.</summary>
internal sealed record LaunchOptions(Role Role, bool Windowed, string? DataFolder, int? Display)
{
    /// <returns>Null if the game was started the normal way. FarmLink leaves it alone then.</returns>
    public static LaunchOptions? Parse(string[] args)
    {
        Role? role = null;
        bool windowed = false;
        string? dataFolder = null;
        int? display = null;

        foreach (string arg in args)
        {
            if (arg == "--farmlink-host")
                role = Role.Host;
            else if (arg == "--farmlink-friend")
                role = Role.Friend;
            else if (arg == "--farmlink-windowed")
                windowed = true;
            else if (ValueOf(arg, "--farmlink-data=") is { } folder)
                dataFolder = folder;
            else if (ValueOf(arg, "--farmlink-display=") is { } text && int.TryParse(text, out int index))
                display = index;
        }

        return role is { } known ? new LaunchOptions(known, windowed, dataFolder, display) : null;
    }

    private static string? ValueOf(string arg, string name) =>
        arg.StartsWith(name, StringComparison.Ordinal) ? arg[name.Length..] : null;
}
