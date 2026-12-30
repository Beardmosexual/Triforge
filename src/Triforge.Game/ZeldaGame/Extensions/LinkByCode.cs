using static Triforge.ZeldaGame.Ram;

namespace Triforge.ZeldaGame;

/// <summary>
/// Port: what a mod has Link do by itself (Game.Link.Dash, SpinAttack, SwingSword, Use, Dig), without its button and without
/// the item. What is asked for is begun by the game's own code, in Link's next frame, at the place where it reads the button.
/// Nothing here runs unless a mod asks.
/// </summary>
public static class LinkByCode
{
    private enum Act { None, Item, Swing, Spin }

    /// <summary>Items of <see cref="Player.Link_HandleYItem"/> on their own: the game has both in one place (8).</summary>
    public const int Shovel = 21, Flute = 22;

    private static Act s_asked;
    private static int s_item, s_running;
    private static byte s_at, s_held;
    private static bool s_free, s_dash;

    private static bool Asked(Act act)
    {
        if (s_asked != act)
            return false;
        s_asked = Act.None;
        return (byte)(frame_counter - s_at) <= 2;   // (older: his frame did not come to it, it is not done later by surprise)
    }

    private static bool Ask(Act act)
    {
        if (!LinkMoving.CanStart(false) || button_b_frames is > 0 and < 9)
            return false;
        (s_asked, s_at) = (act, frame_counter);
        return true;
    }

    /// <summary>He uses item <paramref name="item"/> in his next frame; <paramref name="free"/>: whether he has it or not, and at no cost.</summary>
    public static bool AskItem(int item, bool free)
    {
        if (!Ask(Act.Item))
            return false;
        (s_item, s_free) = (item, free);
        return true;
    }

    public static bool AskSwing() => Ask(Act.Swing);
    public static bool AskSpin() => Ask(Act.Spin);

    /// <summary>Link_HandleYItem: the item asked for, 0 when there is none; it is then in use until his hands are free.</summary>
    internal static int TakeItem()
    {
        if (s_running != 0 && (link_item_in_hand | link_position_mode) == 0 && (button_mask_b_y & 0x40) == 0)
            s_running = 0;
        if (s_asked != Act.Item)
            return 0;
        s_running = Asked(Act.Item) ? s_item : 0;
        return s_running;
    }

    internal static bool TakeSwing() => s_asked == Act.Swing && Asked(Act.Swing);
    internal static bool TakeSpin() => s_asked == Act.Spin && Asked(Act.Spin);

    /// <summary>The item in use is lent to him: he need not have it, and it costs nothing.</summary>
    internal static bool IsFree => s_running != 0 && s_free;

    /// <summary>He runs as with the boots, at once or after <paramref name="charge"/> frames on the spot (0 to 29).</summary>
    public static bool Dash(int facing, int charge)
    {
        if (!LinkMoving.CanStart(false))
            return false;
        Player.Link_ResetSwordAndItemUsage();
        link_direction_facing = (byte)(facing << 1);
        Player.Link_PerformDash();
        if (link_is_running == 0)
            return false;
        link_countdown_for_dash = (byte)System.Math.Clamp(charge, 0, 29);
        index_of_dashing_sfx = 0;
        link_speed_setting = 16;
        link_animation_steps = 0;
        link_some_direction_bits = link_direction = link_direction_last = (byte)(8 >> facing);
        (s_dash, s_held) = (true, (byte)(joypad1H_last & 0xf));
        return true;
    }

    /// <summary>A dash begun with the button: a mod's is over.</summary>
    internal static void DashBegins() => s_dash = false;

    /// <summary>His dash is a mod's: it needs no button held.</summary>
    internal static bool IsDashing => s_dash && link_is_running != 0;

    /// <summary>The way held as a mod's dash began does not stop it: only one pressed since.</summary>
    internal static bool StopsDash(byte way)
    {
        if (way == s_held)
            return false;
        s_held = 0;
        return way != 0 && way != (8 >> (link_direction_facing >> 1));
    }
}
