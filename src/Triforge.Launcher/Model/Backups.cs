using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace Triforge.Launcher.Model;

/// <summary>
/// A profile's copies of its game files: backups\&lt;time&gt;.zip of its saves\ (sram.dat, the save states, the game files'
/// options and achievements, the mods' data). One is made before each game (the launcher's settings); the last
/// <see cref="Kept"/> stay.
/// Bringing one back, or importing game files, first makes a copy of what is there.
/// </summary>
public static class Backups
{
    /// <summary>How many copies a profile keeps (the launcher's settings).</summary>
    public static int Kept => LauncherSettings.Current.CopiesKept;

    public sealed record Copy(string Path, DateTime At, long Bytes);

    private static string FolderOf(Profile p) => Path.Combine(p.Folder, "backups");

    public static IReadOnlyList<Copy> Of(Profile p)
    {
        string dir = FolderOf(p);
        if (!Directory.Exists(dir))
            return Array.Empty<Copy>();
        return Directory.GetFiles(dir, "*.zip").Select(f => new FileInfo(f)).OrderByDescending(f => f.LastWriteTime)
            .Select(f => new Copy(f.FullName, f.LastWriteTime, f.Length)).ToList();
    }

    /// <summary>Makes a copy of the profile's game files now (none when it has none); the oldest beyond <see cref="Kept"/> go.</summary>
    public static Copy Make(Profile p, bool trim = true)
    {
        if (!Directory.Exists(p.AllSavesFolder) || !Directory.EnumerateFiles(p.AllSavesFolder, "*", SearchOption.AllDirectories).Any())
            return null;
        string dir = FolderOf(p);
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.zip");
        for (int i = 2; File.Exists(path); i++)
            path = Path.Combine(dir, $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}_{i}.zip");
        using (var fs = File.Create(path))
            Write(p, fs);
        if (trim)
            foreach (var old in Of(p).Skip(Kept))
                File.Delete(old.Path);
        return Of(p).FirstOrDefault(c => c.Path == path);
    }

    /// <summary>The profile's game files as a .zip, into that stream (Export).</summary>
    public static void Write(Profile p, Stream to)
    {
        using var zip = new ZipArchive(to, ZipArchiveMode.Create, true);
        if (!Directory.Exists(p.AllSavesFolder))
            return;
        foreach (string f in Directory.EnumerateFiles(p.AllSavesFolder, "*", SearchOption.AllDirectories))
        {
            using var src = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var e = zip.CreateEntry(Path.GetRelativePath(p.AllSavesFolder, f).Replace('\\', '/'), CompressionLevel.Optimal);
            using var dst = e.Open();
            src.CopyTo(dst);
        }
    }

    /// <summary>
    /// Puts these game files in place of the profile's (a copy of the ones there is made first). Throws when the file
    /// is not game files (no sram.dat in it).
    /// </summary>
    public static void Restore(Profile p, Stream from)
    {
        using var zip = new ZipArchive(from, ZipArchiveMode.Read);
        if (!zip.Entries.Any(e => e.Name == "sram.dat"))
            throw new InvalidDataException("these are not Triforge game files (no sram.dat in it)");
        Make(p, trim: false);   // (the copy being brought back may be the oldest: none goes now)
        string root = Path.GetFullPath(p.AllSavesFolder) + Path.DirectorySeparatorChar;
        if (Directory.Exists(p.AllSavesFolder))
            Directory.Delete(p.AllSavesFolder, true);
        Directory.CreateDirectory(p.AllSavesFolder);
        foreach (var e in zip.Entries.Where(e => !e.FullName.EndsWith('/')))
        {
            string to = Path.GetFullPath(Path.Combine(p.AllSavesFolder, e.FullName));
            if (!to.StartsWith(root, StringComparison.Ordinal))
                continue;
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            e.ExtractToFile(to, true);
        }
    }
}
