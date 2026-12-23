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
    private const string RuleName = "FarmLink phone play", ZipSwitch = "--zip=";
    private const int DefaultPort = 8087;
    private static readonly Guid Downloads = new("374DE290-123F-4565-9164-39C4925E467B");
    private static readonly UTF8Encoding NoMark = new(false);

    private static bool isAllowed;
    private static (string Path, DateTime Changed, bool IsRight) lastZip;
    private static Process? server;
    private static readonly Stopwatch sinceStart = new();
    private static IntPtr job;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)] private static extern string SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid folder, uint flags, IntPtr token);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateJobObject(IntPtr security, string? name);
    [DllImport("kernel32.dll")] private static extern bool SetInformationJobObject(IntPtr job, int kind, byte[] limits, int length);
    [DllImport("kernel32.dll")] private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    private static string Folder => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "phone");
    private static string Exe => Path.Combine(Folder, "web-server.exe");
    private static string Pages => Path.Combine(Folder, "static");
    private static string Settings => Path.Combine(Folder, "server", "config.json");

    public static bool IsAdded => File.Exists(Exe);
    public static bool IsRunning => server is { HasExited: false };

    /// <summary>The port in its settings, so that somebody can change it there.</summary>
    public static int Port => File.Exists(Settings) && Regex.Match(File.ReadAllText(Settings), "\"bind_address\"\\s*:\\s*\"[^\"]*:(\\d+)\"") is { Success: true } found ? int.Parse(found.Groups[1].Value) : DefaultPort;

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

        if (!File.Exists(Settings))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Settings)!);
            File.WriteAllText(Settings, Resources.Text("moonlight-web.json").Replace("{port}", DefaultPort.ToString()), NoMark);
        }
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
            if (isAllowed || (File.Exists(Settings) && File.ReadAllText(Settings).Contains("\"127.0.0.1:"))) // then only this PC can reach it, which needs no rule
                return true;
            try
            {
                object policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2")!)!;
                object rules = Get(policy, "Rules")!, rule = rules.GetType().InvokeMember("Item", BindingFlags.InvokeMethod, null, rules, [RuleName])!;
                isAllowed = string.Equals((string?)Get(rule, "ApplicationName"), Exe, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is TargetInvocationException or COMException or IOException or UnauthorizedAccessException) { } // there is no such rule
            return isAllowed;
        }
    }

    private static object? Get(object from, string name) => from.GetType().InvokeMember(name, BindingFlags.GetProperty, null, from, null);

    /// <summary>Let devices in the same home network reach it, and nobody else. Needs administrator rights.</summary>
    public static int Allow()
    {
        Firewall($"delete rule name=\"{RuleName}\"");
        Firewall($"delete rule name=all program=\"{Exe}\""); // Windows adds a rule that blocks it if somebody once said no
        return Firewall($"add rule name=\"{RuleName}\" dir=in action=allow program=\"{Exe}\" profile=any remoteip=localsubnet");
    }

    private static int Firewall(string what)
    {
        using Process tool = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "netsh.exe"), "advfirewall firewall " + what) { UseShellExecute = false, CreateNoWindow = true })!;
        tool.WaitForExit();
        return tool.ExitCode;
    }

    // ----- running it

    /// <summary>Start it if it isn't running. Windows ends it together with this program, even after a crash.</summary>
    public static void Start()
    {
        if (IsRunning)
            return;
        if (server != null && sinceStart.Elapsed < TimeSpan.FromSeconds(30)) // don't start it over and over
            throw new InvalidOperationException($"Moonlight Web closed right away. Maybe another program uses port {Port}.\n\nYou can choose another one at \"bind_address\" in this file, then open FarmLink again:\n{Settings}");
        foreach (Process old in Process.GetProcessesByName("web-server").Where(IsOurs)) // left over from a FarmLink that was replaced while it was open
        {
            old.Kill();
            old.WaitForExit();
        }
        WritePages();
        server = Process.Start(new ProcessStartInfo(Exe) { WorkingDirectory = Folder, UseShellExecute = false, CreateNoWindow = true })!;
        sinceStart.Restart();
        if (job == IntPtr.Zero)
        {
            job = CreateJobObject(IntPtr.Zero, null);
            byte[] limits = new byte[IntPtr.Size == 8 ? 144 : 112]; // JOBOBJECT_EXTENDED_LIMIT_INFORMATION
            limits[17] = 0x20; // LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE (0x2000)
            SetInformationJobObject(job, 9, limits, limits.Length);
        }
        AssignProcessToJobObject(job, server.Handle);
    }

    private static bool IsOurs(Process process)
    {
        try { return string.Equals(process.MainModule?.FileName, Exe, StringComparison.OrdinalIgnoreCase); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
    }
}
