using HarmonyLib;
using StardewValley;
using StardewValley.SDKs;

namespace FarmLink.Patches;

/// <summary>Leaves Steam out of the friend's copy, so what they do doesn't unlock achievements on the host's account.</summary>
internal static class NoSteam
{
    public static void Apply() => AccessTools.Field(typeof(Program), "_sdk").SetValue(null, new NullSDKHelper());
}
