# Fight screens

What a fight shows: health bars, damage numbers, a wave counter, a results page and a shop page. A mod takes the ones it wants. The bars, numbers and counter only draw: the
fight goes on the same with or without them.

## Health bars

```csharp
var bars = context.AddHealthBars("enemies");
bars.Show = BarsFor.All;
bars.Parts.Add(BarPart.Name());
bars.Parts.Add(BarPart.Crown());
bars.Parts.Add(BarPart.Elements());
bars.Parts.Add(BarPart.Effects());
```

| `Show` | Who has a bar |
|---|---|
| `All` | Every enemy |
| `Bosses` | Only bosses |
| `Attacked` | The one Link attacked last, for `AttackedFor` frames |
| `Custom` | Those your own rule picks: `Which` |
| `None` | Nobody (the default) |

`Which` also narrows down the other choices. `OnlyHurt` leaves out those with all their health.

| `Place` | Where |
|---|---|
| `OverEnemy` | Over each enemy's head |
| `Left`, `Right`, `Top`, `Bottom` | A list on the screen, at most `Most` long. The player can move it with Move the HUD. |

What stands beside the health is up to you. Nothing is shown until you add it:

| Part | Shows |
|---|---|
| `BarPart.Name()` | Its name, with its traits |
| `BarPart.Health()` | The health in numbers |
| `BarPart.Elements()` | The symbols of its elements |
| `BarPart.Effects()` | What it suffers from or is helped by, with the time left |
| `BarPart.Crown()` | A crown on the elite |
| `BarPart.Banner(...)` | A banner in its team's color |
| `BarPart.TraitIcons()` | The pictures of its traits (`Trait.Icon`) |

A part of your own gives a picture, a text, or several. `FightIcons` has small pictures to use:

```csharp
var bars = context.AddHealthBars("marks");
bars.Show = BarsFor.All;
bars.Parts.Add(BarPart.Banner(s => s.Traits.Has(Game.Traits.Fire) ? 0xff2040e0 : null));
bars.Parts.Add(new BarPart("danger", BarSide.After, s => s.MaxHealth >= 20 ? new BarMark(FightIcons.Skull) : null));
```

A big bar for a boss at the bottom, all its bodies in one:

```csharp
var boss = context.AddHealthBars("boss");
boss.Show = BarsFor.Bosses;
boss.Place = BarsPlace.Bottom;
boss.Together = true;
boss.Parts.Add(BarPart.Name());
```

`Width`, `Height`, `Size`, `Lift` and the colors change how a bar looks, and `Draw` draws it your way. `bars.AddOptions()` lets the player choose for whom and where, in the
options. `Sprite.MaxHealth` is the most health a sprite has had, for bars you make yourself.

## Damage numbers

```csharp
var numbers = context.AddDamageNumbers();
numbers.Show = BarsFor.All;   // the same choices as the bars
numbers.OnLink = true;        // the hearts Link loses
numbers.Healing = true;       // and gets back
```

`Text` and `Color` change what is written for a blow.

## Wave counter

```csharp
var counter = context.AddWaveCounter("wave");
counter.Announces = true;     // each new wave in big letters
```

It shows while [waves](Waves-and-Room-Types) run: which one it is, and how many enemies are left. `Title`, `Line` and `Announcement` change the words.

## Results

For a fight with [scores](Fight-Scores), the page comes by itself once the fight is over:

```csharp
var arena = context.AddScoring("floors");
arena.ResultsAfter = 60;      // frames after the end
arena.Results = page =>
{
    page.Title = "Floor cleared";
    page.More.Add(("Rupees", Game.Link.Rupees.ToString()));
    page.Buttons.Add(new ResultsButton("Next floor", () => Game.Log.Write("MyMod", "on we go")));
    page.Buttons.Add(new ResultsButton("Rest here"));
};
```

Or open it when you like: `Game.Ui.Screens.Open(new ResultsScreen(card))`.

## A page for a shop

```csharp
var page = new ShopPage("Between the floors", new ShopOffer[]
{
    new(ReceiptId.TenBombs, 30, "Ten bombs") { Description = "For walls, and for crowds." },
    new("Full hearts", 50, () => Game.Link.Heal(160)) { Picture = FightIcons.Heart, Stock = 1 },
});
page.Greeting = "Rest while you can.";
Game.Shops.OpenPage(page);
```

As many goods as you like. The price is taken at once. Items of the game or of a mod are held up when the page closes, one after the other, and a save state in between loses
none. Anything else is your own function. `Stock` is how many there are, `CanBuy` whether it is for sale now.
