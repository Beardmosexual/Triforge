using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Triforge.Modding;

namespace Triforge.Api;

/// <summary>
/// How rare a loot is, and how that shows: the ready ones are <see cref="Common"/> to <see cref="Legendary"/>; make your own with <c>new</c>, or change the ready ones.
/// </summary>
public sealed class LootRarity
{
    /// <summary>A rarity.</summary>
    /// <param name="name">Its name to show.</param>
    /// <param name="rank">How rare: 0 common. Luck (<see cref="LootTable.Luck"/>) helps the higher ones more.</param>
    /// <param name="color">Its color.</param>
    public LootRarity(string name, int rank, Color color) => (Name, Rank, Color) = (name, rank, color);

    /// <summary>Its name to show.</summary>
    public string Name { get; set; }
    /// <summary>How rare: 0 common.</summary>
    public int Rank { get; set; }
    /// <summary>Its color.</summary>
    public Color Color { get; set; }
    /// <summary>How high the light that stands over it is, pixels; 0: none.</summary>
    public int Light { get; set; }
    /// <summary>What sounds as it falls out; null: nothing.</summary>
    public SoundEffect? DropSound { get; set; }
    /// <summary>What sounds as Link picks it up; null: nothing.</summary>
    public SoundEffect? TakeSound { get; set; } = SoundEffect.ItemPickup;

    /// <summary>Common: no light.</summary>
    public static LootRarity Common { get; } = new("Common", 0, new Color(0xe8, 0xe8, 0xe8));
    /// <summary>Uncommon: a small green light.</summary>
    public static LootRarity Uncommon { get; } = new("Uncommon", 1, new Color(0x58, 0xd8, 0x58)) { Light = 20 };
    /// <summary>Rare: a blue light.</summary>
    public static LootRarity Rare { get; } = new("Rare", 2, new Color(0x50, 0x98, 0xff)) { Light = 36 };
    /// <summary>Epic: a high violet light.</summary>
    public static LootRarity Epic { get; } = new("Epic", 3, new Color(0xc0, 0x60, 0xff)) { Light = 56, DropSound = SoundEffect.Fairy };
    /// <summary>Legendary: a very high golden light.</summary>
    public static LootRarity Legendary { get; } = new("Legendary", 4, new Color(0xff, 0xb0, 0x30)) { Light = 88, DropSound = SoundEffect.Secret };

    /// <summary>Its name.</summary>
    public override string ToString() => Name;
}

/// <summary>The pictures of loot, made here: nothing of the game's.</summary>
internal static class LootPictures
{
    private static readonly Dictionary<(int, uint, int), ModImage> s_lights = new();

    /// <summary>A light that stands on the ground: bright below, thinner and fainter above, half see-through as a net of pixels.</summary>
    public static ModImage Light(int height, Color color, int step)
    {
        var key = (height, color.PackedValue, step);
        if (s_lights.TryGetValue(key, out var had))
            return had;
        if (s_lights.Count > 256)
            s_lights.Clear();
        const int w = 12;
        var px = new uint[w * height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < w; x++)
            {
                double up = 1 - y / (double)height, side = Math.Abs(x - 5.5) / 6;                // up: 1 at the ground... 0 at the top
                up = 1 - up;
                double bright = up * (1 - side * side) + 0.12 * Math.Sin((y + step * 4) * 0.45);
                if (bright * 16 > ((x * 5 + y * 3) % 7 + (x ^ y) % 2 * 4) + 1.5)
                    px[y * w + x] = side < 0.25 && up > 0.5 ? 0xffffffff : color.PackedValue | 0xff000000;
            }
        return s_lights[key] = new ModImage(w, height, px);
    }

    /// <summary>A small bag, for what has no picture.</summary>
    public static ModImage Bag { get; } = Make(
        "................",
        "......#..#......",
        ".....#o##o#.....",
        "......#oo#......",
        "......yyyy......",
        ".....#oooo#.....",
        "....#ooooo-#....",
        "...#oo+ooo--#...",
        "..#oo+ooooo--#..",
        "..#oo+ooooo--#..",
        "..#oooooooo--#..",
        "..#-ooooooo--#..",
        "...#--ooo---#...",
        "....########....",
        "................",
        "................");

    /// <summary>What lies on the ground under it.</summary>
    public static ModImage Shadow { get; } = Make("..######..", "##########", "..######..");

    private static ModImage Make(params string[] rows)
    {
        var px = new uint[rows.Length * rows[0].Length];
        for (int i = 0; i < px.Length; i++)
            px[i] = rows[i / rows[0].Length][i % rows[0].Length] switch { '#' => 0xff181828, 'o' => 0xff4888c0, '-' => 0xff305880, '+' => 0xffa0d8f8, 'y' => 0xff30c0f8, _ => 0u };
        return new ModImage(rows[0].Length, rows.Length, px);
    }
}
