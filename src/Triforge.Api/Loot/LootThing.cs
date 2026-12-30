using System;
using Triforge.Modding;

namespace Triforge.Api;

/// <summary>
/// Something a loot table can give: one of the game's pickups or items, a mod's item, a creature, another table, or whatever a mod makes of it.
/// For a kind of your own, make a class of it and say in <see cref="OnTaken"/> what Link gets.
/// </summary>
public abstract class LootThing
{
    /// <summary>What it is called.</summary>
    public virtual string Name => GetType().Name;
    /// <summary>Its picture as it lies on the ground, and as Link holds it up; null: a small bag.</summary>
    public virtual ModImage Picture => null;
    /// <summary>Link got it, picked up or straight away.</summary>
    /// <param name="got">What it is, how many, and where it came from.</param>
    public abstract void OnTaken(LootGot got);
    /// <summary>
    /// It is about to lie on the ground at that place. True: it saw to that itself, as the game's hearts and creatures do. False (as made): it hops out and lies there as a
    /// <see cref="LootOnGround"/> until Link walks over it.
    /// </summary>
    /// <param name="got">What it is.</param>
    /// <param name="x">Where, x of its middle (world pixels).</param>
    /// <param name="y">Where, y of its foot.</param>
    /// <param name="floor">The floor: 0 the upper one.</param>
    public virtual bool OnDropped(LootGot got, int x, int y, int floor) => false;
    /// <summary>False: it is never put into a chest's place (<see cref="LootRule.Replaces"/>), it falls beside it.</summary>
    public virtual bool FitsChest => true;

    /// <summary>
    /// One of the game's pickups, which works as it does in the game: a heart, a rupee, a fairy, a bee... A key or the shield is
    /// <see cref="Item(ReceiptId)"/>: the game's own pickups of these are of one room.
    /// </summary>
    /// <param name="pickup">Which.</param>
    public static LootThing Pickup(SpriteId pickup) => pickup switch
    {
        SpriteId.SmallKey => new ItemLoot(ReceiptId.SmallKey),
        SpriteId.BigKey => new ItemLoot(ReceiptId.BigKey),
        SpriteId.FighterShield => new ItemLoot(ReceiptId.FightersShield),
        _ => new PickupLoot(pickup),
    };
    /// <summary>One of the game's items: Link holds it up with the fanfare, as from a chest.</summary>
    /// <param name="item">Which.</param>
    public static LootThing Item(ReceiptId item) => new ItemLoot(item);
    /// <summary>A mod's item.</summary>
    /// <param name="item">Which.</param>
    /// <param name="heldUp">True: Link holds it up with the fanfare.</param>
    public static LootThing Item(ModItemType item, bool heldUp = true) => new ModItemLoot(item, heldUp);
    /// <summary>A creature that jumps out: an enemy, a person, a mod's sprite.</summary>
    /// <param name="type">Which.</param>
    /// <param name="ready">Called with it once it is there.</param>
    public static LootThing Creature(CreatureType type, Action<Sprite> ready = null) => new CreatureLoot(type, ready);
    /// <summary>A perk, for a run that goes on (<see cref="PerkSet"/>). Without one he gets nothing.</summary>
    /// <param name="set">Of which set.</param>
    /// <param name="perk">Which; null: the choice of cards comes.</param>
    public static LootThing Perk(PerkSet set, Perk perk = null) => new PerkLoot(set, perk);
    /// <summary>Anything: say what happens when Link gets it.</summary>
    /// <param name="name">What it is called.</param>
    /// <param name="picture">Its picture; null: a small bag.</param>
    /// <param name="taken">What Link gets.</param>
    public static LootThing Own(string name, ModImage picture, Action<LootGot> taken) => new OwnLoot(name, picture, taken);

    /// <summary>What it is called.</summary>
    public override string ToString() => Name;
}

internal sealed class PickupLoot(SpriteId pickup) : LootThing
{
    public SpriteId Type => pickup;
    public override string Name => Game.Sprites[pickup]?.Name ?? pickup.ToString();
    public override bool FitsChest => false;
    public override bool OnDropped(LootGot got, int x, int y, int floor)
    {
        for (int i = 0; i < Math.Min(got.Count, 8); i++)
            LootRunner.Pickup((int)pickup, x + LootRunner.Beside(i, got.Count), y, floor, i);
        return true;
    }
    // (nothing gives a pickup without its sprite: it falls at his feet)
    public override void OnTaken(LootGot got) => OnDropped(got, Game.Link.X + 8, Game.Link.Y + 24, Game.Link.Floor);
}

internal sealed class ItemLoot(ReceiptId item) : LootThing
{
    public ReceiptId Item => item;
    public override string Name => System.Text.RegularExpressions.Regex.Replace(item.ToString(), "(?<=[a-z])(?=[A-Z0-9])", " ");
    public override ModImage Picture => ItemRegistry.Instance.ReceiptIcon(item);
    public override void OnTaken(LootGot got)
    {
        for (int i = 0; i < got.Count; i++)
            ShopRunner.Bring(item);
    }
}

internal sealed class ModItemLoot(ModItemType item, bool heldUp) : LootThing
{
    public ModItemType Item => item;
    public bool HeldUp => heldUp;
    public override string Name => item.Name;
    public override ModImage Picture => item.Icon;
    public override void OnTaken(LootGot got)
    {
        for (int i = 0; i < got.Count; i++)
            if (heldUp) ShopRunner.Bring(item);
            else ModItemRegistry.Instance.Give(item);
    }
}

internal sealed class CreatureLoot(CreatureType type, Action<Sprite> ready) : LootThing
{
    public override string Name => type.Name;
    public override bool FitsChest => false;
    public override bool OnDropped(LootGot got, int x, int y, int floor)
    {
        for (int i = 0; i < Math.Min(got.Count, 8); i++)
            type.Spawn(x - 8 + LootRunner.Beside(i, got.Count), y - 16, s =>
            {
                s.Floor = floor;
                ready?.Invoke(s);
            });
        return true;
    }
    public override void OnTaken(LootGot got) => OnDropped(got, Game.Link.X + 8, Game.Link.Y + 40, Game.Link.Floor);
}

internal sealed class PerkLoot(PerkSet set, Perk perk) : LootThing
{
    public override string Name => perk?.Name ?? set.Name;
    public override ModImage Picture => perk?.Icon ?? FightIcons.Star;
    public override void OnTaken(LootGot got)
    {
        if (!set.IsRunning)
            return;
        for (int i = 0; i < got.Count; i++)
            if (perk != null) set.Give(perk);
            else set.Offer();
    }
}

internal sealed class OwnLoot(string name, ModImage picture, Action<LootGot> taken) : LootThing
{
    public override string Name => name;
    public override ModImage Picture => picture;
    public override void OnTaken(LootGot got) => taken?.Invoke(got);
}
