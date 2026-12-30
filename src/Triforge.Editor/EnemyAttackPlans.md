# Visual enemy attack plans

Open **Database → Enemies (or Bosses) → Attacks & AI**. Choose **New pattern & assign…** to design a reusable attack and make it this enemy's default. Base enemies and Enemy Studio variants both have the tab. The pattern library shows where each pattern is assigned; rename or edit a shared pattern without breaking its references, duplicate it for a new version, or delete an unused pattern.

On the map, choose **New event → Enemy encounter**, then open the visible **Attacks & AI** card on its event page. Choose a base enemy or saved variant, keep its database default, assign another reusable pattern, or customize a local copy. AI tactics, speed, preferred distance and sight are beside the pattern controls. No setup command is required.

Database defaults apply to native map enemies as well as event enemies. A variant can inherit its base enemy's default. A page override applies only while that state page is active; switching pages replaces it with the new page's settings. **Native attacks / no planned pattern** explicitly disables an inherited plan; **Use the enemy's database default** restores inheritance. Turn off **Enable enemy AI and combat on this page** for a peaceful event actor.

## Build an encounter

1. Choose **Spiral barrage**, **Aimed fan & ring**, **Melee combo** or **Mixed boss sequence**, then **Use preset**.
2. Select a phase on the left. Add projectile, melee or recovery phases; duplicate, reorder or remove them to shape the sequence.
3. Set each phase's warning, active time and recovery. **60 frames is one second.** The gold warning is harmless; red shows active melee damage. **Lock player at wind-up** leaves a predictable opening to dodge. Tracking aim follows the player's current position. **Lead Link (predict movement)** uses the existing `TargetTrack` API behind `Behaviors.ShootAhead` to anticipate where the player is going. Try it with **Moving target** during rehearsal.
4. Use **Play**, **Step**, **Restart** and the timeline. Drag the green target or enable **Moving target**. **Rehearse only the selected phase** lets you work on one block without changing the saved sequence. Scrubbing covers the first 60 seconds; Play can continue beyond it.
5. Set **Cycles**: 0 repeats; a positive number finishes. A finite default runs once for that enemy; it does not automatically restart after finishing.
6. Save the pattern and use the event page's **Test draft** or the map's **Test play** to fight the enemy in the actual level. Save the project to keep changes on disk.

**Edit shared pattern** updates every assignment using that library entry. **Preview / customize a local copy** opens an independent copy: Cancel leaves the assignment alone; saving makes it local to that enemy definition or event page. The source pattern stays unchanged. Cancel and undo also restore library edits and assignments.

For scripted changes during a fight, **Add command → Enemy actions → Design enemy attack plan** remains available. That command stores its own sequence and exposes the enemy target and **Wait for plan to finish**; waiting requires a finite cycle count and includes surviving projectiles. Explicit enemy-control commands can override page defaults. Older quick encounters contain a Native AI setup command: saving their direct Attacks & AI settings replaces that exact legacy setup, while preserving other commands.

## Projectile phases

**Planned bullets** support dense streams, fans, rings and rotating spiral arms. Adjust shots per volley, fan width, rotation per volley, interval, speed, acceleration, curve, lifetime, hit radius, damage and color. Speed 16 means one pixel per frame; damage 8 means one heart. Damage 0 makes a harmless pattern for rehearsal.

Planned bullets use their visible circles as hit areas and pass through scenery. There are at most 512 live bullets per enemy and 2,048 across the map; excess shots are skipped. A plan has up to 32 phases and a planned volley up to 64 shots.

Choose a native projectile to reuse the existing game attack. These retain their own motion, damage and collision after launch. The preview draws their initial flight paths as hollow circles and does not count native hits. Actual behavior and available sprite slots are checked in Test play. Native volleys have at most 16 shots.

Native enemy arrows point along their actual flight vector at any angle. Their native art, colors, wall impacts and shield response are retained. Custom projectile looks keep their own rendering.

## Melee phases

| Pattern | Controls |
| --- | --- |
| Sweeping slash | Reach, hit width and sweep arc |
| Forward thrust | Reach and hit width along the aim direction |
| Lunge | Reach, hit width and travel distance over the active time |
| Circular slam | Radius around the enemy |

A melee phase can damage the player once. Player invulnerability and dungeon floors are respected. Lunges use the game's movement collision and require **Control enemy movement**. The rehearsal shows their open-space path; walls can shorten the actual move.

## Enemy control and game state

With **Control enemy movement** checked, the plan owns movement and attacks while running. The enemy remains vulnerable to the player's attacks. Uncheck it to add projectile, sweep, thrust or slam phases alongside the enemy's current AI and attacks.

The projectile presets leave this unchecked so guards keep their native movement and animations. Melee and mixed presets enable it for lunges. Applying a preset also sets this option; existing saved plans retain their choice. For an older projectile plan that holds its guard still, uncheck **Control enemy movement**. Projectile tracking no longer turns a held guard to follow every change in firing angle.

**Attacks & AI → Keep native movement & animation** restores native AI and releases a pattern's movement ownership. A shared pattern becomes a local copy, so other enemies keep their assignments. A lunge must first be removed because it needs movement ownership. The active-settings caption explicitly reports when a pattern pauses AI.

The same panel exposes the API's stand still, look around, wander and pathfinding behaviors alongside the combat tactics. Native AI keeps the enemy's own gait and movement rules. Choosing a replacement movement behavior deliberately replaces its motion while retaining its native drawing and attacks. The database's **Speed (%)** scales native speed; tactic speed is measured in 1/16 pixel per frame.

Custom enemies placed from the palette onto custom maps now retain their variant reference, including size, palette, speed and traits. For enemies placed by an older build, open the event's **Attacks & AI** card and select the saved custom enemy again. Existing entries are not matched by name automatically because names can be changed or duplicated.

Authored native projectiles carry their source graphics instead of borrowing an unrelated nearby enemy's sheet. Lightning and Mothula trails retain those graphics too. Native boss shots keep their existing inheritance and motion. Prediction changes the launch aim; projectiles such as lightning can still follow their engine-owned movement afterward.

See the [enemy API exposure inventory](EnemyApiCoverage.md) for the available controls and remaining API gaps.

**Range** gates phase progression; 0 means any distance. Existing bullets continue travelling when the player leaves the range. Holding actors pauses the plan. A new plan replaces that enemy's previous scripted attack. **Stop enemy attack plan** clears its bullets and owned native shots and restores its previous movement and appearance. **Restore enemy control** also restores the other event-authored appearance and palette overrides.

Use the existing [enemy actions](EnemyActions.md) to select a base enemy or Enemy Studio variant, set tactics, borrow art, edit palettes or play named custom animations. The attack planner's rehearsal shares timing and hit geometry with the game; the map test supplies scenery, native AI and native projectile behavior.

Use a matching editor/game pair. `--enemycombatlibrary` checks database and event-page entry points, inheritance, shared references, local overrides, save/reopen, Cancel/undo, and automatic runtime behavior. `--enemyplans` exercises sequence timing, collision, visual controls, persistence, Cancel, native shots, actor ownership and runtime damage. `--enemyactions` and `--enemystudio` cover the existing enemy tools alongside it.
