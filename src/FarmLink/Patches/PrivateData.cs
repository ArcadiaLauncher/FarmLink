using System.IO;
using HarmonyLib;
using StardewValley;

namespace FarmLink.Patches;

/// <summary>Keeps this copy's settings in a folder of its own, so the two copies never write the same file.</summary>
internal static class PrivateData
{
    private static string Folder = null!;

    public static void Apply(Harmony harmony, string folder)
    {
        Folder = folder;
        HarmonyMethod prefix = new(typeof(PrivateData), nameof(BeforeGetFolder));
        harmony.Patch(AccessTools.Method(typeof(Program), nameof(Program.GetAppDataFolder)), prefix: prefix);
        harmony.Patch(AccessTools.Method(typeof(Program), nameof(Program.GetLocalAppDataFolder)), prefix: prefix);
    }

    private static bool BeforeGetFolder(string? subfolder, bool createIfMissing, ref string __result)
    {
        __result = subfolder == null ? Folder : Path.Combine(Folder, subfolder);
        if (createIfMissing)
            Directory.CreateDirectory(__result);
        return false;
    }
}
