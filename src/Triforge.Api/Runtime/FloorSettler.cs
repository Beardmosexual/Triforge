using System;
using System.Collections.Generic;
using System.Linq;

namespace Triforge.Api;

/// <summary>Puts what a mod placed in a room of a random floor onto the floor its shape has, never across the ways between its doors.</summary>
internal sealed class FloorSettler
{
    private const int n = FloorShape.Size;
    private readonly FloorShape _shape;
    private readonly List<(int X, int Y)> _ends = new();   // where each door's way begins
    private readonly bool[] _solid = new bool[n * n], _used = new bool[n * n];

    public FloorSettler(FloorCell cell)
    {
        _shape = cell.Shape;
        foreach (var d in cell.Doors)
        {
            var (dx, dy) = RandomFloorPlan.Step(cell.SideOf(d));
            _ends.Add((dx == 0 ? 15 : dx < 0 ? FloorShape.Left : FloorShape.Right - 1, dy == 0 ? 15 : dy < 0 ? FloorShape.Top : FloorShape.Bottom - 1));
        }
    }

    // (8-pixel tiles to the 16-pixel ones it touches)
    private static (int X, int Y, int W, int H) Tiles(int x, int y, int w, int h) => (x >> 1, y >> 1, (x + w + 1 >> 1) - (x >> 1), (y + h + 1 >> 1) - (y >> 1));

    // Its place in 8-pixel tiles, or the nearest there is; null: none.
    private (int X, int Y)? Place(int x, int y, int w, int h, bool solid, int below)
    {
        var t = Tiles(x, y, w, h);
        if (Good(t.X, t.Y, t.W, t.H, solid, below))
        {
            Take(t.X, t.Y, t.W, t.H, solid);
            return (x, y);
        }
        (w, h) = (w + 1 >> 1, h + 1 >> 1);
        foreach (var (px, py) in Enumerable.Range(0, n * n).Select(i => (X: i % n, Y: i / n)).Where(p => _shape.Has(p.X, p.Y, w, h + below))
                     .OrderBy(p => (p.X - t.X) * (p.X - t.X) + (p.Y - t.Y) * (p.Y - t.Y)))
            if (Good(px, py, w, h, solid, below))
            {
                Take(px, py, w, h, solid);
                return (px * 2, py * 2);
            }
        return null;
    }

    private void Take(int x, int y, int w, int h, bool solid) => Each(x, y, w, h, i => { _used[i] = true; _solid[i] |= solid; return true; });

    private static bool Each(int x, int y, int w, int h, Func<int, bool> tile)
    {
        for (int j = y; j < y + h; j++)
            for (int i = x; i < x + w; i++)
                if (i < 0 || j < 0 || i >= n || j >= n || !tile(j * n + i))
                    return false;
        return true;
    }

    private bool Good(int x, int y, int w, int h, bool solid, int below)
    {
        if (!_shape.Has(x, y, w, h + below) || !Each(x, y, w, h, i => !_used[i]))
            return false;
        if (!solid)
            return true;
        var before = (bool[])_solid.Clone();
        Each(x, y, w, h, i => _solid[i] = true);
        bool open = Open(below > 0 ? (x, y + h) : null);
        Array.Copy(before, _solid, before.Length);
        return open;
    }

    // Link, two tiles wide, gets from each door to each other (and to a place).
    private bool Open((int X, int Y)? also)
    {
        if (_ends.Count == 0)
            return true;
        bool Free(int x, int y) => _shape.Has(x, y, 2, 2) && !_solid[y * n + x] && !_solid[y * n + x + 1] && !_solid[(y + 1) * n + x] && !_solid[(y + 1) * n + x + 1];
        var seen = new bool[n * n];
        var next = new Queue<(int X, int Y)>();
        void See(int x, int y)
        {
            if (x >= 0 && y >= 0 && x < n - 1 && y < n - 1 && !seen[y * n + x] && Free(x, y))
            {
                seen[y * n + x] = true;
                next.Enqueue((x, y));
            }
        }
        See(_ends[0].X, _ends[0].Y);
        while (next.TryDequeue(out var at))
        {
            See(at.X - 1, at.Y);
            See(at.X + 1, at.Y);
            See(at.X, at.Y - 1);
            See(at.X, at.Y + 1);
        }
        return _ends.All(e => seen[e.Y * n + e.X])
            && (also is not { } a || Each(Math.Max(0, a.X - 1), a.Y, 2, 1, i => true) && (seen[a.Y * n + a.X] || a.X > 0 && seen[a.Y * n + a.X - 1]));
    }

    public void Settle(FloorCell cell, RoomDefinition room)
    {
        // chests first (a key must be reached), then what stands, then who walks
        var rank = new List<(int Layer, int At, int Rank)>();
        for (int l = 0; l < room.Objects.Length; l++)
            for (int i = 0; i < room.Objects[l].Count; i++)
                if (Moves(room.Objects[l][i]) is var kind && kind > 0)
                    rank.Add((l, i, kind));
        var gone = new List<(int Layer, int At)>();
        foreach (var (l, i, kind) in rank.OrderBy(r => r.Rank))
        {
            var o = room.Objects[l][i];
            var (w, h) = kind switch { 1 => (2, 2), 2 => (4, 3), 4 => (2, 2), _ => (4, 4) };
            if (Place(o.X, o.Y, w, h, kind != 4, kind <= 2 ? 1 : 0) is not { } to)
            {
                if (kind > 2)   // (a chest stays: what is in it goes by its number)
                    gone.Add((l, i));
                continue;
            }
            if (to == (o.X, o.Y))
                continue;
            for (int s = 0; s < room.Secrets.Count; s++)
                if (room.Secrets[s] is var hid && hid.X == o.X && hid.Y == o.Y)
                    room.Secrets[s] = new RoomSecret(to.X, to.Y, hid.Kind);
            room.Objects[l][i] = At(o, to.X, to.Y);
        }
        foreach (var (l, i) in gone.OrderByDescending(g => g.At))
            room.Objects[l].RemoveAt(i);
        Move(room.Torches, t => (t.X, t.Y), (t, x, y) => t with { X = x, Y = y }, true);
        Move(room.Blocks, b => (b.X, b.Y), (b, x, y) => b with { X = x, Y = y }, true);
        // (the way a door leads in stays free of enemies as far as it can)
        for (int i = 0; i < room.Sprites.Count; i++)
            if (room.Sprites[i] is { IsKeyDrop: false } s && Place(s.X * 2, s.Y * 2, 2, 2, false, 0) is { } at)
                room.Sprites[i] = RoomSprite.FromStored((byte)(s.B0 & 0xe0 | at.Y >> 1), (byte)(s.B1 & 0xe0 | at.X >> 1), s.Type);
        for (int i = 0; i < room.ModSprites.Count; i++)
            if (room.ModSprites[i] is var m && Place(m.X >> 3, m.Y >> 3, 2, 2, false, 0) is { } to && to != (m.X >> 3, m.Y >> 3))
                room.ModSprites[i] = m with { X = to.X * 8, Y = to.Y * 8 };
        // where Link comes in, and where the way on is: clear floor
        var (sx, sy) = cell.Kind.StartAt;
        if (cell.IsStart && Place(sx * 2, sy * 2, 2, 2, false, 0) is { } start)
            cell.StartAt = (start.X >> 1, start.Y >> 1);
        var (ex, ey) = cell.Kind.ExitAt;
        if (cell.IsExit && Place((ex >> 3) - 2, (ey >> 3) - 2, 4, 4, false, 0) is { } exit)
            cell.ExitAt = exit == ((ex >> 3) - 2, (ey >> 3) - 2) ? (ex, ey) : (exit.X * 8 + 16, exit.Y * 8 + 16);
    }

    private void Move<T>(List<T> all, Func<T, (int X, int Y)> where, Func<T, int, int, T> put, bool solid)
    {
        for (int i = all.Count - 1; i >= 0; i--)
            if (Place(where(all[i]).X, where(all[i]).Y, 2, 2, solid, 0) is { } to)
                all[i] = put(all[i], to.X, to.Y);
            else
                all.RemoveAt(i);
    }

    // 1 a chest, 2 a big chest, 3 some other single thing, 4 a pot; 0 stays where it is (walls, floors).
    private static int Moves(RoomObject o)
    {
        if (o.B0 >= 0xfc || o.B2 < 0xf8)
            return 0;
        int id = (o.B2 & 7) << 4 | (o.B1 & 3) << 2 | o.B0 & 3;
        return id switch { 0x19 => 1, 0x31 => 2, 0x2f => 4, _ => 0 };
    }

    private static RoomObject At(RoomObject o, int x, int y) => RoomObject.FromStored((byte)(x << 2 | o.B0 & 3), (byte)(y << 2 | o.B1 & 3), o.B2);
}
