using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Triforge.Launcher.Model;

namespace Triforge.Launcher.Shell;

/// <summary>
/// Linux's own dialogs to choose a file or a folder (GTK's native chooser: the desktop's - KDE's on a Steam Deck -, and for a Flatpak
/// the one the system shows from outside, which gives the app that file alone). Photino's are GTK's built-in ones: a
/// Flatpak would see none of the player's files in them, and they suggest no name to save under.
/// Called on the window's thread.
/// </summary>
internal static class GtkFiles
{
    private const string Gtk = "libgtk-3.so.0", GLib = "libglib-2.0.so.0", GObject = "libgobject-2.0.so.0", Gio = "libgio-2.0.so.0";
    private const int kOpen = 0, kSave = 1, kFolder = 2, kAccept = -3;

    [DllImport(Gtk)] private static extern IntPtr gtk_file_chooser_native_new([MarshalAs(UnmanagedType.LPUTF8Str)] string title, IntPtr parent, int action, IntPtr accept, IntPtr cancel);
    [DllImport(Gtk)] private static extern int gtk_native_dialog_run(IntPtr dialog);
    [DllImport(Gtk)] private static extern void gtk_native_dialog_destroy(IntPtr dialog);
    [DllImport(Gtk)] private static extern void gtk_file_chooser_set_select_multiple(IntPtr chooser, bool several);
    [DllImport(Gtk)] private static extern void gtk_file_chooser_set_do_overwrite_confirmation(IntPtr chooser, bool ask);
    [DllImport(Gtk)] private static extern bool gtk_file_chooser_set_current_folder(IntPtr chooser, [MarshalAs(UnmanagedType.LPUTF8Str)] string folder);
    [DllImport(Gtk)] private static extern void gtk_file_chooser_set_current_name(IntPtr chooser, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Gtk)] private static extern IntPtr gtk_file_chooser_get_filenames(IntPtr chooser);
    [DllImport(Gtk)] private static extern IntPtr gtk_file_filter_new();
    [DllImport(Gtk)] private static extern void gtk_file_filter_set_name(IntPtr filter, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Gtk)] private static extern void gtk_file_filter_add_pattern(IntPtr filter, [MarshalAs(UnmanagedType.LPUTF8Str)] string pattern);
    [DllImport(Gtk)] private static extern void gtk_file_chooser_add_filter(IntPtr chooser, IntPtr filter);
    [DllImport(Gio)] private static extern IntPtr g_dbus_proxy_new_for_bus_sync(int bus, int flags, IntPtr info, string name, string path, string face, IntPtr cancel, IntPtr error);
    [DllImport(Gio)] private static extern IntPtr g_dbus_proxy_get_cached_property(IntPtr proxy, string name);
    [DllImport(GLib)] private static extern void g_variant_unref(IntPtr value);
    [DllImport(GLib)] private static extern void g_slist_free(IntPtr list);
    [DllImport(GLib)] private static extern void g_free(IntPtr memory);
    [DllImport(GObject)] private static extern void g_object_unref(IntPtr thing);

    [StructLayout(LayoutKind.Sequential)]
    private struct Link
    {
        public IntPtr Data, Next;
    }

    public static string[] Open(string title, bool several, (string Name, string[] Patterns)[] kinds) => Show(title, kOpen, several, null, kinds);

    public static string Save(string title, string name, (string Name, string[] Patterns)[] kinds) => Show(title, kSave, false, name, kinds)?.FirstOrDefault();

    public static string Folder(string title) => Show(title, kFolder, false, null, Array.Empty<(string, string[])>())?.FirstOrDefault();

    private static string[] Show(string title, int action, bool several, string name, (string Name, string[] Patterns)[] kinds)
    {
        IntPtr d = gtk_file_chooser_native_new(title, IntPtr.Zero, action, IntPtr.Zero, IntPtr.Zero);
        try
        {
            Prepare(d, action, several, name, kinds);
            return gtk_native_dialog_run(d) == kAccept ? Chosen(d) : null;
        }
        finally
        {
            gtk_native_dialog_destroy(d);
            g_object_unref(d);
        }
    }

    /// <summary>Whether the system shows a dialog to choose a file: a Flatpak asks it of the desktop's portal, which some have not (<see cref="PageFiles"/> then).</summary>
    public static bool FromSystem => s_fromSystem ??= GameSystem.Current.Name != "flatpak" || HasPortal();
    private static bool? s_fromSystem;

    private static bool HasPortal()
    {
        const int session = 2;
        IntPtr portal = g_dbus_proxy_new_for_bus_sync(session, 0, IntPtr.Zero, "org.freedesktop.portal.Desktop", "/org/freedesktop/portal/desktop", "org.freedesktop.portal.FileChooser", IntPtr.Zero, IntPtr.Zero);
        if (portal == IntPtr.Zero)
            return false;
        IntPtr version = g_dbus_proxy_get_cached_property(portal, "version");
        if (version != IntPtr.Zero)
            g_variant_unref(version);
        g_object_unref(portal);
        return version != IntPtr.Zero;
    }

    private static void Prepare(IntPtr d, int action, bool several, string name, (string Name, string[] Patterns)[] kinds)
    {
        foreach (var (label, patterns) in kinds)
        {
            IntPtr f = gtk_file_filter_new();
            gtk_file_filter_set_name(f, label);
            foreach (string p in patterns)
                foreach (string written in new[] { p, p.ToUpperInvariant() }.Distinct())   // (.SFC is another name than .sfc there)
                    gtk_file_filter_add_pattern(f, written);
            gtk_file_chooser_add_filter(d, f);
        }
        gtk_file_chooser_set_current_folder(d, PageFiles.Start(action == kOpen));
        if (action == kSave)
        {
            gtk_file_chooser_set_current_name(d, name);
            gtk_file_chooser_set_do_overwrite_confirmation(d, true);
        }
        else
            gtk_file_chooser_set_select_multiple(d, several);
    }

    private static string[] Chosen(IntPtr d)
    {
        var files = new List<string>();
        IntPtr list = gtk_file_chooser_get_filenames(d);
        for (IntPtr at = list; at != IntPtr.Zero;)
        {
            var link = Marshal.PtrToStructure<Link>(at);
            files.Add(Marshal.PtrToStringUTF8(link.Data));
            g_free(link.Data);
            at = link.Next;
        }
        g_slist_free(list);
        return files.Count == 0 ? null : files.ToArray();
    }
}
