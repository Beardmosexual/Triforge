using static Triforge.ZeldaGame.Ram;

namespace Triforge.ZeldaGame;

/// <summary>
/// Port (modding): Link's picture in its parts. The game computes all of him each frame as always (his sword's reach, his blinking
/// after a blow); then the parts a mod hides are taken out of the OAM, and a picture of a mod's goes where his body was among them.
/// </summary>
internal static class LinkParts
{
    public const int Body = 1, Held = 2, Shield = 4, Ground = 8, All = 15;

    // Which part wrote each entry this frame (0: none of his).
    private static readonly byte[] s_of = new byte[128];
    private static int s_hidden;
    private static bool s_on;

    /// <summary>The pose he was drawn in last: its row and step (as yt, rt in LinkOam_Main), where he faced.</summary>
    public static byte Pose, Step, Facing;
    /// <summary>His place as drawn (on stairs a little beside his own).</summary>
    public static int X, Y;
    /// <summary>He was seen: not blinking, not under the cape...</summary>
    public static bool Seen;

    public static void Begin()
    {
        s_hidden = GameHost.Player.LinkHidden || ExtCamera.Active && ExtCamera.LinkOffView ? All : GameHost.Player.HiddenLinkParts & All;
        s_on = s_hidden != 0 || GameHost.Player.DrawsLinkBody;
        if (!s_on)
            return;
        for (int e = 0; e < 128; e++)
            s_of[e] = (byte)(g_ram[0x801 + e * 4] != 0xf0 ? 0x80 : 0);   // (written before him: not his)
    }

    public static void Posed(byte pose, byte step) => (Pose, Step, Facing) = (pose, step, link_direction_facing);

    /// <summary>What was written since the last call is that part.</summary>
    public static void Drawn(int part)
    {
        if (!s_on)
            return;
        for (int e = 0; e < 128; e++)
            if (s_of[e] == 0 && g_ram[0x801 + e * 4] != 0xf0)
                s_of[e] = (byte)part;
    }

    public static void End(int bodyAt, byte priority, bool seen)
    {
        (X, Y, Seen) = (link_x_coord, link_y_coord, seen);
        if (!s_on)
            return;
        int hidden = s_hidden;
        s_on = false;
        if ((hidden & Body) == 0)
            hidden |= GameHost.Player.DrawLinkBody(bodyAt, priority);
        for (int e = 0; e < 128; e++)
            if ((s_of[e] & hidden) != 0)
                g_ram[0x801 + e * 4] = 0xf0;
    }
}
