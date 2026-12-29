using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Readers;
using Triforge.Modding;
using Triforge.Presentation.Input;
using Triforge.Presentation.Ui;

namespace Triforge.Api;

/// <summary>
/// A file or a folder the player chose (<see cref="PlayerFiles.Choose(string, IReadOnlyList{string}, Action{PlayerFile}, IReadOnlyList{string})"/>) or dropped on the window
/// (<see cref="FileGivenArgs.File"/>), read where it is: it may weigh gigabytes. <see cref="Unpack"/> takes what a mod wants out of an
/// archive (.zip, .7z, .rar, .tar) or a folder, in the same way.
/// </summary>
public sealed class PlayerFile
{
    /// <summary>A file of a folder: its name from that folder ("music/title.ogg"), its length (-1: not known), how it is read.</summary>
    internal readonly record struct Part(string Name, long Length, Func<Stream> Open);

    private readonly Func<Stream> _open;
    private readonly Func<IReadOnlyList<Part>> _parts;

    private PlayerFile(string name, long length, Func<Stream> open, Func<IReadOnlyList<Part>> parts) => (Name, Length, _open, _parts) = (name, length, open, parts);

    internal static PlayerFile Of(string name, long length, Func<Stream> open) => new(name, length, open, null);
    internal static PlayerFile Of(string name, IReadOnlyList<Part> parts) => new(name, parts.Sum(p => Math.Max(0, p.Length)), null, () => parts);
    internal static PlayerFile Of(string name, byte[] bytes) => new(name, bytes.Length, () => new MemoryStream(bytes, false), null);

    /// <summary>The file or the folder of that path, for one a mod finds in its own folder: an archive the player put there.</summary>
    /// <exception cref="IOException">There is nothing there.</exception>
    public static PlayerFile FromPath(string path)
    {
        string name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return Directory.Exists(path) ? new(name.Length == 0 ? path : name, 0, null, () => In(path)) : new(name, new FileInfo(path).Length, () => Read(path), null);
    }

    private static Stream Read(string path) => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1 << 16);

    // (as deep as a pack is: a link that leads back above does not go round for ever)
    private static IReadOnlyList<Part> In(string folder) =>
        new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 8 })
            .Select(f => new Part(Path.GetRelativePath(folder, f.FullName).Replace('\\', '/'), f.Length, () => Read(f.FullName))).ToList();

    /// <summary>Its name, with its ending.</summary>
    public string Name { get; }

    /// <summary>Its ending, in small letters (".zip"); "" for a folder.</summary>
    public string Kind => IsFolder ? "" : Path.GetExtension(Name).ToLowerInvariant();

    /// <summary>A folder: its files are taken with <see cref="Unpack"/>.</summary>
    public bool IsFolder => _parts != null;

    /// <summary>How many bytes it holds (0 for a folder that was not looked into).</summary>
    public long Length { get; }

    /// <summary>What it holds, to be read from any place in it. To be closed after use. Not for a folder.</summary>
    /// <exception cref="IOException">It cannot be read.</exception>
    public Stream Open() => _open?.Invoke() ?? throw new InvalidOperationException($"{Name} is a folder: Unpack takes its files");

    /// <summary>
    /// Takes files out of it, an archive (.zip, .7z, .rar, .tar) or a folder, and writes them in a new folder of the mod's. It is done beside the
    /// game, which goes on; <see cref="FileUnpacking.Progress"/> tells how far it is. The folder appears once everything is in it: never
    /// a half. Hidden files are left out, and nothing is written outside the folder, whatever the names in the archive.
    /// </summary>
    /// <param name="folder">The folder made, that is not there yet (<c>context.PathOf("Packs/One")</c>).</param>
    /// <param name="place">
    /// What to do with each file, given its name inside ("music/title.ogg"): the name to write it under in the folder, null to leave it.
    /// Called beside the game: it only looks at the name.
    /// </param>
    /// <param name="done">Called by the game once it is over, also when it failed (<see cref="FileUnpacking.Error"/>).</param>
    /// <example><code>
    /// Game.Ui.Files.Choose("Choose a pack", new[] { ".zip", ".7z", ".rar" }, file =>
    ///     file.Unpack(context.PathOf("Packs/New"), name => name.EndsWith(".ogg") ? name : null, end =>
    ///         context.Log(end.Error ?? $"{end.Count} files of {file.Name}")));
    /// </code></example>
    public FileUnpacking Unpack(string folder, Func<string, string> place, Action<FileUnpacking> done = null)
    {
        ArgumentNullException.ThrowIfNull(place);
        var work = new FileUnpacking(this, Path.GetFullPath(folder));
        Task.Run(() =>
        {
            work.Run(place);
            SystemFiles.Answers.Enqueue(() =>
            {
                work.IsDone = true;
                if (done != null)
                    PlayerFiles.Tell(done, () => done(work));
            });
        });
        return work;
    }

    /// <summary>A size for the player: "412 MB".</summary>
    internal static string Size(long bytes) => bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : bytes >= 1L << 20 ? $"{bytes >> 20} MB" : $"{Math.Max(1, bytes >> 10)} KB";

    // Every file inside, one after the other in the order they are read; "take" is given its name, what it holds and its sum (0: not known).
    internal void Walk(Action<long> total, Func<string, bool> wanted, Action<string, Stream, uint> take, CancellationToken stop)
    {
        if (IsFolder)
        {
            var parts = _parts().Where(p => wanted(p.Name)).ToList();
            total(parts.Any(p => p.Length < 0) ? -1 : parts.Sum(p => p.Length));
            foreach (var part in parts)
            {
                stop.ThrowIfCancellationRequested();
                using var from = part.Open();
                take(part.Name, from, 0);
            }
            return;
        }
        using var file = Open();
        using var archive = ArchiveFactory.Open(file, new ReaderOptions { LeaveStreamOpen = true });
        var entries = archive.Entries.Where(e => !e.IsDirectory && e.LinkTarget == null && e.Key != null).ToList();
        if (!archive.IsComplete || entries.Any(e => e.IsSplitAfter))
            throw new MultiVolumeExtractionException(Name);
        var want = entries.Where(e => wanted(e.Key.Replace('\\', '/'))).ToList();
        if (want.Any(e => e.IsEncrypted))
            throw new SharpCompress.Common.CryptographicException(Name);
        total(want.Sum(e => Math.Max(0, e.Size)));
        if (want.Count == 0)
            return;
        // (a .zip and a .7z hold the sum of each file, that the library leaves to us)
        uint Sum(IEntry e) => archive.Type is ArchiveType.Zip or ArchiveType.SevenZip ? (uint)e.Crc : 0;
        // (files packed together are read once, in their order: each one apart would start again from the first)
        if (archive.IsSolid || archive.Type == ArchiveType.SevenZip)
        {
            var names = want.Select(e => e.Key).ToHashSet();
            using var reader = archive.ExtractAllEntries();
            while (reader.MoveToNextEntry())
            {
                stop.ThrowIfCancellationRequested();
                if (reader.Entry.IsDirectory || !names.Contains(reader.Entry.Key))
                    continue;
                using var from = reader.OpenEntryStream();
                take(reader.Entry.Key!.Replace('\\', '/'), from, Sum(reader.Entry));
            }
            return;
        }
        foreach (var entry in want)
        {
            stop.ThrowIfCancellationRequested();
            using var from = entry.OpenEntryStream();
            take(entry.Key!.Replace('\\', '/'), from, Sum(entry));
        }
    }
}

/// <summary>Files being taken out of an archive or a folder of the player's (<see cref="PlayerFile.Unpack"/>).</summary>
public sealed class FileUnpacking
{
    private readonly CancellationTokenSource _stop = new();
    private readonly List<string> _names = new();
    private long _total, _written;

    internal FileUnpacking(PlayerFile file, string folder) => (File, Folder) = (file, folder);

    /// <summary>What is unpacked.</summary>
    public PlayerFile File { get; }

    /// <summary>The folder it goes in.</summary>
    public string Folder { get; }

    /// <summary>How far it is, from 0 to 1.</summary>
    public float Progress => Interlocked.Read(ref _total) is > 0 and var all ? Math.Clamp(Interlocked.Read(ref _written) / (float)all, 0, 1) : 0;

    /// <summary>It is over, well or not.</summary>
    public bool IsDone { get; internal set; }

    /// <summary>What went wrong, said for the player; null: nothing.</summary>
    public string Error { get; private set; }

    /// <summary>It was stopped by <see cref="Cancel"/>: nothing is kept.</summary>
    public bool IsCancelled => _stop.IsCancellationRequested;

    /// <summary>How many files were written. 0 without an error: the mod wanted none of them, and no folder was made.</summary>
    public int Count { get; private set; }

    /// <summary>The names of all the files inside, taken or not, once it is over.</summary>
    public IReadOnlyList<string> Names => IsDone ? _names : Array.Empty<string>();

    /// <summary>Stops it.</summary>
    public void Cancel() => _stop.Cancel();

    internal void Run(Func<string, string> place)
    {
        string part = Folder + ".part";
        try
        {
            if (Directory.Exists(Folder))
                throw new IOException($"{Folder} is there already");
            Clear(part);
            var places = new Dictionary<string, string>();
            File.Walk(total =>
            {
                Interlocked.Exchange(ref _total, total);
                Room(total);
            }, name =>
            {
                string last = name[(name.LastIndexOf('/') + 1)..];
                if (last.Length == 0 || last[0] == '.' || name.StartsWith("__MACOSX/", StringComparison.Ordinal))
                    return false;
                _names.Add(name);
                if (place(name) is not { } to || Inside(part, to) is not { } path)
                    return false;
                places[name] = path;
                return true;
            }, (name, from, sum) => Write(from, places[name], sum), _stop.Token);
            if (Count > 0)
                Move(part);
        }
        catch (Exception ex) when (ex is not (OutOfMemoryException or AccessViolationException))
        {
            Count = 0;
            Error = ex switch
            {
                OperationCanceledException => null,
                NoRoomException => string.Format(EngineTexts.FilesNoRoom, PlayerFile.Size(_total)),
                SharpCompress.Common.CryptographicException or System.Security.Cryptography.CryptographicException => EngineTexts.FilesLocked,
                MultiVolumeExtractionException or MultipartStreamRequiredException => EngineTexts.FilesInParts,
                IOException or UnauthorizedAccessException when ex.GetType().Namespace == "System.IO" && ex is not (EndOfStreamException or InvalidDataException) => string.Format(EngineTexts.FilesNotUnpacked, ex.Message),
                _ => EngineTexts.FilesDamaged,
            };
            Diagnostics.GameLog.Log($"[FILES] {File.Name}: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            try { Clear(part); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Diagnostics.GameLog.Log($"[FILES] {part}: {ex.Message}"); }
        }
    }

    private sealed class NoRoomException : Exception { }

    private void Room(long total)
    {
        long free;
        try { free = new DriveInfo(Folder).AvailableFreeSpace; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return; }
        if (free < total + (64L << 20))
            throw new NoRoomException();
    }

    // The path of that name in the folder, with no letter a system refuses; null when it leads out of it.
    private static string Inside(string folder, string name)
    {
        var parts = name.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => string.Concat(p.Select(c => c < ' ' || "<>:\"|?*".Contains(c) ? '-' : c)).Trim(' ', '.')).Where(p => p.Length != 0).ToArray();
        if (parts.Length == 0)
            return null;
        string path = Path.GetFullPath(Path.Combine(folder, Path.Combine(parts)));
        return path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? path : null;
    }

    private void Write(Stream from, string path, uint sum)
    {
        if (System.IO.File.Exists(path))
            return;   // (two names that are the same for this system)
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var to = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16);
        var buffer = new byte[1 << 17];
        uint crc = ~0u;
        for (int n; (n = from.Read(buffer, 0, buffer.Length)) > 0;)
        {
            _stop.Token.ThrowIfCancellationRequested();
            to.Write(buffer, 0, n);
            if (sum != 0)
                crc = Crc(crc, buffer.AsSpan(0, n));
            // (an archive that says less than it holds does not fill the disk)
            if (Interlocked.Add(ref _written, n) > _total + (1L << 20) && _total >= 0)
                throw new InvalidDataException("more than it said");
        }
        if (sum != 0 && ~crc != sum)
            throw new InvalidDataException($"{Path.GetFileName(path)} is damaged");
        Count++;
    }

    private static readonly uint[] s_crc = Enumerable.Range(0, 256).Select(i =>
    {
        uint c = (uint)i;
        for (int k = 0; k < 8; k++)
            c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    private static uint Crc(uint crc, ReadOnlySpan<byte> bytes)
    {
        foreach (byte b in bytes)
            crc = s_crc[(byte)(crc ^ b)] ^ (crc >> 8);
        return crc;
    }

    // (an antivirus may still be reading what was just written)
    private void Move(string part)
    {
        for (int i = 0; ; i++)
            try
            {
                Directory.Move(part, Folder);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && i < 30 && !Directory.Exists(Folder)) { Thread.Sleep(100); }
    }

    private static void Clear(string part)
    {
        if (Directory.Exists(part))
            Directory.Delete(part, true);
    }
}
