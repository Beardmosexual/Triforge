# Events

An event is a [GameEvent](GameEvent-T): `Subscribe` a handler and the game calls it each time the thing happens.
The whole list, with what each one gives: [Every event](Events-Index).

## Where they are

By subject, under `Game.Events` ([EventHub](EventHub)):

| Group | What happens there |
|---|---|
| `Game.Events.Frame` | A frame starts, a frame ended. |
| `Game.Events.Input` | The buttons are read (a mod may change them). |
| `Game.Events.Game` | A game file is started, saved, a save state loaded, the game reset, its module changed. |
| `Game.Events.World` | An area or a room entered, a room ready, a door taken, a chest opened, a dungeon entered or left. |
| `Game.Events.Player` | Link hurt, healed, dead; an item given or used; rupees, magic, gear changed. |
| `Game.Events.Sprites` | A sprite appeared, was hurt, died, was removed. |
| `Game.Events.Bosses` | A boss beaten. |
| `Game.Events.Text` | A text about to show. |
| `Game.Events.Story`, `Title`, `FileSelect`, `Menus`, `Program` | The story's steps, the title screen, the file select, the menus, the program itself. |
| `Game.Events.Time`, `Game.Events.Weather` | The hour, the day, the season, the weather changed. |

And on the objects themselves: a type's events are for all its actors, an actor's for that one.

```csharp
Game.Events.World.RoomEntered.Subscribe(e => context.Log($"Link is in {e.Room.Id}"));
Game.Enemies[EnemyId.Octorok].Died.Subscribe(e => Game.Link.Rupees += 5);     // any Octorok
Game.Link.Damaged.Subscribe(e => context.Log($"Link lost {e.Amount}"));        // Link himself
```

## Stopping what is about to happen

Events named as something about to happen (`Damaging`, `ItemGiving`, `ItemUsing`, `EntranceEntering`...) let a
handler change it, or stop it with `Cancel`.

```csharp
// Link takes half the damage, and none at all from a hammer
Game.Events.Player.Damaging.Subscribe(e =>
{
    if (e.ByHammer) e.Cancel = true;
    else e.Amount = Math.Max(1, e.Amount / 2);
});
```

## The buttons

`Game.Events.Input.Read` is raised as the game reads the buttons of the frame, before its logic. It is the one
place to read them: it gives the buttons the game plays with, those of a replay too. A mod may change `Held`.

```csharp
Game.Events.Input.Read.Subscribe(e =>
{
    if ((e.Pressed & Buttons.Select) != 0)
        context.Log("Select was pressed this frame");
    e.Held &= ~Buttons.Y;            // Y does nothing while this mod runs
});
```

## Every frame

```csharp
Game.Events.Frame.Ended.Subscribe(e =>
{
    if (e.Frame % 60 == 0 && Game.World.IsPlaying)
        Game.Link.Magic = Math.Min(128, Game.Link.Magic + 1);   // a little magic back every second
});
```

## Before or after the other mods

The handlers of an event are called in the order they came. A mod that must have the first word, or the last one, says it: a
[HandlerOrder](HandlerOrder).

```csharp
// what the other mods made of the damage, seen after them
Game.Events.Player.Damaging.Subscribe(e => context.Log($"Link loses {e.Amount}"), HandlerOrder.Last);
```

`Early` and `Late` are for most cases; `First` and `Last` for what has to stand before or after everything.

## Stop listening

`Subscribe` gives back what ends the subscription.

```csharp
IDisposable listening = null;
listening = Game.Events.World.AreaEntered.Subscribe(e =>
{
    context.Log("The first area entered");
    listening.Dispose();
});
```

## Events of your own

A mod can have events for others to subscribe to. It keeps them where the others reach them, and raises them:

```csharp
var floorCleared = new GameEvent<int>("MyMod.FloorCleared");
floorCleared.Subscribe(floor => context.Log($"Floor {floor} cleared"));
floorCleared.Raise(3);
```

`Raise` also works on the game's events, for something your mod did itself that the game cannot know of. It only tells the other mods: the game does nothing by it.

## Good to know

- Handlers run on the game's thread, at the end of the frame (`Input.Read` apart). No lock is needed.
- A handler that throws is written once to `Mods/mods.log`; the game goes on.
- An event raised by a save state loaded (`Game.Events.Game.StateLoaded`) tells a mod its own fields may be stale:
  read them again from its `FileData`.
