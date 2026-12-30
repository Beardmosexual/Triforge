using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Triforge.ZeldaGame;

namespace Triforge.Presentation.Ui;

/// <summary>
/// Link's heads as the game draws them (his graphics in use, the colors of a mail) with the hair in a chosen color, the
/// hair color picker's preview; and the whole of him, for his clothes' colors.
/// </summary>
internal static class LinkHeads
{
    /// <summary>The heads shown: facing down, to the side (the sheet's first row: 8 heads of 2 x 2 tiles).</summary>
    public static readonly int[] Shown = { 3, 0 };

    /// <summary>The mail whose colors the preview takes: Link's in the game being played, else the green one.</summary>
    public static int Mail => Ram.link_armor < 3 ? Ram.link_armor : 0;

    /// <summary>
    /// One head (16 x 16 pixels, RGBA as <see cref="UiPainter.Pixels"/> takes them), its hair in <paramref name="hair"/>
    /// (BGR555; -1: the mail's own).
    /// </summary>
    public static uint[] Head(int head, int mail, int hair)
    {
        var px = new uint[16 * 16];
        byte[] gfx = Assets.kLinkGraphics;
        if (gfx == null)
            return px;
        var colors = new uint[16];
        for (int i = 1; i < 16; i++)
        {
            int c = LinkColors.Shown(mail, i - 1, 0, LinkColors.ClothesChosen, -1);
            if (i - 1 == LinkColors.kHair && hair >= 0)
                c = hair & 0x7fff;
            colors[i] = Rgba(c);
        }
        for (int t = 0; t < 4; t++)
        {
            int tile = head * 2 + (t & 1) + (t >> 1) * 16;   // top left, top right, bottom left, bottom right
            int b = tile * 32;
            if (b + 32 > gfx.Length)
                continue;
            for (int y = 0; y < 8; y++)
            {
                int p0 = gfx[b + y * 2], p1 = gfx[b + y * 2 + 1], p2 = gfx[b + 16 + y * 2], p3 = gfx[b + 16 + y * 2 + 1];
                for (int x = 0; x < 8; x++)
                {
                    int s = 7 - x;
                    int v = (p0 >> s & 1) | (p1 >> s & 1) << 1 | (p2 >> s & 1) << 2 | (p3 >> s & 1) << 3;
                    px[((t >> 1) * 8 + y) * 16 + (t & 1) * 8 + x] = colors[v];
                }
            }
        }
        return px;
    }

    /// <summary>A BGR555 color as RGBA (0xAABBGGRR, opaque), each 5-bit channel spread over 8 bits as the screen shows it.</summary>
    public static uint Rgba(int c)
    {
        uint r = (uint)(c & 31), g = (uint)(c >> 5 & 31), b = (uint)(c >> 10 & 31);
        r = r << 3 | r >> 2; g = g << 3 | g >> 2; b = b << 3 | b >> 2;
        return 0xff000000u | b << 16 | g << 8 | r;
    }

    // ---------------------------------------------------------------- the whole Link, walking

    private const int kWidth = 24, kHeight = 28, kLeft = 4, kTop = 2;   // the picture around him, room for his longest step
    private static readonly Dictionary<(int Facing, int Step), byte[]> s_bodies = new();   // each pixel's place in his colors, 0 none

    /// <summary>The size of <see cref="Body"/>.</summary>
    public static Point BodySize => new(kWidth, kHeight);

    /// <summary>
    /// Link walking, without his sword and shield, facing 0 up, 2 down, 4 left, 6 right: his graphics in use, the colors of a mail
    /// and of the gloves he wears (0 none, 1, 2) with those chosen (<see cref="LinkColors.Shown"/>). <see cref="BodySize"/> pixels, RGBA.
    /// </summary>
    public static uint[] Body(int facing, double seconds, int mail, int gloves, int[] clothes, int hair)
    {
        var px = new uint[kWidth * kHeight];
        if (Assets.kLinkGraphics == null)
            return px;
        int step = (int)(seconds * 7.5) % PlayerOam.StepsOfPose(0);
        if (!s_bodies.TryGetValue((facing, step), out var places))
            s_bodies[(facing, step)] = places = Places(facing, step);
        var colors = new uint[16];
        for (int i = 1; i < 16; i++)
            colors[i] = Rgba(LinkColors.Shown(mail, i - 1, gloves, clothes, hair));
        for (int i = 0; i < px.Length; i++)
            if (places[i] != 0)
                px[i] = colors[places[i]];
        return px;
    }

    /// <summary>His graphics may be others now (a mod's sprite): the pictures are made again.</summary>
    public static void ForgetBodies() => s_bodies.Clear();

    private static byte[] Places(int facing, int step)
    {
        var places = new byte[kWidth * kHeight];
        byte[] gfx = Assets.kLinkGraphics;
        foreach (var piece in PlayerOam.PiecesOf(0, step, facing, 0, 0))
        {
            if (!piece.IsBody)
                continue;
            for (int y = 0; y < piece.Size; y++)
                for (int x = 0; x < piece.Size; x++)
                {
                    int fx = piece.FlipX ? piece.Size - 1 - x : x, fy = piece.FlipY ? piece.Size - 1 - y : y;
                    int b = piece.Tiles[fy / 8 * 2 + fx / 8], row = b + (fy & 7) * 2, bit = 7 - (fx & 7);
                    int to = piece.X + x + kLeft, down = piece.Y + y + kTop;
                    if (b < 0 || row + 17 >= gfx.Length || to is < 0 or >= kWidth || down is < 0 or >= kHeight)
                        continue;
                    int v = gfx[row] >> bit & 1 | (gfx[row + 1] >> bit & 1) << 1 | (gfx[row + 16] >> bit & 1) << 2 | (gfx[row + 17] >> bit & 1) << 3;
                    if (v != 0)
                        places[down * kWidth + to] = (byte)v;
                }
        }
        return places;
    }
}
