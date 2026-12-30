using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Triforge.Launcher.Model;

/// <summary>
/// A replay opened with the mods it was made with, when the game's own are not (src/Triforge/Host/BugLog/ReplayMods.cs): the game
/// left it in the profile's folder and ended. The player is told what each mod takes - nothing, or a download of the mod browser -
/// and nothing is done before a yes. Then they go in a profile of the replay's own (LauncherData\replay, shown nowhere, made anew
/// for each): the player's mods, their versions and the game files stay as they are. A mod only comes from the player's profile,
/// the library or the catalogue: the replay only names them.
/// </summary>
public static class ReplayWithMods
{
    /// <summary>What the game leaves in the profile's folder: the replay's name and mods, the replay beside it.</summary>
    public const string Asked = "replay-asked.json", AskedReplay = "replay-asked.tfreplay";

    public enum From { None, Profile, Library, Catalogue }

    /// <summary>A mod of the replay: where that version comes from (None: <paramref name="Why"/> it cannot be had), and the one the profile has.</summary>
    public sealed record Mod(string Id, string Name, string Version, From From, long Size, string Why, InstalledMod Mine);

    /// <summary>A replay waiting for the player's answer.</summary>
    public sealed record Waiting(Profile Profile, string Name, string File, IReadOnlyList<Wanted> Wanted);

    public sealed record Wanted(string Id, string Name, string Version, bool OtherBuild);

    private sealed class Note
    {
        public string Name { get; set; }
        public List<Wanted> Mods { get; set; } = new();
    }

    private static string Folder => Path.Combine(ProfileStore.LauncherFolder, "replay");
    private static string Kept => Path.Combine(ProfileStore.LauncherFolder, "replay-asked");

    private static Waiting s_waiting;

    /// <summary>The replay a game left since, once; null: none (or one of another day).</summary>
    public static Waiting Next()
    {
        foreach (var p in ProfileStore.All)
        {
            string note = Path.Combine(p.Folder, Asked), replay = Path.Combine(p.Folder, AskedReplay);
            try
            {
                if (!File.Exists(note))
                    continue;
                bool old = DateTime.UtcNow - File.GetLastWriteTimeUtc(note) > TimeSpan.FromDays(1);
                var said = new FileInfo(note).Length <= ModInfo.MaxManifest ? JsonSerializer.Deserialize<Note>(File.ReadAllText(note), Profile.Json) : null;
                File.Delete(note);
                if (old || said == null || !File.Exists(replay))
                {
                    File.Delete(replay);
                    continue;
                }
                if (Directory.Exists(Kept))
                    Directory.Delete(Kept, true);
                Directory.CreateDirectory(Kept);
                string name = Path.GetFileName(said.Name ?? "");
                if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    name = "replay.tfreplay";
                string file = Path.Combine(Kept, name);
                File.Move(replay, file);
                return s_waiting = new(p, name, file, said.Mods.Where(m => !string.IsNullOrEmpty(m?.Id)).ToList());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        }
        return null;
    }

    /// <summary>What each of its mods takes.</summary>
    public static IReadOnlyList<Mod> Plan(Waiting w)
    {
        var mine = w.Profile.Mods;
        return w.Wanted.Select(m =>
        {
            var has = mine.Where(x => Is(x.Id, m.Id)).OrderBy(x => x.Off).FirstOrDefault();
            string name = has?.Name ?? Catalog.Find(m.Id)?.Name ?? m.Name ?? m.Id;
            var listed = Catalog.Find(m.Id)?.Find(m.Version);
            Mod With(From from, long size = 0, string why = null) => new(m.Id, name, m.Version, from, size, why, has);
            // (the same version but not the same code: only the catalogue's can be another)
            if (!m.OtherBuild || listed == null)
            {
                if (has != null && Versions.Same(has.Version, m.Version))
                    return GameApi.Loads(has.Api) == false ? With(From.None, why: GameApi.Wants(has.Api)) : With(From.Profile);
                if (Library.Find(m.Id, m.Version) is { } kept && !string.IsNullOrEmpty(m.Version))
                    return GameApi.Loads(kept.Api) == false ? With(From.None, why: GameApi.Wants(kept.Api)) : With(From.Library);
            }
            if (listed == null)
                return With(From.None, why: "unlisted");
            return GameApi.Loads(listed.Api) == false ? With(From.None, why: GameApi.Wants(listed.Api)) : With(From.Catalogue, listed.Size);
        }).ToList();
    }

    private static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The player said yes: the replay's profile, made with those of its mods that can be had, and the replay's file.
    /// <paramref name="tell"/>: a download's mod, which one of how many, how far. The problems, if any; no profile when a download fails.
    /// </summary>
    public static (Profile Profile, string Replay, List<string> Problems) Make(Action<Mod, int, int, double> tell)
    {
        var w = s_waiting ?? throw new InvalidOperationException("This replay is no longer waiting.");
        var plan = Plan(w).Where(m => m.From != From.None).ToList();
        var down = plan.Where(m => m.From == From.Catalogue).ToList();
        // (all the downloads first: one that fails leaves nothing half done)
        for (int i = 0; i < down.Count; i++)
        {
            var (m, n) = (down[i], i + 1);
            var listed = Catalog.Find(m.Id);
            tell?.Invoke(m, n, down.Count, 0);
            Catalog.Fetch(listed, listed.Find(m.Version), f => tell?.Invoke(m, n, down.Count, f));
        }
        if (Directory.Exists(Folder))
            Directory.Delete(Folder, true);
        string info = Path.Combine(w.Profile.Folder, "settings.json");
        var p = new Profile { Id = Path.GetFileName(Folder), Folder = Folder, Name = "Replay", Notes = "", Rom = w.Profile.Rom };
        Directory.CreateDirectory(p.ModsFolder);
        Directory.CreateDirectory(p.SavesFolder);
        p.Save();
        if (File.Exists(info))
            File.Copy(info, Path.Combine(Folder, "settings.json"));   // (the player's picture, buttons and mods' options)
        // (the options menu's example pictures, long to make)
        ProfileStore.CopyFolder(Path.Combine(w.Profile.SavesFolder, "previews"), Path.Combine(p.SavesFolder, "previews"), skip: d => Path.GetFileName(d) == "maker");
        foreach (var m in plan)
            if (m.From == From.Profile)
            {
                ProfileStore.CopyFolder(m.Mine.Folder, Path.Combine(p.ModsFolder, Path.GetFileName(m.Mine.Folder)));
                foreach (string package in w.Profile.PackagesOf(m.Mine.Id, Path.GetDirectoryName(m.Mine.Folder)))
                    File.Copy(package, Path.Combine(p.ModsFolder, Path.GetFileName(package)), true);
            }
            else if (Library.Find(m.Id, m.Version) is { } kept)
                File.Copy(kept.Source, Path.Combine(p.ModsFolder, Path.GetFileName(kept.Source)), true);
        var problems = new List<string>();
        if (plan.Any(m => m.From != From.Profile) && Library.InstallNow(p) is { } problem)
            problems.Add(problem);
        var there = p.Mods;
        foreach (var m in plan.Where(m => !there.Any(x => Is(x.Id, m.Id) && Versions.Same(x.Version, m.Version))))
            if (problems.Count == 0)
                problems.Add($"{m.Name} {m.Version} could not be installed.");
        string replay = Path.Combine(Folder, w.Name);
        File.Copy(w.File, replay, true);
        return (p, replay, problems);
    }

    /// <summary>The player's answer was given: it waits no more.</summary>
    public static void Forget()
    {
        s_waiting = null;
        try
        {
            if (Directory.Exists(Kept))
                Directory.Delete(Kept, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
