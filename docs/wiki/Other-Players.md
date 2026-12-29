# Other players on this computer

A second controller can be read by itself, for a helper, a rival or a second player on the same screen. (Players on other computers: [Multiplayer](Multiplayer).)

```csharp
using Microsoft.Xna.Framework;

var second = context.AddPlayer();          // in Load; AddPlayer(3) and AddPlayer(4) for two more

Game.Events.Frame.Starting.Subscribe(_ =>
{
    if (!Game.World.IsPlaying || !second.IsConnected)
        return;
    Vector2 way = second.Direction;    // the stick or the cross, a length of 1 at most
    if (second.IsPressed(Buttons.B))
        Game.Sound.PlayEffect(SoundEffect.Chime);
});
```

- As long as no mod asks, nothing changes: every controller moves Link.
- Once one does, the first controller plugged in is Link's and the next is the second player's. The keyboard is Link's.
- Its buttons are the ones the player chose for the game's own (**Options, Controls**), so `Buttons.B` is the button that swings Link's sword.
- In the menus every controller still does everything.

## Who has which controller

| | |
| --- | --- |
| `IsConnected`, `Connected`, `Disconnected` | They have a controller; one is plugged in or gone. |
| `IsUsed` | False: the controller is Link's too, and still read. For a player who joins with a button (below). |
| `TakesTheOnlyOne` | With a single controller, it is theirs, and Link is played on the keyboard. |
| `SwapWith(1)` | Trades controllers with Link. |

A second player who joins with Start:

```csharp
var second = context.AddPlayer();
second.IsUsed = false;
Game.Events.Frame.Starting.Subscribe(_ =>
{
    if (!second.IsUsed && second.IsPressed(Buttons.Start))
        second.IsUsed = true;          // from now on it no longer moves Link
});
```

## What can be read

`Held`, `Pressed`, `Released` and `IsHeld`, `IsPressed`, `IsReleased` for the twelve buttons; `LeftStick`, `RightStick` (-1 to 1, Y down as in the world), `LeftTrigger`,
`RightTrigger` (0 to 1), `IsLeftStickHeld`, `IsRightStickHeld`. `Vibrate(strong, weak)` makes that controller vibrate.

All of it is read by the game's frames and kept in the replays and the bug reports, as Link's buttons are. So what the second player does may change the game: a
replay plays it again the same, with no controller plugged in.

## What they move

That is the mod's: a sprite of its own ([Actors](Actors)), a cursor drawn over the game ([Graphics](Graphics)), or a creature of the game. Link himself takes only
the first player's buttons; a mod may still give him others in `Game.Events.Input.Read`.

A second player's figure stays in the picture only if the mod sees to it: keep it near Link, or let the camera hold both in view with `Game.Camera.FollowWith`.
