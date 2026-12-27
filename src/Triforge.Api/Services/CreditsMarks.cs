using System;
using System.Collections.Generic;
using System.Linq;

using Triforge.ZeldaGame;

namespace Triforge.Api;

/// <summary>
/// The signs the credits' letters lack, drawn as they are (big letters: 8 x 16, a dark edge; small ones: 8 x 8) in the
/// layer's tiles the credits of the version played leave free.
/// </summary>
internal static class CreditsMarks
{
    private const int LayerTiles = 0x7000;

    // the ink of a big sign, its rows from the letters' first to one below their last
    private static readonly (char C, string[] Rows)[] kBig =
    {
        (':', new[] { "", "", "", "", ".#", ".#", "", "", ".#", ".#" }),
        ('.', new[] { "", "", "", "", "", "", "", "", "", ".#", ".#" }),
        (',', new[] { "", "", "", "", "", "", "", "", "", ".#", ".#", "#" }),
        ('/', new[] { "....#", "....#", "...#", "...#", "...#", "..#", "..#", ".#", ".#", ".#", "#" , "#" }),
        ('-', new[] { "", "", "", "", "", ".###" }),
        ('_', new[] { "", "", "", "", "", "", "", "", "", "", "#####" }),
        ('!', new[] { ".#", ".#", ".#", ".#", ".#", ".#", ".#", "", "", ".#", ".#" }),
        ('?', new[] { ".##", "#..#", "...#", "...#", "..#", ".#", ".#", "", "", ".#", ".#" }),
        ('\'', new[] { ".#", ".#", ".#" }),
        ('&', new[] { ".#", "#.#", "#.#", "#.#", ".#", ".#", "#.#.#", "#..#", "#..#", "#..#", ".##.#" }),
        ('#', new[] { "", "", ".#.#", ".#.#", "#####", ".#.#", ".#.#", "#####", ".#.#", ".#.#" }),
        ('(', new[] { "..#", ".#", "#", "#", "#", "#", "#", "#", "#", ".#", "..#" }),
        (')', new[] { "#", ".#", "..#", "..#", "..#", "..#", "..#", "..#", "..#", ".#", "#" }),
        ('+', new[] { "", "", "", "..#", "..#", "#####", "..#", "..#" }),
    };

    // a small sign's, on the letters' eight rows
    private static readonly (char C, string[] Rows)[] kSmall =
    {
        (',', new[] { "", "", "", "", "", ".##", ".#" }), ('\'', new[] { "", ".##", ".#" }), ('-', new[] { "", "", "", ".####" }), ('.', new[] { "", "", "", "", "", ".##", ".##" }),
        ('!', new[] { "", ".##", ".##", ".##", "", "", ".##" }), ('?', new[] { "", ".###", "....#", "..##", "", "", "..#" }),
        (':', new[] { "", "", ".##", "", "", ".##" }), ('/', new[] { "", "....#", "...#", "...#", "..#", "..#", ".#" }),
    };

    private static readonly SortedDictionary<int, (int Slot, char C, bool Bottom)> s_used = new();   // the signs written, by tile

    // The signs' tiles, one a slot (the big ones' two halves, then the small ones), for the version whose letters these are.
    private static ushort[] s_letters;
    private static int[] s_tiles;

    // Tiles that no letter, digit nor word of the game's own credits is: the USA's leave the text's second half (0x100-0x1FF)
    // free, the Japanese versions have their letters there.
    private static int[] Tiles()
    {
        var letters = StoryCredits.Letters;
        if (s_letters != null && s_letters.AsSpan().SequenceEqual(letters))
            return s_tiles;
        var taken = new HashSet<int>(letters.Select(t => (int)t));
        taken.UnionWith(letters.Skip(26).Select(t => t + 0x10));   // (the big letters' lower halves)
        for (int digit = 0; digit < 10; digit++)
            taken.UnionWith(new[] { StoryCredits.DigitTile + digit, StoryCredits.DigitTile + digit + 0x10 });
        var words = GameData.Instance.Assets.GetOriginal("kEnding_MapData");
        for (int i = 0; i + 1 < words.Length; i += 2)
            taken.Add((words[i] | words[i + 1] << 8) & 0x3ff);
        s_tiles = Enumerable.Range(0x140, 0xc0).Concat(Enumerable.Range(0x100, 0x40)).Where(t => !taken.Contains(t)).Take(kBig.Length * 2 + kSmall.Length).ToArray();
        s_letters = (ushort[])letters.Clone();
        s_used.Clear();
        return s_tiles;
    }

    private static int Find((char C, string[] Rows)[] of, char c) => Array.FindIndex(of, m => m.C == c);

    /// <summary>The tile of a small sign, -1: none.</summary>
    public static int Small(char c) => Find(kSmall, c) is >= 0 and var k ? Used(kBig.Length * 2 + k, c, false) : -1;

    /// <summary>The tile of a big sign's upper or lower half, -1: none.</summary>
    public static int Big(char c, bool bottom) => Find(kBig, c) is >= 0 and var k ? Used(k * 2 + (bottom ? 1 : 0), c, bottom) : -1;

    private static int Used(int slot, char c, bool bottom)
    {
        var tiles = Tiles();
        if (slot >= tiles.Length)
            return -1;
        s_used[tiles[slot]] = (slot, c, bottom);
        return tiles[slot];
    }

    /// <summary>The sign a tile of theirs is, null for the others.</summary>
    public static (char C, bool Bottom)? Of(int tile) => s_used.TryGetValue(tile, out var mark) ? (mark.C, mark.Bottom) : null;

    /// <summary>The tiles of the signs written, during the credits.</summary>
    public static void Draw()
    {
        foreach (var (tile, mark) in s_used)
            Picture(mark.Slot).CopyTo(ZeldaRtl.Env.vram.AsSpan(LayerTiles + tile * 8));
    }

    // A sign's eight rows of two planes: the ink (2) in a dark edge (1) for the big ones, in a light one (3) for the small ones.
    private static ushort[] Picture(int k)
    {
        bool big = k < kBig.Length * 2;
        string[] rows = big ? kBig[k / 2].Rows : kSmall[k - kBig.Length * 2].Rows;
        int top = big ? 2 - (k & 1) * 8 : 0;
        bool Ink(int x, int y) => y - top is var r && r >= 0 && r < rows.Length && x > 0 && x <= rows[r].Length && rows[r][x - 1] == '#';
        var words = new ushort[8];
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
            {
                int colour = Ink(x, y) ? 2 : Enumerable.Range(0, 9).Any(n => Ink(x + n % 3 - 1, y + n / 3 - 1)) ? big ? 1 : 3 : 0;
                words[y] |= (ushort)((colour & 1) << 7 - x | (colour >> 1) << 15 - x);
            }
        return words;
    }
}
