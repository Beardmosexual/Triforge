using System;
using System.Linq;

namespace Triforge.Api;

/// <summary>
/// The game drew some of its people from the front only. These are their heads from the side and from behind, for the water, drawn here
/// and colored from their own picture: a letter stands for the color at a place in it (h: a strand in black hair).
/// </summary>
internal static class SwimHeads
{
    private const int kWide = 16;

    private sealed record Head(PersonId[] Whose, (char Letter, int X, int Y)[] Colors, string Left, string Back);

    /// <summary>His picture from the front with his head turned; itself where the game has that view (or nobody drew one).</summary>
    public static uint[] Turned(PersonId who, Facing facing, uint[] front, int w, int h)
    {
        var head = facing == Facing.Down || w != kWide ? null : s_heads.FirstOrDefault(q => q.Whose.Contains(who));
        string art = head == null ? null : facing == Facing.Up ? head.Back : head.Left;
        if (art == null)
            return front;
        int first = Array.FindIndex(front, c => c >> 24 != 0) / w;
        var made = (uint[])front.Clone();
        for (int i = 0; i < SwimPictures.kHead * w && first * w + i < made.Length; i++)
        {
            int x = i % w, at = i / w * w + (facing == Facing.Right ? w - 1 - x : x);
            char letter = at < art.Length ? art[at] : '.';
            made[first * w + i] = letter == '.' ? 0 : letter == 'h' ? 0xff4a4a4a : head.Colors.First(q => q.Letter == letter) is var (_, cx, cy) ? front[cy * w + cx] : 0;
        }
        return made;
    }

    private static readonly Head[] s_heads =
    {
        new(new[] { PersonId.Sahasrahla, PersonId.Aginah, PersonId.Murahdahla }, new[] { ('A', 6, 1), ('B', 6, 2), ('C', 6, 3), ('D', 8, 4) }, 
            "......AAAA......" +
            "....AABCCBAA...." +
            "...ABCCDDCCBA..." +
            "...ACCCDDCCCBA.." +
            "..ABCCCCCCCCBA.." +
            "..ABDDCCCCABBBA." +
            "..ADAACCCACABBA." +
            ".ABCAACCCACABBA." +
            ".ACCCCCCBACABBA." +
            ".AAADDDBBBAABBA." +
            "..ADDDDDDBBBBA.." +
            "..ADDDDDDAABA..." +
            "...ADDDDA.AA....", 
            "......AAAA......" +
            ".....ABCCBA....." +
            ".....ACCCCA....." +
            "..A.ABCCDDCA.A.." +
            ".ACAABCCDDCAACA." +
            ".ACABBCCCCCBACA." +
            ".ACABBCCCCBBACA." +
            ".ABCABBBBBBACBA." +
            "..ABABBBBBBABA.." +
            "..AABBBBBBBBAA.." +
            "...ADBBBBBBDA..." +
            "...AADBBBBDAA..." +
            "....AAAAAAAA...."),
        new(new[] { PersonId.SweepingLady }, new[] { ('A', 4, 1), ('B', 4, 2), ('C', 8, 7), ('D', 6, 9) }, 
            ".....AAA.AAA...." +
            "....ABBBABBBA..." +
            "...ABBBABBBBBA.." +
            "..ABBABBBBBABBA." +
            "..ABABBBBBBBABA." +
            "..ABBBBBBBBBBBA." +
            "..AABBAABBBBBBA." +
            "..ACAACCABBBABA." +
            "..ADDCDDCABBBBA." +
            ".ADAACDDCABBABA." +
            ".ADDDDDDCABBBA.." +
            "..ACDDDCCABBBA.." +
            "...AACCCAAAAA...", 
            "....AAA..AAA...." +
            "...ABBBAABBBA..." +
            "..ABBBABBABBBA.." +
            ".ABBABBBBBBABBA." +
            ".ABABBBBBBBBABA." +
            ".ABABBBBBBBBABA." +
            "ABBBBBBBBBBBBBBA" +
            "ABBABBBBBBBBABBA" +
            "ABBABBABBABBABBA" +
            "ABBBBBABBABBBBBA" +
            "ABABBABBBBABBABA" +
            ".ABBBABBBBABBBA." +
            "..AAAAAAAAAAAA.."),
        new(new[] { PersonId.BottleVendor }, new[] { ('A', 5, 0), ('B', 6, 1), ('C', 4, 2), ('D', 1, 8), ('E', 13, 8) }, 
            ".....AAAAAA....." +
            "....ABBABBBA...." +
            "...ABBABBBBCA..." +
            "..ABBABBBBBCCA.." +
            "..ABBAAAAABCCA.." +
            "..AAABBBBBCAAA.." +
            "..ABBAAAAAACCA.." +
            "..AAABBBBCCCCA.." +
            "..AEAAAAAADDA..." +
            "..AEAAEEDAEDA..." +
            ".AEEEEEEDAEDA..." +
            "..AAEEEDDDAA...." +
            "...AAAAAAA......", 
            ".....AAAAAA....." +
            "....ACBBBBCA...." +
            "...ACBBABBBCA..." +
            "..ACCBBBABBBCA.." +
            "..ACCAAAAAABBA.." +
            "..AAACBBBBBAAA.." +
            "..ACCAAAAAABBA.." +
            ".AAAACBBBBCAAAA." +
            "ADDACCAAAACCADDA" +
            "ADEAACCBBCCAAEDA" +
            ".ADAAACCCCAAADA." +
            "..AADAAAAAADAA.." +
            "....ADDDDDDA...."),
        new(new[] { PersonId.InnKeeper }, new[] { ('A', 5, 1), ('B', 5, 3), ('C', 1, 6), ('D', 7, 7) }, 
            ".....AAAAAA....." +
            "...AAAAAAAAAA..." +
            "..AAABAABAAAAA.." +
            "..AABAAAABAhAAA." +
            "..AAAAAAAAAAhAA." +
            "..AAAAAAAAAAAhA." +
            "..ACCAAAAADAAAA." +
            "..ACCCAADACAAhA." +
            "..ACACCDDACDAAA." +
            ".ACCACCCDACDAA.." +
            ".ADCCCCCDDDAAA.." +
            "..AADAACCDDAA..." +
            "...AAAAAAAAA....", 
            ".....AA.AAA....." +
            "...AAAAAAAAAA..." +
            "..AAABAAAABAAA.." +
            "..AAAABAABAAAA.." +
            ".AAhAAAAAAAAhAA." +
            "ACAhAAhAAhAAhACA" +
            "ACAAhAhAAhAhAACA" +
            "ADCAhAAhhAAhACDA" +
            "ADDAAhAAAAhAADDA" +
            ".ADAAAhAAhAAADA." +
            "..AAAAAAAAAAAA.." +
            "...ADAAAAAADA..." +
            "....AAAAAAAA...."),
        new(new[] { PersonId.TroughBoy }, new[] { ('A', 5, 3), ('B', 5, 4), ('C', 6, 4), ('D', 3, 8), ('F', 3, 10) }, null, 
            ".....AA..AA....." +
            "....ABCAACBA...." +
            "...ABCCCCCCBA..." +
            "...ABBCCCCBBA..." +
            "..AABBBBBBBBAA.." +
            "..ADABBBBBBADA.." +
            "..ADABBBBBBADA.." +
            "..AFDABBBBADFA.." +
            "...AFFAAAAFFA..." +
            "...AFFDDDDFFA..." +
            "...AAFFFFFFAA..."),
    };
}
