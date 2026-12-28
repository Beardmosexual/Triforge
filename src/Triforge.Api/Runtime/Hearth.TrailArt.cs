using System;
using Triforge.Api;
using static Triforge.Modding.FieldInk;
namespace Triforge.Modding;

internal static class TrailArt
{
    private const uint Bark=0x562e2a,Oak=0xb26839,Honey=0xffbb56,Stone=0x86849e,Ice=0x8ceaff,
        Pearl=0xf9f1da,Leaf=0x389956,Grass=0xb4dc53,Rose=0xe96968,Ruby=0x9c3851,Violet=0xab72e0;
    private static readonly ModImage[] Icons=new ModImage[27],Flames=new ModImage[8];
    internal static ModImage Icon(int n)=>Icons[n]??=Draw(n);
    private static ModImage Draw(int n)
    {
        var g=new FieldInk(16,16);
        void R(int x,int y,int w,int h,uint c)=>g.Rect(x,y,w,h,c);
        void Gem(int x,int y,int size,uint c){g.Gem(x,y,size+1,Deep);g.Gem(x,y,size,c);}
        void Slash(int x,int y,int count,int dx,uint c)
        {
            for(int i=0;i<count;i++)R(x+i*dx-1,y+i-1,3,3,Deep);
            for(int i=0;i<count;i++)g.Dot(x+i*dx,y+i,c);
        }
        void Chest(uint c)
        {
            R(1,4,14,10,Deep);R(2,5,12,8,c);R(2,6,12,1,Honey);
            R(2,8,12,1,Deep);R(3,5,1,8,Bark);R(12,5,1,8,Bark);
            R(6,7,4,4,Deep);R(7,8,2,2,Gold);
        }
        void Bottle(uint c)
        {
            R(5,1,6,6,Deep);R(6,2,4,2,Oak);R(6,4,4,4,Ice);
            R(3,6,10,8,Deep);R(4,5,8,10,Deep);R(4,7,8,6,Ice);R(5,6,6,8,c);
            R(4,9,8,3,c);R(6,7,2,2,Pearl);R(7,12,3,1,Deep);
        }
        switch(n)
        {
            case 0:case 6:
                for(int i=0;i<2;i++){
                    int y=4+5*i;R(1,y,13,5,Deep);R(2,y+1,11,3,Oak);R(3,y+1,8,1,Honey);
                    Gem(12,y+2,2,Honey);g.Dot(12,y+2,Bark);
                }
                R(5,4,2,10,Bark);R(6,4,1,9,Grass);
                if(n==6){Gem(8,4,4,Rose);Gem(8,5,2,Gold);}break;
            case 1:case 13:
                Gem(6,9,5,Stone);Gem(11,10,3,Stone);R(4,7,4,2,Paper);R(10,9,2,1,Pearl);
                if(n==13)Slash(12,2,12,-1,Honey);break;
            case 2:case 15:
                for(int j=0;j<12;j++){int d=j<3?j:Math.Max(0,4-Math.Abs(j-5));
                    R(1+d,2+j,14-2*d,1,Deep);R(2+d,2+j,12-2*d,1,n==2?Oak:Ruby);}
                R(6,3,4,2,Honey);R(7,7,2,5,n==2?Bark:Rose);break;
            case 3:
                for(int i=0;i<11;i++){int x=4+i/2,w=7-i/2;R(x-1,3+i,w+2,1,Deep);R(x,3+i,w,1,i<3?Honey:Pearl);}
                R(5,6,2,2,Stone);break;
            case 4:Gem(8,8,6,Violet);Gem(8,7,4,Ice);R(8,3,1,9,Pearl);R(5,7,6,1,Pearl);break;
            case 5:case 10:
                Slash(2,4,9,1,Leaf);Slash(12,2,11,-1,Grass);R(7,4,2,10,Leaf);
                Gem(7,4,2,n==5?Honey:Rose);Gem(12,6,2,Grass);break;
            case 7:Gem(8,8,6,Oak);Gem(8,7,4,Honey);Slash(8,4,4,-1,Pearl);Slash(11,7,4,-1,Pearl);break;
            case 8:Bottle(Rose);break;case 9:Bottle(0x4b7fc7);break;case 11:Bottle(Honey);break;
            case 12:g.Edge(2,3,12,10,Deep);g.Edge(3,4,10,8,Gold);Slash(3,3,10,1,Oak);Slash(12,3,10,-1,Oak);break;
            case 14:Bottle(Ruby);Gem(8,10,2,Honey);break;
            case 16:
                for(int i=0;i<2;i++){int x=2+i*6;R(x,3,6,10,Deep);R(x+1,4,4,8,Oak);R(x,4,6,2,Grass);R(x+1,10,6,3,Leaf);}break;
            case 17:Chest(Leaf);R(5,1,6,4,Deep);R(6,2,4,2,Oak);break;
            case 18:Slash(11,2,11,-1,Gold);R(12,3,1,9,Ice);Gem(12,12,1,Rose);break;
            case 19:Slash(12,3,11,-1,Oak);Slash(7,1,8,1,Ice);R(5,1,4,2,Pearl);break;
            case 20:case 21:case 22:case 24:case 25:
                R(2,9,2,6,Bark);R(11,9,2,6,Bark);R(1,7,14,4,Deep);R(2,8,12,2,Oak);R(2,8,12,1,Honey);
                if(n==20){R(6,2,2,6,Oak);R(3,2,9,3,Stone);R(4,2,7,1,Pearl);}
                if(n==21){Gem(5,5,3,Violet);Gem(11,5,2,Ice);}
                if(n==24){Gem(5,5,3,Leaf);Gem(10,4,3,Grass);Gem(8,7,2,Rose);}
                if(n is 22 or 25){R(3,3,10,11,Deep);R(4,4,8,9,Stone);R(5,7,6,5,Ruby);Gem(8,9,2,Honey);R(2,2,12,2,n==22?Bark:Ice);}break;
            case 23:Chest(Oak);break;
            case 26:Slash(13,2,12,-1,Oak);Gem(12,3,2,Ice);R(2,11,4,2,Pearl);break;
        }
        return new(16,16,g.Pixels);
    }
    internal static ModImage Fire(int phase,bool trap)
    {
        int id=phase+(trap?4:0);
        if(Flames[id]!=null)return Flames[id];
        var g=new FieldInk(24,25);
        for(int i=0;i<10;i++)
        {
            double angle=i*Math.PI/5;
            int x=12+(int)Math.Round(9*Math.Cos(angle)),y=18+(int)Math.Round(4*Math.Sin(angle));
            g.Gem(x,y,2,Deep);g.Gem(x,y-1,1,trap?Gold:Stone);
        }
        for(int i=0;i<12;i++){g.Rect(6+i,15+i/3,2,3,Bark);g.Rect(6+i,19-i/3,2,2,Oak);}
        for(int j=0;j<13;j++)
        {
            int d=(13-j)/2,u=12+(int)Math.Round(Math.Sin(phase*1.57+j*.52)*j/4);
            g.Rect(u-d,18-j,2*d+1,1,j<5?Rose:0xff6734);
            if(d>=1)g.Rect(u-d+1,18-j,2*d-1,1,Honey);
            if(j<7)g.Rect(u-d/2,18-j,d+1,1,Pearl);
        }
        g.Dot(7+phase,6-phase,Honey);g.Rect(16-phase,4+phase,1,2,Rose);
        return Flames[id]=new(24,25,g.Pixels);
    }
}

internal static partial class Hearth
{
    private static ModImage _meter;
    private static int _meterId=-1;
    internal static FieldInk Meter(int food,int energy,bool harsh)
    {
        var g=new FieldInk(81,11);
        g.Rect(1,1,79,9,Deep);g.Rect(2,0,77,11,Deep);
        for(int i=0;i<10;i++)
        {
            int x=11+7*i;
            g.Rect(x,2,6,4,Line);g.Rect(x,2,Math.Clamp((food-i*10+1)*6/10,0,6),4,food<20?0xf15b66:Gold);
            g.Rect(x,7,6,2,Panel);g.Rect(x,7,Math.Clamp((energy-i*10+1)*6/10,0,6),2,Mint);
        }
        g.Gem(5,5,3,harsh?0xeb6657:Gold);g.Rect(5,2,1,6,Deep);g.Rect(6,1,2,2,Mint);
        return g;
    }
    private static void ShowTrail(TrailPack p)
    {
        bool danger=p.Exposed(_climate);
        int id=p.Food+101*p.Energy+(danger?12000:0);
        if(id!=_meterId)
        {
            var g=Meter(p.Food,p.Energy,danger);_meter=new(g.Width,g.Height,g.Pixels);_meterId=id;
        }
        Game.Graphics.DrawHud(_meter,0,169,41);
    }
}
