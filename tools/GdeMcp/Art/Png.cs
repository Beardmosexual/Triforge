using System.Buffers.Binary;
using System.IO.Compression;

namespace GdeMcp.Art;

/// <summary>PNG files as pixels (0xAABBGGRR), read and written with nothing but .NET.</summary>
internal static class Png
{
    private static readonly byte[] kSign = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    public static byte[] Write(uint[] px, int w, int h)
    {
        var raw = new byte[h * (w * 4 + 1)];
        for (int y = 0, i = 0; y < h; y++)
        {
            raw[i++] = 0;
            for (int x = 0; x < w; x++, i += 4) BinaryPrimitives.WriteUInt32LittleEndian(raw.AsSpan(i), px[y * w + x]);
        }
        using var ms = new MemoryStream();
        ms.Write(kSign);
        var head = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(head, w);
        BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), h);
        head[8] = 8; head[9] = 6;
        Chunk(ms, "IHDR", head);
        Chunk(ms, "IDAT", Deflate(raw));
        Chunk(ms, "IEND", Array.Empty<byte>());
        return ms.ToArray();
    }

    public static byte[] Deflate(byte[] raw)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal, true)) z.Write(raw);
        return ms.ToArray();
    }

    private static void Chunk(Stream to, string kind, byte[] data)
    {
        var b = new byte[data.Length + 12];
        BinaryPrimitives.WriteInt32BigEndian(b, data.Length);
        for (int i = 0; i < 4; i++) b[4 + i] = (byte)kind[i];
        data.CopyTo(b, 8);
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(8 + data.Length), Crc(b.AsSpan(4, data.Length + 4)));
        to.Write(b);
    }

    private static readonly uint[] kCrc = Enumerable.Range(0, 256).Select(n => { uint c = (uint)n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ c >> 1 : c >> 1; return c; }).ToArray();
    private static uint Crc(ReadOnlySpan<byte> b) { uint c = 0xffffffff; foreach (byte x in b) c = kCrc[(c ^ x) & 255] ^ c >> 8; return ~c; }

    public static (uint[] Px, int W, int H) Read(byte[] file, bool solid = false)
    {
        if (file.Length < 33 || !file.AsSpan(0, 8).SequenceEqual(kSign)) throw new FormatException("not a PNG file");
        int w = 0, h = 0, bits = 0, kind = 0;
        byte[] plte = null, trns = null;
        using var data = new MemoryStream();
        for (int i = 8; i + 12 <= file.Length;)
        {
            int n = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(i));
            if (n < 0 || i + 12 + n > file.Length) throw new FormatException("the PNG is cut short");
            string t = System.Text.Encoding.ASCII.GetString(file, i + 4, 4);
            var d = file.AsSpan(i + 8, n);
            if (t == "IHDR")
            {
                (w, h, bits, kind) = (BinaryPrimitives.ReadInt32BigEndian(d), BinaryPrimitives.ReadInt32BigEndian(d[4..]), d[8], d[9]);
                if (d[12] != 0) throw new FormatException("an interlaced PNG: save it without interlacing");
                if (w < 1 || h < 1 || (long)w * h > 1 << 24) throw new FormatException($"a PNG of {w} x {h}: too big");
            }
            else if (t == "PLTE") plte = d.ToArray();
            else if (t == "tRNS") trns = d.ToArray();
            else if (t == "IDAT") data.Write(d);
            else if (t == "IEND") break;
            i += 12 + n;
        }
        int channels = kind switch { 0 or 3 => 1, 2 => 3, 4 => 2, 6 => 4, _ => throw new FormatException("a PNG of a kind that does not exist") };
        int bpp = Math.Max(1, channels * bits / 8), stride = (w * channels * bits + 7) / 8;
        var raw = new byte[h * (stride + 1)];
        data.Position = 0;
        using (var z = new ZLibStream(data, CompressionMode.Decompress))
            try { z.ReadExactly(raw); } catch (EndOfStreamException) { throw new FormatException("the PNG is cut short"); }
        var px = new uint[w * h];
        var last = new byte[stride];
        for (int y = 0; y < h; y++)
        {
            var line = raw.AsSpan(y * (stride + 1) + 1, stride);
            int filter = raw[y * (stride + 1)];
            for (int i = 0; i < stride; i++)
            {
                int a = i >= bpp ? line[i - bpp] : 0, b = last[i], c = i >= bpp ? last[i - bpp] : 0;
                line[i] += (byte)(filter switch { 1 => a, 2 => b, 3 => (a + b) / 2, 4 => Paeth(a, b, c), _ => 0 });
            }
            line.CopyTo(last);
            for (int x = 0; x < w; x++)
            {
                int V(int ch) => bits == 8 ? last[x * channels + ch] : bits == 16 ? last[(x * channels + ch) * 2] : last[x * bits / 8] >> 8 - bits - x * bits % 8 & (1 << bits) - 1;
                int grey = 255 / ((1 << Math.Min(bits, 8)) - 1);
                uint p;
                if (kind == 3)
                {
                    int v = V(0);
                    if (plte == null || v * 3 + 2 >= plte.Length) throw new FormatException("the PNG's palette is damaged");
                    p = Rgba(plte[v * 3], plte[v * 3 + 1], plte[v * 3 + 2], trns != null && v < trns.Length ? trns[v] : 255);
                }
                else if (kind is 0 or 4) p = Rgba(V(0) * grey, V(0) * grey, V(0) * grey, kind == 4 ? V(1) : trns is { Length: 2 } && V(0) == (bits == 16 ? trns[0] : trns[1]) ? 0 : 255);
                else p = Rgba(V(0), V(1), V(2), kind == 6 ? V(3) : trns is { Length: 6 } && V(0) == trns[bits == 16 ? 0 : 1] && V(1) == trns[bits == 16 ? 2 : 3] && V(2) == trns[bits == 16 ? 4 : 5] ? 0 : 255);
                px[y * w + x] = solid ? p | 0xff000000 : p >> 24 == 0 ? 0 : p;
            }
        }
        return (px, w, h);
    }

    private static int Paeth(int a, int b, int c) { int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c); return pa <= pb && pa <= pc ? a : pb <= pc ? b : c; }
    public static uint Rgba(int r, int g, int b, int a = 255) => (uint)(r | g << 8 | b << 16 | a << 24);
}

/// <summary>GIF files: an animation to show somewhere (256 colours, a pixel is there or not).</summary>
internal static class Gif
{
    public static byte[] Write(IReadOnlyList<(uint[] Px, int Ms)> frames, int w, int h)
    {
        var count = new Dictionary<uint, int>();
        foreach (var (px, _) in frames)
            foreach (uint c in px) if (c >> 24 >= 128) count[c | 0xff000000] = count.GetValueOrDefault(c | 0xff000000) + 1;
        var table = count.OrderByDescending(k => k.Value).Take(255).Select(k => k.Key).ToList();
        var index = new Dictionary<uint, byte>();
        for (int i = 0; i < table.Count; i++) index[table[i]] = (byte)(i + 1);
        foreach (uint c in count.Keys) if (!index.ContainsKey(c)) index[c] = (byte)(1 + table.IndexOf(table.MinBy(t => Color.Distance(t, c))));
        using var ms = new MemoryStream();
        var o = new BinaryWriter(ms);
        o.Write("GIF89a"u8); o.Write((ushort)w); o.Write((ushort)h); o.Write((byte)0xF7); o.Write((byte)0); o.Write((byte)0);
        for (int i = 0; i < 256; i++) { uint c = i > 0 && i <= table.Count ? table[i - 1] : 0; o.Write((byte)c); o.Write((byte)(c >> 8)); o.Write((byte)(c >> 16)); }
        o.Write(new byte[] { 0x21, 0xFF, 11 }); o.Write("NETSCAPE2.0"u8); o.Write(new byte[] { 3, 1, 0, 0, 0 });
        foreach (var (px, t) in frames)
        {
            o.Write(new byte[] { 0x21, 0xF9, 4, 0b1001 }); o.Write((ushort)Math.Max(2, (t + 5) / 10)); o.Write((byte)0); o.Write((byte)0);
            o.Write((byte)0x2C); o.Write((ushort)0); o.Write((ushort)0); o.Write((ushort)w); o.Write((ushort)h); o.Write((byte)0);
            o.Write((byte)8);
            var packed = Lzw(px.Select(c => c >> 24 >= 128 ? index[c | 0xff000000] : (byte)0).ToArray());
            for (int i = 0; i < packed.Count; i += 255) { int n = Math.Min(255, packed.Count - i); o.Write((byte)n); o.Write(packed.GetRange(i, n).ToArray()); }
            o.Write((byte)0);
        }
        o.Write((byte)0x3B);
        return ms.ToArray();
    }

    private static List<byte> Lzw(byte[] px)
    {
        var bytes = new List<byte>();
        int bits = 9, hold = 0, held = 0, next = 258;
        var codes = new Dictionary<int, int>();
        void Put(int code) { hold |= code << held; held += bits; while (held >= 8) { bytes.Add((byte)hold); hold >>= 8; held -= 8; } }
        Put(256);
        int at = px[0];
        for (int i = 1; i < px.Length; i++)
        {
            int key = at << 8 | px[i];
            if (codes.TryGetValue(key, out int c)) { at = c; continue; }
            Put(at);
            if (next < 4096) { if (next == 1 << bits && bits < 12) bits++; codes[key] = next++; }
            else { Put(256); codes.Clear(); next = 258; bits = 9; }
            at = px[i];
        }
        Put(at);
        if (next == 1 << bits && bits < 12) bits++;
        Put(257);
        if (held > 0) bytes.Add((byte)hold);
        return bytes;
    }
}

internal static class Color
{
    public static int R(uint c) => (int)(c & 255);
    public static int G(uint c) => (int)(c >> 8 & 255);
    public static int B(uint c) => (int)(c >> 16 & 255);
    public static int A(uint c) => (int)(c >> 24);
    public static double Light(uint c) => (R(c) * 0.299 + G(c) * 0.587 + B(c) * 0.114) / 255;
    public static double Distance(uint a, uint b) { double r = R(a) - R(b), g = G(a) - G(b), l = B(a) - B(b); return Math.Sqrt(r * r * 0.3 + g * g * 0.59 + l * l * 0.11); }
    public static uint Mix(uint a, uint b, double t) => Png.Rgba((int)Math.Round(R(a) + (R(b) - R(a)) * t), (int)Math.Round(G(a) + (G(b) - G(a)) * t), (int)Math.Round(B(a) + (B(b) - B(a)) * t), A(a));
    public static string Hex(uint c) => $"#{R(c):X2}{G(c):X2}{B(c):X2}" + (A(c) == 255 ? "" : $"{A(c):X2}");
    public static uint Parse(string t)
    {
        string h = t.TrimStart('#');
        if (h.Length is not (6 or 8) || !uint.TryParse(h, System.Globalization.NumberStyles.HexNumber, null, out uint v)) throw new ToolException($"\"{t}\" is not a colour (#RRGGBB, #RRGGBBAA, or a name of the palette: copper.2)");
        if (h.Length == 6) v = v << 8 | 255;
        return Png.Rgba((int)(v >> 24), (int)(v >> 16 & 255), (int)(v >> 8 & 255), (int)(v & 255));
    }

    /// <summary>One pixel over another.</summary>
    public static uint Over(uint under, uint c, int blend = 0)
    {
        int a = A(c);
        if (a == 0) return under;
        int ua = A(under);
        if (blend != 0 && ua > 0)
        {
            int Do(int s, int d) => blend switch
            {
                1 => s * d / 255, 2 => s + d - s * d / 255, 3 => d < 128 ? 2 * s * d / 255 : 255 - 2 * (255 - s) * (255 - d) / 255,
                4 => Math.Min(s, d), 5 => Math.Max(s, d), 16 => Math.Min(255, s + d), 17 => Math.Max(0, d - s), _ => s,
            };
            c = Mix(c, Png.Rgba(Do(R(c), R(under)), Do(G(c), G(under)), Do(B(c), B(under)), a), ua / 255.0);
        }
        if (a == 255 || ua == 0) return c;
        double oa = a + ua * (255 - a) / 255.0;
        int M(int s, int d) => (int)Math.Round((s * a + d * ua * (255 - a) / 255.0) / oa);
        return Png.Rgba(M(R(c), R(under)), M(G(c), G(under)), M(B(c), B(under)), (int)Math.Round(oa));
    }
}
