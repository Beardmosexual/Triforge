using System;
using System.Collections.Generic;
using System.Linq;

namespace Triforge.Api;

/// <summary>A door between two rooms of a <see cref="RandomFloorPlan"/>.</summary>
public sealed class FloorDoor
{
    internal FloorDoor(FloorCell from, Facing side, FloorCell to) => (From, Side, To) = (from, side, to);

    /// <summary>The room it is in, seen from the start.</summary>
    public FloorCell From { get; internal set; }
    /// <summary>The wall of <see cref="From"/> it is in.</summary>
    public Facing Side { get; internal set; }
    /// <summary>The room it leads to.</summary>
    public FloorCell To { get; internal set; }
    /// <summary>What it is, in <see cref="From"/>. <see cref="RoomDoorType.SmallKey"/>: it takes one of the floor's keys.</summary>
    public RoomDoorType Type { get; set; } = RoomDoorType.Normal;
    /// <summary>What it is on its other side, in <see cref="To"/>.</summary>
    public RoomDoorType BackType { get; set; } = RoomDoorType.Normal;
    /// <summary>It is not one of those that connect the floor, but one more: a round way.</summary>
    public bool IsExtra { get; internal set; }
    /// <summary>
    /// No door and no wall is there, but an opening so many 16-pixel tiles wide (4 to 24, even): the two rooms are one hall. 0: a door. It needs a floor
    /// that is <see cref="RandomFloor.Joined"/> and two rooms with a <see cref="FloorCell.Shape"/>.
    /// </summary>
    public int Open { get; set; }
    /// <summary>It takes a small key.</summary>
    public bool IsLocked => Type == RoomDoorType.SmallKey;
    /// <summary>The room on its other side.</summary>
    public FloorCell Other(FloorCell cell) => cell == From ? To : From;
    /// <summary>The two rooms.</summary>
    public override string ToString() => $"{From} {Side} {To}{(IsLocked ? " locked" : "")}";
}

/// <summary>One room's place on a <see cref="RandomFloorPlan"/>.</summary>
public sealed class FloorCell
{
    internal FloorCell(RandomFloorPlan plan, int x, int y) => (Plan, X, Y) = (plan, x, y);

    /// <summary>The floor it is of.</summary>
    public RandomFloorPlan Plan { get; }
    /// <summary>Its column on the floor, 0 the leftmost.</summary>
    public int X { get; }
    /// <summary>Its row, 0 the topmost.</summary>
    public int Y { get; }
    /// <summary>The room of the game it is.</summary>
    public Room Room => WorldRegistry.Instance.Rooms[RoomNumber];
    internal int RoomNumber => (int)Plan.Floor.TopLeft + X + Y * 16;
    /// <summary>Which of the floor's rooms it was made of. A mod may set another one while the floor is planned.</summary>
    public FloorRoom Kind { get; set; }
    /// <summary>Its doors.</summary>
    public IReadOnlyList<FloorDoor> Doors => _doors;
    internal readonly List<FloorDoor> _doors = new();
    /// <summary>How many doors it is from the start.</summary>
    public int Depth { get; internal set; }
    /// <summary>It is on the shortest way from the start to the exit.</summary>
    public bool IsOnTheWay { get; internal set; }
    /// <summary>It has one door only.</summary>
    public bool IsDeadEnd => _doors.Count == 1;
    /// <summary>Link comes in here.</summary>
    public bool IsStart => Plan.Start == this;
    /// <summary>The way on is here.</summary>
    public bool IsExit => Plan.Exit == this;
    /// <summary>How many of the floor's keys lie here.</summary>
    public int Keys { get; set; }
    /// <summary>Link was in it.</summary>
    public bool WasEntered { get; internal set; }
    /// <summary>Link is in it.</summary>
    public bool IsHere => Plan.Floor.Current == Plan && Plan.Floor.Here == this;
    /// <summary>Dice of its own: the same each time the floor is made of the same seed, whatever other rooms do.</summary>
    public GameRandom Random { get; internal set; }
    /// <summary>Its ground; null: the walls are those of its kind's definition. Once the floor is planned it is there to look at.</summary>
    public FloorShape Shape
    {
        get
        {
            if (_shape != null || !HasShape)
                return _shape;
            var s = new FloorShape(new GameRandom(unchecked((long)Random.Seed * 31 + 17)), _doors.Where(d => d.Open > 0).Select(d => (SideOf(d), d.Open)));
            (Kind.Shape ?? Plan.Floor.Shape)(this, s);
            s.Finish(_doors.Select(SideOf));
            return _shape = s;
        }
    }
    internal FloorShape _shape;
    internal bool HasShape => Kind != null && Kind.Definition.Layout == RoomLayout.OneRoom && (Kind.Shape != null || Kind.IsEmptyOne && Plan.Floor.Shape != null);
    /// <summary>Where Link stands when he comes in here: 16-pixel tiles, his feet (<see cref="FloorRoom.StartAt"/>, on its floor).</summary>
    public (int X, int Y) StartAt { get => _startAt ?? Kind.StartAt; internal set => _startAt = value; }
    /// <summary>Where the way on is here: room pixels, its middle (<see cref="FloorRoom.ExitAt"/>, on its floor).</summary>
    public (int X, int Y) ExitAt { get => _exitAt ?? Kind.ExitAt; internal set => _exitAt = value; }
    private (int, int)? _startAt, _exitAt;
    internal readonly List<(int X, int Y)> _keysAt = new();
    /// <summary>Its door in that wall; null: none.</summary>
    public FloorDoor DoorAt(Facing side) => _doors.FirstOrDefault(d => SideOf(d) == side);
    /// <summary>In which of its walls a door is.</summary>
    public Facing SideOf(FloorDoor door) => door.From == this ? door.Side : RandomFloorPlan.Back(door.Side);
    /// <summary>Its place and its kind.</summary>
    public override string ToString() => $"{Kind?.Name ?? "?"}({X},{Y})";
}

/// <summary>
/// A floor as it was drawn up: which rooms, where, and the doors between them. A mod gets it before the rooms are made
/// (<see cref="RandomFloor.Planned"/>) and may change it: other kinds, more doors, other doors, keys elsewhere. The floor is only used if Link can
/// get from its start to its exit (<see cref="CanBeDone"/>).
/// </summary>
public sealed class RandomFloorPlan
{
    internal RandomFloorPlan(RandomFloor floor, long seed, int level) => (Floor, Seed, Level, Rules) = (floor, seed, level, FloorRunner.RulesOf(floor));
    internal readonly int[] Rules;   // (as the floor's were then: the mod may change them for the next one)

    /// <summary>What it was made by.</summary>
    public RandomFloor Floor { get; }
    /// <summary>What it was made of: the same seed (and level) makes the same floor again.</summary>
    public long Seed { get; }
    /// <summary>How deep in the run it is: 1, the first.</summary>
    public int Level { get; }
    /// <summary>Its rooms.</summary>
    public IReadOnlyList<FloorCell> Cells => _cells;
    internal readonly List<FloorCell> _cells = new();
    /// <summary>Its doors.</summary>
    public IReadOnlyList<FloorDoor> Doors => _cells.SelectMany(c => c._doors).Distinct().ToList();
    /// <summary>Where Link comes in.</summary>
    public FloorCell Start { get; set; }
    /// <summary>Where the way on is.</summary>
    public FloorCell Exit { get; set; }
    /// <summary>The room at a place; null: none is there.</summary>
    public FloorCell this[int x, int y] => _cells.FirstOrDefault(c => c.X == x && c.Y == y);

    internal static Facing Back(Facing side) => (Facing)((int)side ^ 1);
    internal static (int X, int Y) Step(Facing side) => side switch { Facing.Up => (0, -1), Facing.Down => (0, 1), Facing.Left => (-1, 0), _ => (1, 0) };

    /// <summary>The room beside another; null: none is there.</summary>
    public FloorCell Beside(FloorCell cell, Facing side) => Step(side) is var (x, y) ? this[cell.X + x, cell.Y + y] : null;

    /// <summary>Another door between two rooms side by side. Null: there is no room on that side, or a door already.</summary>
    public FloorDoor Connect(FloorCell cell, Facing side)
    {
        ArgumentNullException.ThrowIfNull(cell);
        if (Beside(cell, side) is not { } to || cell.DoorAt(side) != null)
            return null;
        var door = new FloorDoor(cell, side, to);
        cell._doors.Add(door);
        to._doors.Add(door);
        return door;
    }

    /// <summary>Takes a door away: a wall is there.</summary>
    public void Remove(FloorDoor door)
    {
        ArgumentNullException.ThrowIfNull(door);
        door.From._doors.Remove(door);
        door.To._doors.Remove(door);
    }

    /// <summary>
    /// Link can get from the start to the exit whatever he does: each key he may spend on a wrong door first. Doors of a kind that asks for more
    /// than keys (bombs, a big key) count as open: that he can open them is the mod's to see to.
    /// </summary>
    public bool CanBeDone => Start != null && Exit != null && Solve(new HashSet<FloorDoor>(), new Dictionary<string, bool>());

    // Every order of opening the locks leads to the exit.
    private bool Solve(HashSet<FloorDoor> open, Dictionary<string, bool> known)
    {
        var seen = Reach(open);
        if (seen.Contains(Exit))
            return true;
        string at = string.Join(" ", open.Select(d => $"{d.From.X},{d.From.Y}{d.Side}").OrderBy(s => s, StringComparer.Ordinal));
        if (known.TryGetValue(at, out bool done))
            return done;
        var locks = seen.SelectMany(c => c._doors).Where(d => d.IsLocked && !open.Contains(d)).Distinct().ToList();
        done = seen.Sum(c => c.Keys) > open.Count && locks.Count > 0 && locks.All(d => Solve(new HashSet<FloorDoor>(open) { d }, known));
        return known[at] = done;
    }

    // (a locked door opens from either side)
    internal HashSet<FloorCell> Reach(IReadOnlySet<FloorDoor> open, FloorDoor without = null)
    {
        var seen = new HashSet<FloorCell> { Start };
        var next = new Queue<FloorCell>(seen);
        while (next.TryDequeue(out var c))
            foreach (var d in c._doors)
                if (d != without && (!d.IsLocked || open == null || open.Contains(d)) && seen.Add(d.Other(c)))
                    next.Enqueue(d.Other(c));
        return seen;
    }

    // How far each room is from the start, which way each door goes, and the way to the exit.
    internal void Measure()
    {
        foreach (var c in _cells)
            (c.Depth, c.IsOnTheWay) = (-1, false);
        var by = new Dictionary<FloorCell, FloorCell>();
        var next = new Queue<FloorCell>();
        Start.Depth = 0;
        next.Enqueue(Start);
        while (next.TryDequeue(out var c))
            foreach (var d in c._doors)
                if (d.Other(c) is { Depth: < 0 } o)
                {
                    (o.Depth, by[o]) = (c.Depth + 1, c);
                    next.Enqueue(o);
                }
        foreach (var d in Doors)
            if (d.To.Depth < d.From.Depth)
            {
                (d.From, d.To, d.Side) = (d.To, d.From, Back(d.Side));
                (d.Type, d.BackType) = (d.BackType, d.Type);
            }
        for (var c = Exit; c != null; c = by.GetValueOrDefault(c))
            c.IsOnTheWay = true;
    }

    /// <summary>The floor drawn with letters: S the start, E the exit, k a key, = and | doors, # and : locked ones. For logs.</summary>
    public string Draw()
    {
        int w = _cells.Max(c => c.X) + 1, h = _cells.Max(c => c.Y) + 1;
        var rows = Enumerable.Range(0, h * 2 - 1).Select(_ => new string(' ', w * 4 - 1).ToCharArray()).ToArray();
        foreach (var c in _cells)
        {
            (rows[c.Y * 2][c.X * 4], rows[c.Y * 2][c.X * 4 + 2]) = ('[', ']');
            rows[c.Y * 2][c.X * 4 + 1] = c.IsStart ? 'S' : c.IsExit ? 'E' : c.Keys > 0 ? 'k' : (c.Kind?.Name ?? "?")[0];
            if (c.DoorAt(Facing.Right) is { } right) rows[c.Y * 2][c.X * 4 + 3] = right.IsLocked ? '#' : '=';
            if (c.DoorAt(Facing.Down) is { } down) rows[c.Y * 2 + 1][c.X * 4 + 1] = down.IsLocked ? ':' : '|';
        }
        return string.Join("\n", rows.Select(r => new string(r).TrimEnd()));
    }

    /// <summary>Its seed and how many rooms it has.</summary>
    public override string ToString() => $"{Floor.FullId} level {Level}, seed {Seed}, {_cells.Count} rooms";
}
