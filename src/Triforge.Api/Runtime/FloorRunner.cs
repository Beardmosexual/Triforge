using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Triforge.Modding;
using Triforge.Presentation.Ui;
using Triforge.ZeldaGame;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Api;

/// <summary>Random floors in the game: their rooms made, where Link is on them, the exit, the map, and all of it kept in files and states.</summary>
internal static class FloorRunner
{
    private const string kFile = "Floors";

    // (the plan is made again from its seed and the rules it was made by: only what happened on it is kept; Next: the rules for the one after)
    internal sealed record Kept(string Id, long Seed, int Level, int[] Entered, bool On, int Leaving, int[] Rules = null, int[] Next = null);

    private static bool s_installed;
    private static List<Kept> s_unknown = new();   // of mods that are not here now
    private static readonly HashSet<RandomFloor> s_on = new();
    private static readonly Dictionary<RandomFloor, int> s_leaving = new();   // Link is on the exit: for how long
    private const int kLeaves = 24;

    public static void Install()
    {
        if (s_installed)
            return;
        s_installed = true;
        HudDrawings.Instance.Add("Triforge.Floors", "Map of a random floor", OnHud);
    }

    private static T Call<T>(RandomFloor f, string what, Func<T> call, T otherwise = default)
    {
        try { return call(); }
        catch (Exception ex) { ModLog.Error(f.Mod, $"api: random floor {f} {what}", ex); return otherwise; }
    }

    // ---- making one

    internal static int[] RulesOf(RandomFloor f) => new[] { f.Width, f.Height, f.Least, f.Most, f.Winding, f.Loops, f.Locks, f.Halls, f.Joined ? 1 : 0, (int)f.Rules };

    private static void SetRules(RandomFloor f, int[] r)
    {
        if (r is { Length: >= 10 })
            (f.Width, f.Height, f.Least, f.Most, f.Winding, f.Loops, f.Locks, f.Halls, f.Joined, f.Rules) = (r[0], r[1], r[2], r[3], r[4], r[5], r[6], r[7], r[8] != 0, (BigRoomRules)r[9]);
    }

    public static RandomFloorPlan Make(RandomFloor floor, long seed, int level, bool asNew)
    {
        var plan = FloorMaker.Plan(floor, seed, level);
        var rooms = WorldRegistry.Instance.Rooms;
        for (int y = 0; y < floor.Height; y++)
            for (int x = 0; x < floor.Width; x++)
            {
                var room = rooms[(RoomId)((int)floor.TopLeft + x + y * 16)];
                room.Types.Clear();
                if (plan[x, y] is { } cell)
                    room.Set(Build(cell));
                else
                    room.Set(floor.Empty());   // (nobody gets there: walls all around)
                if (asNew)
                    room.ForgetState();
            }
        if (floor.Joined)
            rooms.SetBigRoom(floor.TopLeft, floor.Width, floor.Height, false, floor.Rules);
        else
            rooms.SetBigRoom(floor.TopLeft, 1, 1);
        (floor.Current, floor.Here) = (plan, null);
        var dungeon = floor.Dungeon;
        dungeon.ClearRooms();
        foreach (var cell in plan._cells)
            dungeon.AddRoom(cell.RoomNumber);
        if (asNew)
        {
            (dungeon.Keys, dungeon.HasBigKey, dungeon.HasMap, dungeon.HasCompass) = (0, false, false, false);
            dungeon.Visited.Clear();
        }
        s_on.Add(floor);
        s_leaving.Remove(floor);
        if (asNew)
            floor.Made.Raise(plan);
        return plan;
    }

    // (the middle of each wall: a door's place there)
    private static int DoorPlace(Facing side) => side is Facing.Up or Facing.Left ? 1 : 7;

    private static RoomDefinition Build(FloorCell cell)
    {
        var (floor, kind) = (cell.Plan.Floor, cell.Kind);
        var room = kind.Definition.Clone();
        foreach (var layer in room.Doors)
            layer.Clear();
        foreach (var d in cell.Doors.Where(d => d.Open == 0))
            room.Doors[2].Add(new RoomDoor(cell.SideOf(d), DoorPlace(cell.SideOf(d)), d.From == cell ? d.Type : d.BackType));
        // (its dice as new: the same room when the floor is made again for a state)
        cell.Random.Seed = cell.Random.Seed;
        Call(floor, $"room {cell} Building", () => { kind.Building?.Invoke(cell, room); return true; });
        Call(floor, $"room {cell} Building", () => { floor.Building?.Invoke(cell, room); return true; });
        Call(floor, $"room {cell} Types", () => { kind.Types?.Invoke(cell, cell.Room.Types); return true; });
        for (int i = 0; i < cell.Keys; i++)
        {
            // (its chest comes after all those the room has: AllTaken and KeyChest count on it)
            room.Objects[0].Add(new RoomObject(RoomSpecialObject.Chest, kind.KeyAt.X + i * 6, kind.KeyAt.Y));
            room.Chests.Add(new RoomChest(ReceiptId.SmallKey));
        }
        cell._keysAt.Clear();
        if (cell.Shape is { } shape)
        {
            if (kind.Settles)
                Call(floor, $"room {cell} settles", () => { new FloorSettler(cell).Settle(cell, room); return true; });
            if (!shape.IsWhole)
                room.Objects[0].AddRange(shape.Pieces());
        }
        var chests = room.Objects.SelectMany(l => l).Where(o => o.B0 < 0xfc && o.B2 == 0xf9 && (o.B1 & 3) == 2 && (o.B0 & 3) == 1).ToList();
        cell._keysAt.AddRange(chests.Skip(chests.Count - Math.Min(cell.Keys, chests.Count)).Select(o => (o.X, o.Y)));
        if (kind.Shuts && cell.Room.Types.Count == 0)
            cell.Room.Types.Add(RoomTypeRegistry.Instance.Clear);
        return room;
    }

    public static void Enter(RandomFloorPlan plan)
    {
        var at = plan.Start.StartAt;
        s_leaving.Remove(plan.Floor);
        WorldRegistry.Instance.Rooms.Enter(plan.Start.Room.Id, at.X, at.Y);
    }

    public static void End(RandomFloor floor)
    {
        s_on.Remove(floor);
        s_leaving.Remove(floor);
        floor.Here = null;
    }

    // ---- each frame

    public static void AfterFrame()
    {
        if (s_on.Count == 0)
            return;
        foreach (var floor in s_on.OrderBy(f => f.FullId, StringComparer.Ordinal).ToList())
        {
            var plan = floor.Current;
            var here = At(plan);
            if (here != floor.Here)
            {
                floor.Here = here;
                if (here != null)
                {
                    floor.RoomEntered.Raise(here);
                    here.WasEntered = true;
                }
            }
            if (here == null || !here.IsExit || !WorldRegistry.Instance.IsIndoors)
                continue;
            var (ex, ey) = here.ExitAt;
            int x = here.Room.WorldX(ex), y = here.Room.WorldY(ey);
            bool open = floor.ExitOpens == null || Call(floor, "ExitOpens", () => floor.ExitOpens(plan));
            if (floor.DrawExit is { } own)
                Call(floor, "DrawExit", () => { own(plan, x, y, open); return true; });
            else
                DrawExit(x, y, open);
            if (!open || !WorldRegistry.Instance.IsPlaying || Math.Abs(Game.Link.X + 8 - x) > 10 || Math.Abs(Game.Link.Y + 18 - y) > 10)
            {
                s_leaving.Remove(floor);
                continue;
            }
            s_leaving[floor] = s_leaving.GetValueOrDefault(floor) + 1;
            if (s_leaving[floor] == 1)
                GameSound.Instance.PlayEffect(SoundEffect.Teleport);
            if (s_leaving[floor] == kLeaves && (floor.Ended == null || !Call(floor, "Ended", () => floor.Ended(plan))) && floor.Current == plan)
                Call(floor, "GoOn", () => floor.GoOn());
        }
    }

    private static FloorCell At(RandomFloorPlan plan)
    {
        if (!WorldRegistry.Instance.IsIndoors)
            return null;
        int room = plan.Floor.Joined ? WorldRegistry.Instance.BigRoom?.LinksPart is { } part ? (int)part.Room.Id : -1 : WorldRegistry.Instance.RoomNumber;
        return plan._cells.Find(c => c.RoomNumber == room);
    }

    // A ring of light on the floor; out while it is shut.
    private static readonly ModImage s_ring = Ring();
    private static ModImage Ring()
    {
        const int w = 32, h = 32;
        var px = new uint[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double d = Math.Sqrt((x - 15.5) * (x - 15.5) + (y - 15.5) * (y - 15.5));
                bool rune = d is > 8.5 and < 11.5 && ((int)Math.Round(Math.Atan2(y - 15.5, x - 15.5) * 8 / Math.PI) & 1) == 0;
                px[y * w + x] = d is > 14 and < 15.6 ? 0xffffffff : d is > 12.6 and <= 14 ? 0xffffd890 : rune ? 0xfffff0c8 : d <= 12.6 ? 0x60f0a040u : 0;
            }
        return new ModImage(w, h, px, w, h);
    }

    private static void DrawExit(int x, int y, bool open)
    {
        double turn = ModHooks.Frame * 2 % 360;
        GraphicsRegistry.Instance.DrawWorld(s_ring, 0, x - 16, y - 16, new PictureStyle { Angle = turn, PivotX = 16, PivotY = 16, Opacity = open ? 1 : 0.3, FootY = -200 });
        if (open)
            LightRegistry.Instance.Glow(x, y, 56, new LightColor(110, 170, 255), 0.1f);
    }

    // ---- the map

    /// <summary>Where the small map ends on the HUD, window pixels (0: it is not there).</summary>
    public static float MapBottom { get; private set; }

    private static void OnHud(UiPainter p)
    {
        MapBottom = 0;
        if (FightDrawing.Hidden || RandomFloorRegistry.Instance.Current is not { Floor: { ShowsMap: true } floor } plan)
            return;
        float u = p.GameScale * HudDrawings.Instance.Size;
        float right = p.GameView.X + p.GameView.Width - 10 * u, top = p.GameView.Y + HudDrawings.Instance.Under(48) * p.GameScale;
        if (RandomFloorRegistry.Instance.DrawMap is { } own)
        {
            Call(floor, "DrawMap", () => { own(p, plan, new Vector2(right, top)); return true; });
            return;
        }
        const int kWide = 11, kHigh = 9, kGap = 3;
        int x0 = plan._cells.Min(c => c.X), x1 = plan._cells.Max(c => c.X), y0 = plan._cells.Min(c => c.Y);
        MapBottom = top + (plan._cells.Max(c => c.Y) - y0 + 1) * (kHigh + kGap) * u;
        float left = right - (x1 - x0 + 1) * (kWide + kGap) * u;
        void Box(float x, float y, float w, float h, Color color) => p.Fill(new Rectangle((int)(left + x * u), (int)(top + y * u), Math.Max(1, (int)(w * u)), Math.Max(1, (int)(h * u))), color);
        bool Known(FloorCell c) => floor.ShowsAll || c.WasEntered || c.Doors.Any(d => d.Other(c).WasEntered);
        foreach (var d in plan.Doors)
        {
            if (!floor.ShowsAll && !d.From.WasEntered && !d.To.WasEntered)
                continue;
            var (dx, dy) = RandomFloorPlan.Step(d.Side);
            float cx = (d.From.X - x0) * (kWide + kGap) + kWide / 2f + dx * (kWide + kGap) / 2f, cy = (d.From.Y - y0) * (kHigh + kGap) + kHigh / 2f + dy * (kHigh + kGap) / 2f;
            if (d.Open > 0)   // (one hall: the two boxes run together)
            {
                Box(cx - (dx != 0 ? 2.5f : 3.5f), cy - (dy != 0 ? 2.5f : 3), dx != 0 ? 5 : 7, dy != 0 ? 5 : 6, new Color(92, 116, 168));
                continue;
            }
            var color = d.IsLocked ? new Color(255, 200, 60) : new Color(200, 210, 225);
            Box(cx - (dx != 0 ? 2.5f : 1.5f), cy - (dy != 0 ? 2.5f : 1.5f), dx != 0 ? 5 : 3, dy != 0 ? 5 : 3, color);
        }
        foreach (var c in plan._cells.Where(Known))
        {
            float x = (c.X - x0) * (kWide + kGap), y = (c.Y - y0) * (kHigh + kGap);
            Box(x - 1, y - 1, kWide + 2, kHigh + 2, Color.Black * 0.8f);
            Box(x, y, kWide, kHigh, c.IsHere ? new Color(96, 200, 96) : c.WasEntered ? new Color(92, 116, 168) : new Color(54, 58, 72));
            if (c.IsExit) Box(x + 3.5f, y + 2.5f, 4, 4, new Color(150, 220, 255));
            else if (c.Keys > 0 && (c.WasEntered || floor.ShowsAll) && !AllTaken(c)) Box(x + 4, y + 3, 3, 3, new Color(255, 200, 60));
        }
    }

    // (the keys' chests are the room's last ones)
    private static bool AllTaken(FloorCell c)
    {
        var room = c.Room;
        int n = room.Chests.Count;
        return Enumerable.Range(Math.Max(0, n - c.Keys), Math.Min(n, c.Keys)).All(room.IsChestOpened);
    }

    // ---- for an AI that crosses it

    // The middle of the first shut chest with a key of the floor.
    internal static (int X, int Y)? KeyChest(FloorCell c)
    {
        int first = Math.Max(0, c.Room.Chests.Count - c.Keys);
        for (int i = 0; i < Math.Min(c.Keys, c._keysAt.Count); i++)
            if (!c.Room.IsChestOpened(first + i))
                return (c.Room.WorldX(c._keysAt[i].X * 8) + 8, c.Room.WorldY(c._keysAt[i].Y * 8) + 8);
        return null;
    }

    // The next door: to the exit if the way is open, else to a key, else through a lock.
    internal static FloorDoor Route(FloorCell here, HashSet<FloorDoor> opened, int keys)
    {
        var first = new Dictionary<FloorCell, FloorDoor> { [here] = null };
        var order = new Queue<FloorCell>(new[] { here });
        var locks = new List<(FloorCell Cell, FloorDoor Door)>();
        while (order.TryDequeue(out var c))
            foreach (var d in c._doors)
            {
                if (first.ContainsKey(d.Other(c)))
                    continue;
                if (d.IsLocked && !opened.Contains(d))
                {
                    locks.Add((c, d));
                    continue;
                }
                first[d.Other(c)] = first[c] ?? d;
                order.Enqueue(d.Other(c));
            }
        if (first.TryGetValue(here.Plan.Exit, out var way))
            return way;
        if (first.Keys.FirstOrDefault(c => c != here && KeyChest(c) != null) is { } chest)
            return first[chest];
        return keys > 0 && locks.Count > 0 ? first[locks[0].Cell] ?? locks[0].Door : null;
    }

    // ---- kept

    public static List<Kept> Keep()
    {
        var all = RandomFloorRegistry.Instance.Where(f => f.Current != null).Select(f => new Kept(f.FullId, f.Current.Seed, f.Current.Level,
            Enumerable.Range(0, f.Current._cells.Count).Where(i => f.Current._cells[i].WasEntered).ToArray(), s_on.Contains(f), s_leaving.GetValueOrDefault(f),
            f.Current.Rules, RulesOf(f))).Concat(s_unknown).ToList();
        return all.Count == 0 ? null : all;
    }

    /// <summary>The floors a state or a game file has, their rooms made again where others are there now. Before what is kept of the rooms is put back.</summary>
    public static void Remake(List<Kept> kept, bool ofState = true)
    {
        foreach (var k in kept ?? new())
        {
            if (RandomFloorRegistry.Instance.Find(k.Id) is not { } floor)
                continue;
            var rules = RulesOf(floor);   // (a file leaves the mod's own as it set them)
            if (floor.Current is not { } now || now.Seed != k.Seed || now.Level != k.Level || k.Rules != null && !k.Rules.SequenceEqual(now.Rules))
            {
                SetRules(floor, k.Rules);
                Call(floor, "made again", () => Make(floor, k.Seed, k.Level, asNew: false));
            }
            SetRules(floor, ofState ? k.Next ?? rules : rules);
        }
    }

    public static void PutBack(List<Kept> kept)
    {
        s_on.Clear();
        s_leaving.Clear();
        s_unknown = new();
        foreach (var f in RandomFloorRegistry.Instance)
            f.Here = null;
        foreach (var k in kept ?? new())
        {
            if (RandomFloorRegistry.Instance.Find(k.Id) is not { } floor)
            {
                s_unknown.Add(k);
                continue;
            }
            if (floor.Current is not { } plan || plan.Seed != k.Seed || plan.Level != k.Level)   // (it could not be made: told)
                continue;
            for (int i = 0; i < plan._cells.Count; i++)
                plan._cells[i].WasEntered = k.Entered.Contains(i);
            if (!k.On)
            {
                s_on.Remove(floor);
                continue;
            }
            s_on.Add(floor);
            floor.Here = At(plan);
            if (k.Leaving > 0)
                s_leaving[floor] = k.Leaving;
        }
        foreach (var f in RandomFloorRegistry.Instance)
            if (kept?.Exists(k => k.Id == f.FullId) != true)
                f.Current = null;
    }

    public static void ToFileData()
    {
        if (Keep() is { } all) ModLoader.CoreFileData.Set(kFile, all);
        else ModLoader.CoreFileData.Remove(kFile);
    }

    /// <summary>A game file starts. Its floors are made before the rooms' flags are read (<see cref="RoomRegistry.FlagsFromFileData"/>).</summary>
    public static void RemakeFromFileData() => Remake(ModLoader.CoreFileData.Get<List<Kept>>(kFile, null), ofState: false);
    public static void FromFileData() => PutBack(ModLoader.CoreFileData.Get<List<Kept>>(kFile, null));
}
