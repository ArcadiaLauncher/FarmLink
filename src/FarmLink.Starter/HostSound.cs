using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace FarmLink.Starter;

/// <summary>Keeps the host's own sound on the host's headset while the friend plays.</summary>
/// <remarks>
/// When a stream starts, Sunshine makes the output it records the default for all of Windows. Everything else on the PC, such as music and voice chat,
/// would then play for the friend and not for the host. Sunshine goes on recording that output when the default changes, so this sets the host's back.
/// </remarks>
internal sealed class HostSound
{
    private const int Playback = 0, Active = 1, Read = 0; // eRender, DEVICE_STATE_ACTIVE, STGM_READ
    private const int Interval = 250; // milliseconds
    private static PropertyKey FullName = new() { Group = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Id = 14 }; // PKEY_Device_FriendlyName

    private readonly IDevices devices = (IDevices)new Devices();
    private readonly ISettings settings = (ISettings)new Settings();
    private readonly string? friendOutput;
    private readonly string?[] hostOutputs = new string?[3]; // Windows has a default for games, for music and for voice chat

    private HostSound(string partOfFriendOutput) => this.friendOutput = this.Find(partOfFriendOutput);

    /// <summary>Remember the host's outputs now, and set them back whenever the friend's output becomes the default.</summary>
    public static void Protect(string partOfFriendOutput)
    {
        HostSound sound = new(partOfFriendOutput);
        if (sound.friendOutput == null)
            return; // the mod's log lists the outputs that exist
        sound.Check();
        new Thread(() =>
        {
            while (true)
            {
                Thread.Sleep(Interval);
                sound.Check();
            }
        }) { IsBackground = true }.Start();
    }

    /// <summary>Whether the PC has an output with this in its name.</summary>
    public static bool Exists(string partOfName) => new HostSound(partOfName).friendOutput != null;

    private void Check()
    {
        for (int use = 0; use < this.hostOutputs.Length; use++)
        {
            if (this.devices.GetDefault(Playback, use, out IDevice output) != 0 || output.GetId(out string id) != 0)
                continue; // there is no output at the moment
            if (id != this.friendOutput)
                this.hostOutputs[use] = id;
            else if (this.hostOutputs[use] is { } own && this.IsActive(own))
                this.settings.SetDefault(own, use);
        }
    }

    private bool IsActive(string id) => this.devices.Get(id, out IDevice output) == 0 && output.GetState(out int state) == 0 && state == Active;

    private string? Find(string partOfName)
    {
        if (this.devices.List(Playback, Active, out IDeviceList list) != 0 || list.GetCount(out int count) != 0)
            return null;
        for (int i = 0; i < count; i++)
        {
            if (list.Get(i, out IDevice output) != 0 || output.OpenProperties(Read, out IProperties properties) != 0 || properties.Get(ref FullName, out PropertyValue name) != 0)
                continue;
            string text = Marshal.PtrToStringUni(name.Text) ?? "";
            PropVariantClear(ref name);
            if (text.IndexOf(partOfName, StringComparison.OrdinalIgnoreCase) >= 0 && output.GetId(out string id) == 0)
                return id;
        }
        return null;
    }

    // ----- Windows' sound outputs. The order of the functions matters. Unused ones have no parameters here.

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class Devices; // MMDeviceEnumerator
    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] private class Settings; // PolicyConfigClient: not documented, but Windows has no other way, and Sunshine uses it too

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevices
    {
        [PreserveSig] int List(int direction, int states, out IDeviceList list);
        [PreserveSig] int GetDefault(int direction, int use, out IDevice device);
        [PreserveSig] int Get([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceList
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int Get(int number, out IDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        void Activate();
        [PreserveSig] int OpenProperties(int access, out IProperties properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IProperties
    {
        void GetCount();
        void GetAt();
        [PreserveSig] int Get(ref PropertyKey key, out PropertyValue value);
    }

    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISettings
    {
        void GetMixFormat();
        void GetDeviceFormat();
        void ResetDeviceFormat();
        void SetDeviceFormat();
        void GetProcessingPeriod();
        void SetProcessingPeriod();
        void GetShareMode();
        void SetShareMode();
        void GetPropertyValue();
        void SetPropertyValue();
        [PreserveSig] int SetDefault([MarshalAs(UnmanagedType.LPWStr)] string id, int use);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct PropertyKey { public Guid Group; public int Id; }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropertyValue { [FieldOffset(8)] public IntPtr Text; } // PROPVARIANT with a text in it

    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropertyValue value);
}
