using System;
using System.Collections.Generic;
using System.Linq;

namespace Triforge.Api;

/// <summary>
/// The ground of one room of a <see cref="RandomFloor"/>, in 16-pixel tiles: where there is floor. All else is wall, drawn with the wall pieces of the
/// room's own look. The room is 32 x 32 tiles, its floor at most those from 3, 4 to 28, 28. A path from each door to the middle is always there,
/// what no door leads to is closed, and gaps too thin for a wall become floor.
/// <code>
/// var den = ctx.AddRandomFloor("cellar", Game.World.Rooms.NewId(0x14)).Add("den");
/// den.Shape = (cell, shape) =>
/// {
///     shape.Fill(8, 8, 16, 16);        // a chamber
///     shape.Cut(13, 13, 6, 6);         // with a block of wall in it
/// };
/// </code>
/// </summary>
public sealed class FloorShape
{
    /// <summary>Tiles across and down.</summary>
    public const int Size = 32;
    /// <summary>The first and last column and row that can be floor.</summary>
    public const int Left = 3, Top = 4, Right = 28, Bottom = 28;
    private const int kWall = 4;   // a wall seen from both sides

    private readonly bool[] _floor = new bool[Size * Size];

    internal FloorShape(GameRandom random, IEnumerable<(Facing Side, int Wide)> open)
    {
        Random = random;
        foreach (var (side, wide) in open)
            _open[(int)side] = wide;
    }

    // (sides with no wall to the next room: how wide, in the middle)
    private readonly int[] _open = new int[4];
    private static bool Within(int at, int wide) => at >= Size / 2 - wide / 2 && at < Size / 2 + wide / 2;

    /// <summary>Dice for it: the same each time this floor is made.</summary>
    public GameRandom Random { get; }

    private bool Inside(int x, int y) => x is >= 0 and < Size && y is >= 0 and < Size
        && (x is >= Left and <= Right && y is >= Top and <= Bottom || y < Top && Within(x, _open[0]) || y > Bottom && Within(x, _open[1])
            || x < Left && Within(y, _open[2]) || x > Right && Within(y, _open[3]));

    // (floor, or the next room's floor past an open side)
    private bool Ground(int x, int y) => this[x, y] || y < 0 && Within(x, _open[0]) || y >= Size && Within(x, _open[1])
        || x < 0 && Within(y, _open[2]) || x >= Size && Within(y, _open[3]);

    /// <summary>How wide it is open to the next room on a side, in tiles, round the middle (<see cref="FloorDoor.Open"/>); 0: a wall or a door is there.</summary>
    public int OpenTo(Facing side) => _open[(int)side & 3];

    /// <summary>There is floor at a tile.</summary>
    public bool this[int x, int y]
    {
        get => Inside(x, y) && _floor[y * Size + x];
        set { if (Inside(x, y)) _floor[y * Size + x] = value; }
    }

    /// <summary>Floor from a tile on, so many across and down.</summary>
    public FloorShape Fill(int x, int y, int width, int height) => Set(x, y, width, height, true);
    /// <summary>Wall there. Less than 4 tiles across or down is too thin for one: it stays floor.</summary>
    public FloorShape Cut(int x, int y, int width, int height) => Set(x, y, width, height, false);
    /// <summary>All of it is floor.</summary>
    public FloorShape FillAll() => Fill(Left, Top, Right - Left + 1, Bottom - Top + 1);

    /// <summary>Drawn with letters: a row of text for each row of tiles, from a tile on. '#' and blanks are wall, all else is floor.</summary>
    public FloorShape Draw(int x, int y, params string[] rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        for (int j = 0; j < rows.Length; j++)
            for (int i = 0; i < rows[j].Length; i++)
                this[x + i, y + j] = rows[j][i] is not ('#' or ' ');
        return this;
    }

    private FloorShape Set(int x, int y, int width, int height, bool floor)
    {
        for (int j = y; j < y + height; j++)
            for (int i = x; i < x + width; i++)
                this[i, j] = floor;
        return this;
    }

    /// <summary>How many tiles of floor it has.</summary>
    public int Count => _floor.Count(f => f);
    /// <summary>All of a room's floor: no walls of its own are needed.</summary>
    public bool IsWhole => _open.All(o => o == 0) && Count == (Right - Left + 1) * (Bottom - Top + 1);

    /// <summary>There is floor all over a place, so many tiles across and down.</summary>
    public bool Has(int x, int y, int width = 1, int height = 1)
    {
        for (int j = y; j < y + height; j++)
            for (int i = x; i < x + width; i++)
                if (!this[i, j])
                    return false;
        return true;
    }

    /// <summary>The place on its floor nearest to a tile, with room for something so many tiles across and down; the tile itself when none is there.</summary>
    public (int X, int Y) Near(int x, int y, int width = 1, int height = 1)
    {
        var best = (X: x, Y: y);
        int least = int.MaxValue;
        for (int j = Top; j <= Bottom; j++)
            for (int i = Left; i <= Right; i++)
                if ((i - x) * (i - x) + (j - y) * (j - y) is var far && far < least && Has(i, j, width, height))
                    (best, least) = ((i, j), far);
        return best;
    }

    /// <summary>Any place on its floor, by its dice, away from its walls by so many tiles if there is one (1).</summary>
    public (int X, int Y) Anywhere(int fromWalls = 1)
    {
        for (int w = Math.Max(0, fromWalls); w >= 0; w--)
        {
            var there = new List<(int, int)>();
            for (int y = Top; y <= Bottom; y++)
                for (int x = Left; x <= Right; x++)
                    if (Has(x - w, y - w, 2 * w + 1, 2 * w + 1))
                        there.Add((x, y));
            if (there.Count > 0)
                return Random.Pick(there);
        }
        return (Size / 2, Size / 2);
    }

    // ---- made good

    internal void Finish(IEnumerable<Facing> doors)
    {
        // a way in from each door, 4 tiles wide, to the middle or to the floor there is before it
        var sides = doors.ToList();
        if (Count == 0)
            Fill(13, 13, 6, 6);
        foreach (var side in sides)
        {
            var (dx, dy) = RandomFloorPlan.Step(side);
            int wide = _open[(int)side], edge = wide > 0 ? 0 : -1, w = Math.Max(4, wide), low = Size / 2 - w / 2;
            int x = dx == 0 ? low : dx < 0 ? edge < 0 ? Left : 0 : edge < 0 ? Right : Size - 1, y = dy == 0 ? low : dy < 0 ? edge < 0 ? Top : 0 : edge < 0 ? Bottom : Size - 1;
            for (int i = 0; i < Size; i++, x -= dx, y -= dy)
            {
                bool there = dx == 0 ? Has(x, y, w, 1) : Has(x, y, 1, w);
                if (there && i > 0 && x is >= Left and <= Right && y is >= Top and <= Bottom && Joined(x, y))
                    break;
                if (dx == 0) Fill(x, y, w, 1); else Fill(x, y, 1, w);
                if (dx == 0 ? y == 16 : x == 16)
                    break;
            }
        }
        for (int i = 0; i < 8 && Close(); i++) { }
        // what no door leads to
        if (sides.Count > 0)
        {
            var (dx, dy) = RandomFloorPlan.Step(sides[0]);
            var seen = From(dx == 0 ? 15 : dx < 0 ? Left : Right, dy == 0 ? 15 : dy < 0 ? Top : Bottom);
            if (sides.Any(s => RandomFloorPlan.Step(s) is var (a, b) && !seen[(b == 0 ? 15 : b < 0 ? Top : Bottom) * Size + (a == 0 ? 15 : a < 0 ? Left : Right)]))
            {
                foreach (var s in sides)   // (parts of it that do not meet: through the middle)
                {
                    var (a, b) = RandomFloorPlan.Step(s);
                    Fill(a > 0 ? 14 : a < 0 ? Left : 14, b > 0 ? 14 : b < 0 ? Top : 14, a == 0 ? 4 : 15, b == 0 ? 4 : 15);
                }
                for (int i = 0; i < 8 && Close(); i++) { }
                seen = From(dx == 0 ? 15 : dx < 0 ? Left : Right, dy == 0 ? 15 : dy < 0 ? Top : Bottom);
            }
            for (int i = 0; i < _floor.Length; i++)
                _floor[i] &= seen[i];
        }
    }

    // (the floor at x, y is part of something bigger than the way in itself: the shape's own)
    private bool Joined(int x, int y) => From(x, y).Count(f => f) >= 24 + 4 * _open.Max();

    private bool[] From(int x, int y)
    {
        var seen = new bool[Size * Size];
        var next = new Queue<(int, int)>();
        void See(int i, int j)
        {
            if (this[i, j] && !seen[j * Size + i])
            {
                seen[j * Size + i] = true;
                next.Enqueue((i, j));
            }
        }
        See(x, y);
        while (next.TryDequeue(out var at))
        {
            See(at.Item1 - 1, at.Item2);
            See(at.Item1 + 1, at.Item2);
            See(at.Item1, at.Item2 - 1);
            See(at.Item1, at.Item2 + 1);
        }
        return seen;
    }

    // Wall is only where a block of 4 x 4 of it fits: the rest is too thin to be drawn, and becomes floor.
    private bool Close()
    {
        const int pad = kWall, n = Size + 2 * pad;
        var wall = new bool[n * n];
        for (int y = 0; y <= n - kWall; y++)
            for (int x = 0; x <= n - kWall; x++)
            {
                bool all = true;
                for (int j = 0; j < kWall && all; j++)
                    for (int i = 0; i < kWall && all; i++)
                        all = !this[x + i - pad, y + j - pad];
                if (all)
                    for (int j = 0; j < kWall; j++)
                        for (int i = 0; i < kWall; i++)
                            wall[(y + j) * n + x + i] = true;
            }
        bool changed = false;
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                if (Inside(x, y) && !this[x, y] && !wall[(y + pad) * n + x + pad])
                    this[x, y] = changed = true;
        return changed;
    }

    // ---- as pieces of the game's walls

    internal IEnumerable<RoomObject> Pieces()
    {
        bool F(int x, int y) => Ground(x, y);
        // floor over the walls of the sides that are open: they are drawn again beside the opening
        for (int a = 0; a < 64; a += 16)
        {
            if (_open[0] > 0) yield return RoomObject.Make(0xc4, a, 0, 3, 1);
            if (_open[1] > 0) yield return RoomObject.Make(0xc4, a, 56, 3, 1);
            if (_open[2] > 0) yield return RoomObject.Make(0xc4, 0, a, 1, 3);
            if (_open[3] > 0) yield return RoomObject.Make(0xc4, 56, a, 1, 3);
        }
        // the dark over all that is no floor
        for (int x = 0; x < Size; x++)
            foreach (var (from, length) in Runs(y => !F(x, y)))
                for (int y = from, left = length; left > 0; y += 15, left -= 15)
                    yield return Stretched(0x60, x, y, Math.Min(left, 15));
        // walls along the floor's sides
        for (int y = 0; y < Size; y++)
        {
            foreach (var (from, length) in Runs(x => F(x, y) && !F(x, y - 1)))
                foreach (var o in Long(0x01, from, y - 2, length, true)) yield return o;
            foreach (var (from, length) in Runs(x => F(x, y) && !F(x, y + 1)))
                foreach (var o in Long(0x02, from, y + 1, length, true)) yield return o;
        }
        for (int x = 0; x < Size; x++)
        {
            foreach (var (from, length) in Runs(y => F(x, y) && !F(x - 1, y)))
                foreach (var o in Long(0x61, x - 2, from, length, false)) yield return o;
            foreach (var (from, length) in Runs(y => F(x, y) && !F(x + 1, y)))
                foreach (var o in Long(0x62, x + 1, from, length, false)) yield return o;
        }
        // corners: of the floor, then of blocks that stand into it
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                if (F(x, y))
                {
                    if (!F(x - 1, y) && !F(x, y - 1) && !F(x - 1, y - 1)) yield return Corner(0, x - 2, y - 2);
                    if (!F(x - 1, y) && !F(x, y + 1) && !F(x - 1, y + 1)) yield return Corner(1, x - 2, y + 1);
                    if (!F(x + 1, y) && !F(x, y - 1) && !F(x + 1, y - 1)) yield return Corner(2, x + 1, y - 2);
                    if (!F(x + 1, y) && !F(x, y + 1) && !F(x + 1, y + 1)) yield return Corner(3, x + 1, y + 1);
                }
                else
                {
                    if (F(x - 1, y) && F(x, y - 1) && F(x - 1, y - 1)) yield return Corner(kOuterNW, x, y);
                    if (F(x - 1, y) && F(x, y + 1) && F(x - 1, y + 1)) yield return Corner(kOuterSW, x, y - 1);
                    if (F(x + 1, y) && F(x, y - 1) && F(x + 1, y - 1)) yield return Corner(kOuterNE, x - 1, y);
                    if (F(x + 1, y) && F(x, y + 1) && F(x + 1, y + 1)) yield return Corner(kOuterSE, x - 1, y - 1);
                }
            }
    }

    private const int kOuterNW = 7, kOuterSW = 6, kOuterNE = 5, kOuterSE = 4;

    private static IEnumerable<(int From, int Length)> Runs(Func<int, bool> there)
    {
        for (int i = 0; i < Size; i++)
        {
            int from = i;
            while (i < Size && there(i))
                i++;
            if (i > from)
                yield return (from, i - from);
        }
    }

    private static IEnumerable<RoomObject> Long(int id, int x, int y, int length, bool across)
    {
        for (int at = 0; at < length; at += 15)
            yield return Stretched(id, across ? x + at : x, across ? y : y + at, Math.Min(length - at, 15));
    }

    private static RoomObject Stretched(int id, int x, int y, int length) => RoomObject.Make(id, x * 2, y * 2, length >> 2, length & 3);
    private static RoomObject Corner(int id, int x, int y) => RoomObject.MakeHigh(id, x * 2, y * 2);

    /// <summary>Drawn with letters, a row for each row of tiles: '.' floor, '#' wall. For logs.</summary>
    public override string ToString() =>
        string.Join("\n", Enumerable.Range(0, Size).Select(y => string.Concat(Enumerable.Range(0, Size).Select(x => this[x, y] ? '.' : '#'))));
}

/// <summary>Ready shapes for the rooms of a <see cref="RandomFloor"/> (<see cref="FloorRoom.Shape"/>, <see cref="RandomFloor.Shape"/>), each different every time.</summary>
public static class FloorShapes
{
    /// <summary>The whole room.</summary>
    public static Action<FloorCell, FloorShape> Whole { get; } = (_, s) => s.FillAll();

    /// <summary>A small chamber, with short ways to its doors.</summary>
    public static Action<FloorCell, FloorShape> Chamber { get; } = (_, s) => Around(s, 8, 14, 8, 13);

    /// <summary>Nothing but narrow ways from door to door, straight or round a corner; a closet at a dead end.</summary>
    public static Action<FloorCell, FloorShape> Corridor { get; } = (c, s) =>
    {
        if (c.IsDeadEnd) s.Fill(12, 12, 8, 8); else s.Fill(14, 14, 4, 4);
    };

    /// <summary>A long hall, across or down.</summary>
    public static Action<FloorCell, FloorShape> Hall { get; } = (_, s) =>
    {
        int thick = s.Random.Next(8, 12);
        if (s.Random.Chance(50)) s.Fill(FloorShape.Left, 16 - thick / 2, 26, thick); else s.Fill(16 - thick / 2, FloorShape.Top, thick, 25);
    };

    /// <summary>A big room with one to three of its corners walled up: like an L, a T, an S.</summary>
    public static Action<FloorCell, FloorShape> Bends { get; } = (_, s) =>
    {
        s.FillAll();
        int corners = s.Random.Next(1, 4), first = s.Random.Next(4);
        for (int i = 0; i < corners; i++)
        {
            int at = first + i & 3, w = s.Random.Next(6, 11), h = s.Random.Next(6, 10);
            s.Cut((at is 0 or 3) ? FloorShape.Left : FloorShape.Right + 1 - w, at < 2 ? FloorShape.Top : FloorShape.Bottom + 1 - h, w, h);
        }
    };

    /// <summary>A way all round a block of wall.</summary>
    public static Action<FloorCell, FloorShape> Ring { get; } = (_, s) =>
    {
        int w = s.Random.Next(4, 7), h = s.Random.Next(4, 6), around = s.Random.Next(4, 7);
        s.Fill(16 - w - around, 16 - h - around, 2 * (w + around), 2 * (h + around)).Cut(16 - w, 16 - h, 2 * w, 2 * h);
    };

    /// <summary>A big room with two to four blocks of wall standing in it.</summary>
    public static Action<FloorCell, FloorShape> Blocks { get; } = (_, s) =>
    {
        s.FillAll();
        int inX = s.Random.Next(3, 5), inY = s.Random.Next(3, 5), w = s.Random.Next(4, 6), h = s.Random.Next(4, 6), which = s.Random.Next(3);
        for (int i = 0; i < 4; i++)
            if (which == 0 || (which == 1) == (i is 0 or 3))
                s.Cut(i % 2 == 0 ? FloorShape.Left + inX : FloorShape.Right + 1 - inX - w, i < 2 ? FloorShape.Top + inY : FloorShape.Bottom + 1 - inY - h, w, h);
    };

    /// <summary>Chambers of different sizes that run into each other.</summary>
    public static Action<FloorCell, FloorShape> Nooks { get; } = (_, s) =>
    {
        Around(s, 6, 9, 6, 9);
        for (int i = s.Random.Next(2, 5); i > 0; i--)
        {
            int w = s.Random.Next(5, 11), h = s.Random.Next(5, 10);
            s.Fill(s.Random.Next(FloorShape.Left, FloorShape.Right + 2 - w), s.Random.Next(FloorShape.Top, FloorShape.Bottom + 2 - h), w, h);
        }
    };

    /// <summary>One of the others each time: small ones often, the whole room seldom, corridors only where a floor goes on.</summary>
    public static Action<FloorCell, FloorShape> Mixed { get; } = (c, s) =>
    {
        var all = new List<Action<FloorCell, FloorShape>> { Chamber, Chamber, Chamber, Hall, Hall, Bends, Bends, Ring, Blocks, Nooks, Nooks, Whole };
        if (!c.IsDeadEnd && !c.IsStart && !c.IsExit && c.Keys == 0)
            all.AddRange(new[] { Corridor, Corridor, Corridor });
        s.Random.Pick(all)(c, s);
    };

    /// <summary>One of these each time.</summary>
    public static Action<FloorCell, FloorShape> Any(params Action<FloorCell, FloorShape>[] shapes)
    {
        if (shapes == null || shapes.Length == 0)
            throw new ArgumentException("at least one shape", nameof(shapes));
        return (c, s) => s.Random.Pick(shapes)(c, s);
    }

    // (a chamber round the middle, not always in the middle of it)
    private static void Around(FloorShape s, int leastW, int mostW, int leastH, int mostH)
    {
        int w = s.Random.Next(leastW, mostW + 1), h = s.Random.Next(leastH, mostH + 1);
        s.Fill(s.Random.Next(18 - w, 15), s.Random.Next(18 - h, 15), w, h);
    }
}
