using System;
using System.Collections.Generic;
using Triforge.Api;

namespace Triforge.Modding;

// Small indexed sets of frames, shared by all visits. Every room uses
// the original stone floor, walls, torches, and two-tile return stair.
internal static class GrottoArt
{
    private const int Ink=0x20182d,Dark=0x393148,Stone=0x60566a,Edge=0x9d8d89,
        Gold=0xf7b745,Pale=0xffefad,White=0xfff7e6,Teal=0x4be6bb,Pond=0x2877aa,
        Sky=0x83deff,Leaf=0x479659,Rose=0xe96385,Berry=0xa43662;
    private static readonly Dictionary<int,ModImage> Cache=new();
    private sealed class Pic(int w,int h)
    {
        private readonly uint[] _p=new uint[w*h];
        internal void Dot(int x,int y,int rgb)
        {
            if((uint)x<w && (uint)y<h)_p[y*w+x]=0xff000000u|(uint)(rgb>>16&255)|(uint)(rgb&0xff00)|(uint)(rgb&255)<<16;
        }
        internal void Box(int x,int y,int width,int height,int rgb)
        {
            for(int j=0;j<height;j++)for(int i=0;i<width;i++)Dot(x+i,y+j,rgb);
        }
        internal void Oval(int x,int y,int rx,int ry,int rgb)
        {
            for(int j=-ry;j<=ry;j++)
            {
                int n=(int)Math.Round(rx*Math.Sqrt(1-j*j/(double)(ry*ry)));
                Box(x-n,y+j,n*2+1,1,rgb);
            }
        }
        internal void Spark(int x,int y,int c,int r)
        {
            Box(x-r,y,1+2*r,1,c);Box(x,y-r,1,1+2*r,c);Dot(x,y,White);
        }
        internal void Bevel(int x,int y,int width,int height,int c,int clip=2)
        {
            for(int j=0;j<height;j++)
            {
                int k=Math.Max(0,clip-Math.Min(j,height-1-j));
                Box(x+k,y+j,width-2*k,1,c);
            }
        }
        internal ModImage Done(int key)=>Cache[key]=new ModImage(w,h,_p);
    }

    internal static ModImage Pool(int tick)
    {
        int t=(tick>>3)&7;
        if(Cache.TryGetValue(t,out var pic))return pic;
        var a=new Pic(96,64);
        a.Oval(48,35,45,25,Ink);
        a.Oval(48,34,44,24,Dark);
        a.Oval(48,31,44,24,Stone);
        a.Oval(48,29,44,24,Edge);
        a.Oval(48,30,43,23,0x706878);
        for(int i=0;i<22;i++)
        {
            double k=i*Math.PI/11;
            int x=48+(int)Math.Round(41*Math.Cos(k)),y=29+(int)Math.Round(21*Math.Sin(k));
            a.Box(x,y,1,Math.Sin(k)>0?7:3,Dark);
            a.Box(x+1,y,2,1,0xd2b89e);
        }
        a.Oval(48,29,39,20,Ink);
        a.Oval(48,30,38,19,0x193b65);
        a.Oval(48,32,36,16,0x1e557c);
        a.Oval(48,34,33,13,Pond);
        a.Oval(48,34,25,11,0x2797ae);
        for(int i=0;i<21;i++)
        {
            int x=18+i*29%56,y=19+i*13%23;
            if(Math.Abs(x-48)+2*Math.Abs(y-30)>38)continue;
            a.Box(x+((i+t)&3),y,2+i%4,1,(i+t)%5==0?Sky:0x46b9cf);
        }
        for(int i=0;i<2;i++)
        {
            int r=4+(t+4*i)%8*3;
            for(int j=0;j<32;j++)
            {
                if((j+t)%6>=4)continue;
                double k=j*Math.PI/16;
                a.Box(47+(int)(Math.Cos(k)*r),30+(int)(Math.Sin(k)*r*.35),3,1,i==0?Teal:Sky);
            }
        }
        for(int i=0;i<8;i++)
        {
            int x=48+(i%2==0?-1:1)*(28+i*7%11),y=19+i*17%23;
            a.Oval(x,y+1,4,2,0x123c46);a.Oval(x,y,4,2,Leaf);
            a.Box(x-2,y-1,4,1,0xaedb6d);a.Dot(x+2,y+1,0x193b65);
            if(i%3==0)a.Spark(x-2,y-3,Rose,2);
        }
        for(int i=0;i<6;i++)a.Spark(19+(i*17)%60,15+i*9%25,Sky,(i+t)%5==1?2:0);
        return a.Done(t);
    }

    internal static ModImage Fairy(int tick)
    {
        int t=(tick>>2)&3,key=10+t;
        if(Cache.TryGetValue(key,out var pic))return pic;
        var a=new Pic(24,27);
        int flap=Math.Abs(2-t);
        foreach(int side in new[]{-1,1})
        {
            for(int i=1;i<=8;i++)
            {
                int u=12+side*(2+i-flap*i/4),v=14-i-flap*2;
                a.Box(u,v-2,1,4+i%2,0x6990cb);a.Box(u,v-1,1,3,0xaff5ff);a.Dot(u,v-1,White);
                if(i<=6){a.Box(12+side*(2+i),14+i/2,1,4,Sky);a.Dot(12+side*(2+i),15+i/2,White);}
            }
        }
        a.Oval(12,11,5,5,0x7f3b64);a.Oval(12,9,4,5,Gold);a.Oval(12,11,3,3,0xffc58b);
        a.Box(10,10,1,2,Ink);a.Box(14,10,1,2,Ink);a.Box(10,6,4,1,Pale);
        a.Box(10,14,5,6,Berry);a.Box(11,14,3,5,Rose);a.Oval(12,19,5,2,Rose);
        a.Box(9,18,6,1,0xffb4cc);a.Box(11,14,3,1,Pale);
        a.Dot(10,21,Pale);a.Dot(14,21,Pale);a.Spark(12,3,Pale,2);
        a.Spark(3,19+t,Sky,1);a.Spark(20,24-t,Pale,1);
        return a.Done(key);
    }

    internal static ModImage Rug()
    {
        if(Cache.TryGetValue(20,out var pic))return pic;
        var a=new Pic(96,54);
        for(int i=3;i<95;i+=3)a.Box(i,1,1,52,0xe29c5e);
        a.Box(1,4,94,46,Ink);a.Box(2,5,92,44,Berry);a.Box(4,7,88,40,Gold);
        a.Box(5,8,86,38,0x612f59);a.Box(9,12,78,30,0x80304c);
        for(int i=12;i<=84;i+=12)
            foreach(int y in new[]{10,44})a.Spark(i,y,Pale,1);
        for(int i=12;i<=84;i+=12)a.Spark(i,34,0xb75150,3);
        return a.Done(20);
    }

    private static void Bottle(Pic a,int x,int y,int body,int glint)
    {
        a.Box(x-2,y-8,5,5,Ink);a.Box(x-1,y-8,3,2,Gold);
        a.Oval(x,y,5,5,Ink);a.Oval(x,y,4,4,body);
        a.Box(x-3,y-2,7,1,glint);a.Box(x-2,y-2,1,3,White);a.Dot(x+2,y+2,glint);
    }
    internal static ModImage Wares(int tick)
    {
        int t=(tick>>4)&3,key=21+t;
        if(Cache.TryGetValue(key,out var pic))return pic;
        var a=new Pic(92,28);
        foreach(int x in new[]{2,64})
        {
            a.Bevel(x,9,26,17,Ink);a.Bevel(x+1,10,24,15,0x79432b);
            a.Box(x+2,11,22,7,0xbe7642);a.Box(x+2,11,22,1,Pale);
            a.Box(x+2,18,22,2,0x532c31);a.Box(x+3,20,2,4,Gold);a.Box(x+21,20,2,4,Gold);
        }
        Bottle(a,9,11,Berry,Rose);Bottle(a,20,13,Rose,0xffb89a);
        Bottle(a,71,13,Pond,Sky);Bottle(a,82,11,0x4b5eaa,Teal);
        a.Spark(t<2?8:79,4,Pale,t%2+1);
        return a.Done(key);
    }

    private static void Symbol(Pic a,int x,int y,int id)
    {
        if(id==0)
        {
            a.Spark(x,y,Gold,6);
            for(int j=-4;j<=4;j++)a.Box(x+j,y+j,1,1,Gold);
            for(int j=-4;j<=4;j++)a.Box(x+j,y-j,1,1,Gold);
            a.Oval(x,y,4,4,0xd66d2d);a.Oval(x,y-1,3,3,Gold);a.Box(x-1,y-2,3,1,Pale);
        }
        else if(id==1)
        {
            a.Oval(x,y,5,5,0x779dea);a.Oval(x,y-1,5,4,Sky);
            a.Oval(x+2,y-2,4,4,Ink);a.Spark(x+3,y-3,White,1);
            a.Box(x-3,y+2,3,1,White);
        }
        else
        {
            for(int i=-4;i<=4;i++)
            {
                int half=4-Math.Abs(i)/2;
                a.Box(x+i-half,y-i,half+2,1,Leaf);
                a.Box(x+i,y-i,half,1,Teal);a.Dot(x+i-1,y-i,Pale);
            }
            a.Dot(x-6,y+5,Teal);
        }
    }
    internal static ModImage Rune(int id,bool lit,bool error)
    {
        int key=30+id+(error?6:lit?3:0);
        if(Cache.TryGetValue(key,out var pic))return pic;
        var a=new Pic(22,22);
        a.Bevel(0,1,22,21,Ink,5);a.Bevel(1,1,20,19,error?Rose:lit?Pale:Edge,4);
        a.Bevel(2,2,18,17,error?Berry:lit?Teal:Stone,4);
        a.Bevel(4,4,14,13,Ink,3);Symbol(a,11,10,id);
        if(lit)a.Spark(17,4,Pale,2);
        return a.Done(key);
    }
    internal static ModImage Tablet(int order,int lit,bool error)
    {
        int key=50+order*8+lit+(error?4:0);
        if(Cache.TryGetValue(key,out var pic))return pic;
        var a=new Pic(80,26);
        a.Bevel(0,0,80,26,Ink,4);a.Bevel(1,1,78,22,Edge,3);
        a.Bevel(2,3,76,19,Stone,3);a.Bevel(4,4,72,16,Ink,2);
        for(int i=0;i<3;i++)
        {
            int x=16+24*i;
            Symbol(a,x,12,FieldTerrain.RuneOrder(order)[i]);
            a.Box(x-5,20,11,2,error?Rose:i<lit?Teal:Dark);
            if(i==2)break;
            for(int j=-3;j<=3;j++)a.Dot(x+13-Math.Abs(j),12+j,i<lit?Teal:Pale);
        }
        return a.Done(key);
    }
}
