# Campaign Studio: maps, events and encounters

Start with a map and **Events (F7)**. The normal workflow is to place or select an event, edit it in context, and try it in the game. Campaign keeps shared authoring state in one place. It uses the existing event book.

## Make and edit a map event

1. **On this map** lists authored events and loaded map objects. Search or select an entry to locate and inspect it. Double-click an entry or an event on the map for its full editor.
2. **+ New event** offers Person, Message/sign, Treasure chest, Door/travel, Enemy encounter and Blank event. Choose a template, then an empty tile. Escape cancels placement. Completing an event returns to selection.
3. Read **When it runs**, **Only if...** and **What happens in order**. The appearance header identifies the actor and expands to reveal its graphic and movement. State-page tabs describe conditions; the last matching page is active.
4. Dialogue can be edited directly in the map inspector. Leaving the field groups that typing session into one undo step. The full event editor has **Add command** for other actions.
5. **Apply** keeps the event window open; **Done** returns to the map. **Save** writes the project to disk. **Cancel** discards the current draft, including a draft that has been tested.

## Try unsaved edits

The event editor's map preview shows the event in gold and a temporary player start in green. Click the preview to choose a nearby test start, then **Test draft / F9**. The editor copies the current project and unsaved edits to a disposable test project and launches the matching game. The event window stays open.

Close the game or choose **Stop test** to continue editing. Stopping or closing the event while its copy is being prepared cancels the pending launch. The temporary start does not change the project's permanent game start, and a blank campaign can test an event before that permanent start has been set.

Normal triggers and game conditions still apply. Selecting a conditional page does not force it to run. This preview does not provide per-test switch/variable overrides or a live save-state debugger. Those controls are deferred.

## Campaign and the loaded game

**Campaign** organizes progress switches, variables, shared events and event-page conditions. **Where used** shows references, and event-state entries link back to the map. Commands change values during play; conditions select pages using those values.

Loaded native objects and interaction indexes provide context. They do not turn every original cutscene into a freely editable script. Original choreography remains engine-owned. The earlier Story Overview, graph and scene stage are preserved behind `--legacy-story-overview`; see [the deferred-work note](STORY-OVERVIEW-DEFERRED.md).

## Enemy defaults and individual fights

Use **Database > Enemies/Bosses > Attacks & AI** to create a reusable attack pattern and assign a default. Base enemies and Enemy Studio variants expose the same tools; a variant can inherit its base enemy's settings. Native map enemies use defaults without a setup script.

An **Enemy encounter** event has its own visible **Attacks & AI** card. Keep the default, select another shared pattern, or make a local copy for that event state. The source label updates when inherited settings become an override. Turning off **Enable enemy AI and combat on this page** makes the actor peaceful.

Editing a shared pattern affects all of its assignments. A local copy affects only its current definition or event page. Changing state pages replaces the page's combat settings. Explicit enemy-control commands can override defaults during a fight.

The visual planner supports projectile, melee and recovery phases, presets, duplication/reordering, warnings, whole-plan or phase rehearsal, scrubbing, stepping and a movable target. See [attack plans](EnemyAttackPlans.md) and [enemy commands](EnemyActions.md).

## Current limits

- Rehearsal models timing and hit geometry in open space. It omits scenery and native AI. Planned bullets pass through scenery; native projectiles keep their engine behavior, and walls can shorten a lunge. Test the actual map for encounter balance.
- Plans have up to 32 phases. Planned bullet limits are 512 per enemy and 2,048 per map. Scrubbing covers the first 60 seconds; playback can continue beyond it.
- Borrowed artwork and palettes do not transplant another enemy's internal AI state. The chosen base enemy remains responsible for its native behavior.
- The deferred scene stage is a storyboard for supported commands, not a complete game simulation. A general nested scene/container editor is not finished.
- Windows automated UI and engine checks cover the workflow. Full campaign playthroughs, manual combat balancing and other desktop platforms still need hands-on validation.

For hill/ramp artwork made with earlier versions, **Paint > Hills & ramps > Rebuild saved edges** prepares an undoable repair preview while retaining authored height, ramp and collision data.
