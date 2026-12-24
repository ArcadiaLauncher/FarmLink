using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Media;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FarmLink.Starter;

/// <summary>Lets FarmLink wait next to the clock when Windows starts, so that the friend can ask to play. Off until somebody turns it on.</summary>
internal static class Autostart
{
    private const string Place = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private static string Command => $"\"{Assembly.GetExecutingAssembly().Location}\" app {Updater.WaitSwitch}" + StreamSetup.TestSwitches;

    public static bool IsOn
    {
        get
        {
            using RegistryKey? list = Registry.CurrentUser.OpenSubKey(Place);
            return string.Equals(list?.GetValue(App.Title) as string, Command, StringComparison.OrdinalIgnoreCase); // not the entry of another copy
        }
        set
        {
            using RegistryKey list = Registry.CurrentUser.CreateSubKey(Place);
            if (value)
                list.SetValue(App.Title, Command);
            else if (IsOn)
                list.DeleteValue(App.Title, throwOnMissingValue: false);
        }
    }

    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);

    /// <summary>Whether a game or a film fills the screen, so that a window would get in the way.</summary>
    public static bool IsScreenBusy => SHQueryUserNotificationState(out int state) == 0 && state is 2 or 3 or 4; // QUNS_BUSY, QUNS_RUNNING_D3D_FULL_SCREEN, QUNS_PRESENTATION_MODE
}

/// <summary>Says that the friend wants to play. It comes up in the corner and doesn't take the keyboard away from anything.</summary>
internal sealed class RingWindow : WoodWindow
{
    private const int PageWidth = 236, PageHeight = 84, OnTop = 0x8; // WS_EX_TOPMOST
    private readonly Timer end = new() { Interval = 175_000 }; // as long as the friend's page waits

    public RingWindow(int unit, Action open) : base(unit, "Your friend wants to play", PageWidth, PageHeight)
    {
        this.StartPosition = FormStartPosition.Manual;
        Rectangle room = Screen.PrimaryScreen.WorkingArea;
        this.Location = new(room.Right - this.Width - 8 * unit, room.Bottom - this.Height - 8 * unit);
        this.AddButton("Open the farm", 14, 54, 116, () =>
        {
            this.Close();
            open();
        });
        this.CancelButton = this.AddButton("Not now", 140, 54, 82, () =>
        {
            Mailbox.SayLater();
            Outside.LookNow();
            this.Close();
        });
        this.AccessibleDescription = "Your friend wants to play.";
        this.end.Tick += (_, _) => this.Close();
        this.end.Start();
        SystemSounds.Asterisk.Play();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams window = base.CreateParams;
            window.ExStyle |= OnTop;
            return window;
        }
    }

    protected override void Draw(Graphics page)
    {
        this.Write(page, "Your friend wants to play!", 16, 14, isBold: true);
        this.Write(page, "One click opens the farm for both of you.", 16, 31);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            this.end.Dispose();
        base.Dispose(disposing);
    }
}
