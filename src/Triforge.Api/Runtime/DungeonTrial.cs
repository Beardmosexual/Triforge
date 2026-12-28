using System;
using System.Collections.Generic;

namespace Triforge.Api;

// Values 0..3 belong to the four original generator purposes.
public enum TrialKind { SpikePit=4, Drop, Fire, Spikes, Beam, Runes, Ice, Water, Dark, Waves, Champion, Boss, Merchant, Prisoner, Reward, Hoard }

public sealed record DungeonTrial(TrialKind Kind,int Seed,int Doors,int Foe=-1,int Below=-1,string Title=null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Warped {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Molten {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ItemId? Seal {get;init;}
    internal int Arms=>Warped?3:2;
    internal bool Combat => Kind is TrialKind.Waves or TrialKind.Champion or TrialKind.Boss;
    internal bool Seals => Combat || Kind==TrialKind.Runes;
    internal int Waves => Kind switch {TrialKind.Waves=>Warped?4:3,TrialKind.Boss=>2,_=>1};
    internal int Count(int wave) => Kind switch {TrialKind.Waves=>Math.Min(4,wave+1),TrialKind.Boss when wave==0=>Warped?3:2,_=>1};
    internal bool Final(int wave) => wave==Waves-1;
    internal bool Leader(int wave) => Kind==TrialKind.Champion || Kind==TrialKind.Boss && Final(wave);
    internal int Mask => Seed&3;
    internal int Phase(int tick) => (tick+(Seed&31))%156;
    internal int BeamY => 16*16;
    internal bool Firing(int tick) => Phase(tick)>=106;
    internal bool Raised(int tick,int row) => (tick+row*60+(Seed&15))%120>=78;
    internal static readonly (int X,int Y)[] Corners=[(11,11),(20,11),(20,20),(11,20)];
    internal (int X,int Y) Rune(int index) => Corners[(Mask+((Seed&4)==0?index:4-index))&3];
    internal int RuneAt(int x,int y)
    {
        for(int i=0;i<4;i++)
        {
            var p=Rune(i);
            if(x>=p.X && x<=p.X+1 && y>=p.Y && y<=p.Y+1)return i;
        }
        return -1;
    }
    internal static int NextRune(int progress,int rune) => rune<0?progress:rune==progress?progress+1:rune==0?1:0;
    internal static bool Pool(int x,int y) => x is >=10 and <=21 && y is >=12 and <=19 &&
        !((x is 10 or 11 or 20 or 21) && (y is 12 or 19));
    internal static bool Pit(int x,int y) => (x is >=10 and <=13 || x is >=18 and <=21) && y is >=13 and <=18;
    // Two rippling channels with a permanent central causeway and a clear
    // outer walkway. The same predicate drives the animated rim and damage.
    internal bool Hot(int x,int y)
    {
        if(!Molten || y<11 || y>20)return false;
        int shift=((y+Mask)%6) switch {0 or 1=>1,3 or 4=>-1,_=>0};
        return Math.Abs(x-11-shift)<=1 || Math.Abs(x-20-shift)<=1;
    }
    internal static bool Chute(int x,int y) => x is >=14 and <=17 && y is >=14 and <=17;
    internal (int x,int y) Flame(int tick,int arm,int distance)
    {
        double a=(tick+(Seed&63))*Math.PI/112+arm*2*Math.PI/Arms;
        return (256+(int)Math.Round(Math.Cos(a)*distance),256+(int)Math.Round(Math.Sin(a)*distance));
    }
    internal bool Burn(int tick,int x,int y)
    {
        for(int i=0;i<Arms;i++) for(int r=16;r<=80;r+=16)
        {
            var p=Flame(tick,i,r);
            if((x-p.x)*(x-p.x)+(y-p.y)*(y-p.y)<=144)return true;
        }
        return false;
    }
    internal bool DamageAt(int tick,int px,int py)
    {
        int x=px>>4,y=py>>4;
        return Kind switch
        {
            TrialKind.SpikePit=>Molten?Hot(x,y):Pit(x,y),
            TrialKind.Spikes=>x is >=10 and <=21 && y is 13 or 18 && Raised(tick,y),
            TrialKind.Fire=>Burn(tick,px,py),
            TrialKind.Beam=>Firing(tick) && (px>=148 && px<=364 && Math.Abs(py-BeamY)<7 ||
                Warped && py>=148 && py<=364 && Math.Abs(px-256)<7),
            _=>false
        };
    }
}

// One source of truth for animated game tiles, hitboxes and the editor preview.
internal static class TrialArt
{
    internal enum Tile { Hole, Pit, Closed, Warn, Raised, Flame, Core, Eye, Aim, Ray, Ice, Pool, Rune, On, Gate, Cage, Plate, Magma, AimDown, RayDown }
    private static readonly Dictionary<(Tile,int),ModImage> Cache=new();
    private static uint C(int rgb)=>(uint)(0xff000000 | (rgb&255)<<16 | rgb&0xff00 | rgb>>16);
    internal static ModImage Spark(int tick)=>Art(Tile.Flame,tick/6%4);
    private static ModImage Art(Tile kind,int phase)
    {
        if(Cache.TryGetValue((kind,phase),out var image))return image;
        var pix=new uint[256];
        void Dot(int x,int y,int color){if((uint)x<16 && (uint)y<16)pix[16*y+x]=C(color);}
        void Box(int x,int y,int w,int h,int color)
        {
            for(int v=y;v<y+h;v++)for(int u=x;u<x+w;u++)Dot(u,v,color);
        }
        const int ink=0x20182b,dark=0x493148,metal=0x957a7b,light=0xfbe6ac,gold=0xe5a747,aqua=0x51e9d4;
        void Rim(int a,int b,int c)
        {
            Box(1,0,14,16,ink);Box(0,1,16,14,ink);Box(1,1,14,14,b);Box(1,1,14,2,a);
            Box(2,2,12,12,c);Box(3,3,10,10,b);
        }
        switch(kind)
        {
            case Tile.Hole:case Tile.Pit:case Tile.Closed:case Tile.Warn:case Tile.Raised:
                bool pit=kind is Tile.Hole or Tile.Pit;
                Box(0,0,16,16,pit?0x141126:dark);
                if(!pit){Rim(metal,0x5b4858,ink);Box(3,4,10,9,dark);}
                if(pit)
                {
                    if((phase&1)!=0){Box(0,0,16,3,0x493340);Box(0,3,16,2,0x2d2035);Box(1,0,7,1,0xb78b66);}
                    if((phase&2)!=0){Box(0,13,16,3,0x73504f);Box(0,15,16,1,0xd9ad78);}
                    if((phase&4)!=0){Box(0,0,3,16,0x54384b);Box(0,0,1,16,metal);}
                    if((phase&8)!=0){Box(13,0,3,16,0x493547);Box(14,1,1,9,metal);}
                }
                if(kind==Tile.Hole){Dot(4,11,0x312644);Dot(12,5,0x362036);break;}
                foreach(int x in new[]{5,10})
                {
                    Box(x-2,10,5,3,ink);
                    if(kind is Tile.Closed or Tile.Warn){Box(x-1,10,3,1,kind==Tile.Warn?0xff6831:metal);continue;}
                    for(int j=0;j<9;j++)
                    {
                        int r=j/4;
                        Box(x-r,3+j,r*2+1,1,0x716380);Dot(x-r,3+j,0xc2d1d1);Dot(x,3+j,0xfff8c9);
                    }
                }
                break;
            case Tile.Magma:
            {
                int wave=phase>>4,edges=phase&15;
                for(int y=0;y<16;y++)for(int x=0;x<16;x++)
                {
                    int edgeDistance=Math.Min(Math.Min((edges&1)>0?y:16,(edges&2)>0?15-y:16),
                        Math.Min((edges&4)>0?x:16,(edges&8)>0?15-x:16));
                    int band=(x+wave*2+(y/3)*3+(y/5)*2)&15;
                    int c=band<2?0xffed78:band<6?0xffac31:band<12?0xe84e21:0xab292c;
                    Dot(x,y,edgeDistance==0?0x432031:edgeDistance==1?0x742533:edgeDistance==2?0xff7832:c);
                }
                break;
            }
            case Tile.AimDown:case Tile.RayDown:
                if(kind==Tile.AimDown)Box(7,phase*2,2,6,0xdf99ff);
                else {Box(5,0,6,16,0x732b96);Box(6,0,4,16,0xe861ea);Box(7,0,2,16,0xfffbd1);}
                break;
            case Tile.Pool:case Tile.Ice:
                bool ice=kind==Tile.Ice;
                int rim=phase&15;
                Box(0,0,16,16,ice?0x88bee4:0x355889);
                for(int i=0;i<16;i++)
                {
                    int f=(i+(phase>>4)*2)&15;
                    int a=f is 3 or 4 or 5?1:f>=11?2:0;
                    int lip=ice?0xd3fcff:0x72ceed;
                    if((rim&1)!=0){Box(i,0,1,a+3,0x293f60);Dot(i,a+3,lip);}
                    if((rim&2)!=0){Box(i,13-a,1,a+3,0x446285);Dot(i,12-a,lip);}
                    if((rim&4)!=0){Box(0,i,a+2,1,0x263956);Dot(a+2,i,lip);}
                    if((rim&8)!=0){Box(14-a,i,a+2,1,0x354962);Dot(13-a,i,lip);}
                }
                int variant=(phase>>4)&7;
                if(ice)
                {
                    int start=2+(variant*5)%6;
                    for(int i=0;i<3+(variant%4);i++)
                    {Dot(start+i,10-i,0xb5ebff);Dot(start+1+i,10-i,0xa5d6f5);}
                    if(variant==1 || variant==5){Box(9,5,5,1,0xf6ffff);Box(11,3,1,5,0xf6ffff);}
                }
                else if(variant is 0 or 1 or 3)
                {
                    int u=3+variant;
                    Box(u,6,4,1,0x548bbf);Box(u+3,5,3,1,0x589fc5);Dot(10-u,10,0x78d9de);
                }
                else if(variant==6)Box(4,10,7,1,0x416a9c);
                break;
            case Tile.Flame:case Tile.Core:
                if(kind==Tile.Core)Rim(gold,dark,ink);
                for(int j=0;j<14;j++)
                {
                    int w=j<7?j*2/3:(14-j)*2/3+1;
                    int x=7+(j<6?(phase+j/3)%3-1:0);
                    Box(x-w-1,j+1,w*2+3,1,0x9e292c);Box(x-w,j+1,w*2+1,1,0xff5b21);
                    if(w>0)Box(x-w+1,j+1,w*2-1,1,0xffaf27);
                    if(j>6 && j<13)Box(x-1,j+1,3,1,0xfff995);
                }
                Dot(12,3+phase,0xffb627);break;
            case Tile.Eye:case Tile.Aim:case Tile.Ray:
                if(kind==Tile.Eye){Rim(light,dark,ink);Box(3,6,10,5,0xd13263);Box(6,5,4,7,light);Box(7,6,2,5,ink);}
                else if(kind==Tile.Aim)Box(phase*2,7,6,2,0xff8384);
                else {Box(0,5,16,6,0xb72662);Box(0,6,16,4,0xf96182);Box(0,7,16,2,0xfffbd1);Dot(3+phase*3,4,0xffcadb);}
                break;
            case Tile.Rune:case Tile.On:case Tile.Plate:
                Rim(kind==Tile.On?aqua:gold,dark,ink);
                int hue=kind==Tile.On?aqua:kind==Tile.Plate?light:0xe5a748;
                for(int i=0;i<=5;i++)foreach(int s in new[]{-1,1}){Dot(7+s*i,3+i,hue);Dot(7+s*i,13-i,hue);}
                for(int j=0;j<=phase;j++)Dot(7+(j%2)*2-(phase>0?1:0),7+(j/2)*2,hue);
                break;
            case Tile.Gate:case Tile.Cage:
                Box(0,2,16,3,ink);Box(0,3,16,1,metal);
                for(int i=2;i<=14;i+=6){Box(i-1,0,3,15,ink);Box(i,0,1,14,metal);Box(i-1,4,3,2,gold);Dot(i,14,light);}
                if(kind==Tile.Gate){Box(4,6,8,7,ink);Box(5,7,6,5,gold);Box(7,8,2,3,dark);}
                break;
        }
        return Cache[(kind,phase)]=new ModImage(16,16,pix);
    }
    internal static void Draw(DungeonTrial plan,int tick,int progress,bool sealedRoom,bool freed,Action<ModImage,int,int,bool> put)
    {
        int phase=tick/6%4;
        void At(Tile tile,int x,int y,int v=0,bool front=false)=>put(Art(tile,v),x,y,front);
        void Group(int x1,int x2,int y1,int y2,Tile tile,Func<int,int,bool> inside)
        {
            for(int y=y1;y<=y2;y++)for(int x=x1;x<=x2;x++)
            {
                if(!inside(x,y))continue;
                int bits=(inside(x,y-1)?0:1)|(inside(x,y+1)?0:2)|(inside(x-1,y)?0:4)|(inside(x+1,y)?0:8);
                if(tile==Tile.Magma)bits|=((tick/8+y*5)&7)<<4;
                if(tile is Tile.Pool or Tile.Ice)bits|=((x*7+y*13+x*y*5+(tile==Tile.Pool?tick/12:0))&7)<<4;
                At(tile,x*16,y*16,bits);
            }
        }
        switch(plan.Kind)
        {
            case TrialKind.SpikePit when plan.Molten:Group(9,22,11,20,Tile.Magma,plan.Hot);break;
            case TrialKind.SpikePit:Group(10,21,13,18,Tile.Pit,DungeonTrial.Pit);break;
            case TrialKind.Drop:Group(14,17,14,17,Tile.Hole,DungeonTrial.Chute);break;
            case TrialKind.Ice:case TrialKind.Water:Group(10,21,12,19,plan.Kind==TrialKind.Ice?Tile.Ice:Tile.Pool,DungeonTrial.Pool);break;
            case TrialKind.Spikes:
                foreach(int row in new[]{13,18})for(int x=10;x<=21;x++)
                    At(plan.Raised(tick,row)?Tile.Raised:plan.Raised(tick+22,row)?Tile.Warn:Tile.Closed,x*16,row*16);
                break;
            case TrialKind.Beam:
                for(int x=9;x<=22;x++)
                {
                    if(plan.Warped)
                    {
                        if(x is 9 or 22)At(Tile.Eye,248,x*16);
                        if(plan.Phase(tick)>=66)At(plan.Firing(tick)?Tile.RayDown:Tile.AimDown,248,x*16,phase,true);
                    }
                    if(x is 9 or 22)At(Tile.Eye,x*16,plan.BeamY-8);
                    if(plan.Phase(tick)>=66)At(plan.Firing(tick)?Tile.Ray:Tile.Aim,x*16,plan.BeamY-8,phase,true);
                }
                break;
            case TrialKind.Fire:
                At(Tile.Core,248,248,phase);
                for(int arm=0;arm<plan.Arms;arm++)for(int r=16;r<=80;r+=16)
                {var f=plan.Flame(tick,arm,r);At(Tile.Flame,f.x-8,f.y-8,(r/16+phase)%4,true);}
                break;
            case TrialKind.Runes:
                for(int i=0;i<4;i++)
                {
                    var p=plan.Rune(i);
                    At(i<progress?Tile.On:i==progress?Tile.Plate:Tile.Rune,p.X*16+8,p.Y*16+8,i);
                }
                break;
            case TrialKind.Prisoner:
                if(!freed)for(int i=-1;i<=1;i++)At(Tile.Cage,256+i*16,226,0,true);break;
        }
        if(sealedRoom)
        {
            for(int side=0;side<4;side++)if((plan.Doors&(1<<side))!=0)
                for(int u=14;u<18;u++)
                    At(Tile.Gate,16*(side<2?u:side==2?4:27),16*(side>=2?u:side==0?4:27),0,true);
        }
    }
}
