# Companions

A companion goes with Link: he follows him through doors, fights beside him, does as he is told, and can be helped back up when he falls.

```csharp
var bram = context.AddCompanion("bram", "Bram");
bram.Person = PersonId.RunningMan;                 // how he looks
bram.MaxHealth = 40;                               // eighths of a heart
bram.Class = CompanionClass.Fighter;
bram.Attacks.Add(CompanionAttack.Sword(level: 2));
bram.Join();
```

Called while your mod loads, `Join` gives him to every game file, once Link is out of bed. Call it later to have him join on the way.

His looks can be a person of the game, a recolored Link (`LinkLook`) or your own drawing (`Draw`). `Game.Companions.OrderButton` is the button for orders. `CompanionOrder.Follow`, `Stay`, `GoTo` and
`Attack` are ready, and `Orders.Add(new CompanionOrder("guard", "Guard the light", c => ...))` is one of your own.

## Classes

| Class | How he fights |
|---|---|
| `Fighter` | Goes in close, strikes and steps back |
| `Lancer` | Fights from the tip of a long weapon |
| `Archer`, `Mage` | Keep away, shoot fast or charge a big attack |
| `Healer` | Keeps clear of enemies and heals whoever needs it most |
| `Guardian` | Stays by Link |
| `Tank` | Draws enemies away, takes less damage, strikes slowly and hard |

A class of your own starts from one of them or from nothing. It can have attributes of its own, as many as you like, that its attacks use up and fill again:

```csharp
var paladin = context.AddCompanionClass("paladin", CompanionClass.Tank with
{
    Name = "Paladin", MaxHealth = 64, Defense = 0.4,
    Attributes = new Dictionary<string, double> { ["faith"] = 100 },
    Attacks = new[]
    {
        CompanionAttack.Heavy(),
        CompanionAttack.HealingCircle() with { When = me => me["faith"] >= 50, Started = me => me["faith"] -= 50 },
    },
    Updating = me => me["faith"] = Math.Min(100, me["faith"] + 0.1),
});
context.AddCompanion("gwen", "Gwen").Class = paladin;
```

## Attacks

`Sword`, `Strike`, `Heavy`, `Bow`, `FireRod`, `Shoot`, `Spark`, `Volley`, `Fireball`, `IceBlast`, `Heal`, `HealingShot` and `HealingCircle` are ready. `CompanionAttack.With(weapon)` uses a
[weapon of your own](Weapons-of-Your-Own). Change any number with `with { ... }`, or write the whole attack in `Does`.

`Charge` makes him stand still and gather strength first. A blow against him breaks it. `Rest` is the pause before he can do it again.

Attacks with `As` or `SwordLevel` hurt what Link's own would hurt. A fire rod does nothing to an enemy that fire does nothing to. `Obeys` keeps only that rule: a big fireball hurts as much as you say, but not an
enemy that the fire rod can't hurt.

## Tactics and scripts

Companions know where every enemy is, how big it is and what it is doing. They follow a simple script: wait out a blow they see coming, strike, step back.

- **Tactics** (`Flank`, `Kite`, `Lead`) are added to that. `new CompanionTactic("behind tank") { Suits = (me, foe, x, y) => ... }` makes places better or worse, and `Does` acts.
- **Guides** tell them about an enemy: `Game.Companions.Guides[kind] = new EnemyGuide { Doing = ..., Reach = ..., Blows = ... }`. `EnemyDoing.WindsUp` is what makes them back out.
- **Scripts** replace it all: `CompanionScript` on a companion, a class, or for one kind of enemy.

`Reaction` (frames) and `Slips` (0 to 1) make them slower and clumsier. They are meant to be helpers that still need help.

## Whom enemies go for

Enemies choose between Link and his companions: the nearest, and whoever hurts them most. `Pull` and `Threat` raise that for a companion, `Defense` is the part of a blow he takes.
`Game.Companions.ChooseTarget` is your own rule, and `DrawsFoes = false` leaves him out.

An enemy of your own needs nothing more: while it is after a companion, the place of `Game.Link` read in its `Update` is the companion's. `Game.Companions.TargetOf(enemy)` tells whom it is after.

## While Link stands still

A companion does what is in his `Idles`, one thing after the other, once Link has stood still for a moment and no enemy is about. With nothing in there (default) he just stands.
As soon as Link walks on, or an enemy comes, he stops and is with him again.

```csharp
var bram = context.AddCompanion("bram", "Bram");
bram.Idles.Add(CompanionIdle.Stroll with { Chance = 3 });   // three times as often as the others
bram.Idles.Add(CompanionIdle.LookAround);
bram.Idles.Add(new CompanionIdle("sing")                     // one of your own
{
    When = me => me.Health == me.MaxHealth,
    Frames = (120, 240),
    Started = me => Game.Sound.PlayEffect(SoundEffect.Fairy),
    Does = (me, frame) => { me.Facing = frame / 16 % 2 == 0 ? Facing.Left : Facing.Right; return true; },   // false: done
});
```

| Ready ones | |
| --- | --- |
| `Stroll` | He walks slowly to a place nearby: never into water, down a ledge or into a pit |
| `LookAround`, `LookAtLink` | He stands and looks |
| `Hop` | Two hops on the spot |
| `Chat` | He goes to another companion, and the two look at each other |
| `Nap` | He nods off where he stands |

| On the companion | |
| --- | --- |
| `IdleAfter`, `IdleRest` | How long Link has to stand still first, and the rest between two of them |
| `Strays` | How far he goes from Link, or from where he was told to wait |
| `ChooseIdle` | Pick the next one yourself: by the place, the time, his health |
| `StartIdle(idle)`, `StopIdle()`, `Idling` | Begin one of his at once, stop it, see which it is |
| `FindIdleSpot()`, `IdleSpot` | For your own: a free place nearby, and one to keep in mind. Saved states keep it |

In one of your own, `WalkTo`, `Facing` and `Use` move him as in a [script](#tactics-and-scripts), and `Draw` draws over him.
A class can bring idles too (`CompanionClass.Idles`). They also run while he waits where he was told to.

## In the water

Where Link swims, his companions swim after him. They jump in after him one by one, keep clear of each other and take their turns wide. They do not fight there, and one who falls can be helped up in the water too.

| He looks like | In the water |
|---|---|
| A person of the game (`Person`) | His own head on Link's swimming body, in his own colors |
| A second Link (`LinkLook`) | Link's swimming pictures in his colors |
| Your own pictures of a person (`Look`) | As a person, once `HeadRows` says how many pixel rows from the top are the head (13 for one of the game's size) |
| Anything else: a dog, a slime | Your own pictures in `SwimLook`, foam included. Without them he is out of sight until Link is ashore |
| One who flies (`Height` above 0) | Goes on over the water |

```csharp
var onLand = context.LoadImage("slime.png");
var inWater = context.LoadImage("slime-swims.png");

var slime = context.AddCompanion("slime", "Slime");
slime.Look = new PersonLook(onLand, 16, 16, 2);
slime.SwimLook = new PersonLook(inWater, 16, 16, 2);

var ghost = context.AddCompanion("ghost", "Ghost");
ghost.InWater = CompanionInWater.StaysDry;   // walks over it; Hides keeps him out of sight
```

With a `Draw` of your own, set `InWater` to `Swims` and ask `IsSwimming` in it.

## Behind Zelda or the old man

The game has some people follow Link itself. Companions line up behind them (`Game.Companions.BehindFollower = false`: beside them). `Game.Link.FollowerNow` tells who it is and where, for a
companion you move yourself.

## What may be hit

Companions leave alone whatever a boss's fight still needs, such as Ganon's trident. Ask the same before an attack of your own:

```csharp
foreach (var foe in Game.Actors.OfType<Sprite>().Where(s => s.IsFairTarget))   // enemies and bosses that can be hurt now
    if (foe.IsFairTargetFor(Weapon.FireRod)) foe.Hurt(Weapon.FireRod);   // and fire does something to this one
```
