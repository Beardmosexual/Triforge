# Story Overview — deferred

Azakaela chose to park Story Overview on December 29, 2026 because its growing graph, outline, stage and inspectors made authoring hard to follow. The current product direction is a custom campaign made primarily through the map and the RPG Maker-style event editor.

Normal startup opens map events. Campaign is a small index of progress switches, variables, shared events and event-page conditions. These use the existing event book; they are not a second scripting system or a save-game state editor.

## Preserved return point

- The visual Story implementation is retained in the `MainWindow.Story*`, `MainWindow.SceneStage`, `MainWindow.SceneRehearsal` and `MainWindow.SceneTest` partials.
- The last Story/terrain baseline is local commit `ff2ac61bf5ace448bacfc253438097f0d5d23236` (Story work began at `f29d996b7f58b920b8a5f29cf17f7baff65ecc19`).
- `--legacy-story-overview --story-overview` deliberately enables the deferred view. Add `--scene-stage` to open its scene editor. Old `--story-overview` shortcuts alone now use normal map authoring.
- Legacy graph and scene tests must also use `--legacy-story-overview`. `--storyblank` covers the two-map scene workflow and engine replay. `--storystudio` covers the graph; `--scenes` covers original scene hooks and puzzles.
- `zelda3_events.json` and `zelda3_story_setups.json` remain intact. Parking the UI neither deletes events nor converts page conditions, commands, globals or preview setups.
- Specialized NPC and room-puzzle tools remain available. Enemy command extensions belong in the normal event editor.

## Before returning to visual Story work

1. Make a short custom campaign comfortably from maps, event pages, shared switches and reusable commands. Validate discoverability with Azakaela before expanding the surface.
2. Agree on a single concrete scene-authoring interaction that improves that workflow. Keep the map and event editor as the clear starting point.
3. Review the preserved scene stage's limits: it is a storyboard for supported commands, not collision, native AI or a complete game-state simulation. Native original cutscene choreography is still engine-owned.
4. Revisit nested containers, motion and state exploration incrementally. Do not restore every old panel or graph by default.
5. Preserve transactional drafts, Cancel, undo/redo, event IDs, cross-map dependencies and save/reopen behavior when reconnecting any visual tools.
