# The 3D view (a trial, off by default)

The world the game has in its memory, built and lit in three dimensions, in place of the game's flat picture. It is a start to
build on, not something to play with yet. Nothing in the menus or the launcher turns it on: `--TF_3D=1` does.

- **Off** (always, unless asked for): `WorldView.Make` is null, `Triforge.View3D.dll` is not loaded, no shader of it is read, and
  each hook is one test for null. It adds that library and four small shader files to the program's folder.
- **On**: the game runs as ever and draws its own picture too. The view reads that moment, builds the world and draws it; the
  HUD, the texts and the menus are the game's, laid over it. Maps, the title and mode 7 stay flat. An error in it is logged
  (`[3D]`) and the flat picture is back for the rest of the run.
- **Android** leaves it out: its project compiles neither `Program.cs` nor this library (the shaders are in the shared content list).

## How it works
`Triforge.Presentation/WorldView.cs` is all the program knows. `Program.cs` says who makes one; `HdLayers.Choose` asks whether it
shows (`OtherWorld`), `FrameRenderer` lets it read once the PPU drew, `ShaderPipeline` lets it draw. The rest is `src/Triforge.View3D`:

| File | What it does |
|---|---|
| `Scene3D` | The view itself: reads, builds, draws, gives up when something fails |
| `Stage` | What the parts share, and `Part`, what each of them can do |
| `Ground` | A window of 96 x 80 tiles around the camera: what each shows and what it is. All that is built comes from it alone |
| `Pieces` | Which object of a room laid each tile. It lays the room once more in the game's memory and puts that memory back |
| `Atlas`, `Atlas.Rooms` | Names for tiles: a wall, a pot, a carpet. From the numbers of the room objects and of how a tile is walked on |
| `Shape`, `.Rooms`, `.Land`, `.Things`, `.Water` | The triangles. A wall's picture is stood up; what stands alone is made of its own picture |
| `Terrain` | How high the land lies outside. The game has no heights: they are worked out from the way its cliffs are drawn |
| `Houses`, `Flora` | Which tiles outside are a house, a tree, a hedge |
| `Cast` | Link, the creatures and what flies: their sprite pieces put together, standing where their feet are |
| `Lamps` | Flames found in the picture, fires, Link's lantern, the light of the place |
| `Models` | Models made by people, where there are some (below) |
| `Skin`, `Solid`, `Water`, `Finish`, `Eye` | The ground's texture, the drawing, the last pass, the camera |

The shaders are `World3D.fx`, `Cards3D.fx`, `Water3D.fx`, `Finish3D.fx` and what they include (`Common3D`, `Light3D`, `Skin3D`, `.fxh`).
Every color comes from the player's own game while it runs: nothing of the game is in these files.

## What is not good yet
- Outside: gaps around trees and houses, roof ridges in loose strips, saw-tooth shores, trees and houses are rough blocks, the light
  is too bright. The land's heights may shift when the window of tiles follows the camera (every 64 pixels).
- Inside: a dark sewer is nearly black. Water is a flat, lit surface.
- What only the flat picture has is missing: the HD effects, filters and screen effects, the weather, the mods' shaders and what
  they draw under the HUD, the color math (fog, light beams), the render resolution.
- Never tried: going from one place to another, texts, fights, bosses, Mirrored worlds, other mods, other graphics cards.
- Reading the ground costs 3 to 5 ms a picture, a new shape outside 13 to 39 ms on the main thread, which shows as a hitch.

## Models
There are none yet, on purpose: people should make them. `Models/NAME.mdl`, NAME one of `What` (`Pot`, `Chest`, `Tree`, `Sign`...), is
put into the library by the build and stands wherever a thing of that name does. Without one, the thing is made of its own picture.

A model holds no texture: a corner says which pixel of the thing's own picture it takes its color from, so that the player's game,
or a mod, colors it. The file is a ZLib stream, little endian:

| Part | Values |
|---|---|
| Head | int32 number of corners (at most 65536), int32 number of indices |
| Each corner | float x, y, z; sbyte normal x, y, z; byte `Matter`; byte how dark its folds keep it; byte how far the wind bends it; two free bytes; uint16 x, uint16 y of the pixel it is colored by, times 256, from the top left of the thing's picture (x 0xFFFF: it shows the picture as it lies there) |
| Each index | uint16, three for a triangle |

A unit is one of the game's pixels: x right, y up, z toward the eye. The origin is the middle of its foot, at the front.

## What it would need from the engine
What the view works out by itself today, slowly or by guessing, and the engine could simply tell. The most useful first.

1. **What a tile is a part of**: the room object that laid it and what lies under it (`Pieces` lays every room twice for this). Outside, the
   block's number and what replaces it once it is lifted.
2. **Heights**: a height and a shape for a tile, a room or an area, given by the engine or a mod. `Terrain` guesses them from the
   cliffs' pictures; this is the weakest part of the view.
3. **The sprites by who they are**: for each sprite piece its owner, that owner's feet and height over the floor, and which pieces are shadows.
4. **An event when a place, or one of its tiles, changes**, so that nothing has to be read and compared every picture.
5. **The camera's true place**, with motion smoothing, and how far a transition between two rooms or areas has come.
6. **More than the screen**: the tiles of the whole area and of the rooms beside, with their colors, whatever is loaded in video memory.
7. **Light as values**: which lamps burn and where, how dark a room is, fades, the hour and the weather (Living World's too).
8. **The layers apart, on request**: a room's two layers, the HUD and the texts, each by itself. (The HUD's is there: `Ppu.hudApart`.)
9. **For mods**: a public way to bring models and heights, and to put a world picture of their own under the HUD.
10. **In the GD Editor**: choosing a model for a tree, a pot or a boss, beside its picture, and setting a height.
