using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace FarmLink.Starter;

/// <summary>Installs the free programs that FarmLink needs: SMAPI for mods, Sunshine for the stream and ViGEmBus for the friend's controller.</summary>
/// <remarks>
/// They come from their own pages and install themselves, only without their questions. SMAPI just goes into the game's folder. The other two need
/// administrator rights, so they are installed together with <see cref="StreamSetup.Run"/>, and Windows asks once.
/// </remarks>
internal static class Installer
{
    public const string FromSwitch = "--from=";
    private const string Smapi = "SMAPI-4.5.2-installer.zip", Sunshine = "Sunshine-Windows-AMD64-installer.msi", Controllers = "ViGEmBus_1.22.0_x64_x86_arm64.exe";
    private const int NeedsRestart = 3010, SunshineFailed = 11, ControllersFailed = 12, ControllersNeedRestart = 13;
    private static readonly TimeSpan SmapiLimit = TimeSpan.FromSeconds(90), InstallLimit = TimeSpan.FromMinutes(5), ServiceLimit = TimeSpan.FromSeconds(30);

    private sealed class Part(string name, int megabytes, string file, string page, string fingerprint, Func<bool> isThere)
    {
        public readonly string Name = name, File = file, Page = page, Fingerprint = fingerprint;
        public readonly int Megabytes = megabytes;
        public readonly Func<bool> IsThere = isThere;
    }

    private static readonly Part[] Parts =
    [
        new("SMAPI", 42, Smapi, "https://github.com/Pathoschild/SMAPI/releases/download/4.5.2/", "dd01ddca7b566bfe0d3b3d2d03833496abc56c53da976241f2ab443f5484acc4", () => File.Exists(Program.GamePath)),
        new("Sunshine", 34, Sunshine, "https://github.com/LizardByte/Sunshine/releases/download/v2026.914.233613/", "1d7fed8beecd5889dc7ff14cf9f42d6d38f37c3066c13c6c2a5f4e91847e0ccf", () => StreamSetup.HasSunshine),
        new("ViGEmBus", 6, Controllers, "https://github.com/nefarius/ViGEmBus/releases/download/v1.22.0/", "89220a7865076b342892f98865f3499fb7c4cfd673159e89d352c360fd014c6a", () => StreamSetup.HasControllers),
    ];

    private static Part[] Missing => Parts.Where(part => !part.IsThere()).ToArray();

    /// <summary>The names of the programs that aren't there yet, as in "SMAPI, Sunshine and ViGEmBus". Empty if there is nothing to install.</summary>
    public static string MissingNames => string.Join(", ", Missing.Select(part => part.Name)) is var names && names.LastIndexOf(", ", StringComparison.Ordinal) is >= 0 and var last
        ? names.Substring(0, last) + " and " + names.Substring(last + 2) : names;

    public static int MissingMegabytes => Missing.Sum(part => part.Megabytes);

    /// <summary>Where the downloads are until everything is installed.</summary>
    public static string Folder => StreamSetup.IsTest ? Path.Combine(StreamSetup.Folder, "setup files") : Path.Combine(Path.GetTempPath(), "FarmLink-setup");

    /// <summary>Download what is missing, and install what needs no administrator rights.</summary>
    public static async Task Prepare(Action<string> tell)
    {
        CleanUp();
        Directory.CreateDirectory(Folder);
        foreach (Part part in Missing)
        {
            tell($"Getting {part.Name}...");
            await Download.Get(part.Page + part.File, part.Fingerprint, Path.Combine(Folder, part.File), percent => tell($"Getting {part.Name}: {percent}%"));
            if (part.File == Smapi)
            {
                tell("Installing SMAPI...");
                await Task.Run(InstallSmapi);
            }
        }
    }

    public static void CleanUp()
    {
        if (Directory.Exists(Folder))
            Directory.Delete(Folder, recursive: true);
    }

    private static void InstallSmapi()
    {
        string game = Path.GetDirectoryName(Program.GamePath)!, files = Path.Combine(Folder, "smapi");
        ZipFile.ExtractToDirectory(Path.Combine(Folder, Smapi), files);
        string installer = Directory.GetFiles(files, "SMAPI.Installer.exe", SearchOption.AllDirectories).First();
        using Process smapi = Process.Start(new ProcessStartInfo(installer, $"--install --game-path \"{game}\" --no-prompt")
            { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Path.GetDirectoryName(installer) })!; // it needs a console window, even if nobody sees it
        if (!smapi.WaitForExit((int)SmapiLimit.TotalMilliseconds))
            smapi.Kill(); // after a problem it waits for a key
        if (!File.Exists(Program.GamePath))
            throw new InvalidOperationException("SMAPI didn't install. Close Stardew Valley and try again, or get it from smapi.io.");
    }

    // ----- with administrator rights

    /// <summary>Install the downloaded programs, then set up the streaming.</summary>
    public static int Run(string[] args)
    {
        StreamSetup.UseTestFolder(args);
        string from = args.First(arg => arg.StartsWith(FromSwitch)).Substring(FromSwitch.Length);
        if (!StreamSetup.HasSunshine && !(Start(from, Sunshine, file => ("msiexec.exe", $"/i \"{file}\" /qn /norestart")) && Soon(() => StreamSetup.HasSunshine)))
            return SunshineFailed;
        if (!StreamSetup.HasControllers)
        {
            if (!Start(from, Controllers, file => (file, "/exenoui /qn /norestart")))
                return ControllersFailed;
            if (!Soon(() => StreamSetup.HasControllers))
                return ControllersNeedRestart;
        }
        return StreamSetup.Run(args);
    }

    /// <summary>What a result of <see cref="Run"/> means.</summary>
    public static string Explain(int result) => result switch
    {
        SunshineFailed => "Sunshine didn't install. Restart the PC and try again.",
        ControllersFailed => "ViGEmBus didn't install. Restart the PC and try again.",
        ControllersNeedRestart => "Almost done! Restart the PC, open FarmLink again and click \"Set up\".",
        _ => "The setup didn't work.\n\n" + StreamSetup.LastNote,
    };

    /// <summary>Check a file again and run it. It can't be exchanged in between, because it stays open here.</summary>
    private static bool Start(string folder, string name, Func<string, (string Program, string Arguments)> command)
    {
        string path = Path.Combine(folder, name);
        if (!File.Exists(path))
            return false;
        using FileStream locked = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (!Download.IsRight(locked, Parts.First(part => part.File == name).Fingerprint))
            return false;
        (string program, string arguments) = command(path);
        if (StreamSetup.IsTest)
        {
            StreamSetup.PretendInstalled(name, $"{Path.GetFileName(program)} {arguments}");
            return true;
        }
        try
        {
            using Process installer = Process.Start(new ProcessStartInfo(program, arguments) { UseShellExecute = false, CreateNoWindow = true })!;
            return installer.WaitForExit((int)InstallLimit.TotalMilliseconds) && installer.ExitCode is 0 or NeedsRestart;
        }
        catch (Win32Exception) { return false; }
    }

    private static bool Soon(Func<bool> isThere)
    {
        for (Stopwatch waiting = Stopwatch.StartNew(); !isThere(); Thread.Sleep(500))
            if (waiting.Elapsed > ServiceLimit)
                return false;
        return true;
    }
}
