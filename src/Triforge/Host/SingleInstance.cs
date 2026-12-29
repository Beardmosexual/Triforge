using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Triforge.Host;

/// <summary>
/// One game per folder of the player's files (GameFolders.Data: the game's own folder, or the player's one of the
/// system): a second start brings the running one forward instead (two copies would each write saves/sram.dat, the
/// older one over the newer one's saves). Another folder (a test copy) runs its own. Never the program's folder alone:
/// an AppImage's is another one at each start.
/// </summary>
public static class SingleInstance
{
    /// <summary>The folder's lock, held until disposed; null when another copy runs (it was brought forward).</summary>
    public static IDisposable TryAcquire()
    {
        string folder = ZeldaGame.GameFolders.Data.TrimEnd('\\', '/').ToLowerInvariant();
        string name = "Triforge." + Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(folder)))[..16];
        try
        {
            var mutex = new Mutex(true, name, out bool first);
            if (first)
                return mutex;
            mutex.Dispose();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Linux: .NET keeps it in the session's folder, and refuses one that is a link or another user's (XDG_RUNTIME_DIR=/var/run
            // on Batocera): the game stopped there as it opened. A file held in the player's folder says the same.
            Triforge.Diagnostics.GameLog.Log($"[START] no lock of the system ({ex.Message}): a file in the player's folder in its place");
            if (HoldFile() is { } held)
                return held;
        }
        BringRunningCopyForward();
        return null;
    }

    // null: another copy holds it
    private static IDisposable HoldFile()
    {
        string file = Path.Combine(ZeldaGame.GameFolders.Data, "running.lock");
        try { return new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); }
        catch (UnauthorizedAccessException) { return new MemoryStream(); }   // a folder nothing can be written in: no lock, and the game opens
        catch (IOException) { return null; }
    }

    private static void BringRunningCopyForward()
    {
        var me = Process.GetCurrentProcess();
        foreach (var p in Process.GetProcessesByName(me.ProcessName))
            if (p.Id != me.Id && p.MainWindowHandle != IntPtr.Zero)
                Forward(p.MainWindowHandle);
    }

    /// <summary>A window put in front, made a window again if it was in the taskbar (Windows only).</summary>
    internal static void Forward(IntPtr window)
    {
        if (IsIconic(window))
            ShowWindow(window, 9);   // SW_RESTORE
        SetForegroundWindow(window);
    }

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
}
