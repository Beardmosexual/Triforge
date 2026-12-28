# Reviewing Paint and Generate in GD Editor

Start with a disposable project field on the visible, unlocked lower layer. Keep a backup before using an existing project. Generated terrain can add custom tilesets, linked rooms, events and per-map state. Older editors may not preserve these records.

## Try the workflows

1. In **Stamp**, sample a block with a right drag and place it. Undo. The existing sample-based terrain tool is still available.
2. Open **Paint** with T. Select Lake, choose Ellipse and drag. Check the shoreline while the pointer is down. With **Apply each stroke** off, subtract with a right drag and change between **Tool library** and **Canvas first**. The draft should stay put. Apply it, then undo.
3. Pin a brush, switch to Canvas first and use Tab to hide or show its settings. The previews are examples drawn from local data. Placement, adjacent tiles and brush settings affect the final stroke.
4. Open **Generate**. Try Terrain with a fixed seed and change one layer while another is locked. Cancel and try World, Village, Encounters, Dungeon or Cave. Wilderness opens a landscape brush in Paint.
5. On a field with a tunnel through a ridge, use **Paint > Nature > Regions** to draw a mountain surface across the ridge. Check both entrances and the roof. Apply, undo, redo, save and reopen. In Test Play, check travel through the tunnel and across the roof separately.

## Code guide

- The editor starts in MainWindow.Workflows.cs. PaintPanel, BrushSamples and ShapePaint handle selection, thumbnails and on-map previews. BlendSheet stores additional generated art in project-local tilesets.
- Generator, FieldRoutes, Continent, Village and Dungeons contain the generator entry points. TunnelMouth handles the arch artwork. FieldCrossings handles passage traversal at runtime.
- By default, World creates regions and two-way roads. Check the preview with population off. Each biome starts at zero. Enable population and raise a rate to request buildings with linked interiors or native enemies. Villagers and shops require a separate choice. Open borders, a second world with paired portals, and changing the starting map are independent options.
- Clearing existing scenery and connecting interiors in Structures and Village require explicit selection. Dungeon and cave sliders start with no enemies or treasure. Dungeon doors start open. Manually assigning a room purpose can add a guard or chest.
- Test in a fresh project. An earlier experimental build used extra event, save and room data for campaigns and combat. This branch does not migrate those experimental projects.
- Runtime support covers custom map layers, crossings, animated terrain, optional atmosphere, regional navigation and home doors. Standard event commands implement ordinary enemies, residents and shops. ApiCheck compiles the public mod paths without TRIFORGE_ENGINE. It does not exercise the engine-only rendering and collision paths.

## Reproduce the native checks

Build Triforge.sln in Release. Run the editor from its Release output using local assets and a fresh disposable directory per invocation.

    dotnet TriforgeEditor.dll --selftest <new-directory> --assets <local-assets> --maps a:2c --brushfield --routes

Repeat with --blend, --crossings, --regions, --generator, --structures, --village, --continents and --drawdungeon in place of --routes. Run --terrainbrush and --surfaceblends without --brushfield. Read selftest.txt in each directory. Keep generated maps, test data, images and local assets private.
