using System;
using System.Collections.Generic;
using Triforge.Api;
using static Triforge.Modding.EnchantedRoad;

namespace Triforge.Modding;

internal static class EnchantedRoadArt
{
    private static readonly Dictionary<(int,int,int,int,int,int),ModImage> Tiles=new();
    private static uint Ink(uint rgb)=>0xff000000u|(rgb&255)<<16|(rgb&0xff00)|rgb>>16;
    private static readonly uint[] Pal=Array.ConvertAll<uint,uint>([
        0x211932,0x493040,0x82533c,0xb67c45,0xe7bb71,0xffefb2,0x183258,0x21558e,
        0x3971b8,0x5ba4db,0x92d8f5,0xdafaff,0x3d3e4d,0x64627a,0x978b96,0xd7c2ab,
        0x204432,0x367340,0x8cc455,0xf1f092,0xd4422d,0xfc8e30,0xffdc54,0xffffff],Ink);
    internal static ModImage Marker(int family)=>Tile(new RoadTrial(ItemId.None,2,0,family),0,false,false,0,-1);
    private static ModImage Tile(RoadTrial t,int part,bool open,bool lit,int phase,int grow)
    {
        var key=(t.Family,t.Face,t.Lane,part,phase,open?16:lit?15:grow);
        if(Tiles.TryGetValue(key,out var saved))return saved;
        int family=t.Family;
        var px=new uint[256];
        void P(int x,int y,int c)
        {
            if((uint)x<16 && (uint)y<16)px[y*16+x]=Pal[c];
        }
        if(family==Earth)
        {
            for(int y=0;y<16;y++)for(int x=0;x<16;x++)
            {
                int u=t.DX!=0?x:y,v=16*t.Lane+(t.DX!=0?y:x);
                if(t.DX+t.DY>0)u=15-u;
                u+=part*16;
                int end=Math.Min(u,31-u),edge=Math.Min(v,31-v);
                int rim=Math.Min(end,edge),c;
                bool solid=open || (grow>=0 && 32-u<=grow*4);
                int chip=((v+1)/3%3+u/6)%3;
                if(rim==0 && end==0 && edge<2)continue;
                if(!solid)c=rim<1?3:rim<2?2:rim<4?1:rim<6 && chip==1?12:0;
                else
                {
                    int block=(v+(u/8%2)*5)%11;
                    c=edge==0?1:edge==1?4:edge==2?2:u%8==0 || block==0?12:
                        u%8==1 || block==1?15:((u*3+v)%11==0?13:14);
                    if(!open && 32-u>grow*4-3)c=5;
                }
                P(x,y,c);
            }
        }
        else if(family==Ice)
        {
            for(int y=1;y<15;y++)for(int x=1;x<15;x++)
                P(x,y,x==1 || x==14 || y==1 || y==14?6:
                    x==7 || y==7 || Math.Abs(x-7)==Math.Abs(y-7)?11:8);
        }
        else if(family==Fire)
        {
            for(int vine=0;vine<4;vine++)
            for(int y=0;y<16;y++)
            {
                int x=1+vine*4+(int)Math.Round(2*Math.Sin((y+vine*5)*.6));
                if(grow>=0 && y<grow*2)continue;
                P(x-1,y,0);P(x,y,16);P(x+1,y,17);P(x+2,y,0);
                if((y+vine)%5==1){P(x-2,y-1,16);P(x-3,y-2,18);P(x,y,18);}
                if((y+vine)%7==3){P(x+2,y-1,20);P(x+2,y-2,22);}
                if(grow>=0 && y<grow*2+3){P(x,y,21);P(x+1,y,22);P(x,y-1,20);}
            }
        }
        else
        {
            bool on=lit || grow>=0;
            for(int y=11;y<16;y++)for(int x=2;x<14;x++)
                P(x,y,x is 2 or 13 || y==15?0:y==11?15:y==14?12:13);
            for(int y=-7;y<=7;y++)for(int x=-7;x<=7;x++)
            {
                int r=x*x+y*y;
                if(r>51)continue;
                int c=r>39?0:r>29?(y<1?4:2):r>24?1:12;
                if(family==Sun)
                {
                    if(r<9)c=on?23:4;
                    else if(r<=25 && (x==0 || y==0 || Math.Abs(x)==Math.Abs(y)))c=on?22:3;
                    else if(r<25)c=on?21:1;
                }
                else
                {
                    double a=Math.Atan2(y,x)-(on?phase*Math.PI/8:0);
                    if(r<4)c=5;
                    else if(r<=29 && Math.Cos(4*a+Math.Sqrt(r)*.6)>-.14)c=on?11:9;
                }
                P(x+7,y+7,c);
            }
        }
        return Tiles[key]=new(16,16,px);
    }
    // Both lanes share one contour, so the ripples and advancing frost meet
    // at the centre. Only the bank, reeds and foam overlap the dry approach.
    private static ModImage Ford(RoadTrial t,int phase,int grow)
    {
        var key=(Ice,t.Face,0,3,phase,grow);
        if(Tiles.TryGetValue(key,out var saved))return saved;
        var px=new uint[48*48];
        void Put(int x,int y,int c)
        {
            if((uint)x<48 && (uint)y<48)px[y*48+x]=Pal[c];
        }
        for(int y=0;y<48;y++)for(int x=0;x<48;x++)
        {
            int u=(t.DX!=0?x:y)-8,v=(t.DX!=0?y:x)-8;
            if(t.DX+t.DY>0)u=31-u;
            double a=Math.Abs(u-15.5)-8.5,b=Math.Abs(v-15.5)-11;
            double d=8.8-Math.Sqrt(Math.Max(0,a)*Math.Max(0,a)+Math.Max(0,b)*Math.Max(0,b))
                -Math.Min(0,Math.Max(a,b))+.57*Math.Sin(.67*v+.33*u)+.7*Math.Cos(.39*v-.5*u);
            if(d<0)continue;
            bool frozen=grow>=0 && 32-u+(v/5%3-1)<=grow*5;
            int c;
            if(d<1)c=1;
            else if(d<2)c=(x+y)%5==1?4:2;
            else if(d<3)c=6;
            else if(frozen)
            {
                int diagonal=(x+y*2)%23;
                c=d<4?11:d<6?9:10;
                if(d>5 && (diagonal==0 || diagonal==3 && x%13>6))c=11;
                if(d>4 && (x+y*3+phase*5)%113==0)c=23;
                if(grow<8 && 32-u>grow*5-3)c=23;
            }
            else
            {
                c=d<4?10:d<7?7:8;
                int wave=(y+(int)Math.Round(Math.Sin((x+phase*2)*.37)))%9;
                if(d>4 && wave==3 && (x+phase+y)%13<6)c=9;
                if(d>6 && (x+phase*4+y*9)%131==3)c=11;
            }
            Put(x,y,c);
        }
        // Broken twigs, a few lit stones and a reed on each bank.
        foreach(var (u,v) in new[]{(8,-2),(21,34),(17,-3),(13,35)})
        {
            int x=t.DX==0?v+8:u+8,y=t.DX==0?u+8:v+8;
            for(int k=-2;k<=2;k++){Put(x+k,y,1);Put(x+k,y-1,Math.Abs(k)==2?2:3);}
            Put(x-1,y-2,4);Put(x,y-2,4);Put(x+1,y-2,2);
            if(u%2!=0)continue;
            for(int k=0;k<5;k++){Put(x+k/2,y-2-k,16);Put(x-1+k/2,y-2-k,18);}
            Put(x-2,y-4,17);Put(x-3,y-5,18);
        }
        return Tiles[key]=new(48,48,px);
    }
    internal static void Draw(RoadTrial t,int x,int y,bool open,bool lit,int age)
    {
        int phase=(int)(ModHooks.Frame/7)&3;
        int grow=age<0?-1:Math.Min(8,age/2);
        if(t.Family==Ice)
        {
            if(t.Lane!=0)return;
            int bx=x+(t.DX<0?16:t.DX>0?-32:0)-8,by=y+(t.DY<0?16:t.DY>0?-32:0)-8;
            Game.Graphics.DrawWorldStanding(Ford(t,phase,open?8:grow),0,bx,by,by-48);
        }
        else if(t.Gap!=0)
        {
            for(int part=0;part<2;part++)
            {
                int bx=x-t.DX*(1+part)*16,by=y-t.DY*(1+part)*16;
                Game.Graphics.DrawWorldStanding(Tile(t,part,open,lit,phase,grow),0,bx,by,by-48);
            }
        }
        else if(!open)Game.Graphics.DrawWorldStanding(Tile(t,0,false,lit,phase,grow),0,x,y,y+14);
    }
    private static readonly Dictionary<(int,int),ModImage> Shots=new();
    internal static void Shot(RoadTrial t,int x,int y)
    {
        var key=(t.Family,t.Face);
        if(!Shots.TryGetValue(key,out var img))
        {
            uint ink=Ink(RelicShape.All[t.Family-1].Tint);
            uint[] px=new uint[15*15];
            for(int u=-6;u<=6;u++)for(int v=-3;v<=3;v++)
            {
                int i=7+u*t.DX+v*t.DY,j=7+u*t.DY+v*t.DX;
                int width=u>=2?(6-u)/2:u< -3?1:0;
                if(Math.Abs(v)<=width+1)px[j*15+i]=Math.Abs(v)>width?Pal[0]:u>3?Pal[23]:ink;
            }
            Shots[key]=img=new ModImage(15,15,px);
        }
        Game.Graphics.DrawWorld(img,0,x-7,y-7,2);
    }
}
