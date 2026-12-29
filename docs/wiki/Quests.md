# Quests

A quest is a list of steps, each with goals that count by themselves. The game shows the current one on the HUD, an arrow points the way, the map marks the place, and a page lists them all.

```csharp
var quest = context.AddQuest("shells", "Shells for the fisherman");
quest.About = "The fisherman by the lake wants three shells.";
var shells = QuestGoal.Own("Shells found", 3);               // shells.Add() where one is picked up
quest.Step("Look for shells on the shore", shells);
quest.Step("Bring them back", QuestGoal.Reach(QuestPlace.Outdoors(3300, 3400, name: "the fisherman")));
quest.Reward(LootThing.Item(ReceiptId.OneHundredRupees));
quest.Start();
```

Called while your mod loads, `Start` begins the quest in every game file, once. Call it later, when Link speaks to someone or finds something, for a quest that begins there. With `Offered`, the player takes it on
from the quests' page.

## Goals

| Goal | Done when |
|---|---|
| `Beat`, `BeatBoss` | Enemies or a boss are beaten |
| `Get`, `Have` | Link gets or has an item |
| `Reach` | He is at a place |
| `Win`, `Score` | Waves are won, a fight scored well |
| `Finish` | Another quest is done |
| `On` | An event of the game or of a mod comes, so many times |
| `When`, `Own` | Your own rule, or your own count |

A goal can be `Optional` or `Hidden`. With `Any` one goal of a step is enough. `QuestStep.Next` names the step that follows, so a quest can split. Give each step an `Id`: the game file keeps the step a player is at by that name, so you can put another one before it in a later version of your
mod. Without one it is kept by its number.

## The quest itself

`CanStart`, `StartsItself`, `Repeats` and `CanGiveUp` are its rules. `Rewards` is a [loot table](Loot-Tables). `Started`, `StepDone`, `Finished` and `FailedTo` run your code. Progress is kept in the
game file and in save states.

`Game.Quests` has every mod's quests: `Tracked`, `ShowsOnHud`, `ShowsWay`, `ShowsOnMap`, and `DrawHud` to draw your own.
