using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Triforge.Launcher.Shell;

/// <summary>
/// The choice of a file or a folder drawn by the launcher's own page, for a Flatpak on a system that shows none (Batocera: no desktop portal).
/// GTK's built-in one cannot stand in: its icons are read by a program the same portal starts, and without them GTK stops the launcher.
/// The page is told names and answers with numbers: it never gives the program a path of its own. Called on a thread that may wait.
/// </summary>
internal static class PageFiles
{
    public const string Open = "open", Save = "save", Folder = "folder";
    private const int kMost = 3000;   // (entries of a folder shown)

    private sealed class Question
    {
        public string Title, Mode, Name, At;
        public bool Several;
        public string[] Patterns;
        public string[] Places;
        public List<(string Path, bool IsFolder)> Entries = new();
        public readonly TaskCompletionSource<string[]> Answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private static Question s_asked;

    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private static string Downloads => Path.Combine(Home, "Downloads");

    /// <summary>Where the player's games are on a system made for playing them, then what a Flatpak is given of the player's folders (tools/release/flatpak.sh).</summary>
    private static readonly string[] s_given = { "/userdata/roms/snes", "/userdata/roms", "/run/media" };

    /// <summary>The folder a choice starts in.</summary>
    public static string Start(bool open)
    {
        if (open && s_given.Take(2).FirstOrDefault(Directory.Exists) is { } games)
            return games;
        return (open || !SharedFolders.Keeps(Home)) && Directory.Exists(Downloads) ? Downloads : Home;
    }

    /// <summary>Asks the page; the files or the folder chosen, null when it is closed without one.</summary>
    public static string[] Show(ILauncherWindow window, string mode, string title, bool several, string name, IEnumerable<string> patterns)
    {
        var q = new Question { Title = title, Mode = mode, Several = several, Name = name, Patterns = patterns.ToArray() };
        q.Places = s_given.Append(Downloads).Where(Directory.Exists).ToArray();
        Go(q, Start(mode == Open));
        Interlocked.Exchange(ref s_asked, q)?.Answer.TrySetResult(null);   // (one at a time)
        window.Send(JsonSerializer.Serialize(new { @event = "files", data = Shown(q) }, State.Json));
        return q.Answer.Task.GetAwaiter().GetResult();
    }

    /// <summary>The page's requests: "files.go" (another folder: its number, a place's, or up), "files.done" (what was chosen; nothing: closed).</summary>
    public static object Receive(string what, JsonObject a)
    {
        if (s_asked is not { } q || q.Answer.Task.IsCompleted)
            return null;
        if (what == "files.go")
        {
            string to = a["place"]?.GetValue<int>() is { } p ? q.Places.ElementAtOrDefault(p)
                : a["entry"]?.GetValue<int>() is { } e ? Entry(q, e, folder: true)
                : Path.GetDirectoryName(q.At);
            if (to != null)
                Go(q, to);
            return Shown(q);
        }
        if (a["cancel"]?.GetValue<bool>() == true)
        {
            q.Answer.TrySetResult(null);
            return null;
        }
        string[] chosen;
        if (q.Mode == Folder)
            chosen = new[] { q.At };
        else if (q.Mode == Save)
        {
            string name = Path.GetFileName((a["name"]?.GetValue<string>() ?? "").Trim());
            if (name is "" or "." or "..")
                return new { missing = true };
            string file = Path.Combine(q.At, name);
            if (Directory.Exists(file))
                throw new InvalidOperationException("A folder has this name already.");
            if (File.Exists(file) && a["replace"]?.GetValue<bool>() != true)
                return new { exists = name };
            chosen = new[] { file };
        }
        else
        {
            chosen = (a["entries"] as JsonArray ?? new JsonArray()).Select(n => Entry(q, n.GetValue<int>(), folder: false)).Where(f => f != null).ToArray();
            if (chosen.Length == 0)
                return new { missing = true };
            if (!q.Several)
                chosen = chosen[..1];
        }
        q.Answer.TrySetResult(chosen);
        return new { done = true };
    }

    private static string Entry(Question q, int n, bool folder)
    {
        var (path, isFolder) = q.Entries.ElementAtOrDefault(n);
        return isFolder == folder ? path : null;
    }

    private static void Go(Question q, string folder)
    {
        var entries = new List<(string, bool)>();
        try
        {
            var dir = new DirectoryInfo(folder);
            var there = dir.EnumerateFileSystemInfos().Where(f => !f.Name.StartsWith('.')).ToList();
            bool IsFolder(FileSystemInfo f) => f is DirectoryInfo || f.LinkTarget != null && Directory.Exists(f.FullName);
            entries.AddRange(there.Where(IsFolder).OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).Select(f => (f.FullName, true)));
            if (q.Mode != Folder)
                entries.AddRange(there.Where(f => !IsFolder(f) && Matches(q, f.Name)).OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).Select(f => (f.FullName, false)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (q.At != null)
                throw new InvalidOperationException("This folder cannot be read.");
        }
        q.At = Path.GetFullPath(folder);
        q.Entries = entries.Take(kMost).ToList();
    }

    private static bool Matches(Question q, string name) =>
        q.Patterns.Length == 0 || q.Patterns.Any(p => FileSystemName.MatchesSimpleExpression(p, name, ignoreCase: true));

    private static object Shown(Question q) => new
    {
        title = q.Title, mode = q.Mode, several = q.Several, name = q.Name, at = q.At,
        up = Path.GetDirectoryName(q.At) != null,
        places = q.Places,
        entries = q.Entries.Select(e => new { name = Path.GetFileName(e.Path), folder = e.IsFolder }).ToArray(),
    };
}
