using System;
using Triforge.ZeldaGame;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Api;

// Game.Link, what he does by code: a dash, a spin, a blow, an item, without the button and without having the item.
public sealed partial class PlayerCharacter
{
    /// <summary>
    /// He can begin one of these now (<see cref="Dash"/>, <see cref="SpinAttack"/>, <see cref="SwingSword"/>, <see cref="Use"/>, <see cref="Dig"/>): he is on
    /// his feet with his hands free, not hurt, not a bunny, not in a doorway or in the water, and no text or menu is open.
    /// </summary>
    public bool CanAct => WorldRegistry.Instance.IsPlaying && LinkMoving.CanStart(false) && button_b_frames is 0 or >= 9;

    /// <summary>
    /// He runs as with the Pegasus Boots, whether he has them or not: until he meets something, the player presses another way, or
    /// <see cref="StopDash"/>. No button is held for it. He bursts piles of rocks and shakes trees as he does with the boots.
    /// </summary>
    /// <param name="way">Which way; null: the way he faces.</param>
    /// <param name="charge">Frames he runs on the spot first, 0 (default: off at once) to 29 (the game's).</param>
    /// <returns>False: he cannot now.</returns>
    public bool Dash(Facing? way = null, int charge = 0) => CanAct && LinkByCode.Dash((int)(way ?? Facing), charge);

    /// <summary>He stops running at once.</summary>
    public void StopDash()
    {
        if (link_is_running != 0)
        {
            ZeldaGame.Player.Link_CancelDash();
            link_speed_setting = 0;
        }
    }

    /// <summary>He does the spin attack with his sword, without charging it. False: he cannot now, or has no sword.</summary>
    public bool SpinAttack() => CanAct && HasSword && LinkByCode.AskSpin();

    /// <summary>He swings his sword once. False: he cannot now, or has no sword.</summary>
    public bool SwingSword() => CanAct && HasSword && LinkByCode.AskSwing();

    private static bool HasSword => link_sword_type is not 0 and not 0xff;

    /// <summary>
    /// He uses one of the game's items, as if it were on Y: the hammer's blow, the hookshot, a medallion... The player's item stays on Y.
    /// The bottle (<see cref="ItemRegistry"/>), the cape and the Cane of Byrna cannot be: the game ends those by the item on Y.
    /// </summary>
    /// <param name="item">The item. <see cref="ItemId.Mushroom"/> is the magic powder, <see cref="ItemId.Flute"/> calls the bird; to dig: <see cref="Dig"/>.</param>
    /// <param name="free">True (default): whether he has it or not, and it takes no magic, bomb or arrow. False: only if he has it, at its cost.</param>
    /// <returns>False: he cannot now, or that item cannot be used so.</returns>
    public bool Use(ItemId item, bool free = true)
    {
        int number = Array.IndexOf(kItemInHand, item);
        if (item is ItemId.None or ItemId.Bottle or ItemId.Cape or ItemId.CaneOfByrna || number <= 0 || !CanAct || !free && !Game.Items.Has(item))
            return false;
        return LinkByCode.AskItem(item == ItemId.Flute ? LinkByCode.Flute : number, free);
    }

    /// <summary>He digs in front of him, as with the shovel, whether he has it or not. False: he cannot now.</summary>
    public bool Dig() => CanAct && LinkByCode.AskItem(LinkByCode.Shovel, true);
}
