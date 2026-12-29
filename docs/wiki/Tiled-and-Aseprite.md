# Tiled and Aseprite

A mod can use the files of two programs many game makers draw with, as they were saved: maps from [Tiled](https://www.mapeditor.org) and drawings from
[Aseprite](https://www.aseprite.org). There is nothing to export. Save the file while the game runs, and the game shows the change.

## A map from Tiled

Put the map, its tilesets and their pictures in the mod's folder, then put the map somewhere:

```csharp
var cellar = context.LoadTiledMap("Maps/cellar.tmx");
cellar.PutInRoom(RoomId.LinksHouse);                    // from the room's top left; or at (x, y), in pixels

var garden = context.LoadTiledMap("Maps/garden.tmx");
garden.PutOutdoors(null, 2304, 3584);                   // the game's overworld, at a world place as Game.Link.X / Y

ModWorld isle = context.LoadTiledMap("Maps/isle.tmx").MakeWorld(context, "isle");   // a world of its own
Game.World.ModWorlds.AddWarp(AreaId.LinksHouse, 20, 40, 2, 2, isle, isle.AddExit(0, 14, 18));
```

`.tmx`, `.tmj` and `.json` are read, with their tilesets (`.tsx`, `.tsj` or inside the map), templates, groups, infinite maps, turned and mirrored tiles,
animated tiles, image layers, tints, opacity and blend modes. The map is orthogonal, with tiles whose size is a multiple of 8.

### Layers

A layer goes on the ground, under Link. To put one elsewhere, give it a class, or a property `layer`, with the name of a [TileLayer](TileLayer): `Top` is over Link
(roofs, tree tops). A property on a group counts for all that is in it.

| Property of a layer | |
| --- | --- |
| `layer` | `Ground` (without it), `GroundHigh`, `Upper`, `Top` |
| `behavior` | What its tiles do when they say nothing themselves |
| `drawn` | `false`: not drawn, its tiles only do what they do (a layer of walls) |

A layer hidden in Tiled is left out, with its tiles and its creatures.

### What a tile does

Give the tile a class, or a property `behavior`, in the tileset: a name of [TileBehavior](TileBehavior) (`Solid`, `DeepWater`, `ThickGrass`, `Spikes`, `Pit`...), or the
number of any other the game has. Three things go without saying:

- Shapes drawn in the tile collision editor are walls. With a class too, the shapes do what the class says.
- A tile that fills its place is a floor, whatever is under it: grass drawn over water is walked on.
- A tile with holes (a flower, a fence) leaves what is under it as it is.

`Game` leaves the game's own there. An object that is a shape (a rectangle, an ellipse, a polygon) with one of these names as its class does that to the ground under it.

### Creatures and places

An object whose class is a type of creature puts one there each time Link comes in: a game's (`Octorok`) or a mod's (`Slime`). A point, a shape or a tile will do;
its middle is the creature's. The property `health` gives it another health.

The other objects are yours. Give them a name or a class:

```csharp
var place = context.LoadTiledMap("Maps/cellar.tmx").PutInRoom(RoomId.LinksHouse);
place.LinkEntered.Subscribe(o => context.Log($"Link is on {o.Name}: {o.Properties.Text("text", "nothing to say")}"));
place.Spawned.Subscribe(e => e.Sprite.Health += 2);
var (x, y) = place.PlaceOf(place.Map.Object("chest"));   // in world pixels, its middle
```

`place.Remove()` takes the map away. `map.Problems` lists what is not shown as in Tiled (the mods' log says it too).

### The tiles themselves

`TiledTileset.Load(path)` reads a tileset, and `map.Tilesets` are those of a map. Neither needs a running game, so a tool can use them too.

| Call | What it gives |
|---|---|
| `Image`, `ImageOf(tile)` | The whole picture, or one tile's |
| `AnimationOf(tile)`, `TileAt(tile, milliseconds)` | Its frames and their times, and the one seen at a moment |
| `ShapesOf(tile)` | The collision shapes drawn on it |
| `PropertiesOf(tile)`, `BehaviorOf(tile)` | Its properties, and what it does in the game |

A layer has its `Opacity`, `Tint` and offset, and `CellAt(column, row)`.

## A drawing from Aseprite

`.aseprite` and `.ase` are read with their layers, groups, blend modes, linked frames, tilemaps, tags and slices, in color, in gray or with a palette.

```csharp
var slime = context.LoadAseprite("Content/slime.aseprite");
Game.Sprites[SpriteId.Octorok].Look = slime.Look("hop");        // a tag, with the time of each frame as it was drawn
```

- **Four directions:** with tags named `walk-down`, `walk-up`, `walk-left`, `walk-right`, ask for `walk`. Left or right alone is enough, the other is its mirror.
- **Its place:** the middle of the drawing's bottom edge is where the creature stands. A slice named `body` says otherwise: it is put on the 16 x 16 pixels of its place.
- **One file, many looks:** `Layers` picks what is shown, hidden in Aseprite or not. `TagOf` picks the tag by what the creature does.

```csharp
var file = context.LoadAseprite("Content/guard.aseprite");
Game.Sprites[SpriteId.GreenSwordSoldier].Look = new AsepriteLook(file, "walk")
{
    Layers = new[] { "body", "helmet" },
    TagOf = guard => guard.DistanceTo(Game.Link) < 32 ? "strike" : "walk",
};
```

Elsewhere, `file.Image` holds the frames side by side for all that takes a [ModImage](ModImage), and `file.FrameAt("walk", milliseconds)` says which to show.
`context.LoadImage("Content/slime.aseprite")` works too.

## With no code

In a [data file](Data-Files):

```json
{
  "maps":    [ { "file": "Maps/cellar.tmx", "room": "LinksHouse" } ],
  "enemies": { "Slime": { "health": 3, "look": { "image": "Content/slime.aseprite", "tag": "hop" }, "behavior": { "wander": { "speed": 8 } } } }
}
```

The `Slime` objects of the map are these slimes.

## Good to know

- The game shows 32,768 colors, and a pixel of a map is there or not: a soft shadow is mixed with what its map has under it on the same layer of the game, not with what
  another layer shows.
- What Link stands in follows the map at once when it is saved. A map put in a room for the first time has its walls from the next time he comes in.
- Tiled can pack tiles with Zstandard. Choose CSV or Base64 (zlib) instead (Map, Map Properties, Tile Layer Format).
- Turned objects are shown straight, and a layer's parallax is not kept.
