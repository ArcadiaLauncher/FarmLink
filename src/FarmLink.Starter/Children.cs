using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace FarmLink.Starter;

/// <summary>Programs that only run as long as FarmLink does. Windows ends them together with it, even after a crash.</summary>
internal static class Children
{
    private static IntPtr job;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateJobObject(IntPtr security, string? name);
    [DllImport("kernel32.dll")] private static extern bool SetInformationJobObject(IntPtr job, int kind, byte[] limits, int length);
    [DllImport("kernel32.dll")] private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    public static void Add(Process process)
    {
        lock (typeof(Children))
        {
            if (job == IntPtr.Zero)
            {
                job = CreateJobObject(IntPtr.Zero, null);
                byte[] limits = new byte[IntPtr.Size == 8 ? 144 : 112]; // JOBOBJECT_EXTENDED_LIMIT_INFORMATION
                limits[17] = 0x20; // LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE (0x2000)
                SetInformationJobObject(job, 9, limits, limits.Length);
            }
        }
        AssignProcessToJobObject(job, process.Handle);
    }

    /// <summary>End what is left over from a FarmLink that was replaced while it was open.</summary>
    public static void EndOld(string exe)
    {
        foreach (Process old in Process.GetProcessesByName(System.IO.Path.GetFileNameWithoutExtension(exe)))
        {
            try
            {
                if (!string.Equals(old.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase))
                    continue;
                old.Kill();
                old.WaitForExit();
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { } // somebody else's, or already gone
        }
    }
}
