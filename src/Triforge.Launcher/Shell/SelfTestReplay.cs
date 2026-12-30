using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Triforge.Launcher.Model;

namespace Triforge.Launcher.Shell;

/// <summary>The self test's part about a replay opened with its own mods (ReplayWithMods): what the game leaves, what each mod takes, the profile made.</summary>
internal static class SelfTestReplay
{
    public static void Run(Action<string, bool> check, Profile p)
    {
        string note = Path.Combine(p.Folder, ReplayWithMods.Asked), replay = Path.Combine(p.Folder, ReplayWithMods.AskedReplay);
        void Leave(string name, params object[] mods)
        {
            File.WriteAllText(note, JsonSerializer.Serialize(new { name, mods }));
            File.WriteAllBytes(replay, new byte[] { 1, 2, 3 });
        }
        var mod = p.Mods.FirstOrDefault(m => !m.Off && GameApi.Loads(m.Api) != false);
        try
        {
            check("no replay was left: nothing is asked", ReplayWithMods.Next() == null);
            Leave("a.tfreplay");
            File.SetLastWriteTimeUtc(note, DateTime.UtcNow.AddDays(-2));
            check("one of another day: not asked, gone", ReplayWithMods.Next() == null && !File.Exists(note) && !File.Exists(replay));
            Leave("../../b.tfreplay", new { id = "tf.nobody.has.it", name = "Nobody's", version = "1.0.0" });
            var w = ReplayWithMods.Next();
            check("a replay left: asked once, its name only a name", w != null && w.Name == "b.tfreplay" && File.Exists(w.File) && !File.Exists(note) && ReplayWithMods.Next() == null);
            check("a mod nobody has cannot be had", ReplayWithMods.Plan(w) is [{ From: ReplayWithMods.From.None, Why: "unlisted" }]);
            if (mod == null)
                return;
            string before = Of(p);
            p.SetOn(mod, false);
            Leave("c.tfreplay", new { id = mod.Id, name = mod.Name, version = mod.Version }, new { id = "tf.nobody.has.it", name = "Nobody's", version = "1.0.0" });
            w = ReplayWithMods.Next();
            check("a mod turned off is the profile's own", ReplayWithMods.Plan(w)[0] is { From: ReplayWithMods.From.Profile, Mine.Off: true });
            var (made, file, problems) = ReplayWithMods.Make(null);
            check("its profile has that mod, on, and only it: " + string.Join(", ", problems), problems.Count == 0 && made.Mods is [{ Off: false } only] && only.Id == mod.Id && File.Exists(file));
            check("the player's profile is as it was: the mod turned off, no other profile shown", p.Mods.First(m => m.Id == mod.Id).Off && ProfileStore.All.All(x => x.Folder != made.Folder));
            p.SetOn(p.Mods.First(m => m.Id == mod.Id), true);
            check("nothing of it changed", Of(p) == before);
        }
        finally
        {
            ReplayWithMods.Forget();
            File.Delete(note);
            File.Delete(replay);
            string own = Path.Combine(ProfileStore.LauncherFolder, "replay");
            if (Directory.Exists(own))
                Directory.Delete(own, true);
        }
    }

    // the profile's mods, file by file
    private static string Of(Profile p) => string.Join("\n", Directory.GetFiles(p.Folder, "*", SearchOption.AllDirectories)
        .Where(f => f.Contains("Mods")).Order(StringComparer.Ordinal).Select(f => f + " " + Net.Sha256(f)));
}
