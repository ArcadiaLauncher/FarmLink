using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FarmLink.Starter;

/// <summary>A screen that isn't there, for people without a second monitor. The friend's game fills it.</summary>
/// <remarks>
/// It comes from the Virtual Display Driver, a free program (MIT). Windows needs administrator rights to switch such a screen on and off, so the setup
/// makes two tasks that do only that. They run Windows' own program and not this one, which other programs could replace.
/// The screen is only on while FarmLink's window is open. Else the mouse could get lost on it.
/// </remarks>
internal static class ExtraScreen
{
    /// <summary>Whether the driver was installed, used and removed on a real PC with exactly this code. Until then, nobody gets the offer.</summary>
    private static readonly bool wasTried = false;

    private const string Page = "https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/download/26.12.3/VirtualDisplayDriver-x64.Driver.Only.zip";
    private const string Fingerprint = "9238068c6288e05445381e7bfb111d71e1a554d44f5f9293d5156d181c83c066", ZipName = "extra-screen.zip";
    private const string Device = @"Root\MttVDD", DriverSettings = @"SOFTWARE\MikeTheTech\VirtualDisplayDriver", TaskOn = "FarmLink screen on", TaskOff = "FarmLink screen off", Certificates = "certificates.txt";
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    /// <summary>A test pretends that there is one monitor, and its value is the fingerprint of a pretend driver.</summary>
    private static string? TestPrint => StreamSetup.IsTest ? Environment.GetEnvironmentVariable("FARMLINK_TEST_SCREEN") : null;

    /// <summary>Only administrators can change this folder, because Windows' driver reads its settings there.</summary>
    private static string Folder => StreamSetup.IsTest ? Path.Combine(StreamSetup.Folder, "extra screen") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "FarmLink screen");
    private static string TestState => Path.Combine(Folder, "is on");

    public static bool IsAdded => Directory.Exists(Folder);
    public static bool IsOffered => !IsAdded && (TestPrint != null || wasTried);

    /// <summary>Whether there is any screen for the friend. Ask on the window's thread.</summary>
    public static bool HasSecond => TestPrint != null ? File.Exists(TestState) : Screen.AllScreens.Length > 1;

    /// <summary>Switch the screen on or off, if it was added.</summary>
    public static void Turn(bool isOn)
    {
        if (!IsAdded)
            return;
        if (!StreamSetup.IsTest)
            Tool("schtasks.exe", $"/run /tn \"{(isOn ? TaskOn : TaskOff)}\"");
        else if (isOn)
            File.WriteAllText(TestState, "");
        else
            File.Delete(TestState);
    }

    /// <summary>Download the driver and let Windows ask for permission to install it. False if the user said no.</summary>
    public static async Task<bool> Add(Action<string> tell)
    {
        tell("Getting the extra screen...");
        Directory.CreateDirectory(Installer.Folder);
        try
        {
            await Download.Get(Page, TestPrint ?? Fingerprint, Path.Combine(Installer.Folder, ZipName), _ => { });
            tell("Adding the extra screen...");
            ProcessStartInfo role = new(Application.ExecutablePath, $"add-screen \"{Installer.FromSwitch}{Installer.Folder}\"{StreamSetup.TestSwitches}") { UseShellExecute = true, Verb = StreamSetup.IsTest ? "" : "runas" };
            using Process adding = Process.Start(role)!;
            int result = await Task.Run(() => { adding.WaitForExit(); return adding.ExitCode; });
            if (result != 0)
                throw new InvalidOperationException(result == 2 ? "This PC already has such a screen from another program. Switch it on there, and FarmLink uses it." : "Windows didn't take the extra screen. Restart the PC and try again, or connect a monitor.");
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return false; } // the user clicked No
        finally { Installer.CleanUp(); }
    }

    // ----- with administrator rights

    public static int Install(string[] args)
    {
        StreamSetup.UseTestFolder(args);
        string zip = Path.Combine(args.First(arg => arg.StartsWith(Installer.FromSwitch)).Substring(Installer.FromSwitch.Length), ZipName);
        if (!StreamSetup.IsTest && Devices().Count > 0)
            return 2;
        try
        {
            if (IsAdded)
                Directory.Delete(Folder, recursive: true);
            using (FileStream locked = new(zip, FileMode.Open, FileAccess.Read, FileShare.Read)) // so that nobody exchanges it in between
            {
                if (!Download.IsRight(locked, TestPrint ?? Fingerprint))
                    return 1;
                locked.Position = 0;
                using ZipArchive package = new(locked);
                package.ExtractToDirectory(Folder);
            }
            string about = File_("MttVDD.inf"), settings = File_("vdd_settings.xml");
            string own = Path.Combine(Folder, "vdd_settings.xml");
            File.WriteAllText(own, OneScreen(File.ReadAllText(settings)));
            if (StreamSetup.IsTest)
            {
                Turn(true);
                return 0;
            }
            Trust(File_("mttvdd.cat"));
            using (RegistryKey key = Machine().CreateSubKey(DriverSettings))
                key.SetValue("VDDPATH", Folder);
            string device = MakeDevice(about);
            MakeTask(TaskOn, $"/enable-device \"{device}\"");
            MakeTask(TaskOff, $"/disable-device \"{device}\"");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or Win32Exception or System.Security.Cryptography.CryptographicException)
        {
            Uninstall(); // all of it or nothing
            return 1;
        }

        static string File_(string name) => Directory.GetFiles(Folder, name, SearchOption.AllDirectories).FirstOrDefault() ?? throw new InvalidDataException(name + " is missing.");
    }

    /// <summary>Take away the screen, its driver, the tasks and everything else that <see cref="Install"/> made.</summary>
    public static void Uninstall()
    {
        if (!IsAdded)
            return;
        if (!StreamSetup.IsTest)
        {
            foreach (string task in new[] { TaskOn, TaskOff })
                Tool("schtasks.exe", $"/delete /tn \"{task}\" /f");
            RemoveDevices();
            Machine().DeleteSubKeyTree(DriverSettings, throwOnMissingSubKey: false);
            string list = Path.Combine(Folder, Certificates);
            using X509Store store = new("TrustedPublisher", StoreLocation.LocalMachine);
            store.Open(OpenFlags.ReadWrite);
            foreach (string print in File.Exists(list) ? File.ReadAllLines(list) : [])
                store.RemoveRange(store.Certificates.Find(X509FindType.FindByThumbprint, print, validOnly: false));
        }
        for (int i = 0; IsAdded && i < 10; i++)
        {
            try { Directory.Delete(Folder, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Thread.Sleep(500); } // the driver may still read it
        }
    }

    private static RegistryKey Machine() => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

    /// <summary>The driver offers many sizes. Windows should only find the one that the friend gets.</summary>
    private static string OneScreen(string settings)
    {
        settings = Regex.Replace(settings, @"\s*<g_refresh_rate>(?!60<)\d+</g_refresh_rate>", "");
        return Regex.Replace(settings, @"\s*<resolution>(?!\s*<width>1920</width>).*?</resolution>", "", RegexOptions.Singleline);
    }

    /// <summary>Without this, Windows would ask whether it should trust the driver's maker. Remembers what is new, so that it can go again.</summary>
    private static void Trust(string catalog)
    {
        X509Certificate2Collection signers = [];
        signers.Import(catalog);
        using X509Store store = new("TrustedPublisher", StoreLocation.LocalMachine);
        store.Open(OpenFlags.ReadWrite);
        X509Certificate2[] added = signers.Cast<X509Certificate2>().Where(signer => !store.Certificates.Contains(signer)).ToArray();
        File.WriteAllLines(Path.Combine(Folder, Certificates), added.Select(signer => signer.Thumbprint));
        foreach (X509Certificate2 signer in added)
            store.Add(signer);
    }

    private static void MakeTask(string name, string arguments)
    {
        string file = Path.Combine(Folder, "task.xml"), program = Path.Combine(Environment.SystemDirectory, "pnputil.exe");
        File.WriteAllText(file, $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Principals><Principal id="Author"><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
              <Settings>
                <MultipleInstancesPolicy>Queue</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><Hidden>true</Hidden><ExecutionTimeLimit>PT1M</ExecutionTimeLimit>
              </Settings>
              <Actions Context="Author"><Exec><Command>{program}</Command><Arguments>{arguments.Replace("&", "&amp;").Replace("\"", "&quot;")}</Arguments></Exec></Actions>
            </Task>
            """, Encoding.Unicode);
        if (!Tool("schtasks.exe", $"/create /tn \"{name}\" /xml \"{file}\" /f"))
            throw new InvalidOperationException("Windows didn't take the task.");
        File.Delete(file);
    }

    private static bool Tool(string name, string arguments)
    {
        using Process tool = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, name), arguments) { UseShellExecute = false, CreateNoWindow = true })!;
        return tool.WaitForExit((int)Limit.TotalMilliseconds) && tool.ExitCode == 0;
    }

    // ----- Windows' list of devices

    private const uint HardwareId = 1, Driver = 9; // SPDRP_HARDWAREID, SPDRP_DRIVER
    private const uint Register = 0x19, Remove = 5, MakeName = 1, Force = 1; // DIF_REGISTERDEVICE, DIF_REMOVE, DICD_GENERATE_ID, INSTALLFLAG_FORCE and SUOI_FORCEDELETE
    private static readonly Guid Display = new("4d36e968-e325-11ce-bfc1-08002be10318");

    [StructLayout(LayoutKind.Sequential)]
    private struct Entry
    {
        public int Size;
        public Guid Class;
        public uint Instance;
        public IntPtr Reserved;
    }

    [DllImport("setupapi.dll", SetLastError = true)] private static extern IntPtr SetupDiCreateDeviceInfoList(ref Guid kind, IntPtr window);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool SetupDiCreateDeviceInfoW(IntPtr list, string name, ref Guid kind, string? description, IntPtr window, uint flags, ref Entry entry);
    [DllImport("setupapi.dll", SetLastError = true)] private static extern bool SetupDiSetDeviceRegistryPropertyW(IntPtr list, ref Entry entry, uint property, byte[] value, int size);
    [DllImport("setupapi.dll", SetLastError = true)] private static extern bool SetupDiGetDeviceRegistryPropertyW(IntPtr list, ref Entry entry, uint property, out uint type, byte[] value, int size, out int needed);
    [DllImport("setupapi.dll", SetLastError = true)] private static extern bool SetupDiCallClassInstaller(uint work, IntPtr list, ref Entry entry);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool SetupDiGetDeviceInstanceIdW(IntPtr list, ref Entry entry, StringBuilder id, int size, out int needed);
    [DllImport("setupapi.dll", SetLastError = true)] private static extern IntPtr SetupDiGetClassDevsW(ref Guid kind, IntPtr enumerator, IntPtr window, uint flags);
    [DllImport("setupapi.dll", SetLastError = true)] private static extern bool SetupDiEnumDeviceInfo(IntPtr list, int number, ref Entry entry);
    [DllImport("setupapi.dll")] private static extern bool SetupDiDestroyDeviceInfoList(IntPtr list);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool SetupUninstallOEMInfW(string name, uint flags, IntPtr reserved);
    [DllImport("newdev.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool UpdateDriverForPlugAndPlayDevicesW(IntPtr window, string hardwareId, string file, uint flags, out bool needsRestart);

    private static Entry NewEntry() => new() { Size = Marshal.SizeOf<Entry>() };

    private static void Check(bool isFine)
    {
        if (!isFine)
            throw new Win32Exception();
    }

    /// <summary>Tell Windows about a device that nobody can plug in, and give it the driver. Returns the device's name.</summary>
    private static string MakeDevice(string about)
    {
        Guid kind = Display;
        IntPtr list = SetupDiCreateDeviceInfoList(ref kind, IntPtr.Zero);
        try
        {
            Entry entry = NewEntry();
            Check(SetupDiCreateDeviceInfoW(list, "Display", ref kind, null, IntPtr.Zero, MakeName, ref entry));
            byte[] id = Encoding.Unicode.GetBytes(Device + "\0\0");
            Check(SetupDiSetDeviceRegistryPropertyW(list, ref entry, HardwareId, id, id.Length));
            Check(SetupDiCallClassInstaller(Register, list, ref entry));
            Check(UpdateDriverForPlugAndPlayDevicesW(IntPtr.Zero, Device, about, Force, out _));
            StringBuilder name = new(260);
            Check(SetupDiGetDeviceInstanceIdW(list, ref entry, name, name.Capacity, out _));
            return name.ToString();
        }
        finally { SetupDiDestroyDeviceInfoList(list); }
    }

    private static List<string> Devices(Action<IntPtr, Entry>? work = null)
    {
        List<string> found = [];
        Guid kind = Display;
        IntPtr list = SetupDiGetClassDevsW(ref kind, IntPtr.Zero, IntPtr.Zero, 0);
        try
        {
            Entry entry = NewEntry();
            for (int i = 0; SetupDiEnumDeviceInfo(list, i, ref entry); i++)
                if (Text(list, entry, HardwareId).Equals(Device, StringComparison.OrdinalIgnoreCase))
                {
                    found.Add(Text(list, entry, Driver));
                    work?.Invoke(list, entry);
                }
        }
        finally { SetupDiDestroyDeviceInfoList(list); }
        return found;
    }

    private static string Text(IntPtr list, Entry entry, uint property)
    {
        byte[] value = new byte[1024];
        return SetupDiGetDeviceRegistryPropertyW(list, ref entry, property, out _, value, value.Length, out int size) ? Encoding.Unicode.GetString(value, 0, size).Split('\0')[0] : "";
    }

    private static void RemoveDevices()
    {
        List<string> files = [];
        foreach (string driver in Devices())
        {
            using RegistryKey? about = Machine().OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + driver);
            if (about?.GetValue("InfPath") is string file && Regex.IsMatch(file, @"^oem\d+\.inf$", RegexOptions.IgnoreCase))
                files.Add(file);
        }
        Devices((list, entry) => SetupDiCallClassInstaller(Remove, list, ref entry));
        foreach (string file in files.Distinct())
            SetupUninstallOEMInfW(file, Force, IntPtr.Zero); // the driver's own copy in Windows
    }
}
