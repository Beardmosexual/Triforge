using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;

namespace Triforge.Modding;

/// <summary>
/// The drawings and maps of the mods (Aseprite, Tiled), read again as they are saved while the game runs: looked at a few times a
/// second on the game's own thread, those that are still used only.
/// </summary>
internal static class LiveFiles
{
    private sealed class Entry
    {
        public Func<IEnumerable<string>> Files;
        public Action Reload;
        public long Read, Seen;   // the files' times as they were read, and at the last look
    }

    private const int kEvery = 20;   // game frames
    // by what uses the files: its functions hold it, so the table must not hold them once it is gone
    private static readonly ConditionalWeakTable<object, Entry> s_entries = new();
    private static int s_wait;

    /// <summary>Calls <paramref name="reload"/> each time one of the files has been saved, as long as <paramref name="owner"/> is used.</summary>
    public static void Watch(object owner, Func<IEnumerable<string>> files, Action reload)
    {
        var e = new Entry { Files = files, Reload = reload };
        e.Read = e.Seen = TimesOf(files());
        s_entries.Add(owner, e);
    }

    /// <summary>The files of <paramref name="owner"/> are no longer looked at.</summary>
    public static void Forget(object owner) => s_entries.Remove(owner);

    public static void AfterFrame()
    {
        if (++s_wait < kEvery)
            return;
        s_wait = 0;
        List<(object Owner, Entry E)> saved = null;
        foreach (var (owner, e) in s_entries)
        {
            long now = TimesOf(e.Files());
            if (now != e.Read && now == e.Seen)   // (the same twice: the program has finished writing)
                (saved ??= new()).Add((owner, e));
            e.Seen = now;
        }
        if (saved == null)
            return;
        foreach (var (owner, e) in saved)
        {
            e.Read = e.Seen;
            try { e.Reload(); }
            catch (Exception ex) { ModLog.Error(null, $"{owner}: saved, but it cannot be read: what it was before stays", ex); }
        }
    }

    private static long TimesOf(IEnumerable<string> files)
    {
        long times = 17;
        foreach (string f in files)
            times = unchecked(times * 31 + (File.Exists(f) ? File.GetLastWriteTimeUtc(f).Ticks : 0));
        return times;
    }
}
