using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Triforge.Diagnostics;

namespace Triforge.Presentation.Input;

/// <summary>A folder shown in the system's own file manager.</summary>
public static class FolderWindow
{
    /// <summary>How a system that is not a computer's shows one (Android's activity sets it); false: it cannot.</summary>
    public static Func<string, bool> Phone;

    /// <summary>Shows a folder; false when it is not there, or when the system has nothing to show it with (written in the log).</summary>
    public static bool Open(string folder)
    {
        // (a file's path would start that file)
        if (!Directory.Exists(folder))
            return false;
        folder = Path.GetFullPath(folder);
        try
        {
            if (Phone != null)
                return Phone(folder);
            var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? "explorer.exe" : OperatingSystem.IsMacOS() ? "open" : "xdg-open") { UseShellExecute = false };
            if (OperatingSystem.IsWindows())
                start.Arguments = $"\"{folder}\"";   // (its own way of reading them: a comma would cut a name without quotes)
            else
                start.ArgumentList.Add(folder);
            using var opened = Process.Start(start);
            // (the explorer answers 1 when all is well; xdg-open says at once that it found nothing)
            return OperatingSystem.IsWindows() || opened == null || !opened.WaitForExit(400) || opened.ExitCode == 0;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            GameLog.Log($"[FILES] {folder} was not shown: {ex.Message}");
            return false;
        }
    }
}
