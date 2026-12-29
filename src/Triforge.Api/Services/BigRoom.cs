using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.ZeldaGame;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Api;

/// <summary>
/// What each room of a big room does by itself as Link walks from one to another (<see cref="RoomRegistry.SetBigRoom(RoomId, int, int, bool, BigRoomRules)"/>):
/// what the game does as it loads a room anew, which a big room, loaded once, does not.
/// </summary>
[Flags]
public enum BigRoomRules
{
    /// <summary>Everything stays as it is until Link leaves the whole big room.</summary>
    None = 0,
    /// <summary>The blocks he pushed go back once he is in another room, but not in a room where a pushed block opened something.</summary>
    BlocksReturn = 1,
    /// <summary>The floor that fell away is whole again once he is in another room.</summary>
    FloorsReturn = 2,
    /// <summary>The room's sprites are put back at their places as he leaves it; those he beat stay beaten, as in the game.</summary>
    EnemiesReturn = 4,
    /// <summary>Its sprites wait, drawn but still, while he is in another room.</summary>
    EnemiesWait = 8,
    /// <summary>Its doors and chests that ask for every enemy beaten count its own only.</summary>
    OwnEnemies = 16,
    /// <summary>A lock opened between two of the rooms is open on both sides.</summary>
    LocksOpenBothSides = 32,
    /// <summary>
    /// Its sprites are drawn with the pictures of their own room (<see cref="RoomDefinition.SpriteGraphics"/>), not with those of the room Link
    /// came in by, so that rooms with other enemies can be joined.
    /// </summary>
    OwnPictures = 64,
    /// <summary>The same, and in the colors of their own room's <see cref="RoomDefinition.Palette"/> too. The game itself loads those with an entrance only.</summary>
    OwnColors = 128,
    /// <summary>Each room as if it were loaded by itself: all of them but <see cref="OwnColors"/>, which the game does not do.</summary>
    RoomByRoom = BlocksReturn | FloorsReturn | EnemiesReturn | EnemiesWait | OwnEnemies | LocksOpenBothSides | OwnPictures,
}

/// <summary>A tile of a room as it is now: its picture and what it does.</summary>
/// <param name="Tile">The tile word as the game stores it (tile number, palette, flips).</param>
/// <param name="Behavior">What it does to who walks there.</param>
public readonly record struct RoomTile(int Tile, TileBehavior Behavior);

/// <summary>
/// The big room Link is in (<see cref="WorldRegistry.BigRoom"/>; made with <see cref="RoomRegistry.SetBigRoom(RoomId, int, int, bool)"/>): its
/// rooms, each with all that it keeps, to read and change while he plays, wherever he is in it.
/// <code>
/// if (Game.World.BigRoom is { } big)
///     foreach (var part in big.Parts)
///         if (part.IsCleared &amp;&amp; part.AreShuttersDown) part.OpenShutters();
/// </code>
/// </summary>
public sealed class BigRoom
{
    internal static readonly BigRoom Instance = new();
    private readonly Dictionary<int, BigRoomPart> _parts = new();

    private BigRoom() { }

    /// <summary>Its top left room.</summary>
    public RoomId TopLeftRoom => (RoomId)DungBigRoom.Head;
    /// <summary>How many rooms across.</summary>
    public int WidthRooms => DungBigRoom.Width;
    /// <summary>How many rooms down.</summary>
    public int HeightRooms => DungBigRoom.Height;
    /// <summary>All of it, in world pixels.</summary>
    public Box Bounds => new(DungBigRoom.X0, DungBigRoom.Y0, WidthRooms * 512, HeightRooms * 512);
    /// <summary>What its rooms do by themselves.</summary>
    public BigRoomRules Rules => (BigRoomRules)DungBigRoom.RulesOf(DungBigRoom.Head);

    /// <summary>Its rooms, row by row.</summary>
    public IReadOnlyList<BigRoomPart> Parts => DungBigRoom.ActiveParts.Select(Of).ToArray();

    /// <summary>One of its rooms, null for a room that is not in it.</summary>
    public BigRoomPart this[RoomId room] => DungBigRoom.IsPart((int)room) ? Of((int)room) : null;

    /// <summary>The room Link is in.</summary>
    public BigRoomPart LinksPart => DungBigRoom.PartOfLink is >= 0 and int r ? Of(r) : null;

    /// <summary>The room at a world pixel, null outside the big room.</summary>
    public BigRoomPart PartAt(int worldX, int worldY) => DungBigRoom.PartOfPlace(worldX, worldY) is >= 0 and int r ? Of(r) : null;

    internal BigRoomPart Of(int room) => _parts.TryGetValue(room, out var p) ? p : _parts[room] = new BigRoomPart(room);
}

/// <summary>
/// One room of the big room Link is in (<see cref="BigRoom.Parts"/>): what it is now, his own room's or another's. Once he has left the big
/// room it is no longer there (<see cref="Exists"/>): reading it gives nothing, changing it throws.
/// </summary>
public sealed class BigRoomPart
{
    private readonly int _room;
    internal BigRoomPart(int room) => _room = room;

    /// <summary>The room.</summary>
    public Room Room => WorldRegistry.Instance.Rooms[_room];
    /// <summary>Link is in the big room it is a part of.</summary>
    public bool Exists => DungBigRoom.IsPart(_room);
    /// <summary>Where it is, in world pixels (512 x 512).</summary>
    public Box Bounds => Exists ? new Box(DungBigRoom.PlaceOfPart(_room).x, DungBigRoom.PlaceOfPart(_room).y, 512, 512) : default;
    /// <summary>Link is in it.</summary>
    public bool IsHere => DungBigRoom.PartOfLink == _room;
    /// <summary>Link has been in it since he came into the big room.</summary>
    public bool WasVisited => Exists && DungBigRoom.WasVisited(_room);

    // ---- Its tiles ----

    /// <summary>
    /// A tile as it is now: 8-pixel tiles from the room's top left (0-63 each way), of the lower layer or the
    /// <paramref name="upper"/> one.
    /// </summary>
    public RoomTile Tile(int x, int y, bool upper = false)
    {
        int at = At(x, y, upper);
        if (!Exists) return default;
        var (word, kind) = DungBigRoom.GetTile(_room, at);
        return new RoomTile(word, (TileBehavior)kind);
    }

    /// <summary>Changes a tile, shown at once; no limit to how many in a frame. Until Link leaves the big room.</summary>
    public void SetTile(int x, int y, RoomTile tile, bool upper = false)
    {
        int at = At(x, y, upper);
        Need();
        DungBigRoom.SetTile(_room, at, (ushort)tile.Tile, (byte)tile.Behavior);
    }

    /// <summary>Changes what a tile does, not its picture.</summary>
    public void SetTileBehavior(int x, int y, TileBehavior behavior, bool upper = false) => SetTile(x, y, Tile(x, y, upper) with { Behavior = behavior }, upper);

    private static int At(int x, int y, bool upper) => (uint)x < 64 && (uint)y < 64 ? (upper ? 0x1000 : 0) + y * 64 + x
        : throw new ArgumentOutOfRangeException(nameof(x), $"Tiles are 0-63 each way: {x}, {y}");

    // ---- What Link moved, broke, turned over ----

    /// <summary>The blocks pushed that are at rest now.</summary>
    public IReadOnlyList<PushedBlock> PushedBlocks => !Exists ? Array.Empty<PushedBlock>()
        : DungBigRoom.Pushed(_room).Select(b => new PushedBlock(b.home is { } h ? ((h & 0x3fff) / 2 % 64, (h & 0x3fff) / 128) : null, BigRoom.Instance.Of(b.room), b.at % 64, b.at / 64 % 64)).ToArray();

    /// <summary>
    /// Its pushed blocks go back to their places, to be pushed again. Where one opened something they stay, unless
    /// <paramref name="all"/>. False: none moved.
    /// </summary>
    public bool PutBlocksBack(bool all = false) { Need(); return DungBigRoom.PutBlocksBack(_room, all); }

    /// <summary>Some of its floor fell away since Link came into the big room.</summary>
    public bool HasFallenFloor => Exists && DungBigRoom.HasFallen(_room);
    /// <summary>The floor that fell away is whole again. False: none had fallen.</summary>
    public bool MendFloor() { Need(); return DungBigRoom.MendFloors(_room); }

    /// <summary>Its star tiles are turned over (Link stepped on one: the holes are elsewhere). Set: the picture of the stars only.</summary>
    public bool AreStarsTurned { get => Exists && this[0x4BC] != 0; set => this[0x4BC] = (byte)(value ? 1 : 0); }

    // ---- Where it leads ----

    /// <summary>The room its holes lead to.</summary>
    public RoomId HoleDestination { get => Way(0); set => SetWay(0, value); }
    /// <summary>The room a staircase leads to (0-3).</summary>
    public RoomId StairDestination(int staircase) => Way(Stair(staircase));
    /// <summary>Has a staircase (0-3) lead elsewhere, until Link leaves the big room.</summary>
    public void SetStairDestination(int staircase, RoomId room) => SetWay(Stair(staircase), room);

    private static int Stair(int n) => (uint)n < 4 ? n + 1 : throw new ArgumentOutOfRangeException(nameof(n), "Staircases are 0-3");
    private RoomId Way(int way) => Exists ? (RoomId)DungBigRoom.GetWay(_room, way) : default;
    private void SetWay(int way, RoomId to) { Need(); DungBigRoom.SetWay(_room, way, (int)to); }

    // ---- Its doors ----

    /// <summary>Its doors, in the order of its list (at most 16).</summary>
    public IReadOnlyList<BigRoomDoor> Doors => !Exists ? Array.Empty<BigRoomDoor>()
        : Enumerable.Range(0, 16).Where(d => DungBigRoom.DoorPlace(_room, d).dir >= 0).Select(d => new BigRoomDoor(this, d)).ToArray();

    /// <summary>It has shutters, and they are down.</summary>
    public bool AreShuttersDown => Exists && DungBigRoom.ShuttersDown(_room) && Doors.Any(d => d.IsShutter);
    /// <summary>Its shutters open: as the game moves them, or with <paramref name="atOnce"/> with no movement nor sound. On the next frame of play.</summary>
    public void OpenShutters(bool atOnce = false) { Need(); DungBigRoom.OrderShutters(_room, false, atOnce); }
    /// <summary>Its shutters come down.</summary>
    public void ShutShutters(bool atOnce = false) { Need(); DungBigRoom.OrderShutters(_room, true, atOnce); }

    // ---- Its sprites ----

    /// <summary>The sprites that belong to it, wherever they are now.</summary>
    public ActorQuery<Sprite> Sprites => Game.Actors.Sprites.Where(s => DungBigRoom.PartOfSprite(s.Slot) == _room);

    /// <summary>No enemy of its own is left, of those the game counts for its doors and chests.</summary>
    public bool IsCleared => Exists && DungBigRoom.IsCleared(_room);

    /// <summary>Its sprites wait, drawn but still, until set back.</summary>
    public bool IsAsleep { get => Exists && DungBigRoom.IsSleeping(_room); set { Need(); DungBigRoom.Sleep(_room, value); } }

    /// <summary>Its sprites are put back at their places on the next frame of play: all but those beaten, or with <paramref name="revive"/> all.</summary>
    public void ResetSprites(bool revive = false) { Need(); DungBigRoom.OrderSprites(_room, revive); }

    /// <summary>The sprite of this place in the room's list (<see cref="RoomDefinition.Sprites"/>) is beaten and does not come back while the game remembers it.</summary>
    public bool IsBeaten(int listPlace) => (sprite_where_in_room[_room] >> Place(listPlace) & 1) != 0;
    /// <summary>Marks a sprite of the room's list beaten or not (it changes nothing to one that is there now).</summary>
    public void SetBeaten(int listPlace, bool beaten)
    {
        Need();
        int bit = 1 << Place(listPlace), was = sprite_where_in_room[_room];
        sprite_where_in_room[_room] = (ushort)(beaten ? was | bit : was & ~bit);
    }
    private static int Place(int n) => (uint)n < 16 ? n : throw new ArgumentOutOfRangeException(nameof(n), "The game remembers the first 16 sprites of a room (0-15)");

    // ---- Anything else ----

    /// <summary>This address of the game's memory (<see cref="Game.Memory"/>) is one that each room of a big room has its own value of.</summary>
    public static bool Keeps(int address) => DungBigRoom.IsKept(address);

    /// <summary>The room's own value of a byte of the game's memory, for what has no name here (<see cref="Keeps"/>).</summary>
    public byte this[int address]
    {
        get => !Keeps(address) ? throw new ArgumentOutOfRangeException(nameof(address), $"0x{address:X} is one value for the whole game: Game.Memory")
            : Exists ? (byte)DungBigRoom.PartRam(_room, address) : (byte)0;
        set
        {
            if (!Keeps(address)) throw new ArgumentOutOfRangeException(nameof(address), $"0x{address:X} is one value for the whole game: Game.Memory");
            Need();
            DungBigRoom.SetPartRam(_room, address, value);
        }
    }

    private void Need()
    {
        if (!Exists) throw new InvalidOperationException($"Link is not in the big room of {Room.Name}");
    }

    /// <summary>The room's name.</summary>
    public override string ToString() => Room.Name;
}

/// <summary>A block Link pushed, at rest (<see cref="BigRoomPart.PushedBlocks"/>).</summary>
/// <param name="From">The tile it was at as he came (0-63 each way), null when that is no longer known.</param>
/// <param name="Part">The room it is in now.</param>
/// <param name="X">Its left tile there.</param>
/// <param name="Y">Its top tile there.</param>
public readonly record struct PushedBlock((int X, int Y)? From, BigRoomPart Part, int X, int Y);

/// <summary>A door of a big room's part (<see cref="BigRoomPart.Doors"/>).</summary>
public sealed class BigRoomDoor
{
    internal BigRoomDoor(BigRoomPart part, int index) => (Part, Index) = (part, index);

    /// <summary>The room it is in.</summary>
    public BigRoomPart Part { get; }
    /// <summary>Its place in the room's list of doors.</summary>
    public int Index { get; }
    private int Number => Part.Room.Number;
    private (int dir, int x, int y) Spot => Part.Exists ? DungBigRoom.DoorPlace(Number, Index) : default;

    /// <summary>The way through it, from inside the room.</summary>
    public Facing Side => (Facing)Math.Max(0, Spot.dir);
    /// <summary>Its left tile in the room.</summary>
    public int X => Spot.x;
    /// <summary>Its top tile in the room.</summary>
    public int Y => Spot.y;
    /// <summary>What kind of door.</summary>
    public RoomDoorType Type => Part.Exists ? (RoomDoorType)DungBigRoom.DoorType(Number, Index) : default;
    /// <summary>It takes a key, small or big.</summary>
    public bool HasLock => Type is >= RoomDoorType.SmallKey and <= RoomDoorType.SmallKeyStairs4;
    /// <summary>It goes up and down with the room's shutters.</summary>
    public bool IsShutter => Type is RoomDoorType.Shutter or RoomDoorType.Shutters;
    /// <summary>A door that opens and shuts, or has a lock, is open.</summary>
    public bool IsOpen => Part.Exists && DungBigRoom.IsDoorOpen(Number, Index);

    /// <summary>The door it faces past the seam, in the next room of the big room; null with none.</summary>
    public BigRoomDoor OtherSide => Part.Exists && DungBigRoom.OtherSide(Number, Index) is { } o ? new BigRoomDoor(BigRoom.Instance.Of(o.room), o.door) : null;

    /// <summary>Its lock opens, no key taken, and stays open in the game file: as the game opens it, or <paramref name="atOnce"/> with no movement nor sound.</summary>
    public void Unlock(bool atOnce = false)
    {
        if (!Part.Exists) throw new InvalidOperationException($"Link is not in the big room of {Part}");
        if (HasLock && !IsOpen) DungBigRoom.OrderLock(Number, Index, atOnce);
    }
}

public sealed partial class WorldRegistry
{
    /// <summary>The big room Link is in (several rooms played as one: <see cref="RoomRegistry.SetBigRoom(RoomId, int, int, bool)"/>), null when he is in none.</summary>
    public BigRoom BigRoom => IsIndoors && DungBigRoom.Active ? BigRoom.Instance : null;
}

public abstract partial class Sprite
{
    /// <summary>
    /// The room of the big room it belongs to: whose doors wait for its end, whose key it drops; null for one that belongs to none (a mod's own,
    /// until set), or outside a big room.
    /// </summary>
    public BigRoomPart HomePart
    {
        get => Exists && DungBigRoom.PartOfSprite(Slot) is >= 0 and int r ? BigRoom.Instance.Of(r) : null;
        set { if (Exists) DungBigRoom.SetPartOfSprite(Slot, value is { Exists: true } ? value.Room.Number : -1); }
    }

    /// <summary>
    /// The room it is drawn as in: with that room's sprite pictures and colors, wherever Link is indoors. Null (as it comes): with those that are
    /// loaded, or those <see cref="BigRoomRules.OwnPictures"/> gives it. What it makes (its shots, its parts) is drawn the same. Kept in save states.
    /// <code>
    /// var guest = Game.Enemies[EnemyId.Pengator].SpawnAnyway(Game.Link.X + 40, Game.Link.Y);
    /// if (guest != null) guest.PicturesFrom = Game.World.Rooms[RoomId.IcePalaceB1BigKey];
    /// </code>
    /// </summary>
    public Room PicturesFrom
    {
        get => Exists && RoomPictures.Of(Slot) is >= 0 and int r ? WorldRegistry.Instance.Rooms[r] : null;
        set { if (Exists) RoomPictures.Set(Slot, value?.Number ?? -1); }
    }

    /// <summary>Its place in its room's list (<see cref="RoomDefinition.Sprites"/>), -1 for one that was not in it. Indoors.</summary>
    public int ListPlace => Exists && player_is_indoors != 0 && sprite_N[Slot] < 0x80 ? sprite_N[Slot] : -1;

    /// <summary>
    /// Takes one of the game's sixteen slots, the contrary of <see cref="LeaveGameSlot"/>: some of the game's creatures only do all they do there.
    /// The object stays the same. True when it is in one (already, or now); false: none is free (<see cref="ActorQuery.FreeGameSlots"/>), it is of
    /// a mod's own type (those run past them), or it is a sprite's turn. From Game.Events.Frame.Ended, for one.
    /// </summary>
    public bool TakeGameSlot()
    {
        if (!Exists) return false;
        if (IsInGameSlot) return true;
        if (ModType != null || ZeldaGame.Sprite.InTurn) return false;
        int to = ActorQuery.FreeGameSlot();
        if (to < 0) return false;
        ActorTable.Swap(Slot, to);
        return true;
    }
}

public sealed partial class ActorQuery
{
    /// <summary>How many of the game's own 16 places for sprites are free.</summary>
    public int FreeGameSlots => Enumerable.Range(0, ExtSpriteSlots.First).Count(k => sprite_state[k] == 0);

    internal static int FreeGameSlot()
    {
        for (int k = ExtSpriteSlots.First - 1; k >= 0; k--)
            if (sprite_state[k] == 0)
                return k;
        return -1;
    }
}
