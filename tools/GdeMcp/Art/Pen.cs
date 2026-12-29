using System.Text.Json;
using System.Text.Json.Nodes;

namespace GdeMcp.Art;

/// <summary>
/// The drawing operations (sprite_draw): each one a JSON object with "op". Shapes are cut hard, pixel by pixel (no soft edges), and the
/// shaded ones (ball, limb, poly) only use the colours of a ramp of the palette, lit from one side: a drawing keeps few colours and one light.
/// </summary>
internal sealed class Pen
{
    private readonly Drawing _d;
    private readonly int _w, _h;
    private uint[] _px;
    private readonly int _frame;
    private readonly string _layer;
    private readonly (double X, double Y, double Z) _light;
    private int _depth;

    public Pen(Drawing d, int frame, string layer, uint[] px, JsonNode light = null)
    {
        (_d, _w, _h, _px, _frame, _layer) = (d, d.W, d.H, px, frame, layer);
        var l = light is JsonArray { Count: 3 } a ? (X: Num(a[0]), Y: Num(a[1]), Z: Num(a[2])) : (X: -0.55, Y: -0.7, Z: 0.55);
        double n = Math.Sqrt(l.X * l.X + l.Y * l.Y + l.Z * l.Z);
        _light = n == 0 ? (0, 0, 1) : (l.X / n, l.Y / n, l.Z / n);
    }

    public static readonly string Help = "pixels, line, curve, rect, ellipse, poly, ball, limb, fill, outline, replace, ramp, speckle, copy, shift, flip, group, clear";

    public void Run(JsonArray ops)
    {
        int n = 0;
        foreach (var o in ops)
        {
            if (o is not JsonObject j) throw new ToolException($"op {n}: not an object");
            try { One(j); }
            catch (ToolException e) { throw new ToolException($"op {n} ({j["op"]}), frame {_frame}, layer {_layer}: {e.Message}"); }
            catch (Exception e) when (e is InvalidOperationException or FormatException or ArgumentException) { throw new ToolException($"op {n} ({j["op"]}): a value of the wrong kind ({e.Message})"); }
            n++;
        }
    }

    // ---------------------------------------------------------------- values

    private static double Num(JsonNode v) => v.GetValueKind() != JsonValueKind.Number ? throw new ToolException($"{v.ToJsonString()} is not a number") : Math.Abs(v.AsValue().GetValue<double>()) <= 4096 ? v.AsValue().GetValue<double>() : throw new ToolException($"{v.ToJsonString()}: 4096 at most");
    private static double N(JsonObject o, string k, double? without = null) => o[k] is { } v ? Num(v) : without ?? throw new ToolException($"needs \"{k}\"");
    private static int I(JsonObject o, string k, int? without = null) => (int)Math.Round(N(o, k, without));
    private static (double X, double Y) P(JsonNode v) => v is JsonArray { Count: >= 2 } a ? (Num(a[0]), Num(a[1])) : throw new ToolException("a point is [x, y]");
    private static List<(double X, double Y)> Points(JsonObject o, int least)
    {
        var l = (o["points"] as JsonArray ?? throw new ToolException("needs \"points\"")).Select(P).ToList();
        return l.Count >= least ? l : throw new ToolException($"needs {least} points or more");
    }

    private uint Colour(JsonObject o, string k = "color") => Find(_d, (string)o[k] ?? throw new ToolException($"needs \"{k}\""));

    /// <summary>A colour: #RRGGBB, or a name of the palette ("copper.2"; "copper": the middle of that ramp).</summary>
    public static uint Find(Drawing d, string name)
    {
        if (name.StartsWith('#')) return Color.Parse(name);
        if (name is "none" or "clear") return 0;
        foreach (var (c, n) in d.Palette) if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) return c;
        var r = Ramp(d, name, false);
        return r != null ? r[r.Length / 2] : throw new ToolException($"the palette has no colour \"{name}\" (it has: {Names(d)})");
    }

    public static string Names(Drawing d) => string.Join(", ", d.Palette.Where(p => p.Name != null).GroupBy(p => p.Name.Split('.')[0]).Select(g => g.Count() > 1 ? $"{g.Key}.0-{g.Count() - 1}" : g.First().Name));

    /// <summary>A ramp's colours, the darkest first.</summary>
    public static uint[] Ramp(Drawing d, string name, bool must = true)
    {
        var r = d.Palette.Where(p => p.Name != null && p.Name.StartsWith(name + ".", StringComparison.OrdinalIgnoreCase) && int.TryParse(p.Name[(name.Length + 1)..], out _))
            .OrderBy(p => int.Parse(p.Name[(name.Length + 1)..])).Select(p => p.Colour).ToArray();
        return r.Length > 0 ? r : must ? throw new ToolException($"the palette has no ramp \"{name}\" (it has: {Names(d)})") : null;
    }

    // ---------------------------------------------------------------- the operations

    private void One(JsonObject o)
    {
        string mode = (string)o["mode"] ?? "over";
        if (mode is not ("over" or "inside" or "behind" or "erase")) throw new ToolException("\"mode\" is over, inside (only on what is drawn), behind (only where nothing is) or erase");
        var before = mode == "inside" ? (uint[])_px.Clone() : null;
        void Plot(int x, int y, uint c)
        {
            if ((uint)x >= (uint)_w || (uint)y >= (uint)_h) return;
            int i = y * _w + x;
            switch (mode)
            {
                case "inside" when before[i] >> 24 == 0: return;
                case "behind" when _px[i] >> 24 != 0: return;
                case "erase": _px[i] = 0; return;
            }
            _px[i] = Color.A(c) is 255 or 0 ? c : Color.Over(_px[i], c);
        }
        switch ((string)o["op"])
        {
            case "clear": Array.Clear(_px); break;
            case "pixels": Pixels(o, Plot); break;
            case "line": Stroke(new[] { (N(o, "x0"), N(o, "y0")), (N(o, "x1"), N(o, "y1")) }, N(o, "size", 1), Colour(o), Plot); break;
            case "curve": Stroke(Smooth(Points(o, 2), o["closed"] is { } cl && (bool)cl), N(o, "size", 1), Colour(o), Plot); break;
            case "rect":
                int rx = I(o, "x"), ry = I(o, "y"), rw = I(o, "w"), rh = I(o, "h");
                bool hollow = o["fill"] is { } fl && !(bool)fl;
                uint rc = Colour(o);
                for (int y = ry; y < ry + rh; y++) for (int x = rx; x < rx + rw; x++) if (!hollow || x == rx || y == ry || x == rx + rw - 1 || y == ry + rh - 1) Plot(x, y, rc);
                break;
            case "ellipse":
                uint ec = Colour(o);
                Ellipse(o, (x, y, _, _) => Plot(x, y, ec));
                break;
            case "ball":
                var br = Ramp(_d, (string)o["ramp"] ?? throw new ToolException("needs \"ramp\""));
                double bias = N(o, "bias", 0), flat = N(o, "flat", 0);
                Ellipse(o, (x, y, nx, ny) => Plot(x, y, Shade(br, nx, ny, bias, flat, x, y, o)));
                break;
            case "limb": Limb(o, Plot); break;
            case "poly": Poly(o, Plot); break;
            case "fill": Flood(I(o, "x"), I(o, "y"), Colour(o)); break;
            case "outline": Outline(o); break;
            case "replace":
                uint from = Colour(o, "from"), to = Colour(o, "to");
                for (int i = 0; i < _px.Length; i++) if (_px[i] == from) _px[i] = to;
                break;
            case "ramp":   // one ramp's colours changed into another's (a hot kettle, a frozen one)
                var ra = Ramp(_d, (string)o["from"] ?? ""); var rb = Ramp(_d, (string)o["to"] ?? "");
                for (int i = 0; i < _px.Length; i++) { int k = Array.IndexOf(ra, _px[i]); if (k >= 0) _px[i] = rb[ra.Length == 1 ? rb.Length / 2 : (int)Math.Round((double)k * (rb.Length - 1) / (ra.Length - 1))]; }
                break;
            case "speckle":
                var rnd = new Random(I(o, "seed", 1));
                double part = N(o, "amount", 0.08);
                uint sc = Colour(o);
                for (int i = 0; i < _px.Length; i++) { bool hit = rnd.NextDouble() < part; if (hit && _px[i] >> 24 != 0) _px[i] = sc; }
                break;
            case "shift": _px = Moved(_px, I(o, "dx", 0), I(o, "dy", 0)); break;
            case "flip":
                bool fx = (string)o["axis"] != "y";
                var f = new uint[_px.Length];
                for (int y = 0; y < _h; y++) for (int x = 0; x < _w; x++) f[y * _w + x] = _px[fx ? y * _w + _w - 1 - x : (_h - 1 - y) * _w + x];
                _px = f;
                break;
            case "copy":
                int cf = I(o, "frame", _frame);
                if (cf < 0 || cf >= _d.Frames) throw new ToolException($"there is no frame {cf}");
                string ln = (string)o["layer"] ?? _layer;
                var src = _d.FindLayer(ln) ?? throw new ToolException($"there is no layer \"{ln}\"");
                Stamp(src.Cels[cf] ?? new uint[_px.Length], o, Plot);
                break;
            case "group":
                if (++_depth > 8) throw new ToolException("groups in groups: 8 deep at most");
                var keep = _px;
                _px = new uint[keep.Length];
                Run(o["ops"] as JsonArray ?? throw new ToolException("needs \"ops\""));
                var drawn = _px;
                _px = keep;
                _depth--;
                Stamp(drawn, o, Plot);
                break;
            default: throw new ToolException($"not an operation (they are: {Help})");
        }
    }

    public uint[] Result => _px;

    private void Pixels(JsonObject o, Action<int, int, uint> plot)
    {
        int x0 = I(o, "x", 0), y0 = I(o, "y", 0);
        var key = (o["key"] as JsonObject ?? throw new ToolException("needs \"key\": { \"a\": \"copper.0\" }")).ToDictionary(k => k.Key, k => Find(_d, (string)k.Value));
        bool flip = o["flipX"] is { } fx && (bool)fx;
        var rows = (o["rows"] as JsonArray ?? throw new ToolException("needs \"rows\"")).Select(r => (string)r).ToList();
        for (int y = 0; y < rows.Count; y++)
            for (int x = 0; x < rows[y].Length; x++)
            {
                char c = rows[y][x];
                if (c is '.' or ' ') continue;
                if (!key.TryGetValue(c.ToString(), out uint col)) throw new ToolException($"row {y} has \"{c}\", which is not in the key ('.' is nothing)");
                plot(x0 + (flip ? rows[y].Length - 1 - x : x), y0 + y, col);
            }
    }

    private static void Stroke(IReadOnlyList<(double X, double Y)> p, double size, uint c, Action<int, int, uint> plot)
    {
        for (int i = 0; i + 1 < p.Count; i++)
        {
            var (a, b) = (p[i], p[i + 1]);
            if (size <= 1)
            {
                int x = (int)Math.Floor(a.X), y = (int)Math.Floor(a.Y), x1 = (int)Math.Floor(b.X), y1 = (int)Math.Floor(b.Y);
                int dx = Math.Abs(x1 - x), dy = -Math.Abs(y1 - y), sx = x < x1 ? 1 : -1, sy = y < y1 ? 1 : -1, e = dx + dy;
                for (int guard = 0; guard < 4096; guard++)
                {
                    plot(x, y, c);
                    if (x == x1 && y == y1) break;
                    int e2 = 2 * e;
                    if (e2 >= dy) { e += dy; x += sx; }
                    if (e2 <= dx) { e += dx; y += sy; }
                }
                continue;
            }
            double r = size / 2;
            for (int y = (int)Math.Floor(Math.Min(a.Y, b.Y) - r); y <= Math.Max(a.Y, b.Y) + r; y++)
                for (int x = (int)Math.Floor(Math.Min(a.X, b.X) - r); x <= Math.Max(a.X, b.X) + r; x++)
                    if (Along(x + 0.5, y + 0.5, a, b).D <= r) plot(x, y, c);
        }
    }

    private static (double T, double D) Along(double x, double y, (double X, double Y) a, (double X, double Y) b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, l = dx * dx + dy * dy, t = l == 0 ? 0 : Math.Clamp(((x - a.X) * dx + (y - a.Y) * dy) / l, 0, 1);
        double ex = x - a.X - dx * t, ey = y - a.Y - dy * t;
        return (t, Math.Sqrt(ex * ex + ey * ey));
    }

    private static List<(double X, double Y)> Smooth(List<(double X, double Y)> p, bool closed)
    {
        var o = new List<(double, double)>();
        int n = p.Count, last = closed ? n : n - 1;
        (double X, double Y) At(int i) => closed ? p[(i + n) % n] : p[Math.Clamp(i, 0, n - 1)];
        for (int i = 0; i < last; i++)
        {
            var (a, b, c, d) = (At(i - 1), At(i), At(i + 1), At(i + 2));
            int steps = (int)Math.Max(4, Math.Abs(c.X - b.X) + Math.Abs(c.Y - b.Y));
            for (int s = 0; s < steps; s++)
            {
                double t = (double)s / steps, t2 = t * t, t3 = t2 * t;
                double F(double w, double x, double y, double z) => 0.5 * (2 * x + (y - w) * t + (2 * w - 5 * x + 4 * y - z) * t2 + (3 * x - w - 3 * y + z) * t3);
                o.Add((F(a.X, b.X, c.X, d.X), F(a.Y, b.Y, c.Y, d.Y)));
            }
        }
        o.Add(At(last));
        return o;
    }

    private void Ellipse(JsonObject o, Action<int, int, double, double> each)
    {
        double cx = N(o, "cx"), cy = N(o, "cy"), rx = N(o, "rx"), ry = N(o, "ry", rx), rot = N(o, "rot", 0) * Math.PI / 180, reach = Math.Max(rx, ry);
        if (rx <= 0 || ry <= 0) return;
        double co = Math.Cos(rot), si = Math.Sin(rot);
        for (int y = Math.Max(0, (int)Math.Floor(cy - reach)); y <= Math.Min(_h - 1, cy + reach); y++)
            for (int x = Math.Max(0, (int)Math.Floor(cx - reach)); x <= Math.Min(_w - 1, cx + reach); x++)
            {
                double dx = x + 0.5 - cx, dy = y + 0.5 - cy, u = (dx * co + dy * si) / rx, v = (-dx * si + dy * co) / ry;
                if (u * u + v * v > 1) continue;
                each(x, y, u * co - v * si, u * si + v * co);
            }
    }

    private uint Shade(uint[] ramp, double nx, double ny, double bias, double flat, int x, int y, JsonObject o)
    {
        double nz = Math.Sqrt(Math.Max(0, 1 - nx * nx - ny * ny));
        double v = (nx * _light.X + ny * _light.Y + nz * _light.Z) * (1 - flat);
        double at = Math.Clamp((v + 0.45) / 1.45 + bias, 0, 0.9999) * ramp.Length;
        int i = (int)at;
        if (o["dither"] is { } d && (bool)d && at - i > 0.7 && (x + y & 1) == 0 && i + 1 < ramp.Length) i++;
        return ramp[i];
    }

    private void Limb(JsonObject o, Action<int, int, uint> plot)
    {
        var ramp = Ramp(_d, (string)o["ramp"] ?? throw new ToolException("needs \"ramp\""));
        double bias = N(o, "bias", 0), flat = N(o, "flat", 0), thick = N(o, "size", 2);
        var p = (o["points"] as JsonArray ?? throw new ToolException("needs \"points\": [[x, y, radius], ...]")).Select(v => (P: P(v), R: v.AsArray().Count > 2 ? Num(v[2]) : thick / 2)).ToList();
        if (p.Count < 2) throw new ToolException("needs 2 points or more");
        double reach = p.Max(q => q.R);
        for (int y = Math.Max(0, (int)(p.Min(q => q.P.Y) - reach) - 1); y <= Math.Min(_h - 1, p.Max(q => q.P.Y) + reach); y++)
            for (int x = Math.Max(0, (int)(p.Min(q => q.P.X) - reach) - 1); x <= Math.Min(_w - 1, p.Max(q => q.P.X) + reach); x++)
            {
                double best = 1.0001, nx = 0, ny = 0;
                for (int i = 0; i + 1 < p.Count; i++)
                {
                    var (t, dist) = Along(x + 0.5, y + 0.5, p[i].P, p[i + 1].P);
                    double r = p[i].R + (p[i + 1].R - p[i].R) * t;
                    if (r <= 0 || dist / r >= best) continue;
                    best = dist / r;
                    nx = (x + 0.5 - p[i].P.X - (p[i + 1].P.X - p[i].P.X) * t) / r;
                    ny = (y + 0.5 - p[i].P.Y - (p[i + 1].P.Y - p[i].P.Y) * t) / r;
                }
                if (best <= 1) plot(x, y, Shade(ramp, nx, ny, bias, flat, x, y, o));
            }
    }

    private void Poly(JsonObject o, Action<int, int, uint> plot)
    {
        var p = o["curved"] is { } cu && (bool)cu ? Smooth(Points(o, 3), true) : Points(o, 3);
        Func<int, int, uint> colour;
        if (o["color"] != null) { uint c = Colour(o); colour = (_, _) => c; }
        else
        {
            var ramp = Ramp(_d, (string)o["ramp"] ?? throw new ToolException("needs \"color\", or \"ramp\" with \"from\", \"to\" and \"stops\""));
            var (a, b) = (P(o["from"] ?? throw new ToolException("needs \"from\"")), P(o["to"] ?? throw new ToolException("needs \"to\"")));
            var stops = (o["stops"] as JsonArray)?.Select(s => Math.Clamp((int)Num(s), 0, ramp.Length - 1)).ToArray() ?? Enumerable.Range(0, ramp.Length).Reverse().ToArray();
            double dx = b.X - a.X, dy = b.Y - a.Y, l = Math.Max(0.001, dx * dx + dy * dy);
            bool dither = o["dither"] is { } di && (bool)di;
            colour = (x, y) =>
            {
                double at = Math.Clamp(((x + 0.5 - a.X) * dx + (y + 0.5 - a.Y) * dy) / l, 0, 0.9999) * stops.Length;
                int i = (int)at;
                if (dither && at - i > 0.65 && (x + y & 1) == 0 && i + 1 < stops.Length) i++;
                return ramp[stops[i]];
            };
        }
        for (int y = Math.Max(0, (int)Math.Floor(p.Min(q => q.Y))); y <= Math.Min(_h - 1, p.Max(q => q.Y)); y++)
            for (int x = Math.Max(0, (int)Math.Floor(p.Min(q => q.X))); x <= Math.Min(_w - 1, p.Max(q => q.X)); x++)
            {
                bool inside = false;
                double px = x + 0.5, py = y + 0.5;
                for (int i = 0, j = p.Count - 1; i < p.Count; j = i++)
                    if (p[i].Y > py != p[j].Y > py && px < (p[j].X - p[i].X) * (py - p[i].Y) / (p[j].Y - p[i].Y) + p[i].X) inside = !inside;
                if (inside) plot(x, y, colour(x, y));
            }
    }

    private void Flood(int x, int y, uint c)
    {
        if ((uint)x >= (uint)_w || (uint)y >= (uint)_h) return;
        uint was = _px[y * _w + x];
        if (was == c) return;
        var todo = new Stack<(int, int)>();
        todo.Push((x, y));
        while (todo.Count > 0)
        {
            var (a, b) = todo.Pop();
            if ((uint)a >= (uint)_w || (uint)b >= (uint)_h || _px[b * _w + a] != was) continue;
            _px[b * _w + a] = c;
            todo.Push((a + 1, b)); todo.Push((a - 1, b)); todo.Push((a, b + 1)); todo.Push((a, b - 1));
        }
    }

    // A line around what is drawn, in each part's own darkest colour ("auto") or one colour; around: "all" goes round every layer together, drawn on this one.
    private void Outline(JsonObject o)
    {
        bool all = (string)o["around"] == "all", corners = o["corners"] is { } k && (bool)k;
        var skip = (o["skip"] as JsonArray)?.Select(x => (string)x).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new();
        foreach (string s in skip) if (_d.FindLayer(s) == null) throw new ToolException($"skip: there is no layer \"{s}\"");
        var look = all ? _d.Frame(_frame, l => !string.Equals(l.Name, _layer, StringComparison.OrdinalIgnoreCase) && l.Visible && !skip.Contains(l.Name)) : _px;
        string name = (string)o["color"] ?? "auto";
        uint one = name == "auto" ? 0 : Find(_d, name);
        var darkest = new Dictionary<uint, uint>();
        foreach (var (c, n) in _d.Palette) if (n != null && n.Contains('.')) darkest[c] = Ramp(_d, n[..n.LastIndexOf('.')], false)?[0] ?? c;
        uint ink = _d.Palette.Count > 0 ? _d.Palette.Where(p => Color.A(p.Colour) == 255).Select(p => p.Colour).DefaultIfEmpty(0xff000000).MinBy(Color.Light) : 0xff000000;
        var result = (uint[])_px.Clone();
        for (int y = 0; y < _h; y++)
            for (int x = 0; x < _w; x++)
            {
                if (look[y * _w + x] >> 24 != 0) continue;
                uint near = 0;
                foreach (var (dx, dy) in new[] { (0, 1), (1, 0), (-1, 0), (0, -1), (1, 1), (-1, 1), (1, -1), (-1, -1) }.Take(corners ? 8 : 4))
                    if ((uint)(x + dx) < (uint)_w && (uint)(y + dy) < (uint)_h && look[(y + dy) * _w + x + dx] is var c && c >> 24 >= 200) { near = c; break; }
                if (near != 0) result[y * _w + x] = one != 0 ? one : darkest.GetValueOrDefault(near, ink);
            }
        _px = result;
    }

    private uint[] Moved(uint[] px, int dx, int dy)
    {
        var to = new uint[px.Length];
        for (int y = 0; y < _h; y++) for (int x = 0; x < _w; x++) if ((uint)(x - dx) < (uint)_w && (uint)(y - dy) < (uint)_h) to[y * _w + x] = px[(y - dy) * _w + x - dx];
        return to;
    }

    // A picture put down moved, turned, resized, mirrored: enlarged four times by its own shapes first (Scale2x), so that turned pixels stay clean.
    private void Stamp(uint[] src, JsonObject o, Action<int, int, uint> plot)
    {
        double dx = N(o, "dx", 0), dy = N(o, "dy", 0), rot = N(o, "rot", 0), sx = N(o, "scaleX", N(o, "scale", 1)), sy = N(o, "scaleY", N(o, "scale", 1));
        if (o["flipX"] is { } fx && (bool)fx) sx = -sx;
        if (sx == 0 || sy == 0) return;
        if (rot == 0 && sx == 1 && sy == 1)
        {
            int ix = (int)Math.Round(dx), iy = (int)Math.Round(dy);
            for (int y = 0; y < _h; y++) for (int x = 0; x < _w; x++) if (src[y * _w + x] >> 24 != 0) plot(x + ix, y + iy, src[y * _w + x]);
            return;
        }
        var (px, py) = o["pivot"] != null ? P(o["pivot"]) : (_w / 2.0, _h / 2.0);
        var big = Twice(Twice(src, _w, _h), _w * 2, _h * 2);
        double a = rot * Math.PI / 180, co = Math.Cos(a), si = Math.Sin(a);
        for (int y = 0; y < _h; y++)
            for (int x = 0; x < _w; x++)
            {
                double ux = x + 0.5 - dx - px, uy = y + 0.5 - dy - py;
                double vx = (ux * co + uy * si) / sx + px, vy = (-ux * si + uy * co) / sy + py;
                int bx = (int)Math.Floor(vx * 4), by = (int)Math.Floor(vy * 4);
                if ((uint)bx < (uint)(_w * 4) && (uint)by < (uint)(_h * 4) && big[by * _w * 4 + bx] is var c && c >> 24 != 0) plot(x, y, c);
            }
    }

    private static uint[] Twice(uint[] s, int w, int h)
    {
        var o = new uint[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                uint p = s[y * w + x], a = y > 0 ? s[(y - 1) * w + x] : p, b = x < w - 1 ? s[y * w + x + 1] : p, c = x > 0 ? s[y * w + x - 1] : p, d = y < h - 1 ? s[(y + 1) * w + x] : p;
                int i = y * 2 * w * 2 + x * 2;
                o[i] = c == a && c != d && a != b ? a : p;
                o[i + 1] = a == b && a != c && b != d ? b : p;
                o[i + w * 2] = d == c && d != b && c != a ? c : p;
                o[i + w * 2 + 1] = b == d && b != a && d != c ? d : p;
            }
        return o;
    }
}
