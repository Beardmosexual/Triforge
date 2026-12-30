# Visual enemy attack plans

Open an enemy's map event, choose **Add command → Enemy actions → Design enemy attack plan**, then **Open visual attack planner…**. Reopening that command goes straight to the planner. For a quick start, place **New event → Enemy encounter** and target **This event's enemy**. Its **When entering the map** page starts the setup once; a repeating attack plan keeps running afterwards.

## Build an encounter

1. Choose **Spiral barrage**, **Aimed fan & ring**, **Melee combo** or **Mixed boss sequence**, then **Use preset**.
2. Select a phase on the left. Add projectile, melee or recovery phases; duplicate, reorder or remove them to shape the sequence.
3. Set each phase's warning, active time and recovery. **60 frames is one second.** The gold warning is harmless; red shows active melee damage. **Lock player at wind-up** leaves a predictable opening to dodge. Tracking aim continues following the player.
4. Use **Play**, **Step**, **Restart** and the timeline. Drag the green target or enable **Moving target**. **Rehearse only the selected phase** lets you work on one block without changing the saved sequence. Scrubbing covers the first 60 seconds; Play can continue beyond it.
5. Set **Cycles**: 0 repeats; a positive number finishes. **Wait for plan to finish** requires a finite count and includes surviving projectiles. Leave it unchecked for a continuing encounter.
6. Save the command and use the map's **Test play** to fight the enemy in the actual level.

The plan is stored inside one event command. Copying the command carries the whole sequence; Cancel discards changes to the planner. It works with page conditions and Campaign switches/variables, so different event states can start different attack plans.

## Projectile phases

**Planned bullets** support dense streams, fans, rings and rotating spiral arms. Adjust shots per volley, fan width, rotation per volley, interval, speed, acceleration, curve, lifetime, hit radius, damage and color. Speed 16 means one pixel per frame; damage 8 means one heart. Damage 0 makes a harmless pattern for rehearsal.

Planned bullets use their visible circles as hit areas and pass through scenery. There are at most 512 live bullets per enemy and 2,048 across the map; excess shots are skipped. A plan has up to 32 phases and a planned volley up to 64 shots.

Choose a native projectile to reuse the existing game attack. These retain their own motion, damage and collision after launch. The preview draws their initial flight paths as hollow circles and does not count native hits. Actual behavior and available sprite slots are checked in Test play. Native volleys have at most 16 shots.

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

**Range** gates phase progression; 0 means any distance. Existing bullets continue travelling when the player leaves the range. Holding actors pauses the plan. A new plan replaces that enemy's previous scripted attack. **Stop enemy attack plan** clears its bullets and owned native shots and restores its previous movement and appearance. **Restore enemy control** also restores the other event-authored appearance and palette overrides.

Use the existing [enemy actions](EnemyActions.md) to select a base enemy or Enemy Studio variant, set tactics, borrow art, edit palettes or play named custom animations. The attack planner's rehearsal shares timing and hit geometry with the game; the map test supplies scenery, native AI and native projectile behavior.

Use a matching editor/game pair. `--enemyplans` exercises sequence timing, collision, visual controls, persistence, Cancel, native shots, actor ownership and runtime damage. `--enemyactions` and `--enemystudio` cover the existing enemy tools alongside it.
