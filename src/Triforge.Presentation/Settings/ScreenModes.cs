using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework.Graphics;

namespace Triforge.Presentation.Settings;

/// <summary>
/// The sizes the main screen can take, for the Resolution line. The game's window knows them; a run with no window (the
/// options asked by the launcher) asks SDL itself, as the window would, else the launcher had only "Auto" to offer.
/// </summary>
internal static class ScreenModes
{
    /// <summary>Every size, once each (none: no screen, as in the comparison with the C).</summary>
    public static IReadOnlyList<(int Width, int Height)> All()
    {
        try
        {
            return GraphicsAdapter.DefaultAdapter.SupportedDisplayModes.Select(m => (m.Width, m.Height)).Distinct().ToList();
        }
        catch (Exception) { }   // (no window yet)
        if (!OperatingSystem.IsAndroid())
            try { return Asked(); }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { }
        return Array.Empty<(int, int)>();
    }

    private static List<(int, int)> Asked()
    {
        var sizes = new List<(int, int)>();
        SDL_SetHint("SDL_MAC_BACKGROUND_APP", "1");   // (a Mac would show the game in its Dock for that second)
        if (SDL_InitSubSystem(kVideo) != 0)
            return sizes;
        try
        {
            for (int i = 0, n = SDL_GetNumDisplayModes(0); i < n; i++)
                if (SDL_GetDisplayMode(0, i, out var mode) == 0 && !sizes.Contains((mode.Width, mode.Height)))
                    sizes.Add((mode.Width, mode.Height));
        }
        finally { SDL_QuitSubSystem(kVideo); }
        return sizes;
    }

    private const uint kVideo = 0x20;   // SDL_INIT_VIDEO

    [StructLayout(LayoutKind.Sequential)]
    private struct Mode
    {
        public uint Format;
        public int Width, Height, RefreshRate;
        public IntPtr DriverData;
    }

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    private static extern int SDL_SetHint([MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    private static extern int SDL_InitSubSystem(uint flags);

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    private static extern void SDL_QuitSubSystem(uint flags);

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    private static extern int SDL_GetNumDisplayModes(int display);

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    private static extern int SDL_GetDisplayMode(int display, int index, out Mode mode);
}
