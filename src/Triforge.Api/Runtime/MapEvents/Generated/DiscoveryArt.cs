using System;
using Triforge.Api;

namespace Triforge.Modding;

// A dark lintel, two hinged oak leaves and a pair of brass catches.
internal static class DiscoveryArt
{
    private static readonly ModImage[] Leaves=new ModImage[7];
    private static uint Ink(uint c)=>0xff000000u|(c&255)<<16|c&0xff00|c>>16;
    private static readonly uint[] Wood=Array.ConvertAll<uint,uint>(
        [0x211925,0x382327,0x593331,0x7a4531,0x9f643a,0xc58c50,0xf3c963,0xffed9b,0x4b4a55,0xa19679],Ink);
    internal static ModImage Door(int frame)
    {
        if(Leaves[frame] is {} cached)return cached;
        var pixels=new uint[24*22];
        for(int y=0;y<22;y++)for(int x=0;x<24;x++)
        {
            int a=Math.Min(x,23-x);
            int top=a<2?5:a<4?3:a<7?1:0;
            if(y<top)continue;
            int c=0;
            int width=10-(frame*10+3)/6;
            if(y==21)c=1;
            else if(y==top || a==0)c=0;
            else if(y==top+1 || a==1)c=3;
            else if(a<2+width)
            {
                int u=(a-2)*10/Math.Max(width,1);
                c=u%4==0?2:u%4==1?5:4;
                if(y==top+2)c=2;
                if(y is 8 or 17)c=u>=8?2:1;
                if(y is 7 or 16 && u<7)c=u is 1 or 5?9:8;
                if(a==width+1)c=1;
                if(width>3 && a==width && y is 12 or 13)c=y==12?7:6;
                if(y==20)c=2;
            }
            pixels[y*24+x]=Wood[c];
        }
        return Leaves[frame]=new(24,22,pixels);
    }

    private static ModImage _statue,_rock,_stone;
    private static readonly (int x,int y)[] Triangle=[(-16,12),(16,12),(0,-18)];
    private static ModImage Rock(int w)
    {
        var pixels=new uint[w*w];
        for(int y=0;y<w;y++)for(int x=0;x<w;x++)
        {
            int a=Math.Min(x,w-1-x),b=Math.Min(y,w-1-y);
            if(a+b<w/4)continue;
            bool rim=a==0 || b==0 || a+b==w/4;
            uint color=rim?0x262330u:y<w/4?0xe2d8a4u:x<w/3?0xb6af8bu:
                y>w*2/3 || x>w*3/4?0x514556u:0x827879u;
            if(!rim && y==w/3 && x>=w/3 && x<=w*2/3)color=0x64565cu;
            pixels[y*w+x]=Ink(color);
        }
        return new(w,w,pixels);
    }
    internal static void Cover(ScriptEvent e,int slide)
    {
        _rock??=Rock(20);_stone??=Rock(10);
        int x=e.X*16+8,y=e.Y*16+8;
        if(e.Discovery==2)
        {
            foreach(var (a,b) in Triangle)
                Game.Graphics.DrawWorldStanding(_stone,0,x+a-5,y+b-6,y+b);
        }
        int sy=y-16*slide/20;
        if(e.Discovery==2)x+=16*slide/20;
        Game.Graphics.DrawWorldStanding(_rock,0,x-10,sy-10,sy+7);
        if(e.Discovery==1)
        {
            if(_statue==null)
            {
                try{_statue=Game.Sprites[SpriteId.ArmosStatue].Pictures.Frame(0)?.Image;}
                catch(InvalidOperationException){_statue=_stone;}
                _statue??=_stone;
            }
            Game.Graphics.DrawWorldStanding(_statue,0,x-_statue.Width/2,sy+2-_statue.Height,sy+9);
        }
    }
}
