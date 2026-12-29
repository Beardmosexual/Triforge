using System;

namespace Triforge.Api;

// Like the native room walls, each opening has a broad high edge and a
// narrower sill on the floor. Face is the wall's position around the room.
internal enum HouseWall { North, East, South, West }

internal static class HomeDoorArt
{
    // One sprite per pose shared between all houses. Each quarter-turn maps
    // (across, down the wall) to screen coordinates without mirroring the art.
    private static readonly ModImage[,,] Frames=new ModImage[4,7,3];
    internal static ModImage Pose(HouseWall face,int phase,bool locked=false,bool street=false)
    {
        phase=Math.Clamp(phase,0,6);
        int type=street?2:locked && phase==0?1:0;
        return Frames[(int)face,phase,type]??=Build(face,phase,type==1,street);
    }

    private static readonly int[] Ink=[
        0x271a20,0x42282a,0x60372b,0x864831,0xa8653b,0xc48049,0xdda760,0xf4ce87,
        0x433844,0x756063,0xab9380,0xe4c39a,0x92502b,0xe99d30,0xffdc67,0xfff6bc,
        0xc8a16a,0x907358,0x6c5040,0xf2dba1];
    // Fixed angles from closed to edge-on. At the fourth movement step
    // the gap is wide enough for the same 16px body as the collision mask.
    private static readonly int[] Degrees=[0,22,40,60,81,85,90];
    private static ModImage Build(HouseWall face,int phase,bool locked,bool street)
    {
        var pixels=new uint[32*32];
        void Pixel(int x,int y,int index)
        {
            int c=Ink[index];
            pixels[y*32+x]=0xff000000u|(uint)((c&255)<<16|c&0xff00|c>>16);
        }
        void Put(int u,int v,int c)
        {
            switch(face)
            {
                case HouseWall.North:Pixel(u,v,c);break;
                case HouseWall.East:Pixel(31-v,u,c);break;
                case HouseWall.South:Pixel(31-u,31-v,c);break;
                default:Pixel(v,31-u,c);break;
            }
        }
        // The two hinge lines follow the bevel of the masonry. Do the
        // perspective division on the native pixel grid, with no filtering.
        static int Inset(int depth)=>depth switch {<10=>0,<17=>1,<24=>2,_=>3};
        double radians=Degrees[phase]*Math.PI/180;
        double across=Math.Cos(radians),into=8*Math.Sin(radians);
        bool capLit=face is HouseWall.North or HouseWall.West;
        for(int v=0;v<32;v++)
        {
            int inset=Inset(v);
            for(int side=0;side<2;side++)
            {
                bool light=side==(face is HouseWall.North or HouseWall.East?0:1);
                for(int u=0;u<16;u++)
                {
                    int x=side==0?u:31-u;
                    int jamb=u-inset;
                    if(jamb<0)
                    {
                        // Sloping return into the floor, shaded under the jamb.
                        if(v<=26 || jamb==-1)Put(x,v,jamb==-1?1:2);
                        continue;
                    }
                    if(jamb<4)
                    {
                        int c=jamb switch{0=>0,1=>light?6:4,2=>light?4:3,_=>1};
                        if(v is 8 or 16 or 23)c=jamb is 1 or 2?2:0;
                        if((v is 9 or 17 or 24) && jamb==1)c=light?7:5;
                        Put(x,v,c);
                        continue;
                    }
                    if(street)
                    {
                        // Daylight at the far edge and a short flight of
                        // steps climbing away from the indoor doormat.
                        int c=v switch
                        {
                            <7=>2,<11=>19,<14=>15,<17=>19,
                            17 or 21 or 26=>18,18 or 22 or 27=>17,
                            20 or 25 or 30=>19,_=>16
                        };
                        if(v is >=18 and <31 && (x+v/5*6)%13==0)c=17;
                        if(jamb==4)c=2;
                        Put(x,v,c);
                    }
                    // Each leaf pivots into the recess. Its free edge travels
                    // in an arc while the outer hinge remains on the jamb.
                    double extent=(12-inset)*across;
                    double fromHinge=u-inset-4+.5;
                    if(fromHinge>=extent)continue;
                    double t=fromHinge/extent;
                    int h=v+(int)Math.Round(into*t);
                    if(h>28 || h<4)continue;
                    int a=(int)(12*t);
                    int color=(a%4) switch {0=>2,1=>5,2=>4,_=>3};
                    if(h<7)color=2;
                    if(h>=26)color=h==28?0:2;
                    if(h is 8 or 21)color=10;
                    if(h is 9 or 10 or 22 or 23)color=8;
                    if(h is 11 or 24)color=0;
                    if((h is 9 or 22) && (a is 2 or 8))color=11;
                    if(a is >=8 and <=10 && h is >=14 and <=18)
                        color=h is 15 or 16? (a==9?14:5):1;
                    if(fromHinge+1>=extent)color=0;
                    Put(x,v,color);
                }
            }
        }
        // A cap and two stone shoes at the native wall's return. Light
        // lands on the screen's upper left, whichever way the opening faces.
        for(int u=0;u<32;u++)
        {
            Put(u,0,0);Put(u,1,capLit?6:3);Put(u,2,capLit?4:5);
            Put(u,3,capLit?3:6);Put(u,4,0);
            if(u%8==0){Put(u,1,2);Put(u,2,1);Put(u,3,2);}
            if(u%8==1)Put(u,2,6);
        }
        for(int i=0;i<2;i++)
        for(int t=0;t<6;t++)
        {
            int x=i==0?t:31-t;
            bool rim=t==0 || t==5;
            Put(x,5,rim?0:5);Put(x,6,rim?0:t is 2 or 3?7:3);Put(x,7,0);
            x=i==0?t+2:29-t;
            Put(x,27,0);Put(x,28,rim?0:6);Put(x,29,rim?0:4);
            Put(x,30,rim?0:2);Put(x,31,0);
        }
        // Keep the keyhole upright in screen space, even on a side door.
        if(locked)
        {
            string[] plate=[
                "...000000...","..0bbbbbb0..","..0b0000a0..","..0a0..090..",
                ".0000000000.","0eeeeeeeeed0","0eddd00dddc0","0edd0000ddc0",
                "0eddd00dddc0","0eddd00dddc0","0dccc00cccc0",".0000000000."];
            for(int y=0;y<plate.Length;y++)
            for(int x=0;x<12;x++)
            {
                char c=plate[y][x];
                if(c!='.')Pixel(10+x,10+y,c<='9'?c-'0':c-'a'+10);
            }
        }
        return new(32,32,pixels);
    }
}
