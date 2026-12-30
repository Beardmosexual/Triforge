using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace GdeMcp;

/// <summary>
/// The project open: a mod's folder (gde.json says it is one). Every file written goes through <see cref="Write"/>: only inside the
/// folder, the old one kept in .gde/history first, so that a call that fails leaves nothing half done and any call can be undone.
/// </summary>
internal static class Project
{
    public const string FileName = "gde.json";
    public static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    public static readonly JsonDocumentOptions Loose = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    private const int kKept = 60;

    private static string s_folder;
    private static string s_call;
    private static readonly List<(string Path, bool Was)> s_written = new();
    private static string s_step;

    public static bool IsOpen => s_folder != null;
    public static string Folder => s_folder ?? throw new ToolException("No project is open: project_open, or project_create, first.");
    public static JsonObject About => ReadJson(FileName);
    public static string Id => (string)About["id"];

    public static void Open(string folder)
    {
        string full = InsideRoot(folder);
        if (!File.Exists(Path.Combine(full, FileName)))
            throw new ToolException($"{full} is not a project of this server (no {FileName}). Projects in {Settings.Root}: {string.Join(", ", List())}");
        s_folder = full;
    }

    public static IEnumerable<string> List() =>
        Directory.EnumerateFiles(Settings.Root, FileName, new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true })
            .Select(f => Path.GetRelativePath(Settings.Root, Path.GetDirectoryName(f)).Replace('\\', '/')).OrderBy(x => x);

    /// <summary>A folder under the server's root, for a project.</summary>
    public static string InsideRoot(string folder) => Inside(Settings.Root, folder, "the server's root");

    /// <summary>A file's full path from one relative to the project: refused outside it.</summary>
    public static string PathOf(string relative) => Inside(Folder, relative, "the project");

    private static string Inside(string root, string path, string what)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ToolException("an empty path");
        string full = Path.GetFullPath(Path.Combine(root, path));
        string rel = Path.GetRelativePath(root, full);
        if (rel == "." && what == "the project" || rel == ".." || rel.StartsWith(".." + Path.DirectorySeparatorChar) || Path.IsPathRooted(rel))
            throw new ToolException($"\"{path}\" is outside {what} ({root}): nothing is written there.");
        // a link on the way would lead out of it
        for (string at = full; at.Length > root.Length; at = Path.GetDirectoryName(at))
            if ((File.Exists(at) || Directory.Exists(at)) && File.GetAttributes(at).HasFlag(FileAttributes.ReparsePoint))
                throw new ToolException($"\"{at}\" is a link: not followed.");
        return full;
    }

    /// <summary>A name used as a file's and an id: letters, digits, _.</summary>
    public static string Name(string name, string what) =>
        Regex.IsMatch(name ?? "", @"^[A-Za-z][A-Za-z0-9_]{0,39}\z") ? name : throw new ToolException($"{what} \"{name}\": letters, digits and _ only, a letter first, 40 at most.");

    public static bool Has(string relative) => File.Exists(PathOf(relative));

    public static string[] Files(string folder, string pattern)
    {
        string d = Path.Combine(Folder, folder);
        return Directory.Exists(d) ? Directory.GetFiles(d, pattern).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray() : Array.Empty<string>();
    }

    public static byte[] Read(string relative)
    {
        string path = PathOf(relative);
        return File.Exists(path) ? File.ReadAllBytes(path) : throw new ToolException($"The project has no {relative}.");
    }

    public static JsonObject ReadJson(string relative)
    {
        try { return JsonNode.Parse(System.Text.Encoding.UTF8.GetString(Read(relative)).TrimStart('\uFEFF'), new() { PropertyNameCaseInsensitive = true }, Loose) as JsonObject ?? throw new ToolException($"{relative} is not a JSON object."); }
        catch (JsonException e) { throw new ToolException($"{relative} is not valid JSON: {e.Message}"); }
    }

    public static void WriteJson(string relative, JsonNode o) => Write(relative, System.Text.Encoding.UTF8.GetBytes(o.ToJsonString(Indented) + "\n"));

    /// <summary>Writes a file of the project; what was there is kept.</summary>
    public static void Write(string relative, byte[] bytes)
    {
        string path = PathOf(relative);
        if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes)) return;
        Keep(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string tmp = path + ".gde-tmp";
        File.WriteAllBytes(tmp, bytes);
        File.Move(tmp, path, true);
    }

    public static void Remove(string relative)
    {
        string path = PathOf(relative);
        if (!File.Exists(path)) throw new ToolException($"The project has no {relative}.");
        Keep(path);
        File.Delete(path);
    }

    /// <summary>Writes something made again at will (a preview, a build's part): not kept, not undone.</summary>
    public static string Scratch(string relative, byte[] bytes)
    {
        string path = PathOf(Path.Combine(".gde", relative));
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, bytes);
        return path;
    }

    /// <summary>Writes a part of the mod made from the project's own files (Content, the mod's code): made again at will, so not kept.</summary>
    public static void Made(string relative, byte[] bytes)
    {
        string path = PathOf(relative);
        if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, bytes);
    }

    // ---------------------------------------------------------------- the history

    private static string History => Path.Combine(Folder, ".gde", "history");

    public static void Begin(string call) { s_call = call; s_step = null; s_written.Clear(); }

    private static void Keep(string path)
    {
        string rel = Path.GetRelativePath(Folder, path);
        if (s_written.Any(w => w.Path == rel)) return;
        if (s_step == null)
        {
            Directory.CreateDirectory(History);
            int n = Steps().Select(d => int.Parse(Path.GetFileName(d)[..6])).DefaultIfEmpty(0).Max() + 1;
            s_step = Path.Combine(History, $"{n:D6}-{s_call}");
            Directory.CreateDirectory(s_step);
        }
        bool was = File.Exists(path);
        if (was)
        {
            string to = Path.Combine(s_step, "files", rel);
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            File.Copy(path, to);
        }
        s_written.Add((rel, was));
        File.WriteAllText(Path.Combine(s_step, "step.json"), new JsonArray(s_written.Select(w => (JsonNode)new JsonObject { ["path"] = w.Path, ["was"] = w.Was }).ToArray()).ToJsonString());
    }

    private static string[] Steps() => Directory.Exists(History) ? Directory.GetDirectories(History).Where(d => Regex.IsMatch(Path.GetFileName(d), @"^\d{6}-")).OrderBy(d => d).ToArray() : Array.Empty<string>();

    public static void End()
    {
        s_step = null;
        if (s_written.Count == 0 || s_folder == null) return;
        s_written.Clear();
        foreach (var old in Steps().SkipLast(kKept)) Directory.Delete(old, true);
    }

    /// <summary>A call that failed: its files as they were.</summary>
    public static string RollBack()
    {
        if (s_step == null) return "";
        string step = s_step;
        (s_step, int n) = (null, s_written.Count);
        s_written.Clear();
        PutBack(step);
        return $"\n({n} file(s) already written by this call were put back as they were.)";
    }

    private static List<string> PutBack(string step)
    {
        var done = new List<string>();
        foreach (var w in JsonNode.Parse(File.ReadAllText(Path.Combine(step, "step.json"))).AsArray())
        {
            string rel = (string)w["path"], path = PathOf(rel);
            if (File.Exists(path)) { string k = Path.Combine(Folder, ".gde", "undone", Path.GetFileName(step), rel); Directory.CreateDirectory(Path.GetDirectoryName(k)); File.Copy(path, k, true); }
            if ((bool)w["was"]) { Directory.CreateDirectory(Path.GetDirectoryName(path)); File.Copy(Path.Combine(step, "files", rel), path, true); }
            else if (File.Exists(path)) File.Delete(path);
            done.Add(rel.Replace('\\', '/'));
        }
        Directory.Delete(step, true);
        return done;
    }

    public static string Undo(int times)
    {
        var said = new List<string>();
        for (int i = 0; i < times; i++)
        {
            if (Steps().LastOrDefault() is not { } step) break;
            string name = Path.GetFileName(step)[7..];
            said.Add($"{name}: {string.Join(", ", PutBack(step))}");
        }
        return said.Count == 0 ? "Nothing to undo." : "Undone:\n" + string.Join("\n", said);
    }

    public static IEnumerable<string> LastSteps(int n) => Steps().TakeLast(n).Select(d => Path.GetFileName(d)[7..]);
}
