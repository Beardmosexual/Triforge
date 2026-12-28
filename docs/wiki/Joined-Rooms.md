# Joined rooms

Several rooms can be played as one: no screen change between them, and the camera goes over all of them. `SetBigRoom` joins them
([The world](The-World)). This page is about what comes after: seeing and changing each of those rooms while Link plays, also the ones he is not in.

```csharp
RoomId hall = (RoomId)0x1250;   // four new rooms: 0x1250 0x1251
                                //                 0x1260 0x1261, each with its definition
Game.World.Rooms.SetBigRoom(hall, 2, 2, openSeams: false, BigRoomRules.RoomByRoom);
```

## What each room does by itself

The game loads a big room once. So, unless told otherwise, a block that Link pushed stays there until he leaves all of the rooms, and the enemies of the last one
are already on their way as he opens the first door. The rules bring back what the game does as it loads a room:

| Rule | |
| --- | --- |
| `BlocksReturn` | Pushed blocks go back once Link is in another room. Where a block opened something, it stays: the game tells by the room's tags, so a mod that takes them off gets its blocks back. |
| `FloorsReturn` | The floor that fell away is whole again. |
| `EnemiesReturn` | Enemies are put back at their places as he leaves. The beaten ones stay beaten. |
| `EnemiesWait` | They stand still until he comes in. |
| `OwnEnemies` | A door that asks for every enemy beaten counts its own room's only. |
| `LocksOpenBothSides` | A lock between two of the rooms, opened from one, is open in the other. |
| `OwnPictures` | Its enemies are drawn with the pictures of their own room. |
| `OwnColors` | The same, and in the colors of their own room too. |

`RoomByRoom` is all of them but `OwnColors`, which the game does not do from room to room. Take the ones you want: `BigRoomRules.EnemiesWait | BigRoomRules.OwnEnemies`.

## Reading and changing a room

`Game.World.BigRoom` is the big room Link is in, or null. Each of its rooms is a `BigRoomPart`.

```csharp
if (Game.World.BigRoom is { } big && big[(RoomId)0x1261] is { } treasury)
{
    treasury.OpenShutters();             // as the game opens them; OpenShutters(atOnce: true) with no movement
    treasury.IsAsleep = false;           // its guards wake up
    treasury.Sprites.First().Remove();   // one less
}
```

A bridge over a pit in the next room, made of the floor beside it:

```csharp
if (Game.World.BigRoom?[(RoomId)0x1261] is { } part)
    for (int x = 12; x < 34; x++)
        for (int y = 31; y < 35; y++)
            part.SetTile(x, y, part.Tile(10, y));
```

A `RoomTile` is a picture and what it does (`TileBehavior`). The change shows at once, and lasts until Link leaves the big room.

- **What Link did:** `PushedBlocks` (from where, to where), `PutBlocksBack()`, `HasFallenFloor`, `MendFloor()`, `WasVisited`.
- **Doors:** `Doors`, each with its `Side`, its `Type`, `IsOpen`, `HasLock`, `Unlock()`, and `OtherSide`, the door it faces in the next room.
- **Ways out:** `HoleDestination`, `StairDestination(n)`, `SetStairDestination(n, room)`.
- **Enemies:** `Sprites`, `IsCleared`, `IsAsleep`, `ResetSprites()` (`revive: true`: the beaten ones too), `IsBeaten(n)` and `SetBeaten(n, true)` by their place in the room's list.
- **All else:** `part[address]`, for the bytes of the game's memory that each room has its own value of (`BigRoomPart.Keeps(address)`).

Doors, locks and sprites that are set up anew take the game's own code: they are done on the next frame that Link can move.

## Knowing where Link is

```csharp
Game.Events.World.RoomChanged.Subscribe(e =>
{
    if (Game.World.BigRoom?.LinksPart is { } part)
        Game.Log.Write("MyMod", $"{part}, {part.Sprites.Count()} there");
});
```

`RoomEntered` is raised once for the whole big room. `RoomChanged` comes each time he walks into another of its rooms.

## Which room a sprite belongs to

A sprite of a room's list belongs to that room wherever it goes: its key, its doors. `sprite.HomePart` tells which, and can be set, also for one that your mod made.
`sprite.ListPlace` is its place in the list.

The game itself has places for 16 sprites. Triforge puts the others in extra ones, where nearly all of them work as well. For one that does not:
`sprite.TakeGameSlot()`, if `Game.Actors.FreeGameSlots` is not 0. `LeaveGameSlot()` gives its place back.

## Rooms with other enemies

The game has the pictures of one room's enemies loaded at a time (`RoomDefinition.SpriteGraphics`): those of the room Link came in by. With `OwnPictures`, each of the
rooms can have its own, so that Stalfos and Pengators can stand in two rooms side by side. A single sprite can be drawn as in any room, in a big room or not:

```csharp
if (Game.Enemies[EnemyId.Pengator].SpawnAnyway(Game.Link.X + 40, Game.Link.Y) is { } guest)
    guest.PicturesFrom = Game.World.Rooms[RoomId.IcePalaceB1BigKey];   // null: as the others again
```

What it makes, such as its shots, is drawn the same way.

## Putting a room's blocks and torches back

`BigRoomPart.PutBlocksBack()` takes the blocks Link pushed back to where they stood. `Room.PutObjectsBack()` also does it for a room he is not in, with the
blocks that fell to another room and the torches: the room has what its definition gives it.

```csharp
Game.World.Rooms[(RoomId)0x1261].PutObjectsBack();
```

## A room that is a copy of the game's

Joining the game's own rooms takes copies of them, with new numbers. Say which one a copy stands for, and it is that room for all else: its chests, its keys, and what the
game does there only:

```csharp
RoomId copy = (RoomId)0x1250;
Game.World.Rooms[copy].Set(Game.World.Rooms[RoomId.SwampPalace1FEntrance].Definition);
Game.World.Rooms[copy].StandsFor = RoomId.SwampPalace1FEntrance;
```
