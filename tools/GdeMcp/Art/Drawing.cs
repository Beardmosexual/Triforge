using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace GdeMcp.Art;

/// <summary>A drawing: Aseprite's own model (layers, frames with their time, tags, slices, a palette whose colours have names).</summary>
internal sealed class Drawing
{
    public sealed class Layer { public string Name = "Layer"; public bool Visible = true, IsGroup; public int Level, Blend, Opacity = 255; public uint[][] Cels; }
    public sealed class Tag { public string Name; public int From, To, Direction, Repeat; public uint Colour = 0xff3aa0e8; }
    public sealed class Slice { public string Name; public int X, Y, W, H; public (int X, int Y)? Pivot; }

    public int W, H;
    public List<int> Times = new();
    public List<Layer> Layers = new();
    public List<Tag> Tags = new();
    public List<Slice> Slices = new();
    public List<(uint Colour, string Name)> Palette = new();
    /// <summary>What was in the file that this model does not keep (said before the file is written over).</summary>
    public List<string> Lost = new();

    public int Frames => Times.Count;

    public Drawing() { }
    public Drawing(int w, int h) => (W, H) = (w, h);

    public Layer FindLayer(string name) => Layers.FirstOrDefault(l => !l.IsGroup && string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase));
    public Tag FindTag(string name) => Tags.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));

    public void AddFrame(int at, int ms, int copyOf = -1)
    {
        foreach (var l in Layers.Where(l => !l.IsGroup))
        {
            var cels = l.Cels.ToList();
            cels.Insert(at, copyOf >= 0 ? (uint[])cels[copyOf]?.Clone() : null);
            l.Cels = cels.ToArray();
        }
        Times.Insert(at, ms);
        foreach (var t in Tags) { if (t.From >= at) t.From++; if (t.To >= at) t.To++; }
    }

    public void RemoveFrame(int at)
    {
        foreach (var l in Layers.Where(l => !l.IsGroup)) { var c = l.Cels.ToList(); c.RemoveAt(at); l.Cels = c.ToArray(); }
        Times.RemoveAt(at);
        foreach (var t in Tags) { if (t.From > at) t.From--; if (t.To >= at) t.To--; }
        Tags.RemoveAll(t => t.To < t.From);
    }

    /// <summary>A frame with its layers put together (only some: by name, hidden or not).</summary>
    public uint[] Frame(int n, Func<Layer, bool> only = null)
    {
        var px = new uint[W * H];
        var groups = new Stack<(int Level, bool Shown)>();
        foreach (var l in Layers)
        {
            while (groups.Count > 0 && groups.Peek().Level >= l.Level) groups.Pop();
            bool shown = l.Visible && (groups.Count == 0 || groups.Peek().Shown);
            if (l.IsGroup) { groups.Push((l.Level, shown)); continue; }
            if (only != null ? !only(l) : !shown) continue;
            if (l.Cels[n] is not { } c) continue;
            for (int i = 0; i < px.Length; i++)
            {
                uint p = c[i];
                if (p >> 24 == 0) continue;
                if (l.Opacity < 255) p = p & 0xffffff | (uint)((p >> 24) * l.Opacity / 255) << 24;
                px[i] = Color.Over(px[i], p, l.Blend);
            }
        }
        return px;
    }

    /// <summary>A tag's frames in the order they are shown, once through (there and back: the ends once).</summary>
    public static List<int> Order(Tag t)
    {
        var there = Enumerable.Range(t.From, t.To - t.From + 1).ToList();
        if (t.Direction is 1 or 3) there.Reverse();
        if (t.Direction >= 2) there.AddRange(Enumerable.Reverse(there).Skip(1).SkipLast(1).ToArray());
        return there;
    }

    // ---------------------------------------------------------------- the file (aseprite/docs/ase-file-specs.md)

    public byte[] Save()
    {
        using var all = new MemoryStream();
        var o = new BinaryWriter(all);
        o.Write(new byte[128]);
        for (int f = 0; f < Frames; f++)
        {
            var chunks = new List<byte[]>();
            if (f == 0)
            {
                var pal = Palette.Count > 0 ? Palette : new() { (0xff000000, null) };
                chunks.Add(Chunk(0x2019, c =>
                {
                    c.Write(pal.Count); c.Write(0); c.Write(pal.Count - 1); c.Write(new byte[8]);
                    foreach (var (col, name) in pal) { c.Write((ushort)(name != null ? 1 : 0)); c.Write(col); if (name != null) Text(c, name); }
                }));
                if (Tags.Count > 0)
                    chunks.Add(Chunk(0x2018, c =>
                    {
                        c.Write((ushort)Tags.Count); c.Write(new byte[8]);
                        foreach (var t in Tags) { c.Write((ushort)t.From); c.Write((ushort)t.To); c.Write((byte)t.Direction); c.Write((ushort)t.Repeat); c.Write(new byte[6]); c.Write(t.Colour & 0xffffff); Text(c, t.Name); }
                    }));
                foreach (var l in Layers)
                    chunks.Add(Chunk(0x2004, c =>
                    {
                        c.Write((ushort)((l.Visible ? 1 : 0) | 2)); c.Write((ushort)(l.IsGroup ? 1 : 0)); c.Write((ushort)l.Level); c.Write(0); c.Write((ushort)l.Blend); c.Write((byte)l.Opacity); c.Write(new byte[3]); Text(c, l.Name);
                    }));
                foreach (var s in Slices)
                    chunks.Add(Chunk(0x2022, c =>
                    {
                        c.Write(1); c.Write(s.Pivot != null ? 2 : 0); c.Write(0); Text(c, s.Name); c.Write(0); c.Write(s.X); c.Write(s.Y); c.Write(s.W); c.Write(s.H);
                        if (s.Pivot is { } p) { c.Write(p.X - s.X); c.Write(p.Y - s.Y); }
                    }));
            }
            for (int n = 0; n < Layers.Count; n++)
            {
                if (Layers[n].IsGroup || Layers[n].Cels[f] is not { } px) continue;
                if (Bounds(px, W, H) is not { } b) continue;
                int layer = n;
                chunks.Add(Chunk(0x2005, c =>
                {
                    c.Write((ushort)layer); c.Write((short)b.X); c.Write((short)b.Y); c.Write((byte)255); c.Write((ushort)2); c.Write((short)0); c.Write(new byte[5]);
                    c.Write((ushort)b.W); c.Write((ushort)b.H);
                    var raw = new byte[b.W * b.H * 4];
                    for (int y = 0; y < b.H; y++) for (int x = 0; x < b.W; x++) BinaryPrimitives.WriteUInt32LittleEndian(raw.AsSpan((y * b.W + x) * 4), px[(b.Y + y) * W + b.X + x]);
                    c.Write(Png.Deflate(raw));
                }));
            }
            o.Write(16 + chunks.Sum(c => c.Length)); o.Write((ushort)0xF1FA); o.Write((ushort)Math.Min(chunks.Count, 0xFFFF)); o.Write((ushort)Times[f]); o.Write((ushort)0); o.Write(chunks.Count);
            foreach (var c in chunks) o.Write(c);
        }
        var file = all.ToArray();
        var head = new BinaryWriter(new MemoryStream(file));
        head.Write(file.Length); head.Write((ushort)0xA5E0); head.Write((ushort)Frames); head.Write((ushort)W); head.Write((ushort)H); head.Write((ushort)32); head.Write(1); head.Write((ushort)100);
        head.Write(0); head.Write(0); head.Write((byte)0); head.Write(new byte[3]); head.Write((ushort)Math.Max(1, Palette.Count)); head.Write((byte)1); head.Write((byte)1); head.Write((short)0); head.Write((short)0); head.Write((ushort)16); head.Write((ushort)16);
        return file;
    }

    private static byte[] Chunk(int kind, Action<BinaryWriter> write)
    {
        using var ms = new MemoryStream();
        var o = new BinaryWriter(ms);
        o.Write(0); o.Write((ushort)kind);
        write(o);
        var b = ms.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(b, b.Length);
        return b;
    }

    private static void Text(BinaryWriter o, string s) { var b = Encoding.UTF8.GetBytes(s ?? ""); o.Write((ushort)b.Length); o.Write(b); }

    public static (int X, int Y, int W, int H)? Bounds(uint[] px, int w, int h)
    {
        int l = w, t = h, r = -1, b = -1;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (px[y * w + x] >> 24 != 0) { l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); b = Math.Max(b, y); }
        return r < 0 ? null : (l, t, r - l + 1, b - t + 1);
    }

    public static bool IsOne(byte[] b) => b.Length > 128 && b[4] == 0xE0 && b[5] == 0xA5;

    public static Drawing Load(byte[] file)
    {
        try { return Parse(file); }
        catch (Exception e) when (e is EndOfStreamException or ArgumentException or IndexOutOfRangeException or InvalidDataException or OverflowException) { throw new FormatException("the drawing is damaged, or cut short"); }
    }

    private static Drawing Parse(byte[] file)
    {
        if (!IsOne(file)) throw new FormatException("not a drawing of Aseprite");
        var i = new BinaryReader(new MemoryStream(file));
        i.ReadInt32(); i.ReadUInt16();
        int frames = i.ReadUInt16();
        var d = new Drawing(i.ReadUInt16(), i.ReadUInt16());
        int depth = i.ReadUInt16(), flags = i.ReadInt32(), speed = i.ReadUInt16();
        i.ReadBytes(8);
        int clear = i.ReadByte();
        if (d.W < 1 || d.H < 1 || frames < 1 || (long)d.W * d.H * frames > 1 << 26 || depth is not (8 or 16 or 32)) throw new FormatException($"{frames} frames of {d.W} x {d.H} at {depth} bits: not a drawing that can be read");
        var colours = new uint[256];
        var names = new Dictionary<int, string>();
        int colourCount = 0;
        bool newer = false;
        var lost = new SortedSet<string>();
        i.BaseStream.Position = 128;
        for (int f = 0; f < frames; f++)
        {
            long start = i.BaseStream.Position;
            int size = i.ReadInt32();
            if (i.ReadUInt16() != 0xF1FA) throw new FormatException($"frame {f + 1} is damaged");
            int count = i.ReadUInt16(), ms = i.ReadUInt16();
            i.ReadUInt16();
            int more = i.ReadInt32();
            d.Times.Add(Math.Max(1, ms > 0 ? ms : speed));
            for (int n = more != 0 ? more : count; n > 0; n--)
            {
                long at = i.BaseStream.Position;
                int length = i.ReadInt32(), kind = i.ReadUInt16();
                if (length < 6 || at + length > file.Length) throw new FormatException($"frame {f + 1} is damaged");
                switch (kind)
                {
                    case 0x0004 or 0x0011 when !newer:
                        int c0 = 0;
                        for (int packets = i.ReadUInt16(); packets > 0; packets--)
                        {
                            c0 += i.ReadByte();
                            int many = i.ReadByte();
                            for (many = many == 0 ? 256 : many; many > 0; many--, c0++)
                            {
                                int full = kind == 4 ? 255 : 63, r = i.ReadByte() * 255 / full, g = i.ReadByte() * 255 / full, b = i.ReadByte() * 255 / full;
                                if (c0 < 256) { colours[c0] = Png.Rgba(r, g, b); colourCount = Math.Max(colourCount, c0 + 1); }
                            }
                        }
                        break;
                    case 0x2019:
                        newer = true;
                        i.ReadInt32();
                        int from = i.ReadInt32(), to = i.ReadInt32();
                        i.ReadBytes(8);
                        for (int c = from; c <= to; c++)
                        {
                            int has = i.ReadUInt16();
                            uint col = i.ReadUInt32();
                            string name = (has & 1) != 0 ? Text(i) : null;
                            if (c < 256) { colours[c] = col; colourCount = Math.Max(colourCount, c + 1); if (name != null) names[c] = name; }
                        }
                        break;
                    case 0x2004:
                        int lf = i.ReadUInt16(), lk = i.ReadUInt16(), level = i.ReadUInt16();
                        i.ReadInt32();
                        int blend = i.ReadUInt16(), opacity = i.ReadByte();
                        i.ReadBytes(3);
                        d.Layers.Add(new Layer { Name = Text(i), Visible = (lf & 1) != 0 && (lf & 64) == 0, IsGroup = lk == 1, Level = level, Blend = blend, Opacity = (flags & 1) != 0 ? opacity : 255, Cels = new uint[frames][] });
                        if ((lf & 64) != 0) lost.Add("a reference layer (kept hidden)");
                        if (blend is not (0 or 1 or 2 or 3 or 4 or 5 or 16 or 17)) lost.Add($"layer \"{d.Layers[^1].Name}\": its blend mode is shown as normal here");
                        break;
                    case 0x2005:
                        int layer = i.ReadUInt16(), x0 = i.ReadInt16(), y0 = i.ReadInt16(), co = i.ReadByte(), ck = i.ReadUInt16(), z = i.ReadInt16();
                        i.ReadBytes(5);
                        if (layer >= d.Layers.Count) break;
                        if (z != 0) lost.Add("cels moved in front of their layer (z-index)");
                        if (ck == 1) { d.Layers[layer].Cels[f] = (uint[])d.Layers[layer].Cels[i.ReadUInt16()]?.Clone(); break; }
                        if (ck == 3) throw new ToolException($"\"{d.Layers[layer].Name}\" is a tilemap layer: in Aseprite, convert it to a normal one (Layer > Convert To > Layer) and save.");
                        int cw = i.ReadUInt16(), ch = i.ReadUInt16(), bytes = depth / 8;
                        if ((long)cw * ch > 1 << 26) throw new FormatException("a cel is damaged");
                        var raw = new byte[cw * ch * bytes];
                        if (ck == 0) i.BaseStream.ReadExactly(raw);
                        else using (var zs = new ZLibStream(new MemoryStream(file, (int)i.BaseStream.Position, (int)(at + length - i.BaseStream.Position)), CompressionMode.Decompress)) zs.ReadExactly(raw);
                        var px = new uint[d.W * d.H];
                        for (int y = 0; y < ch; y++)
                            for (int x = 0; x < cw; x++)
                            {
                                if ((uint)(x0 + x) >= (uint)d.W || (uint)(y0 + y) >= (uint)d.H) { lost.Add("pixels outside the canvas"); continue; }
                                int k = (y * cw + x) * bytes;
                                uint p = depth == 32 ? BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(k)) : depth == 16 ? Png.Rgba(raw[k], raw[k], raw[k], raw[k + 1]) : raw[k] == clear ? 0 : colours[raw[k]];
                                if (co < 255) p = p & 0xffffff | (uint)((p >> 24) * co / 255) << 24;
                                px[(y0 + y) * d.W + x0 + x] = p >> 24 == 0 ? 0 : p;
                            }
                        d.Layers[layer].Cels[f] = px;
                        break;
                    case 0x2018:
                        int tags = i.ReadUInt16();
                        i.ReadBytes(8);
                        for (; tags > 0; tags--)
                        {
                            var t = new Tag { From = i.ReadUInt16(), To = i.ReadUInt16(), Direction = i.ReadByte(), Repeat = i.ReadUInt16() };
                            i.ReadBytes(6);
                            t.Colour = i.ReadUInt32() | 0xff000000;
                            t.Name = Text(i);
                            if (t.From <= t.To && t.To < frames) d.Tags.Add(t);
                        }
                        break;
                    case 0x2022:
                        int keys = i.ReadInt32(), sf = i.ReadInt32();
                        i.ReadInt32();
                        var s = new Slice { Name = Text(i) };
                        i.ReadInt32();
                        (s.X, s.Y, s.W, s.H) = (i.ReadInt32(), i.ReadInt32(), i.ReadInt32(), i.ReadInt32());
                        if ((sf & 1) != 0) { i.ReadBytes(16); lost.Add($"slice \"{s.Name}\": its nine parts"); }
                        if ((sf & 2) != 0) s.Pivot = (s.X + i.ReadInt32(), s.Y + i.ReadInt32());
                        if (keys > 1) lost.Add($"slice \"{s.Name}\": it moves from frame to frame, its first place is kept");
                        d.Slices.Add(s);
                        break;
                    case 0x2020: lost.Add("notes put on layers or cels (user data)"); break;
                }
                i.BaseStream.Position = at + length;
            }
            i.BaseStream.Position = start + size;
        }
        if (depth != 32) lost.Add(depth == 8 ? "the indexed colour mode (written back in RGB, with the same palette)" : "the greyscale mode (written back in RGB)");
        for (int c = 0; c < colourCount; c++) d.Palette.Add((colours[c], names.GetValueOrDefault(c)));
        d.Lost = lost.ToList();
        return d;
    }

    private static string Text(BinaryReader i) => Encoding.UTF8.GetString(i.ReadBytes(i.ReadUInt16()));
}
