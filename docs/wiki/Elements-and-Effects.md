# Elements and effects

An effect is something that is on a creature, or on Link, for a while: burning, frozen, slowed, shocked, poisoned. An element is what weapons and
effects are made of, so that a creature can be strong or weak against all of it at once. You use the ready ones, change them, or make your own in code
or in a file. Nothing in the game gives an effect by itself: a mod does.

```csharp
Game.Actors.Enemies.First().Statuses.Give(Game.Statuses.Burning);
Game.Link.Statuses.Give(Game.Statuses.Slowed, 120);      // for two seconds
```

## The ready ones

In [Game.Statuses](StatusRegistry). They are made like any mod's, so you may change them too.

| Effect | Element | What it does |
|---|---|---|
| `Burning` | fire | 3 seconds. Takes 1 health every three quarters of a second; a quarter of a heart from Link. |
| `Frozen` | ice | 3 seconds, Link a little over one. Held in place, and harmless. The hammer shatters the ice for three times the harm. |
| `Slowed` | ice | 4 seconds at half the speed. |
| `Shocked` | lightning | 3 seconds. Stiff for a moment every second, and every other hurt takes half as much again. |
| `Poisoned` | poison | 8 seconds. Takes 1 health now and then, and counts up to four times over. It leaves the last bit of health. |

Fire thaws what is frozen or slowed, and ice puts out what burns. Who was frozen or shocked cannot be so again for a moment (`Rest`), so nobody is held
for good. Bosses are hurt and slowed, but not held, unless you set `HoldsBosses`.

## Who gives them

- **You, at any time:** `creature.Statuses` ([StatusSet](StatusSet)): `Give`, `Remove`, `Clear`, `Has`. A `Creature` is any sprite, or Link.
- **Link's weapons:**

```csharp
Game.Statuses.OnWeapon(Weapon.FireRod, Game.Statuses.Burning, damage: 2);
Game.Statuses.OnSword(Game.Statuses.Poisoned, 240);
```

`damage` is what the blow itself takes. Give one for the rods, the medallions and the powder: by themselves they may burn a creature up or freeze it for
good, and then there is nobody left to have the effect. `OnHammer` and `OnThrown` are for the hammer and what Link throws.

- **A trait:** what its creature touches or shoots gets the effect, Link or one it has a [feud](Enemies-That-Think) with. Of the
  [ready traits](Enemy-Traits), `Fire` sets Link on fire and `Ice` slows him.

```csharp
Game.Traits.Magic.Inflict(Game.Statuses.Shocked, chance: 0.25);   // one time in four
```

## Strong and weak

A trait says how much an element or a single effect does to its creature. 0 is nothing at all, 2 twice as much:

```csharp
Game.Traits.Flying.Against(Game.Elements.Lightning, 2);
Game.Traits.Elite.Against(Game.Statuses.Frozen, 0.5);
```

For a weapon of that element it counts for the blow; for an effect, for how long it lasts and how much it hurts. Several traits multiply.

| Element | Its weapons | Its effects |
|---|---|---|
| `Fire` | fire rod, Bombos | `Burning` |
| `Ice` | ice rod, Ether | `Frozen`, `Slowed` |
| `Lightning` | | `Shocked` |
| `Poison` | | `Poisoned` |
| `Magic` | magic powder | |

`Game.Elements.Lightning.Weapons.Add(Weapon.Ether)` puts a weapon in one, and `context.AddElement("wind")` makes one of your own.

## An effect of your own

```csharp
var rooted = context.AddStatus("rooted");
(rooted.Name, rooted.Duration, rooted.Holds) = ("Rooted", 90, true);
(rooted.Every, rooted.Damage, rooted.DamageOnLink) = (30, 1, 1);
rooted.Color = Trait.Tint(0xff40a060, 0.8);                       // 0xAABBGGRR
rooted.PutsOut.Add(Game.Statuses.Slowed);
rooted.Ended = (who, status) => context.Log($"{who.Name} is free");
```

| Part | What it is |
|---|---|
| `Duration`, `DurationOnLink` | How many frames it lasts, 60 a second. |
| `Rest` | Frames after it in which it cannot come back. |
| `MaxStacks` | How many times over it can be had; each hurts once more. |
| `Every`, `Damage`, `DamageOnLink`, `Kills` | How often it hurts, how much (Link's in eighths of a heart), and whether it can kill. |
| `Speed`, `Harm` | How many times as fast one goes, and how many times as much any other hurt takes. |
| `Holds`, `HoldEvery`, `HoldFrames`, `HoldsBosses` | One can do nothing: all the time, or for some frames of every so many. |
| `Element` | What it is made of. |
| `PutsOut` | Other effects it ends. |
| `Color` | A change of each color; `Trait.Tint` makes one. |
| `Started`, `Updated`, `Ended` | Your code as it comes, each frame, and as it goes. |
| `Damaging` | Who has it is about to be hurt by something else: change how much, or cancel. |

Each one that is on somebody is a [Status](Status): `Left`, `Time`, `Stacks`, and `From`, who gave it.

A say in every effect that is about to come, here for a ring against the cold:

```csharp
Game.Statuses.Giving.Subscribe(e => e.Cancel |= e.Who == Game.Link && e.Effect == Game.Statuses.Frozen);
```

And in what they take: `DamageArgs.Status` is the effect that hurts, null for anything else.

## In a file

The same with no code, in a [data file](Data-Files):

```json
{
  "statuses": {
    "rooted": { "name": "Rooted", "element": "poison", "duration": 90, "holds": true, "every": 30, "damage": 1, "tint": "#60A040", "putsOut": ["burning"] },
    "weak": { "name": "Weak", "duration": 400, "speed": 0.8, "harm": 2, "tint": "#A060C0" }
  },
  "traits": {
    "thorny": { "name": "Thorny", "inflicts": { "rooted": 60, "poisoned": null }, "against": { "fire": 2, "poison": 0, "frozen": 0.5 } }
  }
}
```

`inflicts` gives how many frames each lasts, `null` for its own time. `against` takes weapons, elements and effects.

## Good to know

- Effects are kept in save states by their ids, so never change an id once the mod is out.
- Link is only held once he stands on the ground: a jump off a ledge or a sword stroke is finished first, and the time starts then.
- Who is held can still be hurt.
- An effect's hurt is no blow: Link does not blink or get pushed back.
- With a Link of your own whose picture has true colors, `Color` does not change him.
