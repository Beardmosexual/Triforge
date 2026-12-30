using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Triforge.Modding;

/// <summary>
/// The drawings and maps of the mods (Aseprite, Tiled), read again as they are saved while the game runs: those that are still used are
/// looked at a few times a second, apart from the game (a disk may take a second to wake up), and read on the game's own thread.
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
    private static Task<List<(object Owner, Entry E)>> s_look;
    private static bool s_any;
    private static int s_wait;

    /// <summary>Calls <paramref name="reload"/> each time one of the files has been saved, as long as <paramref name="owner"/> is used.</summary>
    public static void Watch(object owner, Func<IEnumerable<string>> files, Action reload)
    {
        var e = new Entry { Files = files, Reload = reload };
        e.Read = e.Seen = TimesOf(files());
        s_entries.Add(owner, e);
        s_any = true;
    }

    /// <summary>The files of <paramref name="owner"/> are no longer looked at.</summary>
    public static void Forget(object owner) => s_entries.Remove(owner);

    public static void AfterFrame()
    {
        if (!s_any || ++s_wait < kEvery || s_look is { IsCompleted: false })
            return;
        s_wait = 0;
        var saved = s_look?.Result;
        s_look = null;
        foreach (var (owner, e) in saved ?? new())
        {
            if (!s_entries.TryGetValue(owner, out _))
                continue;
            e.Read = e.Seen;
            try { e.Reload(); }
            catch (Exception ex) { ModLog.Error(null, $"{owner}: saved, but it cannot be read: what it was before stays", ex); }
        }
        s_look = Task.Run(Saved);
    }

    // Those whose files have been saved since they were read.
    private static List<(object Owner, Entry E)> Saved()
    {
        List<(object Owner, Entry E)> saved = null;
        foreach (var (owner, e) in s_entries)
        {
            long now = TimesOf(e.Files());
            if (now != e.Read && now == e.Seen)   // (the same twice: the program has finished writing)
                (saved ??= new()).Add((owner, e));
            e.Seen = now;
        }
        return saved;
    }

    private static long TimesOf(IEnumerable<string> files)
    {
        long times = 17;
        foreach (string f in files)
        {
            long time = 0;
            try { time = File.Exists(f) ? File.GetLastWriteTimeUtc(f).Ticks : 0; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            times = unchecked(times * 31 + time);
        }
        return times;
    }
}
