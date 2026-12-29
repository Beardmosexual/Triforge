using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Triforge.Modding;

namespace Triforge.Api;

/// <summary>
/// A drawing of Aseprite (.aseprite, .ase) as the artist saved it, with nothing to export: its layers put together as Aseprite shows
/// them, its frames with their own times, its tags as animations, its slices. Saved again while the game runs, it is read again:
/// what shows it shows the new drawing.
/// <code>
/// var slime = context.LoadAseprite("Content/slime.aseprite");
/// Game.Enemies[EnemyId.Octorok].Look = slime.Look("walk");
/// </code>
/// </summary>
public sealed class AsepriteFile
{
    private AsepriteReader _file;
    private readonly Dictionary<string, ModImage> _images = new();

    private AsepriteFile(string path)
    {
        Path = path;
        Read();
        LiveFiles.Watch(this, () => new[] { Path }, () =>
        {
            Read();
            Changed.Raise(this);
        });
    }

    /// <summary>Reads a file. In a mod: <see cref="ModContext.LoadAseprite"/>, which takes a path in the mod's folder.</summary>
    /// <exception cref="FormatException">It is not a drawing of Aseprite, or it is damaged.</exception>
    public static AsepriteFile Load(string path) => new(path);

    internal static bool IsOne(string path) => path.EndsWith(".aseprite", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".ase", StringComparison.OrdinalIgnoreCase);

    private void Read()
    {
        var file = AsepriteReader.Read(File.ReadAllBytes(Path));
        _file = file;
        _images.Clear();
        Tags = file.Tags;
        Slices = file.Slices;
        Layers = file.Layers.Select(l => new AsepriteLayer(l.Name, l.Shown, l.IsGroup, l.Level)).ToArray();
        Image = file.Strip(null);
    }

    /// <summary>The file.</summary>
    public string Path { get; }

    /// <summary>Its frames side by side, each the size of the drawing: the layers that are shown in Aseprite.</summary>
    public ModImage Image { get; private set; }

    /// <summary>The drawing's width, pixels.</summary>
    public int Width => _file.Width;

    /// <summary>The drawing's height, pixels.</summary>
    public int Height => _file.Height;

    /// <summary>How many frames it has.</summary>
    public int FrameCount => _file.Durations.Length;

    /// <summary>How long each frame is shown, in milliseconds.</summary>
    public IReadOnlyList<int> Durations => _file.Durations;

    /// <summary>Its tags: the animations named in it.</summary>
    public IReadOnlyList<AsepriteTag> Tags { get; private set; }

    /// <summary>Its slices: the rectangles named in it.</summary>
    public IReadOnlyList<AsepriteSlice> Slices { get; private set; }

    /// <summary>Its layers, the one at the back first.</summary>
    public IReadOnlyList<AsepriteLayer> Layers { get; private set; }

    /// <summary>The file was saved again, and read.</summary>
    public GameEvent<AsepriteFile> Changed { get; } = new("AsepriteFile.Changed");

    /// <summary>The file's name.</summary>
    public override string ToString() => System.IO.Path.GetFileName(Path);

    /// <summary>The tag of a name (capitals or not); null: none.</summary>
    public AsepriteTag Tag(string name) => Tags.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The slice of a name (capitals or not); null: none.</summary>
    public AsepriteSlice Slice(string name) => Slices.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Its frames with these layers only, hidden in Aseprite or not (a group: all that is shown in it): one file for a character and the hats he may wear.
    /// </summary>
    public ModImage ImageOf(params string[] layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        string key = string.Join('\n', layers).ToLowerInvariant();
        if (!_images.TryGetValue(key, out var image))
        {
            foreach (string name in layers)
                if (!Layers.Any(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)))
                    throw new ArgumentException($"{System.IO.Path.GetFileName(Path)} has no layer \"{name}\" (it has: {string.Join(", ", Layers.Select(l => l.Name))})");
            _images[key] = image = _file.Strip(layers);
        }
        return image;
    }

    /// <summary>The frame of <see cref="Image"/> to show after a time: of a tag (null: of the whole drawing, again and again).</summary>
    public int FrameAt(string tag, double milliseconds)
    {
        if (tag == null)
            return AsepriteTag.At(Enumerable.Range(0, FrameCount).ToArray(), Durations, 0, milliseconds, out _);
        var t = Tag(tag) ?? throw new ArgumentException($"{System.IO.Path.GetFileName(Path)} has no tag \"{tag}\" (it has: {string.Join(", ", Tags.Select(x => x.Name))})");
        return t.FrameAt(milliseconds);
    }

    /// <summary>
    /// A look for an actor that plays this file. <paramref name="tag"/>: the animation (null: the first of the file, or all of its
    /// frames when it has no tag). See <see cref="AsepriteLook"/> for one drawn in four directions.
    /// </summary>
    public AsepriteLook Look(string tag = null) => new(this, tag);
}

/// <summary>A layer of an Aseprite drawing.</summary>
/// <param name="Name">Its name.</param>
/// <param name="IsVisible">It is shown in Aseprite (it and the groups it is in).</param>
/// <param name="IsGroup">A group of layers.</param>
/// <param name="Level">How many groups it is in.</param>
public sealed record AsepriteLayer(string Name, bool IsVisible, bool IsGroup, int Level);

/// <summary>A slice of an Aseprite drawing: a rectangle with a name, in the drawing's pixels.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Bounds">The rectangle, as in the first frame that has it.</param>
/// <param name="Pivot">Its pivot, in the drawing's pixels; null: none.</param>
public sealed record AsepriteSlice(string Name, Box Bounds, (int X, int Y)? Pivot);

/// <summary>A tag of an Aseprite drawing: an animation.</summary>
public sealed class AsepriteTag
{
    private readonly IReadOnlyList<int> _durations;

    internal AsepriteTag(string name, int from, int to, int direction, int repeat, IReadOnlyList<int> durations)
    {
        (Name, From, To, Repeat, _durations) = (name, from, to, repeat, durations);
        // A turn: once through, there and back for the ping-pongs (whose ends are shown once).
        var there = Enumerable.Range(from, to - from + 1);
        if (direction is 1 or 3)
            there = there.Reverse();
        var turn = there.ToList();
        if (direction >= 2 && repeat == 0)
            turn.AddRange(Enumerable.Reverse(turn).Skip(1).SkipLast(1).ToArray());
        else if (direction >= 2)   // (each time through counts for one, the next one goes the other way)
        {
            var one = turn.ToArray();
            for (int n = 1; n < repeat; n++)
                turn.AddRange((n % 2 == 1 ? Enumerable.Reverse(one) : one).Skip(1).ToArray());
            Repeat = 1;
        }
        Frames = turn.ToArray();
        Length = Frames.Sum(f => _durations[f]);
    }

    /// <summary>Its name.</summary>
    public string Name { get; }

    /// <summary>Its first frame in the drawing, from 0.</summary>
    public int From { get; }

    /// <summary>Its last frame in the drawing.</summary>
    public int To { get; }

    /// <summary>How many times <see cref="Frames"/> is played before it stays on the last frame; 0: without end.</summary>
    public int Repeat { get; }

    /// <summary>The frames in the order they are shown (a reversed tag, a ping-pong: as Aseprite plays them).</summary>
    public IReadOnlyList<int> Frames { get; }

    /// <summary>How long <see cref="Frames"/> takes, in milliseconds.</summary>
    public int Length { get; }

    /// <summary>The frame of the drawing to show after a time, in milliseconds.</summary>
    public int FrameAt(double milliseconds) => At(Frames, _durations, Repeat, milliseconds, out _);

    /// <summary>The tag has an end (<see cref="Repeat"/>) and is over after this time.</summary>
    public bool IsOverAt(double milliseconds) => Repeat > 0 && milliseconds >= (double)Length * Repeat;

    internal static int At(IReadOnlyList<int> frames, IReadOnlyList<int> durations, int repeat, double ms, out bool over)
    {
        double length = 0;
        foreach (int f in frames)
            length += durations[f];
        over = repeat > 0 && ms >= length * repeat;
        if (over)
            return frames[^1];
        ms = length <= 0 ? 0 : Math.Max(0, ms) % length;
        foreach (int f in frames)
            if ((ms -= durations[f]) < 0)
                return f;
        return frames[^1];
    }
}

/// <summary>Reads the file's format (aseprite/docs/ase-file-specs.md) and puts its layers together.</summary>
internal sealed class AsepriteReader
{
    internal sealed class Layer
    {
        public string Name;
        public bool Visible, Shown, IsGroup, IsReference, IsBackground;
        public int Level, Blend, Opacity, Tileset, Parent = -1;
    }

    private sealed class Cel
    {
        public int Layer, X, Y, Opacity, Z, Width, Height;
        public uint[] Pixels;   // 0xAABBGGRR
    }

    private sealed record Tiles(int Width, int Height, int Count, uint[] Pixels, bool EmptyIsZero);

    private const int kMaxPixels = 1 << 26;   // (a damaged file's sizes)

    public int Width, Height;
    public int[] Durations;
    public readonly List<Layer> Layers = new();
    public AsepriteTag[] Tags = Array.Empty<AsepriteTag>();
    public AsepriteSlice[] Slices = Array.Empty<AsepriteSlice>();
    private List<Cel>[] _cels;
    private readonly Dictionary<int, Tiles> _tilesets = new();
    private readonly uint[] _palette = new uint[256];
    private int _depth, _clear, _flags;

    public static AsepriteReader Read(byte[] data)
    {
        var r = new AsepriteReader();
        try { r.ReadFile(data); }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or InvalidDataException or EndOfStreamException or OverflowException)
        {
            throw new FormatException("the file is damaged, or cut short", ex);
        }
        return r;
    }

    // A place in the file, moved as it is read.
    private ref struct Bytes
    {
        public ReadOnlySpan<byte> Left;
        public Bytes(ReadOnlySpan<byte> left) => Left = left;
        public ReadOnlySpan<byte> Take(int n) { var t = Left[..n]; Left = Left[n..]; return t; }
        public int Byte() => Take(1)[0];
        public int Word() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));
        public int Short() => BinaryPrimitives.ReadInt16LittleEndian(Take(2));
        public uint UInt() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
        public int Int() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));
        public string Text() => Encoding.UTF8.GetString(Take(Word()));
    }

    private void ReadFile(byte[] data)
    {
        var head = new Bytes(data);
        head.Take(4);
        if (head.Word() != 0xA5E0)
            throw new FormatException("it is not a drawing of Aseprite");
        int frames = head.Word();
        (Width, Height, _depth, _flags) = (head.Word(), head.Word(), head.Word(), head.Int());
        int speed = head.Word();
        head.Take(8);
        _clear = head.Byte();
        if (Width == 0 || Height == 0 || frames == 0 || (long)Width * Height * frames > kMaxPixels || _depth is not (8 or 16 or 32))
            throw new FormatException($"{frames} frames of {Width} x {Height} at {_depth} bits: not a drawing that can be read");
        Durations = new int[frames];
        _cels = new List<Cel>[frames];
        bool newPalette = false;
        var tags = new List<(string Name, int From, int To, int Direction, int Repeat)>();
        var slices = new List<AsepriteSlice>();
        var rest = new Bytes(data.AsSpan(128));
        for (int f = 0; f < frames; f++)
        {
            _cels[f] = new();
            int size = rest.Int();
            var frame = new Bytes(rest.Take(size - 4));
            if (frame.Word() != 0xF1FA)
                throw new FormatException($"frame {f + 1} is damaged");
            int chunks = frame.Word(), ms = frame.Word();
            frame.Take(2);
            int more = frame.Int();
            Durations[f] = Math.Max(1, ms > 0 ? ms : speed);
            for (int n = more != 0 ? more : chunks; n > 0; n--)
            {
                int length = frame.Int();
                var c = new Bytes(frame.Take(length - 4));
                switch (c.Word())
                {
                    case 0x0004 when !newPalette: OldPalette(ref c, 255); break;
                    case 0x0011 when !newPalette: OldPalette(ref c, 63); break;
                    case 0x2019: newPalette = true; Palette(ref c); break;
                    case 0x2004: ReadLayer(ref c); break;
                    case 0x2005: ReadCel(ref c, f); break;
                    case 0x2023: ReadTileset(ref c); break;
                    case 0x2022: slices.Add(ReadSlice(ref c)); break;
                    case 0x2018:
                        int count = c.Word();
                        c.Take(8);
                        for (int i = 0; i < count; i++)
                        {
                            int from = c.Word(), to = c.Word(), direction = c.Byte(), repeat = c.Word();
                            c.Take(10);
                            tags.Add((c.Text(), from, to, direction, repeat));
                        }
                        break;
                }
            }
        }
        Tags = tags.Where(t => t.From <= t.To && t.To < frames).Select(t => new AsepriteTag(t.Name, t.From, t.To, t.Direction, t.Repeat, Durations)).ToArray();
        Slices = slices.Where(s => s != null).ToArray();
    }

    private void OldPalette(ref Bytes c, int full)
    {
        int i = 0;
        for (int packets = c.Word(); packets > 0; packets--)
        {
            i += c.Byte();
            int n = c.Byte();
            for (n = n == 0 ? 256 : n; n > 0; n--, i++)
            {
                uint r = (uint)(c.Byte() * 255 / full), g = (uint)(c.Byte() * 255 / full), b = (uint)(c.Byte() * 255 / full);
                if (i < 256)
                    _palette[i] = 0xff000000 | b << 16 | g << 8 | r;
            }
        }
    }

    private void Palette(ref Bytes c)
    {
        c.Take(4);
        int from = c.Int(), to = c.Int();
        c.Take(8);
        for (int i = from; i <= to; i++)
        {
            int flags = c.Word();
            uint color = c.UInt();
            if ((flags & 1) != 0)
                c.Text();
            if (i < 256)
                _palette[i] = color;
        }
    }

    private void ReadLayer(ref Bytes c)
    {
        int flags = c.Word(), type = c.Word(), level = c.Word();
        c.Take(4);
        int blend = c.Word(), opacity = c.Byte();
        c.Take(3);
        var l = new Layer
        {
            Name = c.Text(), Visible = (flags & 1) != 0, IsReference = (flags & 64) != 0, IsBackground = (flags & 8) != 0, IsGroup = type == 1, Level = level,
            Blend = blend, Opacity = (_flags & (type == 1 ? 2 : 1)) != 0 ? opacity : 255, Tileset = type == 2 ? c.Int() : -1,
        };
        for (int i = Layers.Count - 1; i >= 0 && l.Parent < 0; i--)
            if (Layers[i].IsGroup && Layers[i].Level == level - 1)
                l.Parent = i;
            else if (Layers[i].Level < level - 1)
                break;
        l.Shown = l.Visible && (l.Parent < 0 || Layers[l.Parent].Shown);
        Layers.Add(l);
    }

    private void ReadTileset(ref Bytes c)
    {
        int id = c.Int(), flags = c.Int(), count = c.Int(), w = c.Word(), h = c.Word();
        c.Take(16);
        c.Text();
        if ((flags & 1) != 0)
            c.Take(8);
        if ((flags & 2) == 0)
            return;   // (its tiles are in another file: what is drawn with them is left out)
        var raw = Inflate(c.Take(c.Int()), (long)w * h * count * _depth / 8);
        _tilesets[id] = new(w, h, count, Colors(raw, w * h * count, false), (flags & 4) != 0);
    }

    private static AsepriteSlice ReadSlice(ref Bytes c)
    {
        int keys = c.Int(), flags = c.Int();
        c.Take(4);
        string name = c.Text();
        AsepriteSlice first = null;
        for (int i = 0; i < keys; i++)
        {
            c.Take(4);
            int x = c.Int(), y = c.Int(), w = c.Int(), h = c.Int();
            if ((flags & 1) != 0)
                c.Take(16);
            (int, int)? pivot = (flags & 2) != 0 ? (x + c.Int(), y + c.Int()) : null;
            if (w > 0 && h > 0)
                first ??= new(name, new Box(x, y, w, h), pivot);
        }
        return first;
    }

    private void ReadCel(ref Bytes c, int frame)
    {
        var cel = new Cel { Layer = c.Word(), X = c.Short(), Y = c.Short(), Opacity = c.Byte() };
        int type = c.Word();
        cel.Z = c.Short();
        c.Take(5);
        if (cel.Layer >= Layers.Count)
            return;
        var layer = Layers[cel.Layer];
        if (type == 1)
        {
            int from = c.Word();
            if (from >= frame || _cels[from].Find(o => o.Layer == cel.Layer) is not { } linked)
                return;
            (cel.Width, cel.Height, cel.Pixels) = (linked.Width, linked.Height, linked.Pixels);
        }
        else if (type is 0 or 2)
        {
            (cel.Width, cel.Height) = (c.Word(), c.Word());
            long bytes = (long)cel.Width * cel.Height * _depth / 8;
            cel.Pixels = Colors(type == 0 ? c.Take((int)bytes) : Inflate(c.Left, bytes), cel.Width * cel.Height, layer.IsBackground);   // (a background has no transparent color)
        }
        else if (type == 3)
        {
            int w = c.Word(), h = c.Word(), bits = c.Word();
            uint idMask = c.UInt(), flipX = c.UInt(), flipY = c.UInt(), diagonal = c.UInt();
            c.Take(10);
            if (bits != 32 || !_tilesets.TryGetValue(layer.Tileset, out var set))
                return;
            var map = Inflate(c.Left, (long)w * h * 4);
            if ((long)w * set.Width * h * set.Height > kMaxPixels)
                throw new InvalidDataException();
            (cel.Width, cel.Height) = (w * set.Width, h * set.Height);
            cel.Pixels = new uint[cel.Width * cel.Height];
            for (int ty = 0; ty < h; ty++)
                for (int tx = 0; tx < w; tx++)
                {
                    uint t = BinaryPrimitives.ReadUInt32LittleEndian(map.AsSpan((ty * w + tx) * 4));
                    long id = t & idMask;
                    if (set.EmptyIsZero ? id == 0 : t == 0xffffffff || id >= set.Count)
                        continue;
                    if (id >= set.Count)
                        continue;
                    for (int y = 0; y < set.Height; y++)
                        for (int x = 0; x < set.Width; x++)
                        {
                            int sx = (t & flipX) != 0 ? set.Width - 1 - x : x, sy = (t & flipY) != 0 ? set.Height - 1 - y : y;
                            if ((t & diagonal) != 0)
                                (sx, sy) = (sy, sx);
                            if (sx < set.Width && sy < set.Height)
                                cel.Pixels[(ty * set.Height + y) * cel.Width + tx * set.Width + x] = set.Pixels[(int)id * set.Width * set.Height + sy * set.Width + sx];
                        }
                }
        }
        else
            return;
        _cels[frame].Add(cel);
    }

    private static byte[] Inflate(ReadOnlySpan<byte> packed, long size)
    {
        if (size is < 0 or > kMaxPixels * 4L)
            throw new InvalidDataException();
        using var z = new ZLibStream(new MemoryStream(packed.ToArray()), CompressionMode.Decompress);
        var r = new byte[size];
        z.ReadExactly(r);
        return r;
    }

    // The file's pixels (indexes, gray and alpha, RGBA) as colors.
    private uint[] Colors(ReadOnlySpan<byte> raw, int count, bool opaque)
    {
        var r = new uint[count];
        for (int i = 0; i < count; i++)
            r[i] = _depth switch
            {
                32 => BinaryPrimitives.ReadUInt32LittleEndian(raw[(i * 4)..]),
                16 => (uint)raw[i * 2] * 0x010101 | (uint)raw[i * 2 + 1] << 24,
                _ => raw[i] == _clear && !opaque ? 0 : _palette[raw[i]],
            };
        return r;
    }

    // ---- its layers put together ----

    /// <summary>The frames side by side: the layers shown, or those named (with the groups' own).</summary>
    public ModImage Strip(string[] only)
    {
        int frames = Durations.Length;
        var strip = new uint[Width * frames * Height];
        var drawn = Layers.Select((l, i) => !l.IsGroup && !l.IsReference && (only == null ? l.Shown : IsNamed(i, only))).ToArray();
        var opacity = Layers.Select((_, i) => Opacity(i)).ToArray();
        for (int f = 0; f < frames; f++)
            foreach (var cel in _cels[f].Where(c => drawn[c.Layer]).OrderBy(c => c.Layer + c.Z).ThenBy(c => c.Z))
                Lay(cel, Layers[cel.Layer].Blend, opacity[cel.Layer] * cel.Opacity / 255.0, strip, f * Width, Width * frames);
        return new ModImage(Width * frames, Height, strip, Width, Height);
    }

    // Named itself, or shown in a group that is.
    private bool IsNamed(int layer, string[] names)
    {
        for (int i = layer; i >= 0; i = Layers[i].Parent)
        {
            if (names.Contains(Layers[i].Name, StringComparer.OrdinalIgnoreCase))
                return true;
            if (!Layers[i].Visible)
                return false;
        }
        return false;
    }

    private double Opacity(int layer)
    {
        double o = 1;
        for (int i = layer; i >= 0; i = Layers[i].Parent)
            o *= Layers[i].Opacity / 255.0;
        return o;
    }

    private void Lay(Cel cel, int blend, double opacity, uint[] to, int left, int stride)
    {
        for (int y = Math.Max(0, -cel.Y); y < cel.Height && cel.Y + y < Height; y++)
            for (int x = Math.Max(0, -cel.X); x < cel.Width && cel.X + x < Width; x++)
            {
                uint s = cel.Pixels[y * cel.Width + x];
                if (s >> 24 != 0)
                {
                    ref uint d = ref to[(cel.Y + y) * stride + left + cel.X + x];
                    d = PixelBlend.Over(d, s, opacity, blend);
                }
            }
    }
}

/// <summary>A see-through color laid on another one, in the blend modes of Aseprite.</summary>
internal static class PixelBlend
{
    /// <summary>Colors 0xAABBGGRR; <paramref name="mode"/>: Aseprite's number, 0 normal.</summary>
    public static uint Over(uint under, uint over, double opacity, int mode = 0)
    {
        double sa = (over >> 24) / 255.0 * opacity, da = (under >> 24) / 255.0;
        if (sa >= 1 && mode == 0)
            return over;
        double a = sa + da * (1 - sa);
        if (a <= 0)
            return 0;
        var s = (R: (over & 0xff) / 255.0, G: (over >> 8 & 0xff) / 255.0, B: (over >> 16 & 0xff) / 255.0);
        var d = (R: (under & 0xff) / 255.0, G: (under >> 8 & 0xff) / 255.0, B: (under >> 16 & 0xff) / 255.0);
        double was = da * (1 - sa) / a;
        (double, double, double) Normal((double R, double G, double B) c) => (c.R + (d.R - c.R) * was, c.G + (d.G - c.G) * was, c.B + (d.B - c.B) * was);
        (double R, double G, double B) r = Normal(s);
        if (mode != 0 && da > 0)
        {
            var m = mode is >= 12 and <= 15 ? Hues(d, s, mode) : (R: One(d.R, s.R, mode), G: One(d.G, s.G, mode), B: One(d.B, s.B, mode));
            // as Aseprite does over what is half seen through: from the plain color to the blended one, twice
            (double R, double G, double B) blended = Normal(m);
            double part = 1 - (1 - da) * (1 - da * sa);
            r = (r.R + (blended.R - r.R) * part, r.G + (blended.G - r.G) * part, r.B + (blended.B - r.B) * part);
        }
        static uint Byte(double v) => (uint)Math.Clamp(v * 255 + 0.5, 0, 255);
        return Byte(a) << 24 | Byte(r.B) << 16 | Byte(r.G) << 8 | Byte(r.R);
    }

    private static double One(double b, double s, int mode) => mode switch
    {
        1 => b * s,
        2 => b + s - b * s,
        3 => HardLight(s, b),
        4 => Math.Min(b, s),
        5 => Math.Max(b, s),
        6 => b <= 0 ? 0 : b >= 1 - s ? 1 : b / (1 - s),
        7 => b >= 1 ? 1 : 1 - b >= s ? 0 : 1 - (1 - b) / s,
        8 => HardLight(b, s),
        9 => s <= 0.5 ? b - (1 - 2 * s) * b * (1 - b) : b + (2 * s - 1) * ((b <= 0.25 ? ((16 * b - 12) * b + 4) * b : Math.Sqrt(b)) - b),
        10 => Math.Abs(b - s),
        11 => b + s - 2 * b * s,
        16 => Math.Min(1, b + s),
        17 => Math.Max(0, b - s),
        18 => b <= 0 ? 0 : b >= s ? 1 : b / s,
        _ => s,
    };

    private static double HardLight(double b, double s) => s <= 0.5 ? b * 2 * s : b + (2 * s - 1) - b * (2 * s - 1);

    // Hue, saturation, color, luminosity.
    private static (double R, double G, double B) Hues((double R, double G, double B) b, (double R, double G, double B) s, int mode) => mode switch
    {
        12 => WithLight(WithSaturation(s, Saturation(b)), Light(b)),
        13 => WithLight(WithSaturation(b, Saturation(s)), Light(b)),
        14 => WithLight(s, Light(b)),
        _ => WithLight(b, Light(s)),
    };

    private static double Light((double R, double G, double B) c) => 0.3 * c.R + 0.59 * c.G + 0.11 * c.B;
    private static double Saturation((double R, double G, double B) c) => Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B));

    private static (double R, double G, double B) WithSaturation((double R, double G, double B) c, double s)
    {
        double min = Math.Min(c.R, Math.Min(c.G, c.B)), range = Saturation(c);
        return range <= 0 ? (0, 0, 0) : ((c.R - min) * s / range, (c.G - min) * s / range, (c.B - min) * s / range);
    }

    private static (double R, double G, double B) WithLight((double R, double G, double B) c, double light)
    {
        double d = light - Light(c);
        c = (c.R + d, c.G + d, c.B + d);
        double min = Math.Min(c.R, Math.Min(c.G, c.B)), max = Math.Max(c.R, Math.Max(c.G, c.B)), l = Light(c);
        double Fit(double v) => min < 0 ? l + (v - l) * l / (l - min) : max > 1 ? l + (v - l) * (1 - l) / (max - l) : v;
        return (Fit(c.R), Fit(c.G), Fit(c.B));
    }
}
