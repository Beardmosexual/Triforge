# Enemy encounters in map events

Start in **Database → Enemies → Attacks & AI** to create reusable patterns and assign enemy defaults. For a specific fight, place **New event → Enemy encounter** on the map and open the event page's visible **Attacks & AI** card. Choose the base enemy or an Enemy Studio variant, then inherit its default, select a shared pattern, or customize a local override. Keep enemy AI and combat enabled on the page. See the [attack pattern guide](EnemyAttackPlans.md) for projectile, melee and bullet-hell sequences.

Commands remain available for changes during the fight. **When entering the map** runs setup commands once on entry; those commands can target **This event's enemy**. New quick encounters inherit their database settings without requiring an AI setup command.

The command library's **Enemy actions** group connects events to Enemy Studio variants, tactical AI, palettes and projectiles. **Animation & effects** works with enemy and ordinary event actors. With a separate controller event, begin with **Select an enemy on the map** or **Spawn an enemy or variant**, then use **Selected or spawned enemy** in the cue controls. Selection belongs to that running event, including common-event calls.

An example ranged encounter:

1. Choose the base enemy on the page, or spawn a saved Enemy Studio variant. This chooses native AI and initial stats.
2. **Set enemy tactics: Keep back**, distance 96, sight 256.
3. Optionally **Change enemy appearance** to another enemy's walking pictures or variant custom art. Native AI, health and contact damage stay with the original actor.
4. **Change enemy palette**: choose a matching preview source, select a swatch, enable its override and edit RGB. Copy preview palette transfers all fifteen colors. Unchecked swatches keep current colors.
5. **Set enemy attack pattern: Fan**, Fireball, 3 shots across 60 degrees, wind-up 30, rest 90. Volleys 0 repeats; a positive number finishes after that many volleys.
6. **Restore enemy control** restores behavior, appearance and palettes and stops scripted attacks and animations. Trait changes remain until explicitly removed.

| Action | Settings |
| --- | --- |
| Select an enemy on the map | Type, tile and radius; nearest living enemy on the player's floor |
| Spawn an enemy or variant | Base enemy AI or saved Enemy Studio variant, tile |
| Change enemy movement | Restore, still, watch, wander, chase, hunt, flee, keep distance; speed and radius |
| Set enemy tactics | Native/previous AI, rush, flank, circle, keep back, ranged alignment, retreat, hide, stand still, look around, wander, pathfind; speed, distance and applicable sight |
| Change enemy appearance | Base walking pictures or variant custom look; size; optional variant palette |
| Change enemy palette | Per-enemy indexed colors, picture preview, swatches and RGB; restore |
| Fire a projectile | Prepared fireball/bone or game projectile, speed and aim |
| Set repeating projectile attack | Simple interval, speed, range and aim; interval 0 stops |
| Set enemy attack pattern | Single, fan, ring or burst; count, fan width, shot gap, wind-up, rest, finite/repeating volleys, rotation and range |
| Design enemy attack plan | Visual sequence of projectile formations, melee attacks and recovery phases; presets, replay, scrubbing and a movable target |
| Stop enemy attack plan | Clear the plan's bullets and native shots, and restore its previous movement and appearance |
| Change an enemy trait | Add, remove or clear existing Enemy Studio traits; Huge/Tiny are exclusive |
| Play an actor animation | Named custom art, captured native motion, or an individual native pose; once/loop and optional wait |
| Flash an actor’s colors | Two temporary tints, frames per color, repetitions and optional wait |
| Explode an actor | Native blast at the actor, with a choice to keep it or remove it for this visit |
| Play a visual effect | Sparkles, sparks, dust or a named Database effect animation at an actor or tile |
| Restore enemy control | Restore previous behavior, appearance and palettes; stop scripted attacks and animations |

For multi-phase bullet hell and telegraphed melee, use the [visual attack planner](EnemyAttackPlans.md). Its **Control enemy movement** setting lets the plan own the fight or run alongside existing AI.

Tactics reuse the existing Squad/Tactics behaviors. A borrowed appearance does not transplant another native enemy's internal state: select that enemy as the base and use a separate appearance when combining them. Native attacks continue alongside the simple scripted projectile commands. Native projectiles retain their behavior after launch, so the direction preview is not a full combat simulation. Use the map's game test to play the encounter.

Speed 16 is one pixel per frame; 60 frames is one second. Pattern wind-up precedes the first shot. Rest starts after the last shot in the volley/burst. Range and floor gate the pattern clock. A new repeating attack or pattern replaces the previous scripted attack on that enemy; rest 0 stops it. Available sprite slots limit simultaneous projectiles.

Palettes apply to indexed art, including borrowed walking pictures. Custom PNG looks use their image colors; edit those in the existing art tools. The palette preview source is a reference and does not change the target's appearance. Explicit palettes 0-7 target a row; -1 uses the actor's main palette, mapped onto a borrowed appearance's main palette.

For a reaction sequence, start with **New event → Touch reaction**. Its Player touch page runs Show text, Flash an actor’s colors with Wait until finished enabled, then Explode an actor. To keep it gone on future visits, set a self switch and add a later page that requires that switch. Test draft starts a real game so you can walk into the actor and see the timing.

**Play an actor animation** previews named animations from the actor’s **Database → Look**, including imported variant art. Captured native pictures come from the sprite API. Use an AI or movement command when the actor should change how it moves or attacks. A missing animation leaves current playback alone. Choose Restore the normal look to stop a loop. Single playback restores the previous look when its frames finish.

Missing/dead targets and missing variants write a game-log diagnostic and leave other actors alone. Map-entry commands wait briefly for native initialization. A missed selection clears the previous target. Actor identity prevents a reused sprite slot from inheriting a dead enemy's controls. Changes affect individual live actors and never rewrite the source variant.

Use matching editor and game builds. `--enemyactions` checks command UI, JSON, cancel, quick encounters, native initialization, targeting, slot reuse, tactics, borrowed appearances, palette rendering/restoration, prepared projectiles, patterns, traits and animation timing. `--enemystudio` checks the existing variant authoring workflow. The suite no longer requires Story Overview.
