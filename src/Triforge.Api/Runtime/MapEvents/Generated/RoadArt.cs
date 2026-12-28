using System;
using System.Collections.Generic;
using Triforge.Api;

namespace Triforge.Modding;

// Shared pixel-scale overlays. The ground under a road remains editable.
// None of these props takes a native actor slot.
internal static partial class RoadArt
{
    private static uint Ink(uint rgb)=>0xff000000u | (rgb&255)<<16 | (rgb&0xff00) | (rgb>>16);
    private static readonly uint[] Colors=Array.ConvertAll<uint,uint>(
        [0x221827,0x47313a,0x764632,0xad6437,0xe59e53,0xffdf91,
         0x353246,0x555069,0x827a8b,0xb5abb3,0xf7dca8,0xe34025,
         0xff8a20,0xffda47,0xfff7ad,0x151327],Ink);

    private static ModImage Carve(params string[] rows)
    {
        var pixels=new uint[16*rows.Length];
        for(int j=0;j<rows.Length;j++)
        for(int i=0;i<rows[j].Length;i++)
            if(rows[j][i]!='.')pixels[16*j+i]=Colors["0123456789ABCDEF".IndexOf(rows[j][i])];
        return new(16,rows.Length,pixels);
    }

    private static readonly ModImage Stake=Carve(
        ".....000000.....","...0055555400...","..054443333240..","..045433444320..",
        "..034444333220..","..022333332110..","...0442222210...","...0344333210...",
        "...0342323210...","...0342323210...","...0489998710...","...0877777610...",
        "...0344323210...","...0342322210...","..103322221101..",".11022211110011.",
        "..110000000011..","....11111111....");
    private static readonly ModImage Down=Carve(
        "...0000000000...","..044454443320..","..034433333210..","..023333322110..",
        "...0000000000...",".....111111.....");
    private static readonly ModImage Anchor=Carve(
        ".....000000.....","....09555580....","...0588888740...","...0497777830...",
        "...0438887320...","....02333210....","....03443210....","...0099988700...",
        "..098767676780..","..087777777760..","..066666666660..","...0034432000...",
        "...0433323210...","..044332322210..","..022221211110..","...0000000000...");
    private static readonly ModImage Shutter=Carve(
        ".00000000000000.","0988888898888890","0877777787777780","0766666676666670",
        "0681001111001860","0781071221701870","0781077227701870","0781077777701870",
        "0781016776101870","0781001661001870","0781070110701870","0781070110701870",
        "0781070110701870","0781070110701870","0761060110601670","0661060110601660",
        "0611060110601160","0111060110601110","0000000000000000");
    private static readonly ModImage Bowl=Carve(
        "...0000000000...","..055444444430..","..043222222210..","...0433333220...",
        "....04544320....",".....033220.....",".....089870.....",".....077660.....",
        "....08777660....","...0888877760...","...0000000000...");
    private static readonly ModImage[] Fire=[
        Carve("........B.......",".......BC.......",".......BCB......",".....BBCDCB.....",
              ".....BCDDCB.....","....BCDEEDCB....",".....BCDEDCB....","......BCCCB....."),
        Carve("......B.........",".......B..B.....","......BCBB......","......BDCB......",
              ".....BCDDCB.....",".....BDEEDCB....","....BCDEDCB.....",".....BCCCB......")];
    private static readonly Dictionary<(int face,int lane,int part,bool deck),ModImage> Floor=new();
    private static ModImage Span(RoadTrial t,int part,bool deck)
    {
        var key=(t.Face,t.Lane,part,deck);
        if(Floor.TryGetValue(key,out var image))return image;
        uint[] px=new uint[256];
        for(int j=0;j<16;j++)for(int i=0;i<16;i++)
        {
            int along=t.DX!=0?i:j;
            if(t.DX+t.DY>0)along=15-along;
            int u=part*16+along,v=t.Lane*16+(t.DX!=0?j:i);
            int edge=Math.Min(v,31-v);
            int end=Math.Min(u,31-u);
            int chip=(v*13+v/3*7)%5/2;
            int c;
            if(deck)
            {
                c=edge switch{0=>0,1=>5,2=>3,3=>1,_=>(u%8) switch{0=>1,1=>4,7=>2,_=>(u*5+v/4)%7==0?2:3}};
                if((edge==5 || edge==6) && u%8 is 3 or 4)c=u%8==3?9:6;
            }
            else
            {
                int r=end-chip;
                c=r<=0?4:r==1?2:r==2?1:r<=5 && (v/3)%2==1?6:r<6?0:15;
                if(edge<2)c=edge==0?2:1;
                if(edge==2 && u%6<3)c=6;
            }
            px[j*16+i]=Colors[c];
        }
        return Floor[key]=new(16,16,px);
    }

    // A cracked, iron-dark boulder with a warm fracture line. Each half
    // is sorted as one object in the horizontal arrangement.
    private static ModImage Rock(int width,int height,int part)
    {
        uint[] px=new uint[width*height];
        for(int j=0;j<height;j++)for(int i=0;i<width;i++)
        {
            int x=i+(part>=0?16*part:0),y=j;
            double dx=(x-(part>=0?15.5:7.5))/(part>=0?15.8:8.0),dy=(y-height*.53)/(height*.48);
            double d=Math.Max(Math.Abs(dx)*.81+Math.Abs(dy)*.55,Math.Max(Math.Abs(dy),Math.Abs(dx)));
            if(d>1)continue;
            int c=d>.91?0:d>.84?6:dy>.52?6:dy>.32 || dx>.50?7:
                dy<-.56 || dx<-.55 && dy<0?9:dy+dx*.55<-.32?8:7;
            int crack=(part>=0?14:7)+(y/4%2==0?y%4:3-y%4);
            if(x==crack && y<height*.8)c=0;
            if(x==crack+1 && y<height*.75)c=4;
            if(y==height/2+(crack-x)/2 && x<crack && x>crack-6)c=6;
            if((x*3+y*11)%37==0 && c==8)c=9;
            px[j*width+i]=Colors[c];
        }
        return new(width,height,px);
    }
    private static readonly ModImage[] Stones=[Rock(16,26,0),Rock(16,26,1),Rock(16,18,-1)];
    internal static ModImage Marker(ItemId tool,bool geographic=false)
    {
        if(geographic && tool==ItemId.Hammer)return Stones[2];
        if(ArsenalMark(tool,0) is {} mark)return mark;
        if(tool!=ItemId.Lamp)return tool==ItemId.Hammer?Stake:Anchor;
        var px=Shutter.GetPixels();
        var bowl=Bowl.GetPixels();
        for(int i=0;i<bowl.Length;i++)if(bowl[i]!=0)px[8*16+i]=bowl[i];
        return new(16,19,px);
    }

    private static void Stand(ModImage image,int x,int y,int foot)=>Game.Graphics.DrawWorldStanding(image,0,x,y,foot);

    internal static void DrawVault(int ox,int oy,Action<ModImage,int,int,int> draw=null)
    {
        for(int y=VaultLayout.Y-3;y<=VaultLayout.Y;y++)
        for(int x=VaultLayout.X-1;x<=VaultLayout.X+2;x++)
            if(VaultLayout.Rim(x,y))
                (draw??Stand)(Shutter,ox+x*16,oy+y*16-3,oy+y*16+14);
    }

    internal static void Draw(RoadTrial t,int x,int y,bool open,bool lit,Action<ModImage,int,int,int> draw=null)
    {
        draw??=Stand;
        void DrawAt(ModImage img,int top,int baseY)=>draw(img,x,y+top,y+baseY);
        if(ArsenalMark(t.Tool,(int)(ModHooks.Frame/8)&1) is {} mark)
        {
            if(!open)DrawAt(mark,0,14);
            return;
        }
        switch(t.Tool)
        {
            case ItemId.Hammer:
                if(t.Geographic)
                {
                    if(!open)DrawAt(Stones[t.DX==0?t.Lane:2],t.DX==0?-10:-2,15);
                }
                else if(open)DrawAt(Down,7,-8);else DrawAt(Stake,-3,14);
                break;
            case ItemId.Lamp:
                if(!open)
                {
                    DrawAt(Shutter,-4,14);
                    DrawAt(Bowl,4,15);
                    if(lit)DrawAt(Fire[(int)(ModHooks.Frame/6)&1],-4,16);
                }
                break;
            case ItemId.Hookshot:
                if(open || !t.Geographic)for(int i=0;i<2;i++)
                {
                    int bx=x-t.DX*(i+1)*16,by=y-t.DY*(i+1)*16;
                    draw(Span(t,i,open),bx,by,by-48);
                }
                if(!open)DrawAt(Anchor,-2,14);
                break;
        }
    }
}
