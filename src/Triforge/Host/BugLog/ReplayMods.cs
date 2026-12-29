using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Triforge.Diagnostics;
using Triforge.Engine.Play;
using Triforge.Presentation.Ui;
using Triforge.ZeldaGame;

namespace Triforge.Host;

/// <summary>
/// The mods a replay was made with beside those of this game: which are missing, turned off or another version, and the offer to
/// play it with the right ones. The game changes nothing itself: on a yes it leaves the replay and its mods in the profile's folder
/// (<see cref="Asked"/>) and ends, and the launcher shows what it would install, asks, and opens the replay again
/// (src/Triforge.Launcher/Model/ReplayWithMods.cs).
/// </summary>
internal static class ReplayMods
{
    /// <summary>What is left for the launcher, in the profile's folder: the mods, and the replay beside it.</summary>
    public const string Asked = "replay-asked.json", AskedReplay = "replay-asked.tfreplay";

    /// <summary>How one of its mods is here. Build: the same version, other code.</summary>
    internal enum Here { Same, Missing, Off, OtherVersion, OtherBuild, NotInReplay }

    /// <summary>A mod of the replay (<see cref="Version"/>), or one only this game has; <see cref="Mine"/>: the version here.</summary>
    internal sealed record Mod(string Id, string Name, string Version, string Mine, Here Is);

    /// <summary>This run only plays the replay it was started with (--only-replay, the launcher's): over with it, and it offers no mods again.</summary>
    public static bool Only { get; } = Array.IndexOf(Environment.GetCommandLineArgs(), "--only-replay") >= 0;

    /// <summary>The replay's mods, then those it was made without, as they are here.</summary>
    public static List<Mod> Beside(SessionFingerprint his)
    {
        var mine = SessionFingerprint.Current().Mods;
        var off = TurnedOff();
        var list = new List<Mod>();
        foreach (var m in his.Mods)
        {
            var here = mine.FirstOrDefault(x => x.Id == m.Id);
            string kept = here?.Version ?? off.GetValueOrDefault(m.Id);
            list.Add(new(m.Id, m.Name, m.Version, kept, here == null ? (kept == null ? Here.Missing : Here.Off)
                : here.Version != m.Version ? Here.OtherVersion : here.Code != m.Code ? Here.OtherBuild : Here.Same));
        }
        list.AddRange(mine.Where(m => his.Mods.All(x => x.Id != m.Id)).Select(m => new Mod(m.Id, m.Name, null, m.Version, Here.NotInReplay)));
        return list;
    }

    // The mods of the profile the player turned off (the launcher's Mods.off\): id, version.
    private static Dictionary<string, string> TurnedOff()
    {
        var off = new Dictionary<string, string>();
        string folder = Path.Combine(GameFolders.Profile, "Mods.off");
        if (!Directory.Exists(folder))
            return off;
        foreach (string dir in Directory.GetDirectories(folder))
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "mod.json")));
                foreach (var p in doc.RootElement.EnumerateObject())
                    if (p.Name.Equals("id", StringComparison.OrdinalIgnoreCase) && p.Value.GetString() is { } id)
                        off[id] = doc.RootElement.EnumerateObject().FirstOrDefault(v => v.Name.Equals("version", StringComparison.OrdinalIgnoreCase)).Value is { ValueKind: JsonValueKind.String } v ? v.GetString() : "";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { }
        return off;
    }

    /// <summary>What does not match, a line each: how it is here, the mod. The first ones when there are many.</summary>
    public static (string, string)[] Lines(List<Mod> mods)
    {
        const int most = 6;
        var unlike = mods.Where(m => m.Is != Here.Same).OrderBy(m => m.Is).ToList();
        var lines = unlike.Take(unlike.Count > most ? most - 1 : most).Select(m => m.Is switch
        {
            Here.Missing => ("Missing", $"{m.Name} {m.Version}"),
            Here.Off => ("Turned off", $"{m.Name} {m.Version}" + (m.Mine == m.Version ? "" : $" (yours is {m.Mine})")),
            Here.OtherVersion => ("Other version", $"{m.Name} {m.Version} (yours is {m.Mine})"),
            Here.OtherBuild => ("Other build", $"{m.Name} {m.Version}"),
            _ => ("Not in it", $"{m.Name} {m.Mine}"),
        }).ToList();
        if (unlike.Count > lines.Count)
            lines.Add(("...", $"and {unlike.Count - lines.Count} more"));
        return lines.ToArray();
    }

    /// <summary>Whether the launcher can be asked for them: a game it started, and mods that are not the replay's.</summary>
    public static bool Offered(List<Mod> mods) =>
        !Only && Modding.ModLoader.FolderOverride == null && LauncherGate.LauncherPath != null
        && mods.Any(m => m.Is is Here.Missing or Here.Off or Here.OtherVersion or Here.NotInReplay);

    /// <summary>The player said yes: the launcher is left the replay and its mods, and the game ends.</summary>
    public static void Ask(string name, byte[] replay, List<Mod> mods)
    {
        try
        {
            string file = Path.Combine(GameFolders.Profile, Asked);
            File.WriteAllBytes(Path.Combine(GameFolders.Profile, AskedReplay), replay);
            File.WriteAllText(file + ".part", JsonSerializer.Serialize(new
            {
                name,
                mods = mods.Where(m => m.Is != Here.NotInReplay).Select(m => new { id = m.Id, name = m.Name, version = m.Version, otherBuild = m.Is == Here.OtherBuild }),
            }));
            File.Move(file + ".part", file, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            BugReport.Refuse(ex.Message);
            return;
        }
        GameLog.Log($"[REPLAY] {name}: the launcher is asked for its mods");
        if (!LauncherGate.IsOpen)
            LauncherGate.OpensAfter = true;
        GameHost.Services.Quit();
    }
}
