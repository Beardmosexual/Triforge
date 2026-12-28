# Fight scores

A mod can grade a fight. The game counts what Link does, your rules turn the counts into points, and the points give a grade. The best score of each fight is kept in the
player's game file.

```csharp
var waves = context.AddWaves("pit");
waves.Add().With(Game.Enemies[EnemyId.Octorok], 4);

var arena = context.AddScoring("arena");
arena.Rules.Add(ScoreRule.Time(par: 60));
arena.Rules.Add(ScoreRule.Hits());
arena.Rules.Add(ScoreRule.Combo(8));
arena.Finished = card => Game.Link.Rupees += card.Points / 100;

waves.Scoring = arena;   // counted from the first wave to the last one beaten
```

With no rule of your own, the usual ones count: time, hits taken, accuracy, combo and weapons used.

## What a fight is

| Give it to | Counted from | To |
|---|---|---|
| Waves: `WaveSet.Scoring` | Their start | The last one beaten |
| A room with types: `Room.Scoring` | The room's start | The room won |
| Anything else: `arena.Start("boss 3")` | Then | `ScoreRun.Finish()`, or `Stop()` to give it up |

The name given to `Start` says which fight it is, so that each has its own best score. A fight goes on from room to room, and is kept in save states. It stops, with no
results, when Link dies. While `ScoreRun.Paused` is true, nothing is counted.

## The rules

| Rule | Points for | Most |
|---|---|---|
| `Time(par, last)` | All up to `par` seconds, then fewer, none from `last` on | 2000 |
| `Hits(points, each)` | Not being hurt; each time takes `each` away | 2000 |
| `Damage(points, eachHeart)` | Not losing hearts | 2000 |
| `Accuracy()` | The share of the attacks that reached an enemy | 1500 |
| `Combo(blows)` | The longest combo | 1500 |
| `Blocks(count)` | Shots stopped by the shield | 500 |
| `Variety(weapons)` | Different weapons used | 1000 |
| `Beaten(count)` | Enemies beaten | 1000 |
| `Count(name, counted, count)` | Something your mod counts | 500 |

Your own rule takes the counts and gives points:

```csharp
var arena = Game.Scorings.Find("MyMod.arena");
arena.Rules.Add(new ScoreRule("Never healed", 500, t => t.Healed == 0 ? 500 : 0, t => t.Healed == 0 ? "yes" : "no"));
```

The last part is what the results show beside its name.

To count something of your own, add to the tally of the fight that is going on:

```csharp
var arena = Game.Scorings.Find("MyMod.arena");
arena.Running?.Tally.Add("secrets");
arena.Rules.Add(ScoreRule.Count("Secrets", "secrets", count: 3));
```

## Combos and grades

Each blow that lands makes the combo one longer. It ends when no blow lands for `ComboTime` frames (150), or when Link is hurt, unless `HurtEndsCombo` is false.

The grades are S from 90% of the points, A from 75%, B from 60%, C from 40%, and D. Change them as you like:

```csharp
var arena = Game.Scorings.Find("MyMod.arena");
arena.Grades.Clear();
arena.Grades.Add(new("Gold", 0.8));
arena.Grades.Add(new("Silver", 0));
```

## The results

For a ready page that shows them, set `ResultsAfter`: see [Fight screens](Fight-Screens).

`Finished` is called with a `ScoreCard`, and `Game.Events.World.FightScored` tells every mod. The card has a line for each rule (`Name`, `Shows`, `Points`, `Most`), the
total, the `Grade`, the whole `Tally`, and `IsBest`. Your mod can also show it its own way.

While a fight goes on, `arena.Running.Tally` has the counts so far, such as `Combo`, `HitsTaken` and `TimeText`. `arena.Running.Card` is what it would be worth now.
`arena.Best("boss 3")` is the best score in the game file played, or null.

## In a data file

```json
{
  "scorings": {
    "gate": {
      "grades": { "Gold": 80, "Silver": 0 },
      "comboTime": 90,
      "rules": [ { "time": 45, "last": 120, "points": 1000 }, { "hits": 500, "name": "Untouched" }, "accuracy", { "combo": 6 } ]
    }
  },
  "waves": { "siege": { "scoring": "gate", "list": [ { "enemies": [ { "type": "GreenSwordSoldier", "count": 3 } ] } ] } }
}
```

The rules are `time`, `hits`, `damage`, `accuracy`, `combo`, `blocks`, `variety` and `beaten`. A room in `"rooms"` takes `"scoring"` too.
