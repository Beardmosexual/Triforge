using System;

namespace Triforge.Modding;

// Only the water in a generated bank moves. World coordinates keep each crest
// in phase across tile seams. Frame zero is the saved static picture.
internal static class ShoreMotion
{
    internal const int Frames=8, Ticks=8;
    private static readonly int[] Tide={0,1,2,1,0,-1,-2,-1};
    internal static bool Wet(uint c)
    {
        int b=(int)(c>>16&255),g=(int)(c>>8&255),r=(int)(c&255);
        return c>>24>=128 && b>=105 && b-r>24 && b>=g+8;
    }
    internal static uint Water(uint c,int x,int y,int frame)
    {
        if(!Wet(c))return c;
        int r=(int)(c&255),g=(int)(c>>8&255),b=(int)(c>>16&255);
        int t=(x+2*y+(y>>3)*5)>>2;
        int drift=Tide[(t+frame)&7]-Tide[t&7];
        int level=drift*(r>125?12:g>120?6:2);
        // A narrow glint travels along the shelf. Its periodic position
        // advances an exact cycle in eight steps so there is no wrap jump.
        int Crest(int f)
        {
            int band=(x+3*y+(y>>2)*11-f*4)&31;
            int sweep=(y*2+x/3+Tide[(x>>3)&7]-f*2)&15;
            if(sweep<2 && band<13)return sweep==0?52:26;
            return band<4 && ((y+2*(x>>4))%5)==0 ? band==0?42:65 : 0;
        }
        if(g>115)level+=Crest(frame)-Crest(0)/3;
        static uint Adjust(int v)=> (uint)Math.Clamp(v,0,255);
        return 0xff000000|Adjust(b+level/2)<<16|Adjust(g+level)<<8|Adjust(r+level);
    }
}

// Only recognized native grove pieces use a grass matte. Keep arbitrary
// upper art (including opaque backgrounds and hand-painted roofs) intact.
internal static class FieldArt
{
    internal static bool Scenery(int tile)=>tile is
        174 or 175 or 126 or 127 or 176 or 20 or 21 or 168 or 137 or 28 or 29 or 118 or
        241 or 78 or 79 or 217 or 154 or 155 or 156 or 149 or 54 or 527 or 877 or 878 or 884 or 885;
}
