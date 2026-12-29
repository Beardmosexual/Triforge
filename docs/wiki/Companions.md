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
