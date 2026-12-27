using System;
using System.ComponentModel;
using System.Diagnostics;
using Triforge.Diagnostics;

namespace Triforge.Presentation.Input;

/// <summary>A web page shown in the player's browser.</summary>
public static class WebPages
{
    /// <summary>How a system that is not a computer's opens one (Android's activity sets it).</summary>
    public static Action<string> Phone;

    /// <summary>Opens a page; false when the system has nothing to open it with (written in the log).</summary>
    public static bool Open(string address)
    {
        try
        {
            if (Phone != null)
                Phone(address);
            else
                Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose();
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            GameLog.Log($"[WEB] {address} was not opened: {ex.Message}");
            return false;
        }
    }
}
