using System;
using System.Collections.Generic;
using System.Linq;

namespace Triforge.Api;

/// <summary>
/// Floors that are different each time: the mod gives rooms and rules, and gets a floor of them, all connected, with a way from the start to the
/// exit, locked doors whose keys can always be reached first, and side rooms. Stepping on the exit leads to the next one.
/// <code>
/// using Microsoft.Xna.Framework.Input;
///
/// var floor = ctx.AddRandomFloor("cellar", Game.World.Rooms.NewId(0x14));
/// floor.LookLike(Game.World.Rooms[RoomId.KakarikoElderHouseWest]);
/// floor.Add("hall");
/// floor.Add("vault", room => room.Torches.Add(new RoomTorch(30, 30))).Part = FloorPart.DeadEnd;
/// floor.Locks = 1;
/// ctx.AddControl("cellar", "Go down to the cellar", "Floors that are never the same.", ControlInput.OfKey(Keys.G), null)
///     .Pressed.Subscribe(() => floor.Begin());      // Link is on the first one
/// </code>
/// Every step can be the mod's: which rooms fit where, the plan before it is built, each room as it is built, the exit, the map.
/// </summary>
public sealed class RandomFloor
{
    internal RandomFloor(Mod mod, string id, string name, RoomId topLeft) => (Mod, Id, Name, TopLeft) = (mod, id, name ?? id, topLeft);

    /// <summary>The mod it is of.</summary>
    public Mod Mod { get; }
    /// <summary>Its name in game files.</summary>
    public string Id { get; }
    /// <summary>The mod's id and its own: "MyMod.cellar".</summary>
    public string FullId => Mod == null ? Id : $"{Mod.Id}.{Id}";
    /// <summary>Its name to show.</summary>
    public string Name { get => _name; set { _name = value; if (Dungeon != null) Dungeon.Name = value; } }
    private string _name;
    /// <summary>
    /// The dungeon its rooms are of: small keys, big key, map and compass of its own, and the map X opens. Each new floor begins with none of them.
    /// </summary>
    public ModDungeon Dungeon { get; internal set; }
    /// <summary>The first of the new rooms it uses: <see cref="Width"/> across and <see cref="Height"/> down from there are its own.</summary>
    public RoomId TopLeft { get; }

    // ---- the rules

    /// <summary>How many rooms it may be wide (4; up to 16).</summary>
    public int Width { get; set; } = 4;
    /// <summary>How many rooms it may be high (3; up to 16).</summary>
    public int Height { get; set; } = 3;
    /// <summary>It has at least so many rooms (6).</summary>
    public int Least { get; set; } = 6;
    /// <summary>It has at most so many rooms (9).</summary>
    public int Most { get; set; } = 9;
    /// <summary>How winding it is, 0 to 100: 0 many short ways from the middle, 100 one long way (60).</summary>
    public int Winding { get; set; } = 60;
    /// <summary>How many of the walls between neighbours get a door more than needed, in hundredths: round ways (20).</summary>
    public int Loops { get; set; } = 20;
    /// <summary>Doors on the way to the exit that take a small key (0). The keys lie in rooms Link can reach before.</summary>
    public int Locks { get; set; }
    /// <summary>
    /// The ground of its rooms (<see cref="FloorShapes.Mixed"/>: chambers, corridors, halls, bends...). For those that say nothing else
    /// (<see cref="FloorRoom.Shape"/>) and were not given as a definition of the mod's.
    /// </summary>
    public Action<FloorCell, FloorShape> Shape { get; set; } = FloorShapes.Mixed;
    /// <summary>How many of its doors are no door but an opening with no wall, in hundredths: two rooms are one hall (25). Only where neither room shuts, nothing is locked, and the floor is <see cref="Joined"/>.</summary>
    public int Halls { get; set; } = 25;
    /// <summary>The rooms are one big one, with no screen change from room to room (true).</summary>
    public bool Joined { get; set; } = true;
    /// <summary>What each room of a joined floor does by itself.</summary>
    public BigRoomRules Rules { get; set; } = BigRoomRules.RoomByRoom;
    /// <summary>Its rooms.</summary>
    public IReadOnlyList<FloorRoom> Rooms => _rooms;
    private readonly List<FloorRoom> _rooms = new();

    private RoomDefinition _look;

    /// <summary>New rooms given with no definition of their own look like this one: its walls, its floor, its colors, its enemies' pictures.</summary>
    public void LookLike(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        _look = room.Original ?? room.Definition;
    }

    /// <summary>One more room to choose from: an empty one of the whole size, looking as <see cref="LookLike"/> says.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="fill">What is in it.</param>
    public FloorRoom Add(string name, Action<RoomDefinition> fill = null)
    {
        var room = Empty();
        fill?.Invoke(room);
        var made = Add(name, room);
        made.IsEmptyOne = true;
        return made;
    }

    /// <summary>One more room to choose from: a mod's own, or a copy of one of the game's.</summary>
    public FloorRoom Add(string name, RoomDefinition room)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(room);
        var made = new FloorRoom(name, room);
        _rooms.Add(made);
        return made;
    }

    /// <summary>One of its rooms by name; null: there is none.</summary>
    public FloorRoom Find(string name) => _rooms.FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase));
    /// <summary>Takes one of its rooms away.</summary>
    public bool Remove(FloorRoom room) => _rooms.Remove(room);

    internal RoomDefinition Empty()
    {
        var room = new RoomDefinition { Layout = RoomLayout.OneRoom, PitsHurt = true };
        if (_look != null)
        {
            (room.Floor1, room.Floor2) = (_look.Floor1, _look.Floor2);
            room.CopyLookFrom(_look);
        }
        return room;
    }

    // ---- rules of your own

    /// <summary>A plan was drawn up: change it as you like. If Link could not get to the exit then, another is drawn up.</summary>
    public Action<RandomFloorPlan> Planned { get; set; }
    /// <summary>False: this plan will not do, another one.</summary>
    public Func<RandomFloorPlan, bool> Accepts { get; set; }
    /// <summary>Changes any of its rooms as it is built, after the room's own <see cref="FloorRoom.Building"/>.</summary>
    public Action<FloorCell, RoomDefinition> Building { get; set; }
    /// <summary>The exit may be used (null: always): once its enemies are beaten, for one.</summary>
    public Func<RandomFloorPlan, bool> ExitOpens { get; set; }
    /// <summary>Link stepped on the exit. True: the mod sees to what comes. False, or null: the next floor.</summary>
    public Func<RandomFloorPlan, bool> Ended { get; set; }
    /// <summary>Draws the exit in place of the ready light: the plan, its middle in the world, and whether it is open.</summary>
    public Action<RandomFloorPlan, int, int, bool> DrawExit { get; set; }
    /// <summary>The map on the HUD: the rooms Link has been in, and those beside them (true).</summary>
    public bool ShowsMap { get; set; } = true;
    /// <summary>The map shows all of it from the start (false).</summary>
    public bool ShowsAll { get; set; }

    /// <summary>Link came into one of its rooms. <see cref="FloorCell.WasEntered"/> tells if he was there before.</summary>
    public GameEvent<FloorCell> RoomEntered { get; } = new("RandomFloor.RoomEntered");
    /// <summary>A floor was made and is there now.</summary>
    public GameEvent<RandomFloorPlan> Made { get; } = new("RandomFloor.Made");

    // ---- now

    /// <summary>The floor there is now; null: none was made.</summary>
    public RandomFloorPlan Current { get; internal set; }
    /// <summary>The room of it Link is in; null: he is not on it.</summary>
    public FloorCell Here { get; internal set; }

    /// <summary>Draws up a floor without making its rooms: to look at, to count, to test rules with. The same seed gives the same one.</summary>
    /// <exception cref="InvalidOperationException">No floor could be made by these rules.</exception>
    public RandomFloorPlan Plan(long seed, int level = 1) => FloorMaker.Plan(this, seed, level);

    /// <summary>Makes a floor: its rooms are there now, as new. Link stays where he is.</summary>
    /// <param name="seed">What it is made of; null: the game's dice.</param>
    /// <param name="level">How deep in the run it is.</param>
    public RandomFloorPlan Make(long? seed = null, int level = 1) => FloorRunner.Make(this, seed ?? (long)(GameRandom.Instance.NextDouble() * int.MaxValue), level, asNew: true);

    /// <summary>A run begins: the first floor is made, and Link is at its start.</summary>
    /// <param name="seed">What it is made of; null: the game's dice.</param>
    /// <exception cref="InvalidOperationException">Link is not walking around: there is no game yet while the mod loads.</exception>
    public RandomFloorPlan Begin(long? seed = null)
    {
        if (!WorldRegistry.Instance.IsPlaying)
            throw new InvalidOperationException($"the random floor '{FullId}' begins while Link walks around, not before");
        var plan = Make(seed);
        Enter();
        return plan;
    }

    /// <summary>The next floor, one level deeper, and Link is at its start.</summary>
    public RandomFloorPlan GoOn()
    {
        var plan = Make(null, (Current?.Level ?? 0) + 1);
        Enter();
        return plan;
    }

    /// <summary>Link is taken to the start of the floor there is.</summary>
    public void Enter()
    {
        if (Current is not { } plan)
            throw new InvalidOperationException($"the random floor '{FullId}' has not been made yet");
        FloorRunner.Enter(plan);
    }

    /// <summary>It is over: no map, no exit. Its rooms stay until others take their place.</summary>
    public void End() => FloorRunner.End(this);

    /// <summary>Its full id.</summary>
    public override string ToString() => FullId;
}

/// <summary>The mods' random floors (<c>Game.Floors</c>).</summary>
public sealed class RandomFloorRegistry : IEnumerable<RandomFloor>
{
    internal static RandomFloorRegistry Instance { get; } = new();
    private readonly List<RandomFloor> _all = new();
    private RandomFloorRegistry() { }

    /// <summary>The floor Link is on; null: none.</summary>
    public RandomFloorPlan Current => _all.FirstOrDefault(f => f.Here != null)?.Current;
    /// <summary>One by its full id ("MyMod.cellar"), capitals or not: another mod's too, to add rooms to. Null: there is none.</summary>
    public RandomFloor Find(string id) => _all.FirstOrDefault(f => string.Equals(f.FullId, id, StringComparison.OrdinalIgnoreCase));
    /// <summary>Draws the map in place of the ready one: the painter, the plan, and its top right corner.</summary>
    public Action<Presentation.Ui.UiPainter, RandomFloorPlan, Microsoft.Xna.Framework.Vector2> DrawMap { get; set; }

    internal RandomFloor Add(Mod mod, string id, string name, RoomId topLeft)
    {
        var f = new RandomFloor(mod, id, name, topLeft);
        if (Find(f.FullId) != null)
            throw new ArgumentException($"the random floor '{f.FullId}' was already added", nameof(id));
        FloorRunner.Install();
        f.Dungeon = DungeonRegistry.Instance.Create(mod, "Floor_" + id);
        f.Dungeon.Name = f.Name;
        _all.Add(f);
        return f;
    }

    // The one a room is of; null: of none.
    internal RandomFloor Of(int room) => _all.FirstOrDefault(f => room >> 8 == (int)f.TopLeft >> 8 && (room & 15) - ((int)f.TopLeft & 15) is >= 0 and var x && x < f.Width &&
        (room >> 4 & 15) - ((int)f.TopLeft >> 4 & 15) is >= 0 and var y && y < f.Height);

    /// <summary>Every one.</summary>
    public IEnumerator<RandomFloor> GetEnumerator() => _all.GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
