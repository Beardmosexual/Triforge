using Triforge.Api;

namespace Triforge.Modding;

// Hang a shuttered sign or a lit lantern beside the door. Both leave
// the threshold clear and use the same depth as the animated door.
internal static class Homecoming
{
    private static readonly ModImage Closed=Sign(false);
    private static readonly ModImage Open=Sign(true);
    private static ModImage Sign(bool lit)
    {
        string[] rows=lit?
        [
            " ############# ",
            " #aabbbbbbbba# ",
            " ###d####d#### ",
            "   #a#  #a#    ",
            "  ##########   ",
            "  #bbbbbbba#   ",
            "  #aaaddaaa#   ",
            "  #adlyylda#   ",
            "  #adlywlda#   ",
            "  #adlyylda#   ",
            "  #aaaddaaa#   ",
            "  #bbbbbbba#   ",
            "  ##########   ",
            "     #g#       ",
            "    #g#g#      "
        ]:
        [
            " ############# ",
            " #aabbbbbbbba# ",
            " ###d####d#### ",
            "   #a#  #a#    ",
            "  ##########   ",
            "  #bbbbbbba#   ",
            "  #aaddddaa#   ",
            "  #adrddrda#   ",
            "  #addr rda#   ",
            "  #adrddrda#   ",
            "  #aaddddaa#   ",
            "  #bbbbbbba#   ",
            "  ##########   ",
            "               ",
            "               "
        ];
        uint[] px=new uint[225];
        for(int i=0;i<px.Length;i++)
        {
            uint c=rows[i/15][i%15] switch {
                '#'=>0x251c27u,'a'=>0x734531u,'b'=>0xb67947u,'d'=>0x402e3au,'r'=>0xe7b199u,
                'l'=>0xed9138u,'y'=>0xffde6du,'w'=>0xffffd5u,'g'=>0x50c59bu,_=>0u};
            if(c>0)px[i]=0xff000000u|(c&255)<<16|c&0xff00|c>>16;
        }
        return new(15,15,px);
    }
    internal static void Draw(ScriptEvent door,bool lit)
        =>Game.Graphics.DrawWorldStanding(lit?Open:Closed,0,door.X*16+30,door.Y*16-19,door.Y*16+1);
}
