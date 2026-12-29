# Mods working together

A mod can offer things by name, and others can use them without a reference to it. Each still works when the other is not there.

```csharp
// in the shop's mod
context.Offer("Price", (string item) => item == "fox" ? 100 : 20);

// in another mod
if (Game.Mods.TryCall("TheShop", "Price", out int price, "fox"))
    context.Log($"a fox costs {price}");
```

`TryCall` is false when that mod is not there, does not offer it, or offers something of another shape.

In a mod's own code:

| Call | What it is for |
|---|---|
| `context.Offer(name, function)` | A function others can call |
| `context.Offer(thing)` | All public methods and properties of an object, by their names |
| `context.OfferEvent<T>(name)` | An event others can hear: `Raise` it when it happens |
| `context.Ask(name, value)` | A value others may change before the mod uses it |

In the other mods:

| Call | What it is for |
|---|---|
| `Game.Mods.TryCall(id, name, ...)` | Calls one thing a mod offers |
| `Game.Mods.Get<T>(id)` | Several of them as an interface of your own; null when the mod is not there or lacks one |
| `Game.Mods.Event<T>("TheShop.Sold")` | Hears its event |
| `Game.Mods.Change<T>("TheShop.Price", price => price / 2)` | Changes its value |
| `Game.Mods.OfferedBy(id)` | All a mod offers |
| `Game.Mods.IsRunning(id, version)` | It is there, and new enough |

Offer in `Load`, look for others in `PostLoad`: all mods are there by then.

## Two mods that do the same thing

When two mods both draw the night, one can leave parts of it to the other. The first offers a switch for each of its parts:

```csharp
var off = new HashSet<string>();                                     // not kept: the other mod says it again at each start
context.Offer("Parts", () => new[] { "Night", "Weather", "Animals" });
context.Offer("SetPart", (string part, bool on) => { if (on) off.Remove(part); else off.Add(part); });

Game.Events.Frame.Ended.Subscribe(_ =>
{
    if (!off.Contains("Night"))
        Game.Graphics.Grade.Darkness = 0.5f;
});
```

The other names what it wants as an interface, and shows its options only when it gets it:

```csharp
public interface ILivelyNight
{
    string[] Parts();
    void SetPart(string part, bool on);
}
```

```csharp
if (Game.Mods.TryCall("LivelyNight", "Parts", out string[] parts))   // in PostLoad; with the interface: Game.Mods.Get<ILivelyNight>("LivelyNight")
    foreach (string part in parts)
        Game.Mods.TryCall("LivelyNight", "SetPart", part, context.Settings.Get("theirs." + part, part == "Animals"));
```

What both need to agree on, such as the hour and the weather, is in `Game.Time` and `Game.Weather`: the mod that has that part sets it, the other only reads it.

Change nothing about an offer once others use it. Add a new one instead.
