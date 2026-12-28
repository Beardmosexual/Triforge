THE LOOP
1. project_create or project_open. 2. sprite_create: canvas, ramps, layers, animations. 3. sprite_draw, then sprite_preview, and again: most drawings need three rounds or more. sprite_info measures what eyes miss.
4. effect_set, creature_set, spell_set. 5. place (game_map shows the room with a grid). 6. validate, mod_build. 7. play: spawn it beside Link, force each move, look at the pictures. 8. mod_build with package.
project_undo takes back any call but editor_export (what was there before it is kept in .gde/editor-backup). A failed call changes nothing.

RULES
- Original art only: never the game's, never another's. No ROM and no game data in the project.
- A person's own drawing comes in with sprite_import (.aseprite as it is, or a PNG sheet) and goes out with sprite_export. Art/NAME.aseprite is an ordinary Aseprite file: whoever has Aseprite can open and save it there; the tools read it again each time.
- Tags are the animations. Used by name: idle, walk, hurt, death, talk, fidget, sleep, and whatever a step's "anim" says. walk_up, walk_down, walk_side are taken by the way it goes, when they are there.
