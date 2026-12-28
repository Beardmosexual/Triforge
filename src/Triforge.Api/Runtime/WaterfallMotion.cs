using System;

namespace Triforge.Modding;

/// <summary>World-pixel span shared by the overlay cells of one removable waterfall.</summary>
public sealed record BookWaterfall(int Left,int Width,int Lip,int Foot,bool Magenta,int Art,int Previous)
{
    public bool Lava {get;init;}
}

internal static class WaterfallMotion
{
    private static readonly uint[] River=Array.ConvertAll<uint,uint>(
        [0x182850,0x203868,0x285098,0x3868b0,0x4888c8,0x68b0e0,0xa0d8f8,0xe0f8ff],SpectralMotion.Ink);
    private static readonly int[] Wave=[0,1,1,1,0,-1,-1,-1];
    private static int Grain(int a,int b)
    {
        uint v=unchecked((uint)(a*73856093 ^ b*19349663));
        v=unchecked((v^(v>>13))*1274126177u);
        return (int)((v^(v>>16))&255);
    }

    // Streaks cross tile boundaries in a single clock. Transparent pixels
    // reveal the original face, and existing water keeps its own motion.
    internal static uint[] Strip(BookWaterfall fall,int tx,int ty,uint[] previous,string terrain)
    {
        var shades=fall.Lava?SpectralMotion.Molten:fall.Magenta?SpectralMotion.Liquid:River;
        var result=previous!=null && terrain=="dark:pool"?
            SpectralMotion.Strip(previous,fall.Lava?SpectralMotion.Lava:SpectralMotion.Pool,tx,ty):new uint[256*ShoreMotion.Frames];
        int height=fall.Foot-fall.Lip;
        for(int k=0;k<256;k++)
        {
            int x=16*tx+k%16,y=16*ty+k/16,u=x-fall.Left,v=y-fall.Lip,b=y-fall.Foot;
            int side=Math.Min(u,fall.Width-1-u),rib=Grain((x+1)/3,fall.Left),lane=Grain(x,fall.Lip);
            int lip=Wave[(x/4+fall.Left)&7],line=Wave[(x/3+fall.Lip)&7];
            int start=fall.Width<24?2:4;
            for(int f=0;f<ShoreMotion.Frames;f++)
            {
                int index=f*256+k;
                if(previous!=null && terrain!="dark:pool")
                    result[index]=terrain=="auto:lake"?ShoreMotion.Water(previous[k],x,y,f):previous[k];
                if(side<0 || height<=0)continue;
                int t=v-lip,reach=b-line;
                int edge=side-start+(t>height*2/3?1:0)+(t>3 && Wave[(v/5-f)&7]>0?1:0);
                int shade=-1;
                if(t<0)
                {
                    // Short curling inlet and reflected glints on the upper shelf.
                    int depth=t+6-Math.Max(0,3-edge);
                    if(depth>=0 && edge>=0)
                    {
                        shade=depth==0 || edge==0?1:depth==1?2:3;
                        if(depth>1 && ((x/3+v-f)&7)==0)shade=5;
                        if(t==-1 && edge>0)shade=6;
                    }
                }
                else if(reach<2 && edge>=0)
                {
                    // Dark gouges separate uneven ribbons. Moving highlights
                    // descend two or four pixels per tick, wrapping after eight.
                    int tail=(v+(rib&31)-4*f)&31,streak=(v+(lane&15)-2*f)&15;
                    shade=3+rib%3;
                    if(lane<36)shade--;
                    if(tail<10 && rib%4!=0)shade++;
                    if(streak<6 && lane>144)shade++;
                    if(streak<3 && lane>208 && tail<15)shade=7;
                    if(t<=2)shade=t==0?7:t==1?6:5;
                    if(edge==0)shade=1;
                    else if(edge==1)shade=u<fall.Width/2?6:2;
                    else if(edge==2 && t>3 && tail<17)shade=6;
                    if(reach>=-5 && edge>0 && tail<13)shade=Math.Min(7,shade+1);
                }
                // Scalloped whitewater, detached spray, and outward ripples.
                int puff=Wave[((x+1)/3+f)&7],foam=reach+puff;
                if(side>0 && foam>=-2 && reach<=3 && side>=Math.Max(1,start-2))
                {
                    shade=foam<=-1?6:foam==0?7:foam<=2?5:3;
                    if(foam>0 && ((x+f*2)&7)<2)shade++;
                }
                if(b>=3 && b<=7 && side>1)
                {
                    int ring=(b*2+Wave[(x/4)&7]-f)&7;
                    if(ring==0 && ((x/3+f/2)&3)!=0)shade=b>5?5:6;
                    else if(ring==1 && b<6)shade=3;
                }
                if(b<0 && b>=-8 && (side<start+1 || lane>212))
                {
                    int age=(f+rib)&7;
                    int arc=-2-age*(7-age)/3;
                    if((b==arc || b==arc-1 && age==3) && (lane&3)!=0 && age<7)shade=7;
                }
                if(shade>=0)result[index]=shades[Math.Clamp(shade,0,7)];
            }
        }
        return result;
    }
}
