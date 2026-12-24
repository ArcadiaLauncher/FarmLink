using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace FarmLink.Starter;

/// <summary>Gets new versions of FarmLink from its own releases on GitHub and puts them in place of this one.</summary>
/// <remarks>
/// Sends nothing but the question for the newest release. The download has to have the fingerprint that GitHub names and hold
/// exactly the version it's called. A file named no-updates.txt next to this program switches all of it off.
/// </remarks>
internal static class Updater
{
    public const string UpdatedSwitch = "--updated=", QuietSwitch = "--quiet", MinimizedSwitch = "--minimized", WaitSwitch = "--wait";
    private const string Releases = "https://api.github.com/repos/ArcadiaLauncher/FarmLink/releases/latest", Downloads = "https://github.com/ArcadiaLauncher/FarmLink/releases/download/", TestSwitch = "--updates=";
    private const int MostBytes = 20_000_000;
    private static readonly TimeSpan Pause = TimeSpan.FromMinutes(10);
    private static readonly string[] Files = ["FarmLink.dll", "manifest.json", "FarmLink.exe"]; // this program last: with it, the update is complete

    private static readonly Stopwatch sinceLook = new();
    private static string lastAnswer = "";
    private static Dictionary<string, byte[]>? ready;

    private static string Home => AppDomain.CurrentDomain.BaseDirectory;
    private static string? TestServer => StreamSetup.IsTest ? Environment.GetCommandLineArgs().FirstOrDefault(arg => arg.StartsWith(TestSwitch))?.Substring(TestSwitch.Length) : null;

    /// <summary>The version that is downloaded and waits for its moment, or nothing.</summary>
    public static Version? Waiting { get; private set; }

    public static Version Current => Short(Assembly.GetExecutingAssembly().GetName().Version);

    /// <summary>Whether it's time to look again. The tests have a server of their own, and never ask the real one.</summary>
    public static bool IsDue => Waiting == null && !(sinceLook.IsRunning && sinceLook.Elapsed < Pause) && (!StreamSetup.IsTest || TestServer != null)
        && !File.Exists(Path.Combine(Home, "no-updates.txt"));

    /// <summary>Look for a newer version and download it. Without internet nothing happens, and the next try comes later.</summary>
    public static void Look()
    {
        sinceLook.Restart();
        try
        {
            if (!Removal.IsModFolder)
                return;
            string answer = Encoding.UTF8.GetString(Get(TestServer ?? Releases, 1_000_000));
            if (answer == lastAnswer)
                return;
            Dictionary<string, object> release = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(answer);
            if (Regex.Match((string)release["tag_name"], @"^v(\d+\.\d+\.\d+)$") is not { Success: true } name || new Version(name.Groups[1].Value) is not { } version || version <= Current)
            {
                lastAnswer = answer;
                return;
            }
            Dictionary<string, object> file = ((object[])release["assets"]).Cast<Dictionary<string, object>>().First(asset => (string)asset["name"] == "FarmLink.zip");
            string place = (string)file["browser_download_url"];
            if (TestServer == null && !place.StartsWith(Downloads))
                return;
            byte[] zip = Get(place, MostBytes);
            using (SHA256 sha = SHA256.Create())
                if ("sha256:" + string.Concat(sha.ComputeHash(zip).Select(digit => digit.ToString("x2"))) != (string)file["digest"])
                    return; // it isn't complete, so try again later
            ready = Unpack(zip);
            if (!Encoding.UTF8.GetString(ready["manifest.json"]).Contains($"\"Version\": \"{version}\""))
                return;
            Waiting = version;
        }
        catch (Exception) { } // no internet, or GitHub answers something unexpected. FarmLink works without it
    }

    /// <summary>Put the new files in place of the old ones: all of them, or none. The caller makes sure that no copy of the game uses them.</summary>
    public static void Install()
    {
        try
        {
            CleanUp(); // so that every .old file belongs to this update
            foreach (string name in Files)
                File.WriteAllBytes(New(name), ready![name]);
            if (Short(AssemblyName.GetAssemblyName(New("FarmLink.exe")).Version) != Waiting)
                throw new InvalidDataException("The new version isn't what it's called."); // it would update itself again and again
            foreach (string name in Files)
                File.Replace(New(name), Path.Combine(Home, name), Old(name)); // Windows allows this even for a program that is running
        }
        catch
        {
            foreach (string name in Files.Where(name => File.Exists(Old(name))))
                GiveBack(name);
            CleanUp();
            throw;
        }
    }

    /// <summary>Put an old file back in its place. If that fails, this stops before anything is deleted.</summary>
    private static void GiveBack(string name)
    {
        string place = Path.Combine(Home, name);
        if (File.Exists(place))
            File.Replace(Old(name), place, null);
        else
            File.Move(Old(name), place); // Windows took the old one away, but couldn't put the new one there
    }

    /// <summary>Open the new version. It waits until this one is closed.</summary>
    public static void OpenNew(params string[] switches)
    {
        IEnumerable<string> same = Environment.GetCommandLineArgs().Skip(1).Where(arg => arg != "app" && arg != QuietSwitch && arg != MinimizedSwitch && arg != WaitSwitch && !arg.StartsWith(UpdatedSwitch));
        string arguments = string.Join(" ", new[] { "app", UpdatedSwitch + Process.GetCurrentProcess().Id }.Concat(switches).Concat(same).Select(arg => $"\"{arg}\""));
        Process.Start(new ProcessStartInfo(Path.Combine(Home, "FarmLink.exe"), arguments) { UseShellExecute = false })?.Dispose();
    }

    /// <summary>Wait for the end of the old version if this is the new one, and delete what it left. Returns whether this is the first start after an update.</summary>
    public static bool Finish(string[] args)
    {
        bool isNew = int.TryParse(args.FirstOrDefault(arg => arg.StartsWith(UpdatedSwitch))?.Substring(UpdatedSwitch.Length), out int before);
        if (isNew)
        {
            try
            {
                using Process old = Process.GetProcessById(before);
                old.WaitForExit(60_000);
            }
            catch (ArgumentException) { } // it's closed already
        }
        CleanUp();
        return isNew;
    }

    private static void CleanUp()
    {
        foreach (string file in Leftovers)
        {
            try { File.Delete(Path.Combine(Home, file)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // still in use: the next start deletes it
        }
    }

    /// <summary>The names of files that can be here for a moment during an update.</summary>
    public static IEnumerable<string> Leftovers => Files.SelectMany(name => new[] { name + ".new", name + ".old" });

    private static string New(string name) => Path.Combine(Home, name + ".new");
    private static string Old(string name) => Path.Combine(Home, name + ".old");
    private static Version Short(Version version) => new(version.Major, version.Minor, version.Build);

    private static Dictionary<string, byte[]> Unpack(byte[] zip)
    {
        using ZipArchive package = new(new MemoryStream(zip));
        return Files.ToDictionary(name => name, name =>
        {
            ZipArchiveEntry entry = package.GetEntry("FarmLink/" + name) ?? throw new InvalidDataException($"{name} is missing.");
            using Stream from = entry.Open();
            return Read(from, MostBytes);
        });
    }

    private static byte[] Get(string address, int most)
    {
        HttpWebRequest request = WebRequest.CreateHttp(address);
        request.UserAgent = "FarmLink"; // GitHub doesn't answer without a name
        request.Timeout = request.ReadWriteTimeout = 15_000;
        using WebResponse answer = request.GetResponse();
        using Stream from = answer.GetResponseStream();
        return Read(from, most);
    }

    private static byte[] Read(Stream from, int most)
    {
        using MemoryStream all = new();
        byte[] piece = new byte[1 << 16];
        for (int count; (count = from.Read(piece, 0, piece.Length)) > 0;)
        {
            all.Write(piece, 0, count);
            if (all.Length > most)
                throw new InvalidDataException("This is far too big.");
        }
        return all.ToArray();
    }
}
