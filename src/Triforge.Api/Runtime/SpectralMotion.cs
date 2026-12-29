using System;

namespace Triforge.Modding;

// Both preview and gameplay use these same 8 frames and 5-bit ramps. Only
// generated art bearing the corresponding editor mark is eligible.
internal static class SpectralMotion
{
    internal const int Crystal=19,Pool=20,Pink=21,Blue=22,Seam=24,Lava=32;
    internal static int Kind(string terrain,int plant)=>terrain switch {
        "dark:pool"=>plant==Lava?Lava:Pool,"wild:plant" when plant is Pink or Blue=>plant,
        "wild:plant" or "auto:hill" or "auto:cliff" when plant==Seam=>Seam,
        "wild:tree" when plant==Crystal=>Crystal,_=>0};
    internal static uint Ink(uint rgb)=>0xff000000 | (rgb&0xf80000)>>16 | (rgb&0xf800) | (rgb&0xf8)<<16;
    private static readonly int[] Tide=[0,1,2,1,0,-1,-2,-1];
    private static readonly int[] Sway=[0,1,1,1,0,-1,-1,-1];
    internal static readonly uint[] Liquid=Array.ConvertAll<uint,uint>(
        [0x501858,0x781870,0xa82090,0xc828a0,0xe840b8,0xf870d0,0xf8a8e0,0xffe8f8],Ink);
    internal static readonly uint[] Molten=Array.ConvertAll<uint,uint>(
        [0x481830,0x801828,0xc82820,0xf04810,0xf87810,0xffa820,0xffd848,0xfff0a0],Ink);
    private static uint Light(uint c,int d)
    {
        uint Channel(int s)=>(uint)Math.Clamp((int)(c>>s&248)+d,0,248)<<s;
        return 0xff000000|Channel(0)|Channel(8)|Channel(16);
    }
    internal static uint[] Strip(uint[] art,int kind,int tx,int ty)
    {
        var strip=new uint[256*ShoreMotion.Frames];
        int offset=(tx*3+ty*5)&7;
        for(int i=0;i<256;i++)
        {
            uint c=art[i];if(c>>24<128)continue;
            int u=i%16,v=i/16,x=tx*16+u,y=ty*16+v;
            int tone=kind is Pool or Lava?Array.IndexOf(kind==Lava?Molten:Liquid,0xff000000|(c&0xf8f8f8)):-1;
            for(int f=0;f<ShoreMotion.Frames;f++)
            {
                int phase=(f+offset)&7,index=i;
                uint color=c;
                if(kind==Pool && tone>=0)
                {
                    int crest=(x+3*y+Tide[(y>>1)&7]-4*f)&31;
                    int wave=Tide[((x>>3)+Tide[(y>>2)&7]+f)&7];
                    int glint=((y+Tide[(x>>3)&7])&7)==0 && crest<6 ? (crest<3?3:2) : 0;
                    int lift=tone>=4 && wave==2?1:0;
                    color=Light(Liquid[Math.Clamp(tone+glint+lift,0,7)],wave==2?8:wave==-2?-8:0);
                }
                else if(kind==Lava && tone>=0)
                {
                    // Keep crust and banks fixed. Heat moves along warped, world-aligned fissures.
                    int pulse=Tide[(f+(x>>2)+Tide[(y>>2)&7])&7];
                    int ember=(x+Tide[(y>>1)&7]+(y>>1)+4*f)&31;
                    int lift=tone<=1?0:ember<2 && pulse>0?2:pulse==2?1:pulse==-2?-1:0;
                    color=Molten[Math.Clamp(tone+lift,0,7)];
                }
                else if(kind is Crystal or Seam)
                {
                    if(kind==Seam ? (c&0xf8f8f8) is 0xb8e0f8 or 0xd8e0c0 or 0xd8c8f0 or 0xe8d8c8 :
                        (c&255)>161 && ((c>>16)&255)>145)
                    {
                        int shine=(x+2*y-4*f)&31;
                        color=Light(c,shine<3?24:0);
                    }
                }
                else if(kind is Pink or Blue)
                {
                    int dx=v<9?Sway[phase]:v<12?Sway[(phase+7)&7]:0;
                    index=v*16+Math.Clamp(u+dx,0,15);
                    if(((c>>16)&255)>95)color=Light(c,Tide[phase]*16);
                }
                strip[f*256+index]=color;
            }
        }
        return strip;
    }
}
