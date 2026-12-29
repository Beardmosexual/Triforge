using System.Collections.Generic;
using System.Linq;

using Triforge.ZeldaGame;

namespace Triforge.Api;

/// <summary>What was bought on a shop's page (<see cref="GameShops.OpenPage"/>) or came out of a loot table, and is still to be held up: one after the other, as Link can. Saved states keep it.</summary>
internal static class ShopRunner
{
    /// <summary>A game's item, or a mod's by its full id.</summary>
    internal sealed record Kept(int Receipt, string Item);

    private static readonly List<Kept> s_bought = new();

    public static void Bought(ShopOffer o)
    {
        if (o.Item is { } item) Bring(item);
        else if (o.ModItem != null) Bring(o.ModItem);
    }

    /// <summary>It is to be held up as soon as Link can.</summary>
    public static void Bring(ReceiptId item) => s_bought.Add(new Kept((int)item, null));
    /// <inheritdoc cref="Bring(ReceiptId)"/>
    public static void Bring(ModItemType item) => s_bought.Add(new Kept(-1, item.FullId));

    /// <summary>It is on its way to Link.</summary>
    public static bool Waits(ModItemType item) => s_bought.Any(b => b.Item == item.FullId);

    public static void AfterFrame()
    {
        if (s_bought.Count == 0)
            return;
        if (Ram.main_module_index is 0 or 1)
        {
            s_bought.Clear();
            return;
        }
        var b = s_bought[0];
        var item = b.Item == null ? null : ModItemRegistry.Instance.Types.GetValueOrDefault(b.Item);
        if (b.Item != null && item == null || (item != null ? PlayerCharacter.Instance.Receive(item) : PlayerCharacter.Instance.Receive((ReceiptId)b.Receipt)))
            s_bought.RemoveAt(0);
    }

    public static List<Kept> Keep() => s_bought.Count == 0 ? null : s_bought.ToList();

    public static void PutBack(List<Kept> kept)
    {
        s_bought.Clear();
        if (kept != null)
            s_bought.AddRange(kept);
    }
}
