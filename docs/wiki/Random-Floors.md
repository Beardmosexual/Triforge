# Random floors

A random floor is different every time. Your mod gives rooms and rules, and the game joins them into a floor: doors, locked doors with their keys, side rooms, and a way from the start
to the exit that can always be walked. Stepping on the exit leads to the next floor.

## A first floor

```csharp
using Microsoft.Xna.Framework.Input;

var cellar = context.AddRandomFloor("cellar", Game.World.Rooms.NewId(0x14));
cellar.LookLike(Game.World.Rooms[(RoomId)0x71]);          // its walls, floor and colors

cellar.Add("start").Part = FloorPart.Start;
cellar.Add("exit").Part = FloorPart.Exit;
cellar.Add("vault", room => room.Torches.Add(new RoomTorch(30, 30))).Part = FloorPart.DeadEnd;

var den = cellar.Add("den");
den.Weight = 3;                                           // three times as often
den.Shuts = true;                                         // its doors open once its enemies are beaten
den.Building = (cell, room) =>
{
    for (int i = 0; i < 2 + cell.Plan.Level; i++)          // more of them the deeper it is
        room.Sprites.Add(new RoomSprite(SpriteId.Stalfos, cell.Random.Next(10, 22), cell.Random.Next(10, 22)));
};

cellar.Locks = 1;
context.AddControl("cellar", "Go down to the cellar", "Floors that are never the same.", ControlInput.OfKey(Keys.G), null)
    .Pressed.Subscribe(() => cellar.Begin());             // Link stands on the first one
```

`Begin` needs a game being played: call it from a control as here, from a person's words, a door or an event, not while your mod loads.

A floor has small keys, a big key, a map and a compass of its own (`cellar.Dungeon`): it takes none of a dungeon's of the game. Each new floor begins without any.

Use `cell.Random` for your dice. The same seed then makes the same floor again, in save states and in replays too.

Saving and quitting ends the floor: the player starts again where the game file starts. To let them take it up again, keep `cellar.Current.Seed` and
`cellar.Current.Level` in your mod's file data, then `cellar.Make(seed, level)` and `cellar.Enter()`: the same floor, as new.

## Shapes

Rooms are not all big squares. Each empty room gets a ground of its own, with the walls of its look around it: `RandomFloor.Shape` for all of them, `FloorRoom.Shape` for one.

| Shape | What it is |
|---|---|
| `FloorShapes.Mixed` | One of the others each time (what you get if you say nothing) |
| `Chamber` | A small room with short ways to its doors |
| `Corridor` | Narrow ways from door to door |
| `Hall` | Long, across or down |
| `Bends` | A big room with some of its corners walled up |
| `Ring` | A way round a block of wall |
| `Blocks` | A big room with blocks of wall standing in it |
| `Nooks` | Chambers that run into each other |
| `Whole` | The whole room |

`FloorShapes.Any(...)` takes one of those you name. A shape of your own is a few lines:

```csharp
var hall = context.AddRandomFloor("hall", Game.World.Rooms.NewId(0x14));
var den = hall.Add("den");
den.Shape = (cell, shape) =>
{
    shape.Fill(8, 8, 16, 16);      // 16-pixel tiles: a chamber
    shape.Cut(13, 13, 6, 6);       // with a block of wall in it
};

hall.Add("vault").Shape = (cell, shape) => shape.Draw(10, 10,
    "....####....",
    "............",
    "............",
    "....####....");
```

You don't have to think of the doors. A way from each door is always there, places no door leads to are closed, and gaps too thin for a wall become floor.

What you place in a room may end up in a wall of its shape. It is then put on the nearest floor, never so that it bars the way between two doors. `Settles = false` leaves all as you
placed it.

`RandomFloor.Halls` is how often two rooms are one open hall with no wall between them. In a plan of your own, `FloorDoor.Open` sets how wide.

A room you give as a definition (`Add(name, definition)`) keeps its own walls.

## Rules of the plan

| Property | What it does |
|---|---|
| `Width`, `Height` | How many rooms the floor may be wide and high |
| `Least`, `Most` | How many rooms it has |
| `Winding` | 0 many short ways, 100 one long one |
| `Loops` | Round ways |
| `Locks` | Locked doors on the way to the exit. Their keys can always be reached first |
| `Joined` | One big room with no screen change |
| `FloorRoom.Part`, `Fits`, `Sides` | Where a room may be |
| `FloorRoom.Weight`, `Least`, `Most` | How often it comes |

`Planned` gets each plan before it is built. You can change its rooms, doors, locks and keys. If the exit could not be reached then, another plan is drawn up. `Accepts` turns a plan down.
`Plan(seed)` draws one up without building it, and `RandomFloorPlan.Draw()` shows it with letters in a log.

## On the floor

- `RoomEntered` and `Made` tell you what happens, `Here` and `Current` where Link is.
- `ExitOpens` says when the exit works, `Ended` what comes after it, and `DrawExit` how it looks.
- `ShowsMap` and `ShowsAll` are about the map in the corner. `Game.Floors.DrawMap` draws your own.
- `End()` ends the run.

Another mod can add rooms to yours: `Game.Floors.Find("YourMod.cellar")?.Add("shop")`.
