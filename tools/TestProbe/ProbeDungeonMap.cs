using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Triforge.Api;
using Triforge.Presentation.Ui;
using Triforge.ZeldaGame;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace Probe;

/// <summary>
/// PPLAN=1: the maps of the dungeons as the API tells them (Dungeon.Map, ModDungeon.Map).
/// 'plan' lines: each dungeon's floors, rooms, quarters, boss, and how many of its rooms differ from what the game's own tables say
/// (read apart, as a mod that knew them would); a mod's dungeon made of rooms on two floors; then, each time it changes, where Link is
/// on the map, what he has seen of it.
/// On the screen: the floor Link is on drawn with squares at the top right, beside the game's own picture of it.
/// PPLAN=all: the pictures of every floor of every dungeon, a dungeon a row, over the game.
/// </summary>
internal static class ProbeDungeonMap
{
    private const BindingFlags kStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private static T Table<T>(string name) => (T)typeof(Messaging).GetField(name, kStatic).GetValue(null);

    private static byte[] Bytes(string asset, int dungeon)
    {
        var block = (MemBlk)typeof(Assets).GetMethod(asset, kStatic).Invoke(null, new object[] { dungeon });
        return block.ptr.AsSpan(block.offset, (int)block.size).ToArray();
    }

    // The same from the tables: (floor, room, column, row, quarters), the n-th room of the layout having the n-th shape.
    private static List<(int, int, int, int, int)> FromTables(int dungeon)
    {
        int size = Table<ushort[]>("kDungMap_Tab5")[dungeon], below = size & 0xf, floors = below + (size >> 4 & 0xf);
        byte[] layout = Bytes("kDungMap_FloorLayout", dungeon), shapes = Bytes("kDungMap_Tiles", dungeon);
        var tiles = Table<ushort[]>("kDungMap_Tab23");
        var all = new List<(int, int, int, int, int)>();
        var first = new Dictionary<int, int>();
        int n = 0;
        for (int f = 0; f < floors; f++)
            for (int i = 0; i < 25; i++)
                if (layout[f * 25 + i] is not 0xf and var room)
                {
                    first.TryAdd(room, n++);   // (a room twice on the map has its first shape twice)
                    int shape = shapes[first[room]] * 4;
                    all.Add((f - below, room, i % 5, i / 5, Enumerable.Range(0, 4).Where(q => tiles[shape + q] != 0xb00).Sum(q => 8 >> q)));
                }
        return all;
    }

    public static void Start(ModContext ctx)
    {
        string what = Game.Launch.Get("PPLAN");
        if (what == null)
            return;
        var own = ctx.CreateDungeon("Cellar");
        own.AddRoom((RoomId)0x1322);
        own.AddRoom((RoomId)0x1323);
        own.AddRoom((RoomId)0x1332, -1);
        own.BossRoom = (RoomId)0x1332;
        bool told = false;
        string last = null;
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            if (!Game.World.IsPlaying)
                return;
            if (!told)
            {
                told = true;
                foreach (var d in Game.World.Dungeons)
                    Tell(ctx, d.Name, d.Map, FromTables((int)d.Id), Table<short[]>("kDungMap_Tab37")[(int)d.Id]);
                Tell(ctx, own.Name, own.Map, null, 0);
                own.AddRoom((RoomId)0x1334, 1);
                Tell(ctx, own.Name + " with a floor more", own.Map, null, 0);
                foreach (int room in new[] { 137, 167, 79, 201 })
                    ctx.Log($"plan: room {room:x} shown as {string.Join(", ", Game.World.Dungeons.Where(d => d.Map.Find((RoomId)room) != null).Select(d => $"{d.Map.Find((RoomId)room)} of {d}"))}");
            }
            var here = Game.World.Dungeons.FirstOrDefault(d => d.IsHere);
            string now = here == null ? $"in none, floor {Game.World.Floor}" : $"{here} floor {Game.World.Floor}, map {here.HasMap}, on {here.Map.Floors.FirstOrDefault(f => f.IsHere)}, at "
                + $"{here.Map.Rooms.FirstOrDefault(r => r.IsHere)}, boss beaten {here.Map.IsBossBeaten}, seen " + string.Join(" ", here.Map.Rooms.Where(r => r.Seen != 0).Select(r => $"{(int)r.Id:x}:{(int)r.Seen:x}"))
                + $" shown {here.Map.Rooms.Count(r => r.Shown != 0)}";
            if (now != last)
                ctx.Log($"plan: {last = now}");
        });
        if (what == "all")
            Game.Ui.Hud.AddFixed(All);
        else
            Game.Ui.Hud.AddFixed(Beside);
    }

    private static void Tell(ModContext ctx, string name, DungeonMap map, List<(int, int, int, int, int)> tables, int bossAt)
    {
        var rooms = map.Rooms.Select(r => (r.Floor.Number, (int)r.Id, r.Column, r.Row, (int)r.Quarters)).ToList();
        string same = tables == null ? "" : $", {rooms.Except(tables).Count() + tables.Except(rooms).Count()} not as the tables have them"
            + $"{(bossAt < 0 != (map.BossRoom == null) || map.BossRoom != null && map.BossAt != ((bossAt >> 8) * 32 + 128, (bossAt & 0xff) * 32 + 128) ? ", BOSS ELSEWHERE" : "")}";
        ctx.Log($"plan: {name}: {map.Columns} x {map.Rows}, {rooms.Count} rooms{same}, boss {(map.BossRoom == null ? "none" : $"{(int)map.BossRoom.Id:x} on {map.BossRoom.Floor} at {map.BossAt}")}");
        foreach (var f in map.Floors)
            ctx.Log($"plan:   {f}: {string.Join(" ", f.Rooms.Select(r => $"{(int)r.Id:x}({r.Column},{r.Row}){(int)r.Quarters:x}"))}");
    }

    private static readonly Dictionary<(DungeonId, int, int), ModImage> s_pictures = new();

    private static void Put(UiPainter p, DungeonId id, DungeonMapFloor f, int x, int y, int size)
    {
        int shown = f.Rooms.Aggregate(0, (s, r) => HashCode.Combine(s, (int)r.Shown));
        if (!s_pictures.TryGetValue((id, f.Number, shown), out var picture))
            s_pictures[(id, f.Number, shown)] = picture = f.Picture();
        p.Fill(new Rectangle(x, y, size, size), Color.Black);
        p.Pixels(picture.Width, picture.Height, picture.GetPixels(), new Rectangle(x, y, size, size));
    }

    private static void Beside(UiPainter p)
    {
        var dungeon = Game.World.Dungeons.FirstOrDefault(d => d.IsHere);
        if (dungeon?.Map.Floors.FirstOrDefault(f => f.IsHere) is not { } floor)
            return;
        int side = 32, left = p.Width - 6 * side, top = 4 * side;
        p.Text(floor.Name, left, top - 24 * p.S, UiTheme.Gold);
        foreach (var room in floor.Rooms)
            if (room.Shown != RoomQuarters.None)
                p.Fill(new Rectangle(left + room.Column * side, top + room.Row * side, side - 1, side - 1),
                    room.IsHere ? UiTheme.Gold : room.Seen != RoomQuarters.None ? Color.LightGray : Color.DimGray);
        Put(p, dungeon.Id, floor, left, top + 6 * side, 160);
    }

    private static void All(UiPainter p)
    {
        int y = 0;
        foreach (var d in Game.World.Dungeons)
        {
            int x = 140;
            p.Fill(new Rectangle(0, y, p.Width, 80), new Color(30, 0, 40));
            p.Text(d.Name, 4, y + 20, UiTheme.Gold, UiTextSize.Small);
            foreach (var f in d.Map.Floors)
            {
                p.Text(f.Name, x, y + 20, UiTheme.Gold, UiTextSize.Small);
                Put(p, d.Id, f, x += 34, y, 80);
                x += 84;
            }
            y += 82;
        }
    }
}
