# Perks

A perk is something Link takes on his way that makes him better, or just different. A mod makes its perks out of parts, puts them in a set, and gives them to Link as a gift or by a
choice of cards. Any mod can change, add or remove parts, in its own perks and in those of others, even while Link has them.

The design follows the gifts of Crono's tower mod, Hyrule Below.

## A first perk

```csharp
var sharp = context.AddPerk("sharp", "Sharper sword");
sharp.Most = 3;
sharp.Texts.Add("Your blows take a tenth more.");
sharp.Texts.Add("Two tenths more.");
sharp.Texts.Add("Three tenths more.");
sharp.Parts.Add(PerkPart.Times(Game.Perks.Damage, n => 1 + 0.1 * n));

var gifts = context.AddPerkSet("gifts", "Gifts");
gifts.Perks.Add(sharp);
gifts.Start();
gifts.Offer("after the boss");
```

`n` is how often Link has the perk, so it can get stronger each time. `Most` is how often he can take it. `gifts.End()` ends the run: all his perks of that set are gone, and the
normal game never sees them.

Start the set and offer its cards while a game is played (`Game.Events.Game.FileStarted`, a boss beaten, a word with someone): `Load` runs before any game file, and what is given
there is gone when one starts.

## The choice of cards

`Offer` puts up cards by chance (`Cards`: how many, `Perk.Weight`: how likely each is). They come once Link stands quietly. Everything stands still until he takes one with left, right
and A. The same number as `seed` brings the same cards.

| Set | What it does |
|---|---|
| `Stronger` | So many of the cards make something he has stronger |
| `Pick` | Your own way to pick the cards |
| `CanSkip` | B takes none |
| `Chosen`, `Skipped`, `NothingLeft` | Your code after the choice |
| `Perk.Needs`, `Excludes`, `CanCome` | When a perk may come at all |

You can also offer cards you pick yourself: `gifts.Offer(new[] { sharp, other })`. Without cards: `gifts.Give(sharp)`, `gifts.Take(sharp)`.

`Look` has the title, sizes, colors and sounds of the cards. `Look.DrawCard` draws a card your own way, and `Perk.DrawStage` only the picture on it.

## Parts that are ready

| Part | What it does |
|---|---|
| `PerkPart.Times`, `PerkPart.Plus` | Changes a number |
| `BlastPart` | A ring of light that hurts whom it reaches |
| `OrbitPart` | Lights that go round Link |
| `StatusPart` | An effect on whom he strikes, or on himself |
| `HealPart` | Health back |
| `DecoyPart` | A copy of Link that enemies go for |
| `DashPart` | He dashes right through enemies, also without the boots |
| `BeamPart` | The sword beam at any health |
| `CatchPart` | A fall that does not count |

Each has numbers of its own to set. `At` says when it happens (`PerkMoment`: a swing, a blow, an enemy beaten, Link hurt, another room), `Every` how often, `When` only while something
is true:

```csharp
var angry = PerkPart.Times(Game.Perks.Damage, n => 1 + 0.35 * n);
angry.When = _ => Game.Link.Health <= Game.Link.MaxHealth / 3;
```

## Parts of your own

Give a plain part its code. What it has to remember belongs in the perk Link has, which save states keep:

```csharp
var gold = new PerkPart("gold");
gold.Beaten = (held, foe) =>
{
    held["beaten"]++;
    if (held["beaten"] % 5 == 0)
        Game.Link.Rupees += 5 * held.Count;
};
```

There are `Taken`, `Started`, `Ended`, `Updated`, `Striking`, `Hurting`, `Beaten` and `Happened`. For more than that, make a class from `PerkPart` or from one of the ready ones.

## Changing a perk

```csharp
if (Game.Perks.Find("OtherMod.orbit") is { } theirs)
{
    theirs.Part<OrbitPart>().Lights = n => 2 * n;
    theirs.Parts.Add(new BlastPart { Radius = _ => 40 });
}
```

It works at once, also while Link has it. `Game.Perks.Offering` is raised before cards come up, so a mod can change them, and `Game.Perks.Taken` when he got a perk.

## The numbers

`Damage`, `Luck`, `LuckyDamage`, `Push`, `DamageTaken`, `Speed`, `SpinCharge`, `SpinSpeed`, `Magic`, `Healing`, `Reach` and `ReachSpeed`, all in `Game.Perks`. All that is added comes
first, then all that multiplies. A number of your own can be changed by the perks of others too:

```csharp
var prices = context.AddPerkNumber("prices", 1);
int price = (int)(80 * prices.Now);
```

A number may count for some blows only. `DamageArgs.Sword` says which kind of sword blow it is (`SwordBlow`: a cut, held out, a spin, a dash, a beam):

```csharp
var push = context.AddPerk("push", "Big push");
push.Parts.Add(PerkPart.Times(Game.Perks.Push, n => 1 + n, blow => blow.Sword == SwordBlow.Cut));
```

## What is kept

What Link has, the choice that is up, and all that is on its way are kept in save states and recordings. With `KeepInFile` (on as made) his perks are in the game file too. Turn it off
if your mod keeps them itself.

`ShowsOnHud` puts the pictures of his perks on the HUD, where the player can move them, and `ShowsInMenu` gives them a page in the item menu.
