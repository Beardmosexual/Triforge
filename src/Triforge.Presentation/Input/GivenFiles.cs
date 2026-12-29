using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Triforge.Presentation.Input;

/// <summary>
/// The files the player gives the running game: dropped on its window, or opened with Triforge from outside (the launcher
/// leaves those in the profile's Opened folder, which is looked at every second and emptied). Taken one by one by the mods'
/// layer; a mod does what it wants with them.
/// </summary>
public static class GivenFiles
{
    /// <summary>The profile's folder where the launcher leaves the files opened with Triforge.</summary>
    public const string Folder = "Opened";
    /// <summary>A bigger file is not read whole: only where it is on the disk is given.</summary>
    public const long Most = 64L << 20;

    /// <summary>A file given: its name, its bytes (null: it could not be read, <see cref="Why"/>), where it is (null: it is not there any more).</summary>
    public readonly record struct Given(string Name, byte[] Bytes, string Why, string Path = null);

    private static readonly Queue<Given> s_given = new();
    private static long s_looked;

    /// <summary>These files and folders were dropped on the window.</summary>
    public static void Drop(IEnumerable<string> paths)
    {
        foreach (string path in paths)
            s_given.Enqueue(Directory.Exists(path) ? new(Path.GetFileName(path), null, "a folder", path) : Read(path));
    }

    /// <summary>The next file given, if there is one.</summary>
    public static bool TryTake(string profile, out Given given)
    {
        if (Environment.TickCount64 - s_looked >= 1000)
        {
            s_looked = Environment.TickCount64;
            Look(Path.Combine(profile, Folder));
        }
        return s_given.TryDequeue(out given);
    }

    // (a ".part" is still being written)
    private static void Look(string folder)
    {
        try
        {
            if (!Directory.Exists(folder))
                return;
            foreach (string file in Directory.GetFiles(folder).Where(f => !f.EndsWith(".part", StringComparison.Ordinal)).OrderBy(File.GetLastWriteTimeUtc))
            {
                var given = Read(file) with { Path = null };   // (it does not stay)
                File.Delete(file);
                s_given.Enqueue(given);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static Given Read(string path)
    {
        string name = Path.GetFileName(path);
        try
        {
            return new FileInfo(path).Length > Most ? new(name, null, "it is too big", path) : new(name, File.ReadAllBytes(path), null, path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return new(name, null, ex.Message); }
    }
}
