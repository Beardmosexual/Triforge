using System;
using System.Collections.Generic;
using Triforge.Api;
using static Triforge.Modding.RelicKind;

namespace Triforge.Modding;

internal static partial class Relics
{
    private static readonly Dictionary<(uint,int),ModImage> Sprites=new();
    private static ModImage Sprite(uint tint,int kind)
    {
        if(Sprites.TryGetValue((tint,kind),out var img))return img;
        string[] pattern=kind switch
        {
            1=>[".oo.oo.","o**o**o","o+****o",".o***o.","..o*o..","...o..."],
            2=>["....ooo","...o+*o","..o+**o",".o+*oo.","o+*o...","o*o....","oo....."],
            3=>["...o...","..o+o..",".o+**o.","o+****o","o***o*o",".o**oo.","..ooo.."],
            4=>["...o...","..o+o..","..o*o..",".o+**o.",".o**oo.","o*oo*oo","ooooooo"],
            5=>["..o..","..+..","o+*+o","..+..","..o.."],
            _=>[".o.","o+o",".o."]
        };
        uint[] px=new uint[pattern.Length*pattern[0].Length];
        for(int i=0;i<px.Length;i++)px[i]=pattern[i/pattern[0].Length][i%pattern[0].Length] switch
            {'o'=>0xff322139,'*'=>Color(tint),'+'=>kind==0?Color(tint):0xffedffff,_=>0};
        return Sprites[(tint,kind)]=new(pattern[0].Length,pattern.Length,px);
    }
    private static void Dot(int x,int y,uint tint,int kind=0,bool flip=false)
    {
        var img=Sprite(tint,kind);
        Game.Graphics.DrawWorld(img,0,x-img.Width/2,y-img.Height/2,2,flip);
    }
    private static void DrawHeart(int x,int y)=>Dot(x,y,0xff599f,1);
    private static void Circle(int x,int y,int radius,uint tint,int count)
    {
        for(int i=0;i<count;i++)
        {
            double angle=i*2*Math.PI/count+_clock*.07;
            Dot(x+(int)(radius*Math.Cos(angle)),y+(int)(radius*Math.Sin(angle)),tint);
        }
    }
    private static void DrawArc(Bolt b)
    {
        int remaining=b.Life-b.Age;
        if(b.Gear.Shape.Kind==Meteors)
            Dot(b.CX,b.CY-remaining*5,b.Gear.Shape.Tint,3);
        else
            for(int i=0;i<12;i++)Dot(b.CX+(i+_clock)%5-2,b.CY-i*5,b.Gear.Shape.Tint);
        Circle(b.CX,b.CY,7,b.Gear.Shape.Tint,5);
    }
    private static void DrawMissile(Bolt b)
    {
        int x=b.CX,y=b.CY;
        uint tint=b.Gear.Shape.Tint;
        if(b.Path is Flight.Bounce or Flight.Ally){Dot(x,y,tint,5);return;}
        if(b.Path==Flight.Mine){Dot(x,y,b.Age%8<4?tint:0xffbf50,3);return;}
        if(b.Path==Flight.Return)
        {
            Dot(x,y,tint,2,(b.Age&4)!=0);
            Dot(x+(b.Age%8-4),y-3,tint);return;
        }
        if(b.Gear.Shape.Kind==EarthRod)
        {
            Dot(x,y-3,tint,4);Dot(x-(int)b.VX*4,y-(int)b.VY*4,tint,4);return;
        }
        if(b.Gear.Shape.Kind is WindRod or Fins)
        {
            for(int i=-3;i<=3;i++)Dot(x-(int)(b.VY*i*2+b.VX*i*i*.3),y+(int)(b.VX*i*2-b.VY*i*i*.3),tint);
            return;
        }
        for(int i=1;i<=3;i++)Dot(x-(int)(i*b.VX*.68),y-(int)(i*b.VY*.68),tint);
        Dot(x,y,tint,b.Gear.Shape.Kind is StoneRod or EmberRod?3:5);
    }
}
