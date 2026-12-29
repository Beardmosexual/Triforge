using System;
using System.Collections.Generic;
using System.Linq;

namespace Triforge.Api;

/// <summary>Draws up the plans of random floors. Integers and its own dice only: the same seed, the same floor, on every machine.</summary>
internal static class FloorMaker
{
    private const int kTries = 300;

    public static RandomFloorPlan Plan(RandomFloor floor, long seed, int level)
    {
        if (floor.Rooms.Count == 0)
            throw new InvalidOperationException($"the random floor '{floor.FullId}' has no rooms to choose from (Add)");
        if (floor.Width < 1 || floor.Height < 1 || ((int)floor.TopLeft & 15) + floor.Width > 16 || ((int)floor.TopLeft >> 4 & 15) + floor.Height > 16)
            throw new InvalidOperationException($"the random floor '{floor.FullId}' is {floor.Width} x {floor.Height} rooms from {(int)floor.TopLeft:x}: that leaves the 16 x 16 rooms of a bank");
        var dice = new GameRandom(unchecked(seed * 1000003 + level));
        string why = "";
        for (int i = 0; i < kTries; i++)
        {
            var plan = new RandomFloorPlan(floor, seed, level);
            why = Try(plan, dice);
            if (why == null)
                return plan;
        }
        throw new InvalidOperationException($"no floor of '{floor.FullId}' fits its rules, {kTries} were tried; the last: {why}");
    }

    // Null: it is good; else what is wrong with it.
    private static string Try(RandomFloorPlan plan, GameRandom dice)
    {
        var floor = plan.Floor;
        int least = Math.Clamp(floor.Least, 1, floor.Width * floor.Height), most = Math.Clamp(floor.Most, least, floor.Width * floor.Height);
        int count = dice.Next(least, most + 1);

        // the rooms, each beside one that is there
        FloorCell Put(int x, int y)
        {
            var c = new FloorCell(plan, x, y) { Random = new GameRandom(unchecked((long)(dice.State ^ (ulong)(x * 7919 + y * 104729)))) };
            plan._cells.Add(c);
            return c;
        }
        plan.Start = Put(dice.Next(floor.Width), dice.Next(floor.Height));
        while (plan._cells.Count < count)
        {
            var open = plan._cells.Where(c => Free(plan, c).Any()).ToList();
            if (open.Count == 0)
                break;
            var from = dice.Chance(floor.Winding) ? open[^1] : dice.Pick(open);
            var side = dice.Pick(Free(plan, from).ToList());
            var (dx, dy) = RandomFloorPlan.Step(side);
            Put(from.X + dx, from.Y + dy);
            plan.Connect(from, side);
        }

        // the exit: the farthest dead end
        plan.Exit = plan.Start;
        plan.Measure();
        plan.Exit = plan._cells.OrderByDescending(c => c.Depth).ThenByDescending(c => c.IsDeadEnd).First();
        plan.Measure();

        // round ways, but none that ends at the exit
        foreach (var c in plan._cells)
            foreach (var side in new[] { Facing.Right, Facing.Down })
                if (!c.IsExit && plan.Beside(c, side) is { IsExit: false } && dice.Chance(floor.Loops) && plan.Connect(c, side) is { } more)
                    more.IsExtra = true;
        plan.Measure();

        // locks on doors that nothing leads around, their keys before them
        var ways = plan.Doors.Where(d => !plan.Reach(null, d).Contains(plan.Exit)).OrderBy(d => d.From.Depth).ToList();
        while (ways.Count > floor.Locks)
            ways.RemoveAt(dice.Next(ways.Count));
        var had = new HashSet<FloorCell>();
        for (int i = 0; i < ways.Count; i++)
        {
            // (a new part of the floor first, a dead end if there is one, the start last)
            var there = plan.Reach(null, ways[i]);
            var fresh = there.Where(c => !had.Contains(c) && c.Keys == 0 && !c.IsStart).ToList();
            var best = fresh.Where(c => !c.IsOnTheWay).ToList();
            var at = best.Count > 0 ? dice.Pick(best) : fresh.Count > 0 ? dice.Pick(fresh) : plan.Start;
            at.Keys++;
            ways[i].Type = ways[i].BackType = RoomDoorType.SmallKey;   // (with the rules' one key for both sides)
            had = there;
        }
        if (ways.Count < floor.Locks)
            return $"only {ways.Count} doors for {floor.Locks} locks";

        // which room is where
        foreach (var c in plan._cells)
            if (c.Kind == null && Choose(plan, c, dice) is { } kind)
                c.Kind = kind;
        foreach (var kind in floor.Rooms)
        {
            // (one that has to come takes the place of one that does not)
            for (int n = plan._cells.Count(c => c.Kind == kind); n < kind.Least; n++)
            {
                var places = plan._cells.Where(c => c.Kind != kind && Fits(kind, c) && (c.Kind == null || c.Kind.Part == FloorPart.Any && plan._cells.Count(o => o.Kind == c.Kind) > c.Kind.Least)).ToList();
                if (places.Count == 0)
                    return $"no place for '{kind}'";
                dice.Pick(places).Kind = kind;
            }
        }
        floor.Planned?.Invoke(plan);
        if (plan._cells.FirstOrDefault(c => c.Kind == null) is { } none)
            return $"no room fits at {none.X},{none.Y}, {(none.IsStart ? "the start" : none.IsExit ? "the exit" : $"depth {none.Depth}")}, doors {string.Join(" ", none.Doors.Select(none.SideOf))}";
        plan.Measure();
        if (!plan.CanBeDone)
            return "the exit can't be reached for sure";
        foreach (var d in plan.Doors)
        {
            if (d.IsLocked && d.BackType == RoomDoorType.Normal) d.BackType = d.Type;   // (one a mod locked)
            if (d.Type == RoomDoorType.Normal && d.From.Kind.Shuts) d.Type = RoomDoorType.Shutters;
            if (d.BackType == RoomDoorType.Normal && d.To.Kind.Shuts) d.BackType = RoomDoorType.Shutters;
        }
        foreach (var d in plan.Doors)
        {
            // (a room that shuts and a lock need a door)
            bool may = floor.Joined && d.Type == RoomDoorType.Normal && d.BackType == RoomDoorType.Normal && d.From.HasShape && d.To.HasShape;
            bool hall = may && dice.Chance(floor.Halls);
            int wide = dice.Next(5, 10) * 2;
            d.Open = !may ? 0 : d.Open > 0 ? Math.Clamp(d.Open & ~1, 4, 24) : hall ? wide : 0;
        }
        foreach (var c in plan._cells)
            c._shape = null;   // (a mod may have looked at it before)
        return floor.Accepts?.Invoke(plan) == false ? "Accepts said no" : null;
    }

    private static IEnumerable<Facing> Free(RandomFloorPlan plan, FloorCell c) => Enum.GetValues<Facing>().Where(side =>
    {
        var (dx, dy) = RandomFloorPlan.Step(side);
        int x = c.X + dx, y = c.Y + dy;
        return x >= 0 && y >= 0 && x < plan.Floor.Width && y < plan.Floor.Height && plan[x, y] == null;
    });

    private static bool Fits(FloorRoom kind, FloorCell c)
    {
        bool part = kind.Part switch
        {
            FloorPart.Start => c.IsStart,
            FloorPart.Exit => c.IsExit,
            FloorPart.Key => c.Keys > 0 && !c.IsStart && !c.IsExit,
            FloorPart.DeadEnd => c.IsDeadEnd && !c.IsStart && !c.IsExit,
            _ => !c.IsStart && !c.IsExit,
        };
        return part && (kind.Sides == null || c.Doors.All(d => kind.Sides.Contains(c.SideOf(d)))) && kind.Fits?.Invoke(c) != false;
    }

    private static FloorRoom Choose(RandomFloorPlan plan, FloorCell c, GameRandom dice)
    {
        List<FloorRoom> There(Func<FloorRoom, bool> which) => plan.Floor.Rooms.Where(k => k.Weight > 0 && which(k) && plan._cells.Count(o => o.Kind == k) < k.Most).ToList();
        // (a start and an exit of its own; a mod that gives none has any other there; a key's own room before others)
        var from = c.IsStart || c.IsExit || c.Keys > 0 ? There(k => k.Part != FloorPart.Any && k.Part != FloorPart.DeadEnd && Fits(k, c)) : There(k => Fits(k, c));
        if (from.Count == 0)
            from = There(k => c.IsStart || c.IsExit ? k.Part == FloorPart.Any && (k.Sides == null || c.Doors.All(d => k.Sides.Contains(c.SideOf(d)))) && k.Fits?.Invoke(c) != false : Fits(k, c));
        int all = from.Sum(k => k.Weight), at = dice.Next(all);
        foreach (var k in from)
            if ((at -= k.Weight) < 0)
                return k;
        return null;
    }
}
