using System;
using System.Collections.Generic;

namespace Triforge.Api;

/// <summary>
/// Small ready-made pictures for what is shown of a fight (<see cref="HealthBars"/>), 9 x 9 pixels. None of them is the game's.
/// A mod's own can be of any size.
/// </summary>
public static class FightIcons
{
    private static readonly Dictionary<uint, ModImage> s_flags = new();

    /// <summary>A flame: fire, burning.</summary>
    public static ModImage Flame { get; } = Draw(
        "....r....",
        "...rr....",
        "...rrr.r.",
        ".r.rorrr.",
        ".rrroorr.",
        ".rroyoorr",
        ".rroyyorr",
        "..royyor.",
        "...rrrr..");
    /// <summary>A snowflake: ice, frozen.</summary>
    public static ModImage Snowflake { get; } = Draw(
        "....c....",
        ".c..w..c.",
        "..c.w.c..",
        "...cwc...",
        "cwwwwwwwc",
        "...cwc...",
        "..c.w.c..",
        ".c..w..c.",
        "....c....");
    /// <summary>A bolt: lightning, shocked.</summary>
    public static ModImage Bolt { get; } = Draw(
        ".....yy..",
        "....yy...",
        "...yy....",
        "..yyyyy..",
        "....yy...",
        "...yy....",
        "..yy.....",
        "..y......",
        ".y.......");
    /// <summary>A drop: poison.</summary>
    public static ModImage Drop { get; } = Draw(
        "....g....",
        "....g....",
        "...ggg...",
        "...ggg...",
        "..gGggg..",
        "..Ggggg..",
        "..Ggggg..",
        "..ggggg..",
        "...ggg...");
    /// <summary>A heart: health.</summary>
    public static ModImage Heart { get; } = Draw(
        ".........",
        ".rr...rr.",
        "rwrr.rrrr",
        "rwrrrrrrr",
        "rrrrrrrrr",
        ".rrrrrrr.",
        "..rrrrr..",
        "...rrr...",
        "....r....");
    /// <summary>A star: magic.</summary>
    public static ModImage Star { get; } = Draw(
        "....p....",
        "....p....",
        "...pwp...",
        ".ppwwwpp.",
        "pwwwwwwwp",
        ".ppwwwpp.",
        "...pwp...",
        "....p....",
        "....p....");
    /// <summary>A crown: the elite.</summary>
    public static ModImage Crown { get; } = Draw(
        ".........",
        "....y....",
        "y..yyy..y",
        "yy.yyy.yy",
        "yyyyyyyyy",
        "yyryyyryy",
        "yyyyyyyyy",
        ".ooooooo.",
        ".........");
    /// <summary>A skull: a boss, a danger.</summary>
    public static ModImage Skull { get; } = Draw(
        "..wwwww..",
        ".wwwwwww.",
        ".wwwwwww.",
        ".wkkwkkw.",
        ".wkkwkkw.",
        ".wwwkwww.",
        "..wwwww..",
        "..wkwkw..",
        ".........");
    /// <summary>An hourglass: slowed, a time.</summary>
    public static ModImage Hourglass { get; } = Draw(
        ".ccccccc.",
        "..wwwww..",
        "..wcccw..",
        "...wcw...",
        "....w....",
        "...w.w...",
        "..w.c.w..",
        "..wcccw..",
        ".ccccccc.");
    /// <summary>A sword: harder blows.</summary>
    public static ModImage Sword { get; } = Draw(
        ".......ww",
        "......wcw",
        ".....wcw.",
        "....wcw..",
        ".o.wcw...",
        ".oowc....",
        "..ooo....",
        ".oo.oo...",
        "oo.......");
    /// <summary>A shield: hurt less.</summary>
    public static ModImage Shield { get; } = Draw(
        ".wwwwwww.",
        ".wbbwbbw.",
        ".wbbwbbw.",
        ".wwwwwww.",
        ".wbbwbbw.",
        ".wbbwbbw.",
        "..wbwbw..",
        "...www...",
        "....w....");
    /// <summary>An arrow up: something good.</summary>
    public static ModImage Up { get; } = Draw(
        ".........",
        "....g....",
        "...ggg...",
        "..ggggg..",
        ".ggggggg.",
        "...ggg...",
        "...ggg...",
        "...ggg...",
        ".........");
    /// <summary>An arrow down: something bad.</summary>
    public static ModImage Down { get; } = Draw(
        ".........",
        "...rrr...",
        "...rrr...",
        "...rrr...",
        ".rrrrrrr.",
        "..rrrrr..",
        "...rrr...",
        "....r....",
        ".........");

    /// <summary>A gem: money, a price.</summary>
    public static ModImage Gem { get; } = Draw(
        "....g....",
        "...gGg...",
        "..gGGgg..",
        "..gGggg..",
        "..gGggg..",
        "..gGggg..",
        "..ggggg..",
        "...ggg...",
        "....g....");

    /// <summary>A team's banner in its color (0xAABBGGRR).</summary>
    public static ModImage Banner(uint color)
    {
        color |= 0xff000000;
        if (s_flags.TryGetValue(color, out var made))
            return made;
        if (s_flags.Count > 256)
            s_flags.Clear();
        uint dark = 0xff000000 | (color >> 1 & 0x7f7f7f);
        return s_flags[color] = Draw(c => c switch { 'x' => color, 'X' => dark, _ => Color(c) },
            "ooooooooo",
            ".xxxxxxx.",
            ".xxxwxxx.",
            ".xxwwwxx.",
            ".xxxwxxx.",
            ".XxxxxxX.",
            ".Xxx.xxX.",
            ".xx...xx.",
            ".x.....x.");
    }

    private static uint Color(char c) => c switch
    {
        'r' => 0xff2838e8, 'o' => 0xff2090f0, 'y' => 0xff50e0f8, 'w' => 0xfff8f8f8, 'c' => 0xfff0b860, 'g' => 0xff40c050, 'G' => 0xffb0f0b8,
        'p' => 0xfff070c0, 'b' => 0xffd06030, 'k' => 0xff201820, _ => 0,
    };

    private static ModImage Draw(params string[] rows) => Draw(Color, rows);

    private static ModImage Draw(Func<char, uint> color, params string[] rows)
    {
        int w = rows[0].Length;
        var px = new uint[w * rows.Length];
        for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = color(rows[y][x]);
        return new ModImage(w, rows.Length, px);
    }
}
