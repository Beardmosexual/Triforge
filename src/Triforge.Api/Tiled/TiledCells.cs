using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Snes;

namespace Triforge.Api;

/// <summary>
/// A Tiled map as the game's tiles of 8 x 8 pixels: for each of its two layers the pictures (what several layers of Tiled put on the same place
/// is drawn into one; places that look the same share one tile), the animated ones drawn again as their time comes, and what each does.
/// </summary>
internal sealed class TiledCells
{
    public const int kGame = -1;   // a behavior: the game's own there

    // A part of a picture put somewhere: a tile, an object's tile, an image layer.
    private readonly record struct Stamp(TiledTileset Set, int Tile, TiledPicture Picture, int Width, int Height, uint Flips, double Opacity, uint Tint, int Mode);

    // One 8 x 8 tile of the game: what is under it, then a stamp whose top left is (X, Y) from the tile's.
    private sealed record Recipe(Recipe Under, Stamp Stamp, int X, int Y, bool High);

    private sealed class Moving
    {
        public Recipe Recipe;
        public Ppu.ExtBgTile Tile;
        public int[] Frames;
    }

    private readonly TiledMap _map;
    private readonly Dictionary<(Recipe Under, Stamp Stamp, int X, int Y, bool High), Recipe> _recipes = new();
    private readonly Dictionary<(Stamp Stamp, int X, int Y), (bool Blank, bool Full, bool Wall)> _parts = new();
    private readonly List<Moving> _moving = new();
    private long _shown = -1;

    /// <summary>The tiles of BG1 (Upper, Top) and BG2 (Ground, GroundHigh), by column and row from the map's top left.</summary>
    public readonly Dictionary<(int X, int Y), Ppu.ExtBgTile>[] Pictures = [new(), new()];
    /// <summary>What the tiles do, of the upper level and of the lower one: a <see cref="TileBehavior"/>.</summary>
    public readonly Dictionary<(int X, int Y), byte>[] Behaviors = [new(), new()];

    /// <summary>The tiles put as objects that are creatures, by their numbers: not drawn.</summary>
    public readonly HashSet<int> Creatures = new();

    /// <summary>Columns and rows of 8 pixels.</summary>
    public int Columns { get; }
    public int Rows { get; }

    public TiledCells(TiledMap map)
    {
        _map = map;
        (Columns, Rows) = (map.PixelWidth / 8, map.PixelHeight / 8);
        var top = new Dictionary<(int, int), Recipe>[] { new(), new() };
        var asked = new Dictionary<(int, int), int>[] { new(), new() };
        foreach (var l in map.Layers.Where(l => l.IsVisible))
        {
            int bg = l.GameLayer >= TileLayer.Upper ? 0 : 1;
            bool drawn = l.Properties.Flag("drawn", true);
            void Put(Stamp s, int x, int y, TiledTile tile)
            {
                int? own = tile == null ? null : Asked(tile.Properties.Text("behavior") ?? tile.Class);
                for (int cy = Math.Max(0, y >> 3); cy < Math.Min(Rows, (y + s.Height + 7) >> 3); cy++)
                    for (int cx = Math.Max(0, x >> 3); cx < Math.Min(Columns, (x + s.Width + 7) >> 3); cx++)
                    {
                        int dx = x - cx * 8, dy = y - cy * 8;
                        var (blank, full, wall) = Part(s, dx, dy);
                        if (drawn && !blank)
                        {
                            bool high = l.GameLayer is TileLayer.GroundHigh or TileLayer.Top;
                            top[bg].TryGetValue((cx, cy), out var under);
                            var key = (under, s, dx, dy, high);
                            if (!_recipes.TryGetValue(key, out var r))
                                _recipes[key] = r = new Recipe(under, s, dx, dy, high);
                            top[bg][(cx, cy)] = r;
                        }
                        // shapes in the collision editor: it is there only that the tile does what it does
                        int? b = tile is { Shapes.Count: > 0 } ? wall ? own ?? (int)TileBehavior.Solid : null : own;
                        b ??= l.Behavior is { } its ? (int)its : string.Equals(l.Properties.Text("behavior"), "game", StringComparison.OrdinalIgnoreCase) ? kGame : null;
                        if (b is { } known)
                            asked[bg][(cx, cy)] = known;
                        else if (bg == 1 && drawn && full && s.Opacity >= 1)
                            asked[bg][(cx, cy)] = (int)TileBehavior.Floor;   // nothing of what is under it is seen
                        else if (bg == 1 && drawn && !blank)
                            asked[bg].TryAdd((cx, cy), (int)TileBehavior.Floor);
                    }
            }
            switch (l.Kind)
            {
                case TiledLayerKind.Tiles: Tiles(l, Put); break;
                case TiledLayerKind.Image when l.Picture != null: Image(l, Put); break;
                case TiledLayerKind.Objects: Objects(l, Put, asked[bg]); break;
            }
        }
        for (int bg = 0; bg < 2; bg++)
        {
            foreach (var (at, b) in asked[bg])
                if (b != kGame)
                    Behaviors[bg][at] = (byte)b;
            var made = new Dictionary<Recipe, Ppu.ExtBgTile>(ReferenceEqualityComparer.Instance);
            foreach (var (at, r) in top[bg])
            {
                if (!made.TryGetValue(r, out var tile))
                {
                    made[r] = tile = new Ppu.ExtBgTile { Pixels = new ushort[64], High = r.High };
                    if (Animations(r).Any())
                        _moving.Add(new Moving { Recipe = r, Tile = tile, Frames = Now(r, 0) });
                    Draw(r, tile.Pixels, 0);
                }
                Pictures[bg][at] = tile;
            }
        }
    }

    private void Tiles(TiledLayer l, Action<Stamp, int, int, TiledTile> put)
    {
        for (int i = 0; i < l.Gids.Length; i++)
        {
            if (TiledTileset.Find(_map.Tilesets, l.Gids[i], out int n) is not { } set)
                continue;
            var (tile, w, h) = SizeOf(set, n);
            uint flips = l.Gids[i] & ~TiledTileset.kNumber;
            if ((flips & TiledTileset.kDiagonal) != 0)
                (w, h) = (h, w);
            // (a tile larger than the grid stands on the bottom left of its place)
            int x = (l.GidLeft + i % l.GidWidth - _map.Left) * _map.TileWidth, y = (l.GidTop + i / l.GidWidth - _map.Top + 1) * _map.TileHeight - h;
            put(new Stamp(set, n, null, w, h, flips, l.Opacity, l.Tint, l.Mode), x + l.OffsetX + set.OffsetX, y + l.OffsetY + set.OffsetY, tile);
        }
    }

    private void Image(TiledLayer l, Action<Stamp, int, int, TiledTile> put)
    {
        var p = l.Picture;
        if (p.Width <= 0 || p.Height <= 0)
            return;
        var s = new Stamp(null, 0, p, p.Width, p.Height, 0, l.Opacity, l.Tint, l.Mode);
        int x0 = l.OffsetX - _map.Left * _map.TileWidth, y0 = l.OffsetY - _map.Top * _map.TileHeight;
        if (l.RepeatX) x0 -= (int)Math.Ceiling(x0 / (double)p.Width) * p.Width;
        if (l.RepeatY) y0 -= (int)Math.Ceiling(y0 / (double)p.Height) * p.Height;
        for (int y = y0; y == y0 || l.RepeatY && y < _map.PixelHeight; y += p.Height)
            for (int x = x0; x == x0 || l.RepeatX && x < _map.PixelWidth; x += p.Width)
                put(s, x, y, null);
    }

    private void Objects(TiledLayer l, Action<Stamp, int, int, TiledTile> put, Dictionary<(int, int), int> asked)
    {
        foreach (var o in l.Objects.Where(o => o.IsVisible))
        {
            double x = o.X + l.OffsetX - _map.Left * _map.TileWidth, y = o.Y + l.OffsetY - _map.Top * _map.TileHeight;
            if (o.Gid != 0)
            {
                if (_map.CreatureOf(o) != null)
                {
                    Creatures.Add(o.Id);   // (it is there itself)
                    continue;
                }
                if (TiledTileset.Find(_map.Tilesets, o.Gid, out int n) is not { } set)
                    continue;
                var (tile, w, h) = SizeOf(set, n);
                put(new Stamp(set, n, null, o.Width > 0 ? (int)Math.Round(o.Width) : w, o.Height > 0 ? (int)Math.Round(o.Height) : h,
                    o.Gid & ~TiledTileset.kNumber, l.Opacity, l.Tint, l.Mode), (int)Math.Round(x), (int)Math.Round(y), tile);
            }
            else if (Asked(o.Properties.Text("behavior") ?? o.Class) is { } b)
            {
                // a shape drawn over the map: what is under it does that
                for (int cy = Math.Max(0, (int)y >> 3); cy <= Math.Min(Rows - 1, (int)(y + o.Height) >> 3); cy++)
                    for (int cx = Math.Max(0, (int)x >> 3); cx <= Math.Min(Columns - 1, (int)(x + o.Width) >> 3); cx++)
                    {
                        int inside = 0;
                        for (int i = 0; i < 64; i++)
                            if (IsIn(o, o.IsEllipse, cx * 8 + (i & 7) + .5 - x + o.X, cy * 8 + (i >> 3) + .5 - y + o.Y))
                                inside++;
                        if (inside >= 32)
                            asked[(cx, cy)] = b;
                    }
            }
        }
    }

    private static int? Asked(string name) => string.Equals(name, "game", StringComparison.OrdinalIgnoreCase) ? kGame : (int?)TiledReader.BehaviorOf(name);

    private static (TiledTile Tile, int Width, int Height) SizeOf(TiledTileset set, int n)
    {
        set.Tiles.TryGetValue(n, out var t);
        return t?.Picture is { } own ? (t, t.Width > 0 ? t.Width : own.Width, t.Height > 0 ? t.Height : own.Height) : (t, set.TileWidth, set.TileHeight);
    }

    // ---- a tile's pixels ----

    // A pixel of the stamp in the pixels of its tile, turned back: by width and height as drawn, then as Tiled turns (the diagonal first).
    private static (double X, double Y, int Width, int Height) Source(in Stamp s, int px, int py)
    {
        var (_, w, h) = s.Set == null ? (null, s.Width, s.Height) : SizeOf(s.Set, s.Tile);
        bool turned = (s.Flips & TiledTileset.kDiagonal) != 0;
        double x = (px + .5) / s.Width, y = (py + .5) / s.Height;
        if ((s.Flips & TiledTileset.kFlipX) != 0) x = 1 - x;
        if ((s.Flips & TiledTileset.kFlipY) != 0) y = 1 - y;
        return turned ? (y * w, x * h, w, h) : (x * w, y * h, w, h);
    }

    private static uint PixelOf(in Stamp s, int tile, int px, int py)
    {
        var (fx, fy, _, _) = Source(s, px, py);
        int x = (int)fx, y = (int)fy;
        if (s.Set == null)
            return s.Picture.At(x, y);
        if (s.Set.Tiles.TryGetValue(tile, out var t) && t.Picture is { } own)
            return own.At(t.X + x, t.Y + y);
        return s.Set.Picture?.At(s.Set.Margin + tile % s.Set.Columns * (s.Set.TileWidth + s.Set.Spacing) + x,
            s.Set.Margin + tile / s.Set.Columns * (s.Set.TileHeight + s.Set.Spacing) + y) ?? 0;
    }

    private static (int Tile, int Ms)[] AnimationOf(in Stamp s) => s.Set != null && s.Set.Tiles.TryGetValue(s.Tile, out var t) ? t.Animation : null;

    // Nothing of the stamp is seen in the 8 x 8 at (-x, -y) of it; all of it hides what is under it; half of it or more is in the shapes of the collision editor.
    private (bool Blank, bool Full, bool Wall) Part(in Stamp s, int x, int y)
    {
        if (_parts.TryGetValue((s, x, y), out var known))
            return known;
        var shapes = s.Set != null && s.Set.Tiles.TryGetValue(s.Tile, out var t) ? t.Shapes : null;
        bool blank = AnimationOf(s) == null;
        int inside = 0, opaque = 0;
        for (int i = 0; i < 64; i++)
        {
            int px = (i & 7) - x, py = (i >> 3) - y;
            if (px < 0 || py < 0 || px >= s.Width || py >= s.Height)
                continue;
            uint alpha = PixelOf(s, s.Tile, px, py) >> 24;
            if (alpha != 0)
                blank = false;
            if (alpha == 0xff)
                opaque++;
            if (shapes is { Count: > 0 })
            {
                var (sx, sy, _, _) = Source(s, px, py);
                if (shapes.Any(o => IsIn(o, o.IsEllipse, sx, sy)))
                    inside++;
            }
        }
        return _parts[(s, x, y)] = (blank, opaque == 64, inside >= 32);
    }

    /// <summary>A point is in the shape of an object.</summary>
    public static bool IsIn(TiledObject o, bool ellipse, double x, double y)
    {
        if (x < o.X || y < o.Y || x >= o.X + o.Width || y >= o.Y + o.Height)
            return false;
        if (ellipse)
        {
            double ex = (x - o.X) / o.Width * 2 - 1, ey = (y - o.Y) / o.Height * 2 - 1;
            return ex * ex + ey * ey <= 1;
        }
        if (o.Points.Count < 3)
            return o.Points.Count == 0;
        bool inside = false;
        for (int i = 0, j = o.Points.Count - 1; i < o.Points.Count; j = i++)
        {
            var (a, b) = (o.Points[i], o.Points[j]);
            if (a.Y > y != b.Y > y && x < (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }
        return inside;
    }

    private static void Draw(Recipe r, ushort[] to, long ms)
    {
        var line = new List<Recipe>();
        for (var at = r; at != null; at = at.Under)
            line.Add(at);
        Span<uint> px = stackalloc uint[64];
        px.Clear();
        for (int n = line.Count - 1; n >= 0; n--)
        {
            var (s, x, y) = (line[n].Stamp, line[n].X, line[n].Y);
            int tile = TileAt(s, ms);
            for (int i = 0; i < 64; i++)
            {
                int sx = (i & 7) - x, sy = (i >> 3) - y;
                if (sx < 0 || sy < 0 || sx >= s.Width || sy >= s.Height)
                    continue;
                uint c = PixelOf(s, tile, sx, sy);
                if (c >> 24 == 0)
                    continue;
                if (s.Tint != 0xffffffff)
                    c = TiledReader.Times(c, s.Tint);
                px[i] = PixelBlend.Over(px[i], c, s.Opacity, s.Mode);
            }
        }
        for (int i = 0; i < 64; i++)
            to[i] = px[i] >> 24 < 0x80 ? (ushort)0 : (ushort)(0x8000 | (px[i] >> 19 & 31) << 10 | (px[i] >> 11 & 31) << 5 | px[i] >> 3 & 31);
    }

    // ---- the animated ones ----

    private static IEnumerable<Stamp> Animations(Recipe r)
    {
        for (; r != null; r = r.Under)
            if (AnimationOf(r.Stamp) != null)
                yield return r.Stamp;
    }

    private static int TileAt(in Stamp s, long ms)
    {
        if (AnimationOf(s) is not { } frames)
            return s.Tile;
        long at = ms % frames.Sum(f => (long)f.Ms);
        foreach (var (tile, time) in frames)
            if ((at -= time) < 0)
                return tile;
        return frames[^1].Tile;
    }

    private static int[] Now(Recipe r, long ms) => Animations(r).Select(s => TileAt(s, ms)).ToArray();

    /// <summary>The time in the game: the tiles whose picture is another one by then are drawn again.</summary>
    public void At(long ms)
    {
        if (_shown == ms)
            return;
        _shown = ms;
        foreach (var m in _moving)
        {
            var now = Now(m.Recipe, ms);
            if (now.AsSpan().SequenceEqual(m.Frames))
                continue;
            m.Frames = now;
            Draw(m.Recipe, m.Tile.Pixels, ms);
        }
    }
}
