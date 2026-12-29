# Loot tables

A loot table says what may drop, how often, and from where. It holds the game's items, a mod's items, creatures, perks, or anything your own code gives.

```csharp
var loot = context.AddLootTable("soldiers");
loot.Nothing = 5;                                          // the weight of getting nothing
loot.Add(SpriteId.Heart, 3);
loot.Add(LootThing.Item(ReceiptId.Boomerang), 0.2).Rarity = LootRarity.Rare;
loot.On(LootSource.Enemy, roll => roll.Sprite.Name.Contains("Soldier"));
```

Weights are shares: 3 comes three times as often as 1. `On` ties the table to a source, `replaces: true` takes the place of what the game would drop there. You can also roll yourself: `Drop(x, y)`
puts it on the ground, `Give()` hands it to Link, and `Roll()` only tells you what it would be.

## Fine tuning

| Entry | What it does |
|---|---|
| `Min`, `Max`, `CountFor` | How many |
| `Always`, `Chance` | It always comes, or has a chance of its own |
| `When`, `WeightFor` | Only at times, or a weight that changes |
| `Grows` | It gets likelier each time it does not come |
| `Rarity` | Its color, light and sounds: a ready one or your own `LootRarity` |

| Table | What it does |
|---|---|
| `Rolls`, `Distinct` | How many things come at once, and whether all differ |
| `Luck` | Your own rule for luck. `Game.Loot.Luck` is the number perks can raise |
| `Stays`, `ShowsName`, `Draw`, `CanTake` | How it lies on the ground |
| `Rolled`, `Taken` | Your code. `Rolled` can still change what comes |

A table can hold another table: `loot.Add(otherTable, 1)`. Things of your own are `LootThing.Own(name, picture, got => ...)`.

Another mod's table is `Game.Loot.Find("OtherMod.soldiers")`. You can add to it or change its entries.
