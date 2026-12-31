using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Triforge.Engine.Settings;

namespace Triforge.Presentation.Ui;

/// <summary>The metals of the panels' frames.</summary>
internal enum UiMetal { Gold, Green, Red, Blue, Copper }

/// <summary>
/// The menus' look the player chose (docs/dev/new-look.md): the new one, metal frames, name plates and the night sky, or
/// Classic, the flat browns the menus had before. All its pictures are drawn here, none is a file: a few small textures, made
/// once for the size the window has.
/// </summary>
internal static class UiStyle
{
    private static DisplaySettings Set => SettingsStore.General.Display;

    public static bool Classic { get; private set; } = true;
    private static MenuLetters s_letters = MenuLetters.Plain;
    private static PixelLetters s_titles, s_texts;
    private static bool s_waits;

    /// <summary>Takes the style and the letters of the options (as the program starts, and when one of them changes).</summary>
    public static void Apply()
    {
        if (!UiTheme.Ready)
            return;
        bool classic = Set.MenuStyle == MenuStyle.Classic;
        var letters = classic ? MenuLetters.Plain : Set.MenuLetters;
        if (classic != Classic)
            UiTheme.Colors(Classic = classic);
        if (letters == s_letters && !s_waits)
            return;
        s_letters = letters;
        s_titles = s_texts = null;
        s_waits = false;
        if (letters == MenuLetters.Triforge)
            s_titles = PixelLetters.Own(UiTheme.TitleFont);
        else if (letters == MenuLetters.Game)
        {
            // (its own pictures: only once its data is there, and Triforge's letters until then)
            s_waits = ZeldaGame.ZeldaRtl.Env?.dialogueFontData == null;
            s_titles = s_waits ? PixelLetters.Own(UiTheme.TitleFont) : PixelLetters.OfGameTitles(UiTheme.TitleFont);
            s_texts = s_waits ? null : PixelLetters.OfGameTexts(UiTheme.TextFont);
        }
        UiPainter.ForgetLines();
    }

    /// <summary>The letters for that size of text; null: the plain ones.</summary>
    public static PixelLetters Letters(UiTextSize size)
    {
        if (s_waits && ZeldaGame.ZeldaRtl.Env?.dialogueFontData != null)
            Apply();
        return size >= UiTextSize.Large ? s_titles : s_texts;
    }

    // ---- The pictures ----

    private static readonly Dictionary<(string Name, int Pixel), Texture2D> s_made = new();

    private static Texture2D Made(string name, int px, Func<(int W, int H, Color[] Dots)> draw)
    {
        if (s_made.TryGetValue((name, px), out var t))
            return t;
        if (s_made.Count > 24)
            s_made.Clear();   // (the window's size changed; not disposed of here: this frame may still draw them)
        var (w, h, dots) = draw();
        var big = new Color[w * px * h * px];
        for (int y = 0; y < h * px; y++)
            for (int x = 0; x < w * px; x++)
                big[y * w * px + x] = dots[y / px * w + x / px];
        t = new Texture2D(UiTheme.Pixel.GraphicsDevice, w * px, h * px);
        t.SetData(big);
        return s_made[(name, px)] = t;
    }

    private static Color Mix(Color a, Color b, float t) => Color.Lerp(a, b, t);
    private static Color Lit(Color c, float k) => new(Math.Min(255, (int)(c.R * k)), Math.Min(255, (int)(c.G * k)), Math.Min(255, (int)(c.B * k)));
    private static readonly Color Ink = new(8, 6, 10);

    /// <summary>A frame's width, in its own pixels (its last two only a shade), and its picture's side.</summary>
    public const int FrameEdge = 6, FrameLine = 4, FrameSide = 96;

    /// <summary>A panel's frame: a dark line, two rows of worked metal, a pale line, a shade inside, a stud at each corner.</summary>
    public static Texture2D Frame(UiMetal metal, int px) => Made("frame " + metal, px, () =>
    {
        var (hi, mid, lo) = metal switch
        {
            UiMetal.Gold => (new Color(255, 236, 90), new Color(226, 160, 32), new Color(140, 88, 18)),
            UiMetal.Green => (new Color(110, 226, 96), new Color(44, 150, 44), new Color(20, 88, 30)),
            UiMetal.Red => (new Color(255, 96, 72), new Color(206, 30, 28), new Color(118, 10, 18)),
            UiMetal.Blue => (new Color(130, 176, 255), new Color(56, 92, 196), new Color(26, 44, 116)),
            _ => (new Color(232, 150, 88), new Color(164, 94, 50), new Color(88, 48, 30)),
        };
        const int n = FrameSide;
        var to = new Color[n * n];
        float[] grain = { 0, 0, .1f, .1f, -.06f, -.06f, .05f, 0, -.1f, -.1f, 0, .08f };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int d = Math.Min(Math.Min(x, y), Math.Min(n - 1 - x, n - 1 - y));
                bool top = y == d, left = !top && x == d, foot = !top && !left && n - 1 - y == d;
                float light = Math.Clamp((top ? .86f : left ? .68f : foot ? .34f : .44f) + grain[(top || foot ? x : y) % 12], 0, 1);
                var metalInk = light > .5f ? Mix(mid, hi, light * 2 - 1) : Mix(lo, mid, light * 2);
                to[y * n + x] = d switch
                {
                    0 => Ink, 1 => Lit(metalInk, 1.12f), 2 => Lit(metalInk, .86f), 3 => Lit(new Color(236, 228, 214), top || left ? 1 : .86f),
                    4 => Color.Black * .43f, 5 => Color.Black * .18f, _ => Color.Transparent,
                };
            }
        string[] stud = { "DDDDDD", "DWMLM.", "DMWWL.", "DLWWM.", "DMLM..", "D....." };
        for (int y = 0; y < 5; y++)
            for (int x = 0; x < 5; x++)
            {
                var c = stud[y][x] switch { 'W' => Color.White, 'L' => Lit(hi, 1.1f), 'M' => mid, _ => Ink };
                foreach (int yy in new[] { y, n - 1 - y })
                    foreach (int xx in new[] { x, n - 1 - x })
                        to[yy * n + xx] = c;
            }
        return (n, n, to);
    });

    /// <summary>A name plate's thin line of copper.</summary>
    public static Texture2D PlateFrame(int px) => Made("plate", px, () =>
    {
        const int n = FrameSide;
        var to = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int d = Math.Min(Math.Min(x, y), Math.Min(n - 1 - x, n - 1 - y));
                bool lit = y == d || x == d;
                to[y * n + x] = d switch { 0 => Ink, 1 => lit ? new Color(250, 190, 96) : new Color(150, 94, 44), 2 => Color.Black * .35f, _ => Color.Transparent };
            }
        return (n, n, to);
    });

    /// <summary>The side of the cloudy pictures, in their own pixels: each goes on into itself.</summary>
    public const int CloudSide = 160;

    /// <summary>The panels' dark inside; the night sky, with its stars.</summary>
    public static Texture2D Clouds(bool night, int px) => Made(night ? "night" : "dark", px, () =>
    {
        const int n = CloudSide;
        var rnd = new Random(night ? 11 : 7);
        var sum = new float[n * n];
        foreach (var (cells, weight) in new[] { (4, 1f), (8, .5f), (16, .25f) })
        {
            var grid = new float[cells * cells];
            for (int i = 0; i < grid.Length; i++) grid[i] = (float)rnd.NextDouble();
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float gx = x * cells / (float)n, gy = y * cells / (float)n;
                    int x0 = (int)gx, y0 = (int)gy, x1 = (x0 + 1) % cells, y1 = (y0 + 1) % cells;
                    float fx = MathHelper.SmoothStep(0, 1, gx - x0), fy = MathHelper.SmoothStep(0, 1, gy - y0);
                    sum[y * n + x] += weight * MathHelper.Lerp(MathHelper.Lerp(grid[y0 * cells + x0], grid[y0 * cells + x1], fx),
                                                               MathHelper.Lerp(grid[y1 * cells + x0], grid[y1 * cells + x1], fx), fy);
                }
        }
        float least = float.MaxValue, most = float.MinValue;
        foreach (float v in sum) (least, most) = (Math.Min(least, v), Math.Max(most, v));
        var (dark, light) = night ? (new Color(10, 10, 34), new Color(26, 28, 84)) : (new Color(9, 10, 20), new Color(20, 23, 40));
        var to = new Color[n * n];
        for (int i = 0; i < to.Length; i++)
            to[i] = Mix(dark, light, MathF.Floor((sum[i] - least) / (most - least) * 7) / 7);
        for (int i = 0; night && i < 70; i++)
        {
            int at = rnd.Next(n * n);
            to[at] = Mix(to[at], new Color(196, 206, 255), i % 20 == 0 ? .7f : i % 3 == 0 ? .45f : .25f);
        }
        return (n, n, to);
    });

    /// <summary>The Triforce, all its sides equal: a triangle is 15 x 13 of its pixels (the small one 7 x 6).</summary>
    public static Texture2D Triforce(bool small, int px) => Made(small ? "triforce small" : "triforce", px, () =>
    {
        var (w, h, edge) = small ? (7, 6, 1) : (15, 13, 2);
        int W = 2 * w + 1, H = 2 * h + 1;
        var to = new Color[W * H];
        foreach (var (cx, top) in new[] { (w, 0), (w / 2, h + 1), (w + 1 + w / 2, h + 1) })
            for (int y = 0; y < h; y++)
            {
                int half = (int)(w / 2 * y / (float)(h - 1) + .5f);
                for (int x = -half; x <= half; x++)
                    to[(top + y) * W + cx + x] = y == h - 1 || half - x < edge && x > 0 ? new Color(196, 128, 22)
                        : x + half < edge ? new Color(255, 248, 170) : new Color(248, 208, 56);
            }
        return (W, H, to);
    });

    /// <summary>The chosen line's inside, from gold at its left to the night at its right.</summary>
    public static Texture2D Glowing => Made("chosen", 1, () =>
    {
        var to = new Color[64];
        for (int x = 0; x < 64; x++)
            to[x] = Mix(new Color(107, 70, 18), new Color(44, 39, 72), x / 63f);
        return (64, 1, to);
    });

    /// <summary>The light around the chosen line: its middle whole, fading out over half its side.</summary>
    public static Texture2D Halo => Made("halo", 1, () =>
    {
        const int n = 32;
        var to = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Math.Clamp(1 - new Vector2(x + .5f - n / 2f, y + .5f - n / 2f).Length() / (n / 2f), 0, 1);
                to[y * n + x] = Color.White * (d * d);
            }
        return (n, n, to);
    });

    // ---- What is chosen comes forward ----

    private static readonly Dictionary<Rectangle, (double From, double Last)> s_risen = new();

    /// <summary>How far that line has come forward, 0 to 1: it does as it is chosen, in a tenth of a second.</summary>
    public static float Risen(Rectangle r, double time)
    {
        if (!s_risen.TryGetValue(r, out var at) || time - at.Last > .1 || time < at.Last)
        {
            if (s_risen.Count > 64) s_risen.Clear();
            at.From = time;
        }
        s_risen[r] = (at.From, time);
        float t = Math.Clamp((float)(time - at.From) / .1f, 0, 1);
        return 1 - (1 - t) * (1 - t);
    }
}
