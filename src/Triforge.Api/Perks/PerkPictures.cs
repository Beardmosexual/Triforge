using System;
using System.Collections.Generic;

namespace Triforge.Api;

/// <summary>The pictures of the ready parts, made here: nothing of the game's.</summary>
internal static class PerkPictures
{
    private static readonly Dictionary<(int, int, int, uint), ModImage> s_made = new();

    private static ModImage Once((int, int, int, uint) key, Func<ModImage> make)
    {
        if (s_made.TryGetValue(key, out var had))
            return had;
        if (s_made.Count > 512)
            s_made.Clear();   // (a mod whose colors change all the time)
        return s_made[key] = make();
    }

    private static uint Mix(uint a, uint b, double t)
    {
        uint c = 0xff000000;
        for (int s = 0; s < 24; s += 8)
            c |= (uint)Math.Round((a >> s & 255) * (1 - t) + (b >> s & 255) * t) << s;
        return c;
    }

    /// <summary>A small ball of light.</summary>
    public static ModImage Ball(int r, uint color) => Once((0, r, 0, color), () =>
    {
        int n = 2 * r + 1;
        var px = new uint[n * n];
        for (int i = 0; i < px.Length; i++)
        {
            double d = Math.Sqrt((i % n - r) * (i % n - r) + (i / n - r) * (i / n - r)) / (r + 0.3);
            px[i] = d > 1 ? 0 : d < 0.5 ? 0xffffffff : Mix(0xffffffff, color, (d - 0.5) * 2);
        }
        return new ModImage(n, n, px);
    });

    /// <summary>A ring of that size, thinner and with more gaps the further it has run (0 to 1).</summary>
    public static ModImage Ring(int r, double run, uint color)
    {
        int step = (int)(Math.Clamp(run, 0, 1) * 16);
        return Once((1, r, step, color), () =>
        {
            int n = 2 * r + 3;
            double thick = 8 - 6 * step / 16.0, gone = Math.Max(0, step - 9) / 8.0;
            var px = new uint[n * n];
            for (int i = 0; i < px.Length; i++)
            {
                int x = i % n - r - 1, y = i / n - r - 1;
                double into = (r - Math.Sqrt(x * x + y * y)) / thick;
                if (into is < 0 or > 1 || ((x * 5 + y * 11 + x * y) & 15) / 16.0 < gone)
                    continue;
                px[i] = into < 0.25 ? 0xffffffff : into < 0.6 ? Mix(0xffffffff, color, 0.6) : ((x + y) & 1) == 0 ? color : 0;
            }
            return new ModImage(n, n, px);
        });
    }

    /// <summary>A picture in another color, half see-through as a net of pixels when wanted.</summary>
    public static ModImage Tinted(ModImage image, uint color, double much, bool net = false)
    {
        var px = image.GetPixels();
        var to = new uint[px.Length];
        for (int i = 0; i < px.Length; i++)
            to[i] = px[i] >> 24 == 0 || net && ((i % image.Width + i / image.Width) & 1) == 0 ? 0 : Mix(px[i], color, much);
        return new ModImage(image.Width, image.Height, to);
    }
}
