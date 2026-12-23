using System;
using System.IO;
using System.Text.Json;
using StardewValley;

namespace FarmLink;

/// <summary>What FarmLink remembers between launches. Each copy keeps its own file next to its game settings.</summary>
internal sealed class SavedState
{
    /// <summary>Host: the farm that opened last.</summary>
    public string? LastFarm { get; set; }

    /// <summary>Friend: the farmer they play.</summary>
    public long FarmerId { get; set; }

    /// <summary>Friend: when they were last seen in a farm.</summary>
    public DateTime LastInFarm { get; set; }

    private static string FilePath => Path.Combine(Program.GetAppDataFolder(), "farmlink.json");

    public static SavedState Load()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<SavedState>(File.ReadAllText(FilePath)) ?? new() : new();
        }
        catch (JsonException)
        {
            return new(); // an unreadable file only costs the friend one extra choice
        }
    }

    public void Save()
    {
        string temporary = FilePath + ".new";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this));
        File.Move(temporary, FilePath, overwrite: true);
    }
}
