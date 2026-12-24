using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace FarmLink.Starter;

/// <summary>Gives the phone's page a link that works everywhere and doesn't contain this home's address.</summary>
/// <remarks>
/// Cloudflare's program connects from this PC to Cloudflare, which hands out a new link every time (a "quick tunnel", without an account).
/// Only the page travels through it. The picture goes straight from the PC to the phone, and takes this way only if nothing else works.
/// </remarks>
internal static class Tunnel
{
    public const string Size = "56 MB", Terms = "https://www.cloudflare.com/website-terms/";
    private const string Version = "2026.12.2", Fingerprint = "6957105acaf646bd45a85f651057bde93738a7124dc41d6324f8abfe530a7264";
    private const string Download = "https://github.com/cloudflare/cloudflared/releases/download/" + Version + "/cloudflared-windows-amd64.exe";
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(20);

    private static readonly object Starting = new();
    private static readonly Stopwatch sinceStart = new();
    private static Process? program;
    private static string address = "";
    private static bool isConnected;

    private static string Exe => Path.Combine(PhonePlay.Folder, "cloudflared.exe");

    /// <summary>A test has its door on this PC only, and no real tunnel.</summary>
    private static bool IsPretended => StreamSetup.IsTest && Environment.GetEnvironmentVariable("FARMLINK_TEST_TUNNEL") != null;

    public static bool IsAdded => IsPretended || File.Exists(Exe);

    /// <summary>The page's address on the internet, or nothing while there is none.</summary>
    public static string Address => IsPretended ? $"http://127.0.0.1:{PhonePlay.Port}" : program is { HasExited: false } && isConnected ? address : "";

    /// <summary>Download it from Cloudflare's own page on GitHub. Refuses anything but the version that FarmLink was tested with.</summary>
    public static Task Add(Action<int> tellPercent) => Starter.Download.Get(Download, Fingerprint, Exe, tellPercent);

    /// <summary>Run it as long as it's needed.</summary>
    public static void Keep(bool isNeeded)
    {
        lock (Starting)
        {
            if (IsPretended)
                return;
            bool isRunning = program is { HasExited: false };
            if (!isNeeded || !IsAdded)
            {
                if (isRunning)
                    program!.Kill();
                program = null;
                sinceStart.Reset();
                return;
            }
            if (isRunning || (sinceStart.IsRunning && sinceStart.Elapsed < Pause))
                return;
            Children.EndOld(Exe);
            (address, isConnected) = ("", false);
            string settings = Path.Combine(PhonePlay.Folder, "server", "tunnel.yml");
            Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
            File.WriteAllText(settings, "# Empty on purpose: FarmLink's link has nothing to do with other tunnels on this PC.\n");
            Process started = new()
            {
                StartInfo = new ProcessStartInfo(Exe, $"tunnel --config \"{settings}\" --no-autoupdate --url http://127.0.0.1:{PhonePlay.Port}")
                    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, WorkingDirectory = PhonePlay.Folder },
            };
            started.ErrorDataReceived += (_, line) =>
            {
                if (started != program || line.Data == null)
                    return;
                if (Regex.Match(line.Data, @"https://(?!api\.)[a-z0-9-]+\.trycloudflare\.com") is { Success: true } found)
                    address = found.Value;
                isConnected |= line.Data.Contains("Registered tunnel connection");
            };
            program = started;
            started.Start();
            started.BeginErrorReadLine();
            Children.Add(started);
            sinceStart.Restart();
        }
    }
}
