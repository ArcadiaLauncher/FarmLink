using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace FarmLink.Starter;

/// <summary>Gives Sunshine, the streaming program, the settings that FarmLink needs, and knows whether it has them.</summary>
internal static class StreamSetup
{
    public const string SteamSpeakers = "Steam Streaming Speakers"; // an output that nobody hears on the PC
    private const string Service = "SunshineService", ControllerDriver = "ViGEmBus", Backup = ".before-farmlink";
    public const string FolderSwitch = "--folder=", PhoneName = "farmlink"; // the name of the phone's page in Sunshine's list
    private const string NothingInstalled = "--nothing-installed"; // a test pretends that the PC is new
    private static readonly TimeSpan ServiceLimit = TimeSpan.FromSeconds(60), ScreensLimit = TimeSpan.FromSeconds(60);
    private static readonly UTF8Encoding NoMark = new(false);

    /// <summary>Where Sunshine keeps its settings. The tests use a folder of their own.</summary>
    public static string Folder { get; private set; } = Path.Combine(Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Sunshine", "config");

    public static bool IsTest { get; private set; }

    /// <summary>What a test's program has to tell the ones that it starts.</summary>
    public static string TestSwitches => IsTest ? $" \"{FolderSwitch}{Folder}\"" + (IsNew ? " " + NothingInstalled : "") : "";

    /// <summary>Use the folder behind --folder= instead of the real one, if there is one.</summary>
    public static void UseTestFolder(string[] args)
    {
        if (args.FirstOrDefault(arg => arg.StartsWith(FolderSwitch)) is { } folder)
            (Folder, IsTest) = (folder.Substring(FolderSwitch.Length), true);
    }

    public static bool HasSunshine => IsNew ? IsPretended("Sunshine") : StateOf(Service) != null;
    public static bool HasControllers => IsNew ? IsPretended("ViGEmBus") : StateOf(ControllerDriver, driver: true) != null;
    public static bool IsInstalled => HasSunshine && HasControllers;
    public static bool IsRunning => StateOf(Service) == ServiceControllerStatus.Running;

    /// <summary>Whether Sunshine already starts this copy of FarmLink, on the friend's screen and with the friend's sound.</summary>
    public static bool IsDone => IsOurs(Folder) && Read(Folder, "sunshine.conf") is { } settings
        && Regex.IsMatch(settings, "^output_name = .+$", RegexOptions.Multiline)
        && settings.Contains("audio_sink = " + SteamSpeakers) == HostSound.Exists(SteamSpeakers);

    /// <summary>Whether Sunshine has settings from somebody else, which would be replaced.</summary>
    public static bool HasOtherSettings => Read(Folder, "apps.json") is { } apps && !apps.Contains("FarmLink.exe");

    /// <summary>The user name of Sunshine's login, or nothing if there is none yet.</summary>
    public static string LoginName => Regex.Match(Read(Folder, "sunshine_state.json") ?? "", "\"username\"\\s*:\\s*\"([^\"]*)\"").Groups[1].Value;

    public static bool HasLogin => LoginName != "";

    /// <summary>The names of the Xboxes and phones that may connect.</summary>
    public static string[] Devices
    {
        get
        {
            string state = Read(Folder, "sunshine_state.json") ?? "";
            int list = state.IndexOf("\"named_devices\"", StringComparison.Ordinal);
            return list < 0 ? [] : Regex.Matches(state.Substring(list), "\"name\"\\s*:\\s*\"([^\"]*)\"").Cast<Match>().Select(name => name.Groups[1].Value).ToArray();
        }
    }

    /// <summary>Write the settings and restart Sunshine twice: once so that it lists the screens, and once to use the friend's. Needs administrator rights.</summary>
    public static int Run(string[] args)
    {
        UseTestFolder(args); // the tests leave the real Sunshine alone
        string folder = Folder;
        try
        {
            if (!IsTest && StateOf(Service) == null)
                throw new InvalidOperationException("Sunshine isn't installed.");
            KeepOldSettings(folder);

            string poster = Poster(folder), exe = Assembly.GetExecutingAssembly().Location;
            Directory.CreateDirectory(Path.GetDirectoryName(poster)!);
            using (Stream picture = Resources.Open("poster.png"))
            using (FileStream file = File.Create(poster))
                picture.CopyTo(file);
            string game = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(exe)!, "..", ".."));
            string apps = Resources.Text("apps.json").Replace("{game}\\\\Mods\\\\FarmLink\\\\FarmLink.exe", Escaped(exe)).Replace("{game}", Escaped(game)).Replace("{poster}", Escaped(poster));
            string settings = Resources.Text("sunshine.conf").TrimEnd() + "\n" + (HostSound.Exists(SteamSpeakers)
                ? $"audio_sink = {SteamSpeakers}\nvirtual_sink = none\ninstall_steam_audio_drivers = disabled\n"
                : "install_steam_audio_drivers = enabled\n"); // Sunshine adds that output when the first stream starts
            File.WriteAllText(Path.Combine(folder, "apps.json"), apps, NoMark);
            File.WriteAllText(Path.Combine(folder, "sunshine.conf"), settings, NoMark);

            if (args.FirstOrDefault(arg => arg.StartsWith(StreamLogin.PasswordSwitch)) is { } login)
                SetLogin(login.Substring(StreamLogin.PasswordSwitch.Length));
            DateTime before = DateTime.Now;
            if (!IsTest)
                Restart();
            string screen = FriendScreen(folder, !IsTest ? before : DateTime.MinValue)
                ?? throw new InvalidOperationException("No second monitor was found. Connect it, switch it on and try again.");
            File.WriteAllText(Path.Combine(folder, "sunshine.conf"), settings + $"output_name = {screen}\n", NoMark);
            if (!IsTest)
                Restart();
            Note(folder, "Done.");
            return 0;
        }
        catch (Exception ex)
        {
            Note(folder, ex is InvalidOperationException ? ex.Message : ex.ToString());
            return 1;
        }
    }

    /// <summary>Sunshine's program changes its login itself. Devices that are already connected stay.</summary>
    private static void SetLogin(string password)
    {
        string program = Path.GetFullPath(Path.Combine(Folder, "..", "sunshine.exe"));
        if (IsTest && !File.Exists(program))
            return;
        using (Process sunshine = Process.Start(new ProcessStartInfo(program, $"--creds {StreamLogin.User} {password}") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(program) })!)
            if (!sunshine.WaitForExit((int)ServiceLimit.TotalMilliseconds))
                sunshine.Kill();
        if (LoginName != StreamLogin.User)
            throw new InvalidOperationException("Sunshine didn't take the new login. Restart the PC and try again.");
    }

    private static bool IsNew => IsTest && Environment.GetCommandLineArgs().Contains(NothingInstalled);
    private static bool IsPretended(string program) => Directory.GetFiles(Folder, $"installed {program}*").Length > 0;

    /// <summary>What a test does instead of installing a program.</summary>
    public static void PretendInstalled(string file, string command) => File.WriteAllText(Path.Combine(Folder, "installed " + file + ".txt"), command);

    /// <summary>What the last setup said.</summary>
    public static string LastNote => Read(Folder, "farmlink-setup.txt")?.Trim() ?? "It didn't start.";

    private static void Note(string folder, string text)
    {
        try { File.WriteAllText(Path.Combine(folder, "farmlink-setup.txt"), text, NoMark); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // the exit code still says that it failed
    }

    /// <summary>Somebody may already use Sunshine for other games, so the first setup keeps a copy of their settings.</summary>
    private static void KeepOldSettings(string folder)
    {
        if (IsOurs(folder, anyCopy: true))
            return;
        foreach (string file in new[] { "apps.json", "sunshine.conf" }.Select(name => Path.Combine(folder, name)).Where(File.Exists))
            File.Copy(file, file + Backup, overwrite: true);
    }

    // ----- giving the settings back

    /// <summary>Whether Sunshine still has anything from FarmLink.</summary>
    public static bool IsThere => HasOurApp(Folder) || new[] { Poster(Folder), Path.Combine(Folder, "farmlink-setup.txt") }.Any(File.Exists);

    private static bool HasOurApp(string folder) => IsOurs(folder, anyCopy: true);
    private static string Poster(string folder) => Path.Combine(folder, "covers", "farmlink.png");

    /// <summary>Give Sunshine the settings from before FarmLink. Games and settings that somebody added since then stay. Needs administrator rights.</summary>
    public static int GiveBack()
    {
        string folder = Folder, apps = Path.Combine(folder, "apps.json"), settings = Path.Combine(folder, "sunshine.conf");
        try
        {
            bool wasOurs = HasOurApp(folder);
            if (wasOurs)
            {
                GiveBackApps(apps, Path.GetFullPath(Path.Combine(folder, "..", "assets", "apps.json")));
                GiveBackSettings(settings);
            }
            foreach (string file in new[] { apps + Backup, settings + Backup, Poster(folder) })
                File.Delete(file);
            GiveBackLogin(Path.Combine(folder, "sunshine_state.json"));
            if (wasOurs && !IsTest && StateOf(Service) == ServiceControllerStatus.Running)
                Restart();
            File.Delete(Path.Combine(folder, "farmlink-setup.txt"));
            return 0;
        }
        catch (Exception ex)
        {
            Note(folder, ex.Message);
            return 1;
        }
    }

    private static void GiveBackApps(string file, string standard)
    {
        JavaScriptSerializer json = new();
        Dictionary<string, object>? Parse(string path)
        {
            try { return File.Exists(path) ? json.DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object> : null; }
            catch (ArgumentException) { return null; } // it isn't complete
        }
        object[] Apps(Dictionary<string, object>? list) => list != null && list.TryGetValue("apps", out object apps) && apps is object[] all ? all : [];
        string? Name(object app) => app is Dictionary<string, object> game && game.TryGetValue("name", out object name) ? name as string : null;

        string original = File.Exists(file + Backup) ? file + Backup : standard;
        Dictionary<string, object>? now = Parse(file), before = Parse(file + Backup);
        object[] added = Apps(now).Where(app => !json.Serialize(app).Contains("FarmLink.exe") && !Apps(before).Any(old => Name(old) == Name(app))).ToArray();
        if (added.Length > 0)
        {
            Dictionary<string, object> list = before ?? now!;
            list["apps"] = Apps(before).Concat(added).ToArray();
            File.WriteAllText(file, json.Serialize(list), NoMark);
        }
        else if (File.Exists(original))
            File.Copy(original, file, overwrite: true);
        else
            File.Delete(file); // Sunshine makes a new one
    }

    /// <summary>Nobody knows FarmLink's own password, so without FarmLink, Sunshine asks for a new login. Connected devices stay.</summary>
    private static void GiveBackLogin(string file)
    {
        if (LoginName != StreamLogin.User)
            return;
        JavaScriptSerializer json = new() { MaxJsonLength = int.MaxValue };
        Dictionary<string, object> state = (Dictionary<string, object>)json.DeserializeObject(File.ReadAllText(file));
        foreach (string part in new[] { "username", "salt", "password" })
            state.Remove(part);
        File.WriteAllText(file, json.Serialize(state), NoMark);
    }

    private static void GiveBackSettings(string file)
    {
        static string Key(string line) => line.Split('=')[0].Trim();
        static string[] Lines(string path) => File.Exists(path) ? File.ReadAllLines(path).Where(line => line.Trim() != "").ToArray() : [];
        HashSet<string> ours = [.. Resources.Text("sunshine.conf").Split('\n').Select(line => line.Trim()), $"audio_sink = {SteamSpeakers}", "virtual_sink = none", "install_steam_audio_drivers = disabled", "install_steam_audio_drivers = enabled"];

        string[] changed = Lines(file).Where(line => !ours.Contains(line.Trim()) && Key(line) != "output_name").ToArray();
        if (changed.Length == 0 && File.Exists(file + Backup))
            File.Copy(file + Backup, file, overwrite: true);
        else
            File.WriteAllLines(file, Lines(file + Backup).Where(old => !changed.Any(line => Key(line) == Key(old))).Concat(changed), NoMark);
    }

    private static bool IsOurs(string folder, bool anyCopy = false) =>
        Read(folder, "apps.json") is { } apps && apps.Contains(anyCopy ? "FarmLink.exe" : Escaped(Assembly.GetExecutingAssembly().Location));

    /// <summary>The id of the first screen that isn't the main one, from the list that Sunshine writes into its log when it starts.</summary>
    private static string? FriendScreen(string folder, DateTime after)
    {
        for (DateTime end = DateTime.Now + ScreensLimit; DateTime.Now < end; Thread.Sleep(500))
        {
            if (File.GetLastWriteTime(Path.Combine(folder, "sunshine.log")) < after || Read(folder, "sunshine.log") is not { } log)
                continue;
            int start = log.LastIndexOf("Currently available display devices:", StringComparison.Ordinal);
            Match list = Regex.Match(start < 0 ? "" : log.Substring(start), @"^\[\r?$.*?^\]", RegexOptions.Multiline | RegexOptions.Singleline);
            if (!list.Success)
                continue;
            foreach (object item in (IEnumerable)new JavaScriptSerializer().DeserializeObject(list.Value))
                if (item is Dictionary<string, object> screen && screen.TryGetValue("info", out object about) && about is Dictionary<string, object> info && info["primary"] is false)
                    return (string)screen["device_id"];
            return null;
        }
        return null;
    }

    private static void Restart()
    {
        using ServiceController service = new(Service);
        if (service.Status != ServiceControllerStatus.Stopped)
        {
            service.Stop();
            service.WaitForStatus(ServiceControllerStatus.Stopped, ServiceLimit);
        }
        service.Start();
        service.WaitForStatus(ServiceControllerStatus.Running, ServiceLimit);
    }

    /// <summary>Whether Sunshine's last list of screens still has the friend's one. Null if there is no list.</summary>
    public static bool? KnowsFriendScreen => Read(Folder, "sunshine.log") is { } log && log.LastIndexOf("Currently available display devices:", StringComparison.Ordinal) is >= 0 and int start
        && Regex.Match(Read(Folder, "sunshine.conf") ?? "", "^output_name = (.+?)\\r?$", RegexOptions.Multiline) is { Success: true } screen ? log.IndexOf(screen.Groups[1].Value, start, StringComparison.Ordinal) >= 0 : null;

    /// <summary>What turns the picture into video, such as "nvenc" or "software". Empty while Sunshine hasn't said it.</summary>
    public static string Encoder => Regex.Matches(Read(Folder, "sunshine.log") ?? "", @"Found H\.264 encoder: \S+ \[(\w+)\]").Cast<Match>().LastOrDefault()?.Groups[1].Value ?? "";

    private static ServiceControllerStatus? StateOf(string name, bool driver = false)
    {
        using ServiceController? service = (driver ? ServiceController.GetDevices() : ServiceController.GetServices()).FirstOrDefault(service => service.ServiceName.Equals(name, StringComparison.OrdinalIgnoreCase));
        return service?.Status;
    }

    private static string Escaped(string path) => path.Replace("\\", "\\\\");

    /// <summary>A file that Sunshine may be writing to at the moment. Null if it isn't there or can't be read.</summary>
    private static string? Read(string folder, string name)
    {
        try
        {
            using StreamReader reader = new(new FileStream(Path.Combine(folder, name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            return reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
}
