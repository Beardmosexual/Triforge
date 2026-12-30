namespace GdeMcp.Art;

/// <summary>A picture being put together, to be looked at.</summary>
internal sealed class Sheet(int w, int h, uint back)
{
    public int W => w;
    public int H => h;
    public readonly uint[] Px = Enumerable.Repeat(back, w * h).ToArray();

    public void Rect(int x, int y, int rw, int rh, uint c) { for (int j = Math.Max(0, y); j < Math.Min(h, y + rh); j++) for (int i = Math.Max(0, x); i < Math.Min(w, x + rw); i++) Px[j * w + i] = Color.Over(Px[j * w + i], c); }
    public void Frame(int x, int y, int rw, int rh, uint c) { Rect(x, y, rw, 1, c); Rect(x, y + rh - 1, rw, 1, c); Rect(x, y, 1, rh, c); Rect(x + rw - 1, y, 1, rh, c); }

    public void Put(uint[] src, int sw, int sh, int x, int y, int zoom = 1)
    {
        for (int j = 0; j < sh * zoom; j++)
            for (int i = 0; i < sw * zoom; i++)
                if ((uint)(x + i) < (uint)w && (uint)(y + j) < (uint)h) { int k = (y + j) * w + x + i; Px[k] = Color.Over(Px[k], src[j / zoom * sw + i / zoom]); }
    }

    // 3 x 5 letters, made for these sheets: each row three bits
    private const string kSet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_.:/#%()+,";
    private static readonly string[] kGlyphs = { "25755", "65656", "34443", "65556", "74647", "74644", "34553", "55755", "72227", "11152", "55655", "44447", "57755", "65555", "25552", "65644", "25563", "65655", "34216", "72222", "55557", "55552", "55775", "55255", "55222", "71247", "75557", "26227", "61247", "61216", "55711", "74616", "34752", "71222", "25252", "25716", "00700", "00007", "00002", "02020", "11244", "57575", "51245", "24442", "21112", "02720", "00024" };

    public int Text(string t, int x, int y, uint c, int zoom = 1)
    {
        foreach (char ch in (t ?? "").ToUpperInvariant())
        {
            int g = kSet.IndexOf(ch);
            if (g >= 0)
                for (int r = 0; r < 5; r++) for (int b = 0; b < 3; b++) if ((kGlyphs[g][r] - '0' >> 2 - b & 1) != 0) Rect(x + b * zoom, y + r * zoom, zoom, zoom, c);
            x += 4 * zoom;
        }
        return x;
    }

    public byte[] Png() => Art.Png.Write(Px, w, h);

    // ---------------------------------------------------------------- the pictures of a drawing

    private static readonly uint kPaper = Color.Parse("#2B2A33"), kLine = Color.Parse("#4A4858"), kInk = Color.Parse("#E9E4D8"), kDim = Color.Parse("#9A95A8");

    public static uint[] Ground(string name) => name switch
    {
        "dark" => new[] { Color.Parse("#1B1A20"), Color.Parse("#1B1A20") }, "light" => new[] { Color.Parse("#D8D4C8"), Color.Parse("#D8D4C8") },
        "grass" => new[] { Color.Parse("#4E9A48"), Color.Parse("#4E9A48") }, "stone" => new[] { Color.Parse("#7C7A86"), Color.Parse("#7C7A86") },
        _ => new[] { Color.Parse("#6F7480"), Color.Parse("#666B77") },
    };

    /// <summary>Every tag a row, its frames in the order they play, each with its number and time.</summary>
    public static Sheet Contact(Drawing d, string ground, int zoom, IReadOnlyList<Drawing.Tag> tags, Func<Drawing.Layer, bool> only = null)
    {
        var rows = tags.Select(t => (t.Name, Frames: Enumerable.Range(t.From, t.To - t.From + 1).ToList(), Loop: t.Repeat == 0)).ToList();
        if (rows.Count == 0) for (int i = 0; i < d.Frames; i += 8) rows.Add((i == 0 ? "frames" : "", Enumerable.Range(i, Math.Min(8, d.Frames - i)).ToList(), true));
        // long tags go on on the next line
        int most = Math.Max(1, Math.Min(10, 1560 / (d.W * zoom + 6)));
        var lines = rows.SelectMany(r => r.Frames.Chunk(most).Select((c, i) => (Name: i == 0 ? r.Name + (r.Loop ? "" : " (once)") : "", Frames: c))).ToList();
        int cw = d.W * zoom + 6, ch = d.H * zoom + 9, wide = Math.Max(240, 8 + cw * lines.Max(l => l.Frames.Length));
        var s = new Sheet(wide, 8 + lines.Sum(l => ch + (l.Name != "" ? 14 : 2)), kPaper);
        var g = Ground(ground);
        int y = 6;
        foreach (var (name, frames) in lines)
        {
            if (name != "") { s.Text(name, 6, y, kInk, 2); y += 13; }
            for (int i = 0; i < frames.Length; i++)
            {
                int x = 6 + i * cw;
                for (int b = 0; b < d.H; b += 8) for (int a = 0; a < d.W; a += 8) s.Rect(x + a * zoom, y + b * zoom, Math.Min(8, d.W - a) * zoom, Math.Min(8, d.H - b) * zoom, g[(a + b) / 8 & 1]);
                s.Frame(x - 1, y - 1, d.W * zoom + 2, d.H * zoom + 2, kLine);
                s.Put(d.Frame(frames[i], only), d.W, d.H, x, y, zoom);
                s.Text($"{frames[i]} {d.Times[frames[i]]}MS", x, y + d.H * zoom + 2, kDim);
            }
            y += ch + (name != "" ? 1 : 2);
        }
        return s;
    }

    /// <summary>An animation as a GIF: a tag played (once ones with a rest at the end), or several one after another.</summary>
    public static byte[] Animation(Drawing d, IReadOnlyList<Drawing.Tag> tags, string ground, int zoom)
    {
        var frames = new List<(uint[], int)>();
        var g = Ground(ground);
        foreach (var t in tags.DefaultIfEmpty(new Drawing.Tag { From = 0, To = d.Frames - 1 }))
            for (int turn = 0; turn < (tags.Count > 1 && t.Repeat == 0 ? 2 : 1); turn++)
            {
                var order = Drawing.Order(t);
                for (int i = 0; i < order.Count; i++)
                {
                    var s = new Sheet(d.W * zoom, d.H * zoom, g[0]);
                    s.Put(d.Frame(order[i]), d.W, d.H, 0, 0, zoom);
                    frames.Add((s.Px, d.Times[order[i]] + (t.Repeat > 0 && i == order.Count - 1 ? 350 : 0)));
                }
            }
        return Gif.Write(frames, d.W * zoom, d.H * zoom);
    }
}

/// <summary>What a pixel artist would frown at, found by measure. It judges nothing else: look at the picture.</summary>
internal static class Critic
{
    public static List<string> Look(Drawing d)
    {
        var said = new List<string>();
        var frames = Enumerable.Range(0, d.Frames).Select(i => d.Frame(i)).ToList();
        var colours = frames.SelectMany(f => f).Where(c => c >> 24 != 0).GroupBy(c => c).ToDictionary(g => g.Key, g => g.Count());
        if (colours.Count == 0) return new() { "Nothing is drawn yet." };
        said.Add($"{colours.Count} colours" + (colours.Count > 32 ? ": many for a 16-bit sprite (15 to 24 read better)" : ""));
        if (colours.Keys.Any(c => c >> 24 < 255)) said.Add($"{colours.Where(c => c.Key >> 24 < 255).Sum(c => c.Value)} see-through pixels: fine for an effect, not for a body");
        var close = colours.Keys.SelectMany((a, i) => colours.Keys.Skip(i + 1).Select(b => (a, b, D: Color.Distance(a, b)))).Where(x => x.D < 7).Take(3).ToList();
        if (close.Count > 0) said.Add("colours nobody can tell apart: " + string.Join(", ", close.Select(c => $"{Color.Hex(c.a)}/{Color.Hex(c.b)}")));
        var empty = Enumerable.Range(0, d.Frames).Where(i => frames[i].All(c => c >> 24 == 0)).ToList();
        if (empty.Count > 0) said.Add($"empty frames: {string.Join(", ", empty)}");
        var cut = new List<int>();
        for (int i = 0; i < d.Frames; i++)
            if (Drawing.Bounds(frames[i], d.W, d.H) is { } b && (b.X == 0 || b.Y == 0 || b.X + b.W == d.W)) cut.Add(i);
        if (cut.Count > 0) said.Add($"touches the canvas's top or side (cut off?): frames {string.Join(", ", cut)}");
        double lone = 0, edge = 0, dark = 0;
        foreach (var f in frames)
            for (int y = 1; y < d.H - 1; y++)
                for (int x = 1; x < d.W - 1; x++)
                {
                    uint c = f[y * d.W + x];
                    if (c >> 24 == 0) continue;
                    bool same = false, rim = false;
                    for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) if ((i, j) != (0, 0)) { uint o = f[(y + j) * d.W + x + i]; same |= o == c; rim |= o >> 24 == 0 && (i == 0 || j == 0); }
                    if (!same) lone++;
                    if (rim) { edge++; if (Color.Light(c) < 0.3) dark++; }
                }
        said.Add($"{lone / d.Frames:0.#} lone pixels a frame" + (lone / d.Frames > 12 ? ": noise? (eyes and glints are fine)" : ""));
        if (edge > 0) said.Add($"{dark / edge:P0} of the outer edge is dark" + (dark / edge < 0.7 ? ": the shape may melt into the ground" : ""));
        foreach (var t in d.Tags)
        {
            var o = Drawing.Order(t);
            if (o.Count > 1 && o.Zip(o.Skip(1)).All(p => frames[p.First].AsSpan().SequenceEqual(frames[p.Second]))) said.Add($"\"{t.Name}\": every frame is the same");
            var feet = o.Select(i => Drawing.Bounds(frames[i], d.W, d.H)).Where(b => b != null).Select(b => b.Value.Y + b.Value.H).ToList();
            if (t.Name.StartsWith("idle", StringComparison.OrdinalIgnoreCase) && feet.Count > 0 && feet.Max() != feet.Min()) said.Add($"\"{t.Name}\": the lowest pixel moves by {feet.Max() - feet.Min()} (feet that slide or float)");
        }
        return said;
    }
}
