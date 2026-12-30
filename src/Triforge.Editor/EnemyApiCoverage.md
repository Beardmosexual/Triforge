# Enemy API controls in the editor

The editor should use the existing API rather than invent parallel behavior systems. This inventory covers enemy authoring; it is not a claim that every API feature is exposed.

| Capability | Existing API | Editor access |
| --- | --- | --- |
| Native movement, animation and attacks | `Behaviors.Original` | Attacks & AI → Native enemy AI; Keep native movement & animation |
| Still, watch, wander, navigate around obstacles | `Behaviors.Still`, `Watch`, `Wander`, `Hunt` | Attacks & AI → Tactic; also Set enemy tactics |
| Rush, flank, surround, keep distance, retreat, cover | `Squad`, `Tactics` | Attacks & AI → Tactic, speed, preferred distance, sight |
| Chase, flee and simple distance movement | `Behaviors.Chase`, `Flee`, `KeepDistance` | Event commands → Change enemy movement |
| Predictive projectile aim | `TargetTrack`, used by `Behaviors.ShootAhead` / `Fighter.Shoot` | Attack planner → Aim → Lead Link |
| Native projectiles and prepared fireballs/bones | `Shot`, `ProjectileType.Spawn` | Projectile phase or Fire a projectile / Set repeating projectile attack |
| Individual stats, size, palette, custom art and traits | `SpriteVariant`, `Actor.Scale`, `SpritePalettes`, `SpriteTraits` | Database enemy tuning / Enemy Studio; event variant selection |
| Reusable attacks and encounter overrides | `EnemyCombatSettings`, `EnemyAttackPlan` | Database and event-page Attacks & AI |
| Runtime appearance, palettes and traits | Existing actor APIs | Enemy actions event commands |
| Named animations and captured native pictures | `DatabaseLook`, `SpritePictures` | Animation & effects → Play an actor animation |
| Temporary actor colors and blast effects | `Trait.Tint`, `Game.Effects.BossExplosion`, `Glitter` | Flash an actor’s colors, Explode an actor, Play a visual effect |

## Gaps that need a usable authoring surface

These exist in the API but are not yet fully exposed by the editor:

- **Shared squads and formations:** `Squad`, `Formation`, `Tactics.March` and `Guard` need explicit group membership, a leader/protected actor and map-based destinations. Current per-enemy tactics do not constitute an authored shared squad.
- **Conditional tactic sequences:** `Tactic.When`, `Most`, `For`, `Rest` and `Fighter.HealthLeft` need readable condition rows, priority and a way to test the transitions.
- **Awareness and calls:** `Squad.CallRange`, `AlertFor`, `Space`, `Idle` and `Alert` need a shared squad inspector. Sight alone is exposed today.
- **Patrol paths:** `Behaviors.Patrol` should use draggable map waypoints with loop/ping-pong and blocked-path feedback. A coordinate text box would be a poor substitute.
- **Targets and factions:** `Squad.ChooseTarget`, `Game.Feuds`, `Fighter.Target` and `Tactics.Guard` need visible actor/group references and clear fallback behavior when a target disappears.
- **Body geometry:** `Actor.Body` and wall probes need an on-sprite hitbox preview. Scaling is exposed; arbitrary hitboxes and wall probes are not.
- **Simple repeating predictive shots:** the planner exposes prediction, but the older repeating-shot command still offers its original aim modes.

The next cohesive pass is a shared squad inspector with map actor selection and patrol points, then conditional tactic rows. Existing event commands remain appropriate for changes during a fight. Rehearsal still omits scenery and native AI; use Test draft / Test play to verify actual movement and projectile behavior.

API references: [Enemies that think](https://github.com/Lejiww/Triforge/wiki/Enemies-That-Think), [Behaviors](https://github.com/Lejiww/Triforge/wiki/Behaviors), [TargetTrack](https://github.com/Lejiww/Triforge/wiki/TargetTrack), and the checked-in `docs/wiki` reference pages.
