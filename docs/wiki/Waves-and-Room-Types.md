# Waves and room types

Two things that go well together: **waves**, groups of enemies that come one after the other, and **room types**, kinds of rooms you make once and give to
as many rooms as you like: beat all the waves, hold out for a minute, light the torches in the right order, and what you invent.

```csharp
var pit = context.AddWaves("pit");
pit.Add("Scouts").With(Game.Enemies[EnemyId.Octorok], 4);
pit.Add("The big one").With(Game.Enemies[EnemyId.Octorok], 1, Game.Traits.Huge, Game.Traits.Fire);

Game.World.Rooms[RoomId.LinksHouse].Types.Add(Game.RoomTypes.Waves, ("waves", pit)).Add(Game.RoomTypes.FallingFloor);
```

## Waves

A [WaveSet](WaveSet) is a whole fight. List its waves, give it a budget, or both: those listed come first, then those the budget picks.

```csharp
var raid = context.AddWaves("raid");
raid.Add().With(Game.Enemies[EnemyId.GreenSwordSoldier], 3).With(Game.Enemies[EnemyId.BlueSwordSoldier], 1);
raid.Budget = new WaveBudget(points: 6, grow: 2)                                       // 6 points for its first wave, 2 more for each after
    .Choice(Game.Enemies[EnemyId.GreenSwordSoldier], 1)
    .Choice(Game.Enemies[EnemyId.BlueSwordSoldier], 3, fromWave: 3);
raid.Total = 10;                                                                       // null: with a budget they never end
raid.Where = WavePlaces.Around(96);
raid.Behavior = Behaviors.Hunt(12);
raid.Cleared = run => Game.Link.Rupees += 50;
raid.Start();                                                                          // here and now, in a room or outdoors
```

| Part | What it is |
|---|---|
| `Rest` | Frames of rest before each wave (120). |
| `MaxAtOnce`, `Every` | Most there at once (8; the others come as those are beaten), and the frames between two that come (15). |
| `TimeLimit` | After so many frames the next wave starts, though some are left. |
| `Warning` | For so many frames a glitter shows where one is about to appear (40). |
| `Where` | `WavePlaces.Anywhere()` in sight, `Around(radius)` Link, `At(points)` of the room or area, or `By(your code)`. |
| `Behavior` | What they do in place of their kind's behavior: a [squad](Squad), so that the wave fights as one. |
| `InOrder` | They come in the order listed instead of mixed. |
| `WaveStarted`, `WaveCleared`, `Cleared`, `Spawned` | Your code. |

A single [Wave](Wave) may have its own `Rest`, `MaxAtOnce`, `Every`, `TimeLimit`, `Where` and `Behavior`. Whatever is a kind of creature can come: a type of the
game, your own, a [breed](Enemy-Traits), each with traits.

`pit.Running` is the fight going on ([WaveRun](WaveRun)), for what you show on screen: `Number`, `Total`, `Left`, `Alive`, `Beaten`, `State`, `Time`, and `Stop()`
and `EndRest()`. Every mod hears of every fight in `Game.Events.World`: `WaveStarted`, `WaveCleared`, `WavesCleared`. A fight ends when Link leaves the place.

## Room types

The ready ones, in [Game.RoomTypes](RoomTypeRegistry):

| Type | Its goal | Settings |
|---|---|---|
| `Clear` | Beat every enemy of the room. | |
| `Waves` | Beat all the waves. | `waves` (a `WaveSet` or its id), `from` (1) |
| `Survive` | Hold out. | `seconds` (60) |
| `TimeLimit` | Lost when the time is over first. | `seconds` (60) |
| `NoHits` | Lost when Link is hurt more often. | `hits` (0) |
| `TorchesInOrder` | Light the torches in the right order; a wrong one, and all go out. | `order` (their numbers, 0 the first) |
| `FallingFloor` | None: the floor falls away, never right under Link. | `after` (3 seconds), `every` (40 frames), `warning` (40), `most` (60 pieces) |

Give a room as many as you like, each with settings of its own there:

```csharp
var room = Game.World.Rooms[RoomId.LinksHouse];
room.Types.Add(Game.RoomTypes.Survive, ("seconds", 30)).Add(Game.RoomTypes.FallingFloor, ("every", 20)).Add(Game.RoomTypes.NoHits, ("hits", 3));
room.Types.Once = true;                      // once won, it stays won in that game file
room.Types.WhenLost = RoomLoss.StayLost;     // instead of starting over after two seconds
```

The room starts once Link is well inside. It is **won** when every goal is reached, and **lost** as soon as one type says so. With a type that shuts them
(`Clear`, `Waves`, `Survive`), its shutters shut until then: doors of the kind `RoomDoorType.Shutters`. A room that starts over keeps the enemies Link has
beaten away: `Clear` is then won with those that are left. Chests stay hidden until it is won when one of its types has
`HidesChests`. Say what a hole in the floor does with [`RoomDefinition.PitsHurt`](RoomDefinition): hurt Link, or let him fall to the room below. With neither, the floor of `FallingFloor` stays.

In [joined rooms](Joined-Rooms), each room has its own types. They start when Link walks into that room, and move its doors only. While one is going on, the others wait.

To grade the fight, see [Fight scores](Fight-Scores).

## A type of your own

```csharp
var circle = context.AddRoomType("circle");
circle.Name = "Hold the circle";
circle.ShutsDoors = true;
circle.Settings.Set("seconds", 6);                                                     // unless a room says otherwise
circle.Updated = part =>                                                               // each frame while it is played
{
    if (Math.Abs(Game.Link.X % 512 - 248) < 40 && Math.Abs(Game.Link.Y % 512 - 240) < 40)       // the middle of the room
        part.Data.Set("held", part.Data.Get("held", 0) + 1);
};
circle.ReachedWhen = part => part.Data.Get("held", 0) >= part.Get("seconds", 6) * 60;
circle.Won = part => Game.Sound.PlayEffect(SoundEffect.Secret);
```

| Part | What it is |
|---|---|
| `Settings` | Their names and what they are when a room does not say. |
| `StartsWhen` | When it begins; nothing: once Link is inside. |
| `ReachedWhen`, `LostWhen` | Its goal, and what loses the room. A type may have neither. |
| `TimeLeft` | Frames left, for what shows them. |
| `ShutsDoors`, `HidesChests` | What the room does until it is won. |
| `Entered`, `Started`, `Updated`, `Ended`, `Won`, `Lost` | Your code. |
| `With` | Another type that comes with it, with settings. |

Your code gets a [RoomPart](RoomPart): `Get("seconds", 60)` is a setting as this room has it, `Data` your own notes for this try (kept in save states), and `Play` the whole room
([RoomPlay](RoomPlay)): `Start`, `Win`, `Lose`, `OpenDoors`, `ShutDoors`, `ShowChests`, `DropFloor`, `MendFloor`, `Time`, `Hits`, `Tries`.

`Game.RoomTypes.Playing` is the room Link is in, null when it has no type. `Game.Events.World` tells `RoomStarted`, `RoomWon` and `RoomLost`. Another mod's type:
`Game.RoomTypes.Find("TheirMod.circle")`, null when that mod is not there.

## In a file

All but your own code, in a [data file](Data-Files):

```json
{
  "waves": {
    "gate": {
      "name": "The gate", "rest": 45, "atOnce": 5, "where": { "around": 88 }, "behavior": "hunt",
      "list": [
        { "enemies": [ { "type": "GreenSwordSoldier", "count": 3 } ] },
        { "name": "The captain", "where": { "at": [[256, 176]] }, "enemies": [ { "type": "BlueSwordSoldier", "traits": ["huge", "fire"] } ] }
      ],
      "budget": { "points": 4, "grow": 1, "choices": [ { "type": "GreenSwordSoldier", "cost": 1 }, { "type": "BlueSwordSoldier", "cost": 2, "fromWave": 4 } ] },
      "total": 6
    }
  },
  "roomTypes": {
    "siege": { "name": "The siege", "hidesChests": true, "with": [ { "type": "waves", "waves": "gate" }, { "type": "timeLimit", "seconds": 120 }, "fallingFloor" ] }
  },
  "rooms": { "LinksHouse": { "types": [ "siege", { "type": "noHits", "hits": 5 } ], "once": true } }
}
```

A fight, its enemies and the room are kept in save states. In a room that was left, everything starts anew, unless it was won `Once`.
