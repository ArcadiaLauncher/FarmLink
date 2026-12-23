using System.Net;
using HarmonyLib;
using Lidgren.Network;

namespace FarmLink.Patches;

/// <summary>Limits the game's own connection to this PC, so the farm isn't open to the network and Windows Firewall has nothing to ask.</summary>
internal static class OnlyThisPc
{
    public static void Apply(Harmony harmony) =>
        harmony.Patch(AccessTools.Constructor(typeof(NetPeerConfiguration), new[] { typeof(string) }), postfix: new HarmonyMethod(typeof(OnlyThisPc), nameof(AfterCreate)));

    private static void AfterCreate(NetPeerConfiguration __instance) => __instance.LocalAddress = IPAddress.Loopback;
}
