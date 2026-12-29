using System;
using System.Collections.Generic;

namespace Triforge.Api;

/// <summary>Where on a floor a <see cref="FloorRoom"/> may be.</summary>
public enum FloorPart
{
    /// <summary>Anywhere but at the start and the exit.</summary>
    Any,
    /// <summary>The start.</summary>
    Start,
    /// <summary>The exit.</summary>
    Exit,
    /// <summary>A dead end, away from the way: a treasure, a shop.</summary>
    DeadEnd,
    /// <summary>Where a key lies.</summary>
    Key,
}

/// <summary>
/// One of the rooms a <see cref="RandomFloor"/> is put together of. It is a room without doors: the floor puts them in. The same one may come
/// several times, and be different each time.
/// <code>
/// var floor = ctx.AddRandomFloor("cellar", Game.World.Rooms.NewId(0x14));
/// var den = floor.Add("den", room => room.Torches.Add(new RoomTorch(30, 20)));
/// den.Weight = 3;                                                    // three times as often as others
/// den.Building = (cell, room) =>                                     // different each time, and harder the deeper it is
/// {
///     for (int i = 0; i &lt; 2 + cell.Plan.Level; i++)
///         room.Sprites.Add(new RoomSprite(SpriteId.Octorok, cell.Random.Next(8, 24), cell.Random.Next(8, 24)));
/// };
/// </code>
/// </summary>
public sealed class FloorRoom
{
    internal FloorRoom(string name, RoomDefinition room) => (Name, Definition) = (name, room);

    /// <summary>Its name.</summary>
    public string Name { get; }
    /// <summary>What it is made of. Its doors are left out: the floor has its own.</summary>
    public RoomDefinition Definition { get; set; }
    /// <summary>Changes the copy that comes to one place on a floor, before it is used: the place, and the room as it is there.</summary>
    public Action<FloorCell, RoomDefinition> Building { get; set; }
    /// <summary>
    /// Its ground, different each time: one of <see cref="FloorShapes"/> or a mod's own; it gets the place and an empty shape. Null: as
    /// <see cref="RandomFloor.Shape"/> says, or as its <see cref="Definition"/> is if the mod gave one. It needs the layout <see cref="RoomLayout.OneRoom"/>.
    /// </summary>
    public Action<FloorCell, FloorShape> Shape { get; set; }
    /// <summary>What stands or walks in a wall of its shape is put on the nearest floor, and never so that it bars the way between two doors (true).</summary>
    public bool Settles { get; set; } = true;
    internal bool IsEmptyOne;   // (made by the floor: its shape is free)
    /// <summary>What the room does there (<see cref="Room.Types"/>): waves, a time limit, doors that shut... The list is empty before.</summary>
    public Action<FloorCell, RoomTypeList> Types { get; set; }
    /// <summary>Where it may be.</summary>
    public FloorPart Part { get; set; }
    /// <summary>A rule of your own on where it may be; null: none.</summary>
    public Func<FloorCell, bool> Fits { get; set; }
    /// <summary>How often it comes, beside the others (1).</summary>
    public int Weight { get; set; } = 1;
    /// <summary>It comes at least so often on each floor (0).</summary>
    public int Least { get; set; }
    /// <summary>It comes at most so often on a floor.</summary>
    public int Most { get; set; } = int.MaxValue;
    /// <summary>The walls that may have a door; null: all four.</summary>
    public IReadOnlyCollection<Facing> Sides { get; set; }
    /// <summary>Its doors shut behind Link until its enemies are beaten or what its <see cref="Types"/> ask for is done.</summary>
    public bool Shuts { get; set; }
    /// <summary>Where the chest with a key stands, when a key comes here: 8-pixel tiles, its top left (30, 14).</summary>
    public (int X, int Y) KeyAt { get; set; } = (30, 14);
    /// <summary>Where Link stands when he comes in at the start: 16-pixel tiles, his feet (16, 20).</summary>
    public (int X, int Y) StartAt { get; set; } = (16, 20);
    /// <summary>Where the way on is, in the exit: room pixels, its middle (256, 240).</summary>
    public (int X, int Y) ExitAt { get; set; } = (256, 240);
    /// <summary>Its name.</summary>
    public override string ToString() => Name;
}
