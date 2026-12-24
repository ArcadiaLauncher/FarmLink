using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace FarmLink.Starter;

/// <summary>Lets the friend play in a phone's browser: runs Moonlight Web next to FarmLink, with FarmLink's own start page and touch controls.</summary>
/// <remarks>Moonlight Web is somebody else's program (GPL-3.0), so everybody downloads it from its own page. It connects to Sunshine like any Moonlight does.</remarks>
internal static class PhonePlay
{
    private const string Version = "3.1.1", FileName = "moonlight-web-x86_64-pc-windows-gnu"; // the touch controls are made for this version
    private const string Fingerprint = "12cfba6017092bae179c90f2e6dd41c4509d0ee2a05af378bb7579a0b6f16a29";
    public const string Download = "https://github.com/MrCreativ3001/moonlight-web-stream/releases/download/v" + Version + "/" + FileName + ".zip";
    private const string PageRule = "FarmLink phone play", PictureRule = "FarmLink phone picture", ZipSwitch = "--zip=";
    private const int DefaultPort = 8087;
    private static readonly Guid Downloads = new("374DE290-123F-4565-9164-39C4925E467B");
    private static readonly UTF8Encoding NoMark = new(false);

    private static bool isAllowed;
    private static (string Path, DateTime Changed, bool IsRight) lastZip;
    private static Process? server;
    private static string current = "";
    private static readonly Stopwatch sinceStart = new();
    private static readonly object Starting = new();
    private static bool isOver;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)] private static extern string SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid folder, uint flags, IntPtr token);

    public static string Folder => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "phone");
    private static string Exe => Path.Combine(Folder, "web-server.exe");
    public static string Pages => Path.Combine(Folder, "static");
    private static string Settings => Path.Combine(Folder, "server", "config.json");

    public static bool IsAdded => File.Exists(Exe);
    public static bool IsRunning => server is { HasExited: false };

    /// <summary>The port of the page. Somebody can choose another one in the settings file: there it's one higher, because Moonlight Web listens behind <see cref="PhoneDoor"/>.</summary>
    public static int Port
    {
        get
        {
            Match found = Regex.Match(File.Exists(Settings) ? File.ReadAllText(Settings) : "", "\"bind_address\"\\s*:\\s*\"([^\"]*):(\\d+)\"");
            return !found.Success ? DefaultPort : int.Parse(found.Groups[2].Value) - (found.Groups[1].Value == "127.0.0.1" ? 1 : 0); // before 0.6.0, it was the page's own port
        }
    }

    // ----- adding it

    /// <summary>The file in the Downloads folder, if it's there and complete.</summary>
    public static string? FindZip()
    {
        try
        {
            foreach (FileInfo file in new DirectoryInfo(SHGetKnownFolderPath(Downloads, 0, IntPtr.Zero)).GetFiles(FileName + "*.zip").OrderByDescending(file => file.LastWriteTime))
            {
                if (lastZip.Path != file.FullName || lastZip.Changed != file.LastWriteTime)
                    lastZip = (file.FullName, file.LastWriteTime, IsRight(file.FullName));
                if (lastZip.IsRight)
                    return file.FullName;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException) { } // the browser is still writing it
        return null;
    }

    private static bool IsRight(string zip)
    {
        using SHA256 sha = SHA256.Create();
        using FileStream file = File.OpenRead(zip);
        return string.Concat(sha.ComputeHash(file).Select(part => part.ToString("x2"))) == Fingerprint;
    }

    /// <summary>Unpack the downloaded file next to FarmLink. Refuses anything but the version that the controls are made for.</summary>
    public static void Add(string zip)
    {
        if (!IsRight(zip))
            throw new InvalidOperationException($"This isn't the right file, or the download isn't complete. FarmLink needs Moonlight Web {Version}.");
        const string Inside = "package/";
        using ZipArchive archive = ZipFile.OpenRead(zip);
        foreach (ZipArchiveEntry entry in archive.Entries.Where(entry => entry.FullName.StartsWith(Inside) && entry.Name != ""))
        {
            string target = Path.GetFullPath(Path.Combine(Folder, entry.FullName.Substring(Inside.Length)));
            if (!target.StartsWith(Folder + Path.DirectorySeparatorChar))
                continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: true);
        }
        WritePages();
    }

    public static int AddFromCommand(string[] args)
    {
        Add(args.First(arg => arg.StartsWith(ZipSwitch)).Substring(ZipSwitch.Length));
        return 0;
    }

    /// <summary>Put FarmLink's pages and pictures into it, and the touch controls onto the page with the stream. Done at every start, so they are as new as FarmLink.</summary>
    private static void WritePages()
    {
        string pictures = Path.Combine(Pages, "farmlink");
        Directory.CreateDirectory(pictures);
        foreach (string name in Assembly.GetExecutingAssembly().GetManifestResourceNames().Where(name => name.StartsWith("phone/")))
            Write(name, Path.Combine(Pages, name.Substring("phone/".Length).Replace("img/", "farmlink/")));
        foreach (string name in new[] { "farmlink.ttf", "farmlink-bold.ttf", "frame.png", "logo.png", "farm-spring.png", "farm-summer.png", "farm-fall.png", "farm-winter.png" })
            Write(name, Path.Combine(pictures, name));

        string stream = Path.Combine(Pages, "stream.html"), page = File.ReadAllText(stream);
        const string Before = "<script src=./config.js></script>", Mine = "<link rel=stylesheet href=controls.css><script src=controls.js></script>";
        if (!page.Contains(Mine))
        {
            if (!page.Contains(Before))
                throw new InvalidOperationException("Moonlight Web's page looks different than expected. Delete the folder \"phone\" next to FarmLink.exe and add it again.");
            page = page.Replace(Before, Mine + Before).Replace("user-scalable=no", "user-scalable=no,viewport-fit=cover")
                .Replace("<title>Stream</title>", "<title>Stardew Valley</title><meta name=mobile-web-app-capable content=yes><meta name=apple-mobile-web-app-capable content=yes>");
            File.WriteAllText(stream, page, NoMark);
        }

    }

    /// <summary>Its settings for right now: who may talk to it, and how phones outside of the house reach the picture.</summary>
    private static string WantedSettings()
    {
        string old = File.Exists(Settings) ? File.ReadAllText(Settings) : "";
        string sunshine = Regex.Match(old, "\"default_http_port\"\\s*:\\s*(\\d+)") is { Success: true } found ? found.Groups[1].Value : "47989";
        bool isOpen = Outside.IsOn && Outside.IsOpenForPhones && Outside.Address != "";
        return Resources.Text("moonlight-web.json").Replace("{port}", $"{Port + 1}").Replace("{sunshine}", sunshine).Replace("{line}", PhoneDoor.SecretLine)
            .Replace("{helpers}", Outside.IsOn && !StreamSetup.IsTest ? "{ \"urls\": [\"stun:stun.cloudflare.com:3478\"] }" : "")
            .Replace("{ports}", isOpen ? $"{{ \"min\": {Outside.FirstPhonePort}, \"max\": {Outside.LastPhonePort} }}" : "null")
            .Replace("{outside}", isOpen ? $"{{ \"ips\": [\"{Outside.Address}\"], \"ice_candidate_type\": \"srflx\" }}" : "null");
    }

    private static void Write(string resource, string path)
    {
        using Stream from = Resources.Open(resource);
        using FileStream to = File.Create(path);
        from.CopyTo(to);
    }

    // ----- the door in Windows' firewall

    /// <summary>Whether Windows lets phones at home reach it. Without that, Windows would ask in the middle of a game.</summary>
    public static bool IsAllowed
    {
        get
        {
            if (isAllowed || StreamSetup.IsTest) // a test only talks to itself, which needs no rule
                return true;
            try
            {
                isAllowed = HasRule(PageRule, Myself) && HasRule(PictureRule, Exe);
            }
            catch (COMException) { } // Windows' firewall doesn't answer
            return isAllowed;
        }
    }

    /// <summary>Whether there is anything in Windows' firewall to take away again.</summary>
    public static bool HasRules => !StreamSetup.IsTest && (HasRule(PageRule, Myself) || HasRule(PictureRule, Exe));

    private static bool HasRule(string name, string program)
    {
        try
        {
            object rules = Get(Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2")!)!, "Rules")!;
            return rules.GetType().InvokeMember("Item", BindingFlags.InvokeMethod, null, rules, [name]) is { } rule
                && string.Equals((string?)Get(rule, "ApplicationName"), program, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is TargetInvocationException or COMException or IOException or UnauthorizedAccessException) { return false; } // there is no such rule
    }

    private static object? Get(object from, string name) => from.GetType().InvokeMember(name, BindingFlags.GetProperty, null, from, null);

    private static string Myself => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "FarmLink.exe");

    /// <summary>Let devices in the same home network open the page. The picture's ports are only open during a game and only answer the phone that opened the page. Needs administrator rights.</summary>
    public static int Allow()
    {
        Forget();
        return Firewall($"add rule name=\"{PageRule}\" dir=in action=allow program=\"{Myself}\" protocol=tcp profile=any remoteip=localsubnet")
            + Firewall($"add rule name=\"{PictureRule}\" dir=in action=allow program=\"{Exe}\" protocol=udp profile=any");
    }

    /// <summary>Take FarmLink's rules out of Windows' firewall. Needs administrator rights.</summary>
    public static void Forget()
    {
        if (StreamSetup.IsTest)
            return;
        foreach (string name in new[] { PageRule, PictureRule })
            Firewall($"delete rule name=\"{name}\"");
        foreach (string program in new[] { Myself, Exe })
            Firewall($"delete rule name=all program=\"{program}\""); // Windows adds a rule that blocks it if somebody once said no
    }

    private static int Firewall(string what)
    {
        using Process tool = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "netsh.exe"), "advfirewall firewall " + what) { UseShellExecute = false, CreateNoWindow = true })!;
        tool.WaitForExit();
        return tool.ExitCode;
    }

    // ----- running it

    /// <summary>Start it if it isn't running, and again when its settings have to change, but not while somebody plays. Windows ends it together with this program, even after a crash.</summary>
    public static void Start(bool friendPlays)
    {
        lock (Starting)
            if (!isOver)
                Keep(friendPlays);
    }

    /// <summary>End it for good, because FarmLink is being removed.</summary>
    public static void Stop()
    {
        lock (Starting)
        {
            isOver = true;
            if (!IsRunning)
                return;
            server!.Kill();
            server.WaitForExit();
        }
    }

    private static void Keep(bool friendPlays)
    {
        string wanted = WantedSettings();
        if (IsRunning)
        {
            if (friendPlays || wanted == current)
                return;
            server!.Kill();
            server.WaitForExit();
        }
        else if (server != null && sinceStart.Elapsed < TimeSpan.FromSeconds(30)) // don't start it over and over
            throw new InvalidOperationException($"Moonlight Web closed right away. {OtherPort(Port + 1)}");
        Children.EndOld(Exe);
        WritePages();
        Directory.CreateDirectory(Path.GetDirectoryName(Settings)!);
        File.WriteAllText(Settings, wanted, NoMark);
        current = wanted;
        try { PhoneDoor.Open(Port, Port + 1, onlyThisPc: StreamSetup.IsTest); }
        catch (System.Net.Sockets.SocketException) { throw new InvalidOperationException($"The phone's page can't open. {OtherPort(Port)}"); }
        server = Process.Start(new ProcessStartInfo(Exe) { WorkingDirectory = Folder, UseShellExecute = false, CreateNoWindow = true })!;
        sinceStart.Restart();
        Children.Add(server);
    }

    private static string OtherPort(int port) => $"Maybe another program uses port {port}.\n\nYou can choose another one at \"bind_address\" in this file, then open FarmLink again:\n{Settings}";
}
