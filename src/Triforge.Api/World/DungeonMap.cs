using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Presentation.Ui;
using Triforge.ZeldaGame;

namespace Triforge.Api;

/// <summary>Quarters of a room: a room is two by two, each about a screen large.</summary>
[Flags]
public enum RoomQuarters
{
    /// <summary>None.</summary>
    None = 0,
    /// <summary>The bottom right one.</summary>
    BottomRight = 1,
    /// <summary>The bottom left one.</summary>
    BottomLeft = 2,
    /// <summary>The top right one.</summary>
    TopRight = 4,
    /// <summary>The top left one.</summary>
    TopLeft = 8,
    /// <summary>The whole room.</summary>
    All = 15,
}

/// <summary>
/// A dungeon's map (<see cref="Dungeon.Map"/>, <see cref="ModDungeon.Map"/>): its floors, the rooms on them as the game's own map (X in
/// the dungeon) lays them out, what Link has seen of them in the game file played, and its boss's place. To draw a map of one's own, or
/// to know which rooms make a dungeon. Read only.
/// <code>
/// using Microsoft.Xna.Framework;
/// using Triforge.Presentation.Ui;
///
/// Game.Ui.Hud.AddFixed(p =&gt;   // the floor Link is on, at the top right
/// {
///     if (Game.World.CurrentDungeon?.Map.Floors.FirstOrDefault(f =&gt; f.IsHere) is not { } floor) return;
///     float side = 12 * p.S, left = p.Width - 6 * side, top = 5 * side;
///     p.Text(floor.Name, left, top - 24 * p.S, UiTheme.Gold);
///     foreach (var room in floor.Rooms)
///         if (room.Shown != RoomQuarters.None)
///             p.Fill(new Rectangle((int)(left + room.Column * side), (int)(top + room.Row * side), (int)side - 1, (int)side - 1),
///                 room.IsHere ? UiTheme.Gold : room.Seen != RoomQuarters.None ? Color.LightGray : Color.DimGray);
/// });
/// </code>
/// </summary>
public sealed class DungeonMap
{
    // what is asked of the dungeon as the map is read: a game's one or a mod's
    internal sealed record Source(Func<bool> IsHere, Func<bool> HasMap, Func<int, int> StandsFor, Func<int, RoomQuarters> Seen, Func<int, ModImage> Picture);

    internal Source From { get; }

    internal DungeonMap(Source from, int columns, int rows, IEnumerable<(int Floor, int Room, int Column, int Row, RoomQuarters Quarters)> rooms, int boss, (int X, int Y) bossAt)
    {
        (From, Columns, Rows) = (from, columns, rows);
        Floors = rooms.GroupBy(r => r.Floor).OrderByDescending(g => g.Key).Select(g => new DungeonMapFloor(this, g.Key, g)).ToArray();
        Rooms = Floors.SelectMany(f => f.Rooms).ToArray();
        BossRoom = Rooms.FirstOrDefault(r => (int)r.Id == boss);
        BossAt = BossRoom == null ? (0, 0) : bossAt;
    }

    /// <summary>Its floors that have rooms, the highest first, as the game's map lists them.</summary>
    public IReadOnlyList<DungeonMapFloor> Floors { get; }

    /// <summary>All its rooms, floor after floor.</summary>
    public IReadOnlyList<DungeonMapRoom> Rooms { get; }

    /// <summary>How many rooms wide the floors are (<see cref="DungeonMapRoom.Column"/>): 5 for the game's dungeons, what a mod's needs for its own.</summary>
    public int Columns { get; }

    /// <summary>How many rooms high the floors are (<see cref="DungeonMapRoom.Row"/>): 5 for the game's dungeons.</summary>
    public int Rows { get; }

    /// <summary>
    /// Where the map shows a room, or null: it is not on this map. Three small rooms of the game are not drawn there: the room next to
    /// each stands for it (Link's head shows in that one).
    /// </summary>
    public DungeonMapRoom Find(RoomId room)
    {
        int shown = From.StandsFor((int)room);
        return Rooms.FirstOrDefault(r => (int)r.Id == shown);
    }

    /// <summary>The boss's room, or null: the map marks none (the castle and its sewers). The compass shows it: <see cref="Dungeon.HasCompass"/>.</summary>
    public DungeonMapRoom BossRoom { get; }

    /// <summary>Where the map puts the boss in <see cref="BossRoom"/>: pixels from the room's top left, 0-511.</summary>
    public (int X, int Y) BossAt { get; }

    /// <summary>The boss is beaten (the game file played): the map does not mark it any more.</summary>
    public bool IsBossBeaten => BossRoom != null && (RoomRegistry.Instance[BossRoom.Id].Flags & 0x800) != 0;
}

/// <summary>A floor of a dungeon's map (<see cref="DungeonMap.Floors"/>).</summary>
public sealed class DungeonMapFloor
{
    internal DungeonMapFloor(DungeonMap map, int number, IEnumerable<(int Floor, int Room, int Column, int Row, RoomQuarters Quarters)> rooms)
    {
        (Map, Number) = (map, number);
        Rooms = rooms.Select(r => new DungeonMapRoom(this, r.Room, r.Column, r.Row, r.Quarters)).ToArray();
    }

    /// <summary>The map it is of.</summary>
    public DungeonMap Map { get; }

    /// <summary>Which floor it is: 0 the ground floor (1F), 1 the one above it, -1 the first under it (B1). Link's: <see cref="WorldRegistry.Floor"/>.</summary>
    public int Number { get; }

    /// <summary>Its name on a map: "1F", "2F", "B1"...</summary>
    public string Name => Number >= 0 ? EngineTexts.DungeonMapFloor.Format(Number + 1) : EngineTexts.DungeonMapBasement.Format(-Number);

    /// <summary>Its rooms, row after row.</summary>
    public IReadOnlyList<DungeonMapRoom> Rooms { get; }

    /// <summary>Link is on it.</summary>
    public bool IsHere => Map.From.IsHere() && WorldRegistry.Instance.Floor == Number;

    /// <summary>
    /// The floor as the game's map draws it now, 80 x 80 pixels, 16 x 16 a room: what Link has seen and, with the dungeon's map, the rest
    /// dim. A new picture each time: to be kept, and asked again when <see cref="DungeonMapRoom.Shown"/> changes. Null for a mod's
    /// dungeon: the game has no drawing of its rooms.
    /// </summary>
    public ModImage Picture() => Map.From.Picture(Number);

    /// <summary>Its <see cref="Name"/>.</summary>
    public override string ToString() => Name;
}

/// <summary>A room on a dungeon's map (<see cref="DungeonMapFloor.Rooms"/>).</summary>
public sealed class DungeonMapRoom
{
    internal DungeonMapRoom(DungeonMapFloor floor, int room, int column, int row, RoomQuarters quarters) =>
        (Floor, Id, Column, Row, Quarters) = (floor, (RoomId)room, column, row, quarters);

    /// <summary>Which room it is (<c>Game.World.Rooms[room.Id]</c>).</summary>
    public RoomId Id { get; }

    /// <summary>The floor it is on.</summary>
    public DungeonMapFloor Floor { get; }

    /// <summary>Its place from the left of the floor, in rooms (0 to <see cref="DungeonMap.Columns"/> - 1).</summary>
    public int Column { get; }

    /// <summary>Its place from the top of the floor, in rooms (0 to <see cref="DungeonMap.Rows"/> - 1).</summary>
    public int Row { get; }

    /// <summary>The quarters it has on the map: a small room is one or two of them.</summary>
    public RoomQuarters Quarters { get; }

    /// <summary>The quarters Link has been in (the game file played, and now).</summary>
    public RoomQuarters Seen => Floor.Map.From.Seen((int)Id) & Quarters;

    /// <summary>The quarters the game's map shows now: those <see cref="Seen"/> and, with the dungeon's map, all of them.</summary>
    public RoomQuarters Shown => Floor.Map.From.HasMap() ? Quarters : Seen;

    /// <summary>Link is in it, or in the small room it stands for (<see cref="DungeonMap.Find"/>).</summary>
    public bool IsHere => Floor.IsHere && WorldRegistry.Instance.Room is { } room && Floor.Map.From.StandsFor((int)room) == (int)Id;

    /// <summary>Its room's name and its floor.</summary>
    public override string ToString() => $"{RoomRegistry.Instance[Id].Name} ({Floor.Name})";
}
