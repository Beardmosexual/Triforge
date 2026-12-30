using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Triforge.Api;

namespace Triforge.Modding;

/// <summary>
/// The grounds, banks and trees the GD Editor's painting tools blend, kept without a picture of the game's: each pixel
/// is written as where it comes from (a tile the player's own game data draws, at the same place), as the change made
/// on that tile (a shade, a tint), or as a color of its own. The whole is then a difference with the player's game data,
/// as a patch is with a ROM: without that data the file says nothing, so a map's file and a shared game never hold a
/// picture of the original's.
/// </summary>
internal static class BlendArt
{
    public const string Extension = ".tfblend";
    /// <summary>A sheet's tiles at most.</summary>
    private const int kMaxTiles = 0x10000;
    private const int kMaxSources = 3;
    private static readonly byte[] kMark = Encoding.ASCII.GetBytes("TFBLEND2");
    private const int kHead = 24;   // (the mark, the game data it needs, its own number)

    // what a pixel is: nothing, one of the tile's sources as it is (1-3), its first source changed, a color of its own
    // (with its alpha: kGlass)
    private const byte kClear = 0, kChanged = 4, kOwn = 5, kGlass = 6;

    public static bool Is(string file) => file?.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>
    /// Tiles (16 x 16, RGBA) written from the pictures they were made of: <paramref name="sources"/>, a look and a map16
    /// tile each, the likeliest first; <paramref name="pixels"/> gives their pictures.
    /// </summary>
    public static byte[] Write(IReadOnlyList<uint[]> tiles, IEnumerable<(int Look, int Tile)> sources, Func<int, int, uint[]> pixels)
    {
        if (tiles.Count > kMaxTiles) throw new InvalidDataException("Too many blended tiles.");
        // the pictures, each once, and where four pixels of a row are found among them
        var from = new List<(int Look, int Tile, uint[] Pixels)>();
        var known = new HashSet<(int, int)>();
        var pictures = new Dictionary<int, List<int>>();
        var groups = new Dictionary<int, List<int>>();
        foreach (var (look, tile) in sources)
        {
            if (from.Count >= 60000) break;
            if (!known.Add((look, tile)) || pixels(look, tile) is not { Length: 256 } px) continue;
            int hash = Hash(px, 0, 256, 0);
            if (!pictures.TryGetValue(hash, out var same)) pictures[hash] = same = new(1);
            if (same.Any(s => from[s].Pixels.AsSpan().SequenceEqual(px))) continue;
            same.Add(from.Count);
            for (int g = 0; g < 64; g++)
            {
                int key = Hash(px, g * 4, 4, g);
                if (!groups.TryGetValue(key, out var there)) groups[key] = there = new(1);
                if (there.Count < 12) there.Add(from.Count);
            }
            from.Add((look, tile, px));
        }

        var used = new Dictionary<int, int>();
        var each = new List<int[]>(tiles.Count);
        var kinds = new byte[tiles.Count * 256];
        var colors = new MemoryStream();
        var votes = new int[from.Count];
        var voted = new List<int>();
        for (int t = 0; t < tiles.Count; t++)
        {
            var px = tiles[t];
            if (px.Length != 256) throw new InvalidDataException("A blended tile is not 16 x 16.");
            var mine = new List<int>();
            for (int turn = 0; turn < kMaxSources; turn++)
            {
                // the pictures that share the most of what is left
                foreach (int s in voted) votes[s] = 0;
                voted.Clear();
                for (int g = 0; g < 64; g++)
                {
                    bool left = false;
                    for (int i = g * 4; i < g * 4 + 4; i++) left |= px[i] >> 24 != 0 && kinds[t * 256 + i] == kClear;
                    if (!left || !groups.TryGetValue(Hash(px, g * 4, 4, g), out var there)) continue;
                    foreach (int s in there) if (votes[s]++ == 0) voted.Add(s);
                }
                int best = -1, most = 3;
                foreach (int s in voted.OrderByDescending(s => votes[s]).ThenBy(s => s).Take(8))
                {
                    var source = from[s].Pixels;
                    int equal = 0;
                    for (int i = 0; i < 256; i++) if (kinds[t * 256 + i] == kClear && px[i] >> 24 != 0 && px[i] == source[i]) equal++;
                    if (equal > most) { best = s; most = equal; }
                }
                if (best < 0) break;
                mine.Add(best);
                var chosen = from[best].Pixels;
                for (int i = 0; i < 256; i++)
                    if (kinds[t * 256 + i] == kClear && px[i] >> 24 != 0 && px[i] == chosen[i]) kinds[t * 256 + i] = (byte)mine.Count;
            }
            // the rest: the first source changed, or the tool's own color
            for (int i = 0; i < 256; i++)
            {
                uint c = px[i];
                if (c >> 24 == 0 || kinds[t * 256 + i] != kClear) continue;
                if (mine.Count > 0 && c >> 24 == 255 && Change(from[mine[0]].Pixels[i], c) is { } change)
                {
                    kinds[t * 256 + i] = kChanged;
                    colors.Write(change);
                    continue;
                }
                kinds[t * 256 + i] = c >> 24 == 255 ? kOwn : kGlass;
                colors.WriteByte((byte)c); colors.WriteByte((byte)(c >> 8)); colors.WriteByte((byte)(c >> 16));
                if (c >> 24 != 255) colors.WriteByte((byte)(c >> 24));
            }
            each.Add(mine.Select(s => used.TryGetValue(s, out int n) ? n : used[s] = used.Count).ToArray());
        }

        var sheet = new MemoryStream();
        using (var packed = new BinaryWriter(new DeflateStream(sheet, CompressionLevel.Optimal, leaveOpen: true)))
        {
            packed.Write(tiles.Count);
            packed.Write(used.Count);
            foreach (var (s, _) in used.OrderBy(u => u.Value)) { packed.Write((byte)from[s].Look); packed.Write((ushort)from[s].Tile); }
            foreach (var mine in each) { packed.Write((byte)mine.Length); foreach (int s in mine) packed.Write((ushort)s); }
            packed.Write(kinds);
            packed.Write(colors.ToArray());
        }
        var body = sheet.ToArray();
        var number = SHA256.HashData(body).AsSpan(0, 8).ToArray();
        var game = GameKey();
        Differ(body, game, number);
        return [.. kMark, .. SHA256.HashData(game).AsSpan(0, 8), .. number, .. body];
    }

    // What no edit of a game's data touches, the same in every official version: the music's first bank.
    private static byte[] GameKey() => SHA256.HashData(Game.Data.Assets.GetOriginal("kSoundBank_intro"));

    private static void Differ(byte[] body, byte[] game, byte[] number)
    {
        var turn = new byte[game.Length + number.Length + 4];
        game.CopyTo(turn, 0);
        number.CopyTo(turn, game.Length);
        Span<byte> with = stackalloc byte[32];
        for (int at = 0, n = 0; at < body.Length; at += 32, n++)
        {
            BitConverter.TryWriteBytes(turn.AsSpan(turn.Length - 4), n);
            SHA256.HashData(turn, with);
            for (int i = 0; i < 32 && at + i < body.Length; i++) body[at + i] ^= with[i];
        }
    }

    /// <summary>The tiles of a written sheet, made again from the pictures <paramref name="pixels"/> gives.</summary>
    public static List<uint[]> Read(byte[] file, Func<int, int, uint[]> pixels) => Read(file, pixels, out _);

    /// <summary>The same, with the pictures they come from.</summary>
    public static List<uint[]> Read(byte[] file, Func<int, int, uint[]> pixels, out List<(int Look, int Tile)> sources)
    {
        if (file == null || file.Length < kHead || !file.AsSpan(0, kMark.Length).SequenceEqual(kMark))
            throw new InvalidDataException("Not a sheet of blended tiles.");
        var game = GameKey();
        if (!SHA256.HashData(game).AsSpan(0, 8).SequenceEqual(file.AsSpan(kMark.Length, 8)))
            throw new InvalidDataException("These blended tiles were made with another game's data.");
        var body = file[kHead..];
        Differ(body, game, file[(kHead - 8)..kHead]);
        using var packed = new BinaryReader(new DeflateStream(new MemoryStream(body), CompressionMode.Decompress));
        int count = packed.ReadInt32(), named = packed.ReadInt32();
        if (count is < 0 or > kMaxTiles || named is < 0 or > 0xffff) throw new InvalidDataException("A sheet of blended tiles out of its limits.");
        sources = new List<(int Look, int Tile)>(named);
        for (int s = 0; s < named; s++) sources.Add((packed.ReadByte() & 0x7f, packed.ReadUInt16()));
        var pictures = sources.Select(s => pixels(s.Look, s.Tile) is { Length: 256 } px ? px : throw new InvalidDataException("A tile these blends come from is missing.")).ToList();
        var each = new uint[count][][];
        for (int t = 0; t < count; t++)
        {
            int n = packed.ReadByte();
            if (n > kMaxSources) throw new InvalidDataException("A blended tile of too many sources.");
            each[t] = new uint[n][];
            for (int k = 0; k < n; k++) each[t][k] = pictures.ElementAtOrDefault(packed.ReadUInt16()) ?? throw new InvalidDataException("A blended tile of an unknown source.");
        }
        var kinds = packed.ReadBytes(count * 256);
        if (kinds.Length != count * 256) throw new EndOfStreamException();
        var tiles = new List<uint[]>(count);
        for (int t = 0; t < count; t++)
        {
            var px = new uint[256];
            for (int i = 0; i < 256; i++)
            {
                byte kind = kinds[t * 256 + i];
                if (kind == kClear) continue;
                if (kind is kOwn or kGlass)
                {
                    uint c = packed.ReadByte() | (uint)packed.ReadByte() << 8 | (uint)packed.ReadByte() << 16;
                    px[i] = c | (kind == kGlass ? packed.ReadByte() : 255u) << 24;
                    continue;
                }
                int k = kind == kChanged ? 0 : kind - 1;
                if (kind > kChanged || k >= each[t].Length) throw new InvalidDataException("A blended tile of an unknown source.");
                uint from = each[t][k][i];
                if (kind == kChanged)
                {
                    uint At(int shift) => (uint)Math.Clamp((int)(from >> shift & 255) + packed.ReadSByte(), 0, 255) << shift;
                    from = 0xff000000u | At(0) | At(8) | At(16);
                }
                px[i] = from;
            }
            tiles.Add(px);
        }
        return tiles;
    }

    /// <summary>The sheet as the game's tiles are given their pictures, from the game data played.</summary>
    public static ModImage Image(byte[] file)
    {
        var tiles = Read(file, SurfaceRecipe.LocalTile);
        var px = Sheet(tiles, out int width, out int height);
        return new ModImage(width, height, px, 16, 16);
    }

    /// <summary>Tiles side by side, 32 a row at most.</summary>
    public static uint[] Sheet(IReadOnlyList<uint[]> tiles, out int width, out int height)
    {
        int cols = Math.Clamp(tiles.Count, 1, 32), rows = Math.Max(1, (tiles.Count + cols - 1) / cols);
        width = cols * 16; height = rows * 16;
        var px = new uint[width * height];
        for (int i = 0; i < tiles.Count; i++)
            for (int y = 0; y < 16; y++) Array.Copy(tiles[i], y * 16, px, (i / cols * 16 + y) * width + i % cols * 16, 16);
        return px;
    }

    private static int Hash(uint[] px, int at, int count, int seed)
    {
        uint h = 2166136261u ^ (uint)seed * 0x9e3779b1u;
        for (int i = at; i < at + count; i++) { h ^= px[i]; h *= 16777619; h ^= h >> 15; }
        return (int)h;
    }

    // what brings a color to another, channel by channel; null: too far
    private static byte[] Change(uint from, uint to)
    {
        var change = new byte[3];
        for (int k = 0; k < 3; k++)
        {
            int d = (int)(to >> (8 * k) & 255) - (int)(from >> (8 * k) & 255);
            if (d is < -128 or > 127) return null;
            change[k] = (byte)(sbyte)d;
        }
        return change;
    }
}
