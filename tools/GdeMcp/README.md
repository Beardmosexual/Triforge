# gde-mcp

An MCP server (stdio) with which a program that speaks MCP draws sprites, makes monsters, people, bosses, effects and spells for Triforge, looks at them,
tries them in the real game and packs the mod. No package is needed: it speaks the protocol itself (both the 2025 and the 2026-07-28 one).

    dotnet build tools/GdeMcp -c Release -o OUT
    OUT/gde-mcp.exe --config CONFIG.json     (the command to give to the MCP client)

CONFIG.json (`config.sample.json`): `root` the folder all projects lie in (nothing outside it is written), `assets` the game data made
from your own ROM, `game` a built Triforge, a copy of its own (one copy per folder runs at a time: with the game open, `play` cannot start;
while a `play` or a build runs, the server answers nothing else). Optional: `repo` (found by itself from OUT inside the repository), `build` words put before a
build's command (a queue), `play` the whole command that runs the game, with `{exe}` `{profile}` `{assets}` `{seconds}` (a hidden desktop).

## How it goes

`guide` tells the program all of this. `project_create` → `sprite_create`, `sprite_draw`, `sprite_preview` (look, correct, look again) →
`creature_set`, `effect_set`, `spell_set` → `game_map`, `place` → `validate` → `play` (pictures and a GIF of the real game) → `mod_build`.
Every call that writes can be taken back (`project_undo`, 60 steps), but `editor_export`: what was there before it is kept in `.gde/editor-backup`.

A project is a normal mod (`gde.json`, C#, Content). Drawings are real Aseprite files in `Art/`: a pixel artist opens them, changes them,
saves, and the next build has the change; new ones come in by `sprite_import` (.aseprite, or a PNG sheet).
`editor_export` puts a creature's looks into a GD Editor project as an enemy of its own; talk, phases and shots only exist in the mod.

## Where what is

- `Bridge/EditorBridge.cs`: the only file that calls the editor and the API. When they change, this is what to look at.
- `Runtime/`: the C# put into each mod (`GdeKit.cs` plays Content/gde.json; `GdeProbe.cs` only in `play`'s build). API 14.19 or later.
- `Art/`, `Tools/`, `Rpc.cs`, `Project.cs`: drawing, tools, protocol, safe files. No Triforge code in them.
- `client/gde.py`: a small client for scripts. `client/check.py`: the check (`python check.py EXE CONFIG`; it needs Pillow).
- `demo/make_demo.py`: makes the demo mod "Haunted Pantry" from nothing. All its art is original.
