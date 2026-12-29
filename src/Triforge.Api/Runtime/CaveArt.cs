using System;
using System.Collections.Generic;

namespace Triforge.Api;

internal enum CaveForm { Spires, Caps, Quartz, Spring, Pool, Moss }
internal enum CaveFace { Floor, North, South, West, East }
internal readonly record struct CaveMark(int X,int Y,CaveForm Form,int Variant,CaveFace Face=CaveFace.Floor)
{
    internal bool Wall=>Face!=CaveFace.Floor;
}

// Optional art over native blocks and shallow water. The image cache is shared
// across rooms and contains only bounded combinations of tint, shape and phase.
internal static class CaveArt
{
    private enum Tint { Stone, Jade, Ocean, Amber, Marsh, Amethyst, Ice, Dusk, Fire }
    private static readonly Dictionary<(Tint,CaveForm,int,int,CaveFace),ModImage> Images=new();

    internal static void Draw(RoomRelief relief,int tick,Action<ModImage,int,int> draw,Action<ModImage,int,int> standing)
    {
        if(relief.Growth is not { Length:>0 and <=40 } marks)return;
        var tint=relief.Warped?Tint.Dusk:relief.Motif switch
        {
            "roots"=>Tint.Jade,"tide"=>Tint.Ocean,"sun"=>Tint.Amber,
            "bog"=>Tint.Marsh,"crystal"=>Tint.Amethyst,"frost"=>Tint.Ice,
            "furnace" or "lava"=>Tint.Fire,"eye"=>Tint.Dusk,_=>Tint.Stone
        };
        foreach(var m in marks)
        {
            if((uint)m.X>=64 || (uint)m.Y>=64 || (uint)m.Face>(uint)CaveFace.East || (uint)m.Form>(uint)CaveForm.Moss)continue;
            bool pool=m.Form is CaveForm.Spring or CaveForm.Pool;
            int phase=m.Form is CaveForm.Spires or CaveForm.Moss?0:((tick>>5)+m.X+m.Y)&7;
            int variant=m.Variant&3;
            var key=(tint,m.Form,variant,phase,m.Face);
            if(!Images.TryGetValue(key,out var art))
                Images[key]=art=new Paint(tint,m.Form,variant,phase,m.Face).Finish();
            int u=m.X*8+(pool?(m.Form==CaveForm.Pool?32:16):m.Wall?4:8);
            int v=m.Y*8+(pool?16:m.Wall?4:8);
            int origin=pool?art.Height/2:m.Wall?20:32;
            var put=!pool && !m.Wall && standing!=null?standing:draw;
            put(art,u-art.Width/2,v-origin);
        }
    }

    private sealed class Paint
    {
        private readonly int w,h,variant,phase;
        private readonly uint[] pixels;
        private readonly Tint tint;
        private readonly CaveForm form;
        private readonly bool wall;
        private readonly CaveFace face;
        private readonly int[] stone,gem,cap,water;
        private const int Ink=0x241b26;
        internal Paint(Tint t,CaveForm kind,int variant,int phase,CaveFace face)
        {
            tint=t;form=kind;this.variant=variant;this.phase=phase;this.face=face;wall=face!=CaveFace.Floor;
            (w,h)=kind switch { CaveForm.Spring=>(72,56),CaveForm.Pool=>(104,56),_=>wall?(40,44):(48,48) };
            pixels=new uint[w*h];
            stone=t switch {
                Tint.Amethyst or Tint.Dusk=>[0x302339,0x483451,0x705275,0x9a7594,0xc39cb2],
                Tint.Ice or Tint.Ocean=>[0x252338,0x374049,0x526270,0x859494,0xb6cbbb],
                Tint.Marsh or Tint.Jade=>[0x2b2323,0x4a3925,0x77603a,0xa18b4d,0xd3b876],
                _=>[0x311e21,0x513123,0x80502e,0xb67a44,0xe3b86c]};
            gem=t switch {
                Tint.Fire or Tint.Amber=>[0x61213b,0xb53130,0xf36920,0xffb335,0xffed8a],
                Tint.Marsh or Tint.Jade=>[0x19363f,0x18614d,0x38a468,0x92df74,0xe6ffc1],
                Tint.Dusk=>[0x461759,0x872180,0xcf359f,0xfb73c1,0xffdbf7],
                Tint.Amethyst when variant%2==0=>[0x322068,0x5433a2,0x945cdd,0xdc96fc,0xffeaff],
                _=>[0x223561,0x225c9a,0x299dd0,0x63dfec,0xd7ffff]};
            cap=t switch {
                Tint.Marsh=>[0x332e42,0x546833,0x95bc38,0xc8e943,0xf9ff93],
                Tint.Ice or Tint.Ocean=>[0x223458,0x235f8e,0x449fbf,0x76e2dd,0xe1fff2],
                Tint.Amethyst or Tint.Dusk=>[0x3b204d,0x7e337b,0xc157b3,0xf69bde,0xffecff],
                Tint.Jade when variant%2==1=>[0x672039,0xa42f41,0xe1444c,0xff7e66,0xffedaa],
                _=>[0x571e2b,0x9b3236,0xc85729,0xf99032,0xffde76]};
            water=t switch {
                Tint.Marsh or Tint.Jade=>[0x17383e,0x1c5550,0x2d7772,0x61ad81,0xc1efab],
                Tint.Dusk or Tint.Amethyst=>[0x292457,0x3c3f7e,0x5460a3,0x759ad7,0xb5f7ff],
                Tint.Amber or Tint.Fire=>[0x263645,0x275360,0x287579,0x56ab9a,0xbce6b6],
                _=>[0x1a315c,0x1e5086,0x3178a5,0x5bb5cb,0xb7f6eb]};
        }
        private void Dot(int x,int y,int rgb)
        {
            if((uint)x<w && (uint)y<h)pixels[x+y*w]=0xff000000u | (uint)((rgb&255)<<16 | rgb&0xff00 | rgb>>16);
        }
        private void Line(int x,int y,int length,int color)
        {
            for(int i=0;i<length;i++)Dot(x+i,y,color);
        }
        private void Rock(int x,int y,int radius,int z,bool moss=false)
        {
            for(int j=-z;j<=z;j++)for(int i=-radius;i<=radius;i++)
            {
                int dx=Math.Abs(i),dy=Math.Abs(j);
                int edge=Math.Min(Math.Min(radius-dx,z-dy),radius+z-(z+1)/2-dx-dy);
                if(edge<0)continue;
                int face=j*3+i;
                int c=edge==0?Ink:stone[face>=2*z?0:face>=z?1:face>=0?2:face>=-2*z?3:4];
                if(moss && edge>0 && j<=-z/3+((x+i*7)&3)-1)c=j<=1-z?0xbbcf5c:j<-z/2?0x739a43:0x41613a;
                Dot(x+i,y+j,c);
            }
        }
        private void Point(int x,int y,int radius,int tall,int lean,bool crystal)
        {
            var ramp=crystal?gem:stone;
            int direction=face==CaveFace.North?1:-1;
            for(int j=0;j<=tall;j++)
            {
                int u=x+lean*j/tall;
                int width=crystal?Math.Min(radius,(tall-j)*radius/Math.Max(1,radius+3)):
                    Math.Max(0,(tall-j)*radius/tall+(j>tall/2?0:(j/3+variant)%2));
                for(int i=-width;i<=width;i++)
                {
                    int color;
                    if(Math.Abs(i)==width || j==0)color=Ink;
                    else if(crystal)
                    {
                        int facet=j-tall+radius+3;
                        color=facet>Math.Abs(i)?ramp[i<0?4:3]:ramp[i<-radius/2?3:i<0?2:i==0?4:i<=radius/2?1:0];
                        if(j<3)color=ramp[i<0?1:0];
                    }
                    else
                    {
                        color=ramp[i<-width/2?4:i<0?3:i==0?2:i<width/2?1:0];
                        if((j==4 || j==9 || j==15) && i>=-width/2)color=ramp[i<0?2:0];
                    }
                    Dot(u+i,y+direction*j,color);
                }
            }
            if(crystal)
            {
                int k=(variant+phase)&7;
                if(k<3)
                {
                    Dot(x+lean-1,y+direction*(tall-4),0xffffff);
                    if(k==1)for(int i=-2;i<=2;i++){Dot(x+lean+i-1,y+direction*(tall-4),0xeaffff);Dot(x+lean-1,y+direction*(tall-4)+i,0xeaffff);}
                }
            }
        }
        private void Mushroom(int x,int baseY,int size,int tilt)
        {
            int height=size+size/2,cy=baseY-height;
            for(int i=0;i<height;i++)
            {
                int u=x+tilt*i/height;
                int width=size>=7?2:1;
                Line(u-width,baseY-i,width*2+1,Ink);
                Line(u-width+1,baseY-i,width*2-1,i>height-4?0x99675b:0xd9a67a);
                if(width==2 && i<height-3)Dot(u-1,baseY-i,0xffedbd);
            }
            x+=tilt;
            for(int j=-size;j<=size/3+1;j++)for(int i=-size;i<=size;i++)
            {
                int arc=(int)Math.Sqrt(size*size-i*i)*3/4;
                int lip=1+(size-Math.Abs(i))/3;
                if(j < -arc || j>lip)continue;
                int color=j==-arc || j==lip || Math.Abs(i)==size?Ink:j>=1?
                    ((i+size)%3==0?0x815154:0xf6b676):j==0?cap[0]:
                    cap[i>size/2?1:j<1-arc/2?(i<0?3:2):2];
                if(j<0 && (i==-size/3 && j==-size/3 || i==size/3 && j==-2 || i==0 && j==-size/2))
                    color=phase==3?0xffffff:cap[4];
                Dot(x+i,cy+j,color);
            }
        }
        private void Water()
        {
            int cx=w/2,cy=h/2,rx=cx-6,ry=21;
            // Cover every pixel of the native shallow-water core. The irregular
            // outer rim, submerged pebbles and roots sit on the surrounding bank.
            for(int v=-cy;v<cy;v++)for(int u=-cx;u<cx;u++)
            {
                double ax=u+0.5,ay=v+0.5;
                double theta=Math.Atan2(ay*1.3,ax);
                double noise=Math.Sin(3*theta+variant)*2+Math.Sin(6*theta-variant)*1.25+Math.Cos(11*theta)*0.8;
                double dist=(1-Math.Sqrt(ax*ax/(rx*rx)+ay*ay/(ry*ry)))*ry+noise;
                double core=Math.Min(cx-18-Math.Abs(ax),18-Math.Abs(ay));
                double depth=Math.Max(dist,core);
                if(depth<0)continue;
                int color=depth<1.1?Ink:depth<2.3?stone[v<0?2:3]:depth<3.8?stone[v<0?0:2]:
                    depth<5?water[v<0?0:3]:depth<8?water[v<0?1:2]:water[1];
                if(depth>=5 && depth<6 && (u+v/3+phase+90)%9<2)color=water[3];
                if(depth>=7.5 && (u*9+v*13+variant*3)%67==0)color=water[2];
                Dot(u+cx,v+cy,color);
            }
            for(int n=0;n<(form==CaveForm.Pool?5:3);n++)
            {
                int k=(phase+3*n)&7;
                int x=cx+(n*19+variant*5)%(rx*2-28)-rx+14,y=cy-7+(n*9+variant*3)%13;
                if(k<6)Line(x-k/2,y,2+k,water[k is 2 or 3?4:2]);
                if(k is 2 or 3)Line(x+4,y+1,3,water[3]);
            }
            bool moss=tint is Tint.Jade or Tint.Marsh or Tint.Ocean;
            int edge=variant%2==0?1:-1;
            Rock(cx+edge*(rx-6),cy-10,6,4,moss);
            Rock(cx+edge*(rx-12),cy-13,4,3,moss);
            Rock(cx-edge*(rx-7),cy+10,5,3,moss);
            Rock(cx-edge*(rx-13),cy+14,3,2);
            if(moss)
            {
                Mushroom(cx-edge*(rx-7),cy+11,4,edge);
                Mushroom(cx-edge*(rx-2),cy+12,3,edge);
            }
            else if(tint is Tint.Amethyst or Tint.Dusk or Tint.Ice)
                Point(cx+edge*(rx-7),cy-9,3,13,edge*3,true);
        }
        internal ModImage Finish()
        {
            if(form is CaveForm.Spring or CaveForm.Pool)Water();
            else
            {
                int x=w/2,y=wall?20:32,flip=(variant&1)==0?1:-1;
                bool moss=form is CaveForm.Caps or CaveForm.Moss || tint is Tint.Marsh or Tint.Jade;
                int toward=face switch {CaveFace.West=>1,CaveFace.East=>-1,_=>0};
                if(!wall)
                {
                    // The base completely hides a native solid 16x16 rock.
                    for(int i=-8;i<8;i++)Line(x-8,y+i,16,stone[0]);
                    Rock(x-6,y-4,7,6,moss);Rock(x+6,y-3,7,6,moss);
                    Rock(x-5,y+4,8,5,moss);Rock(x+6,y+4,7,5,moss);
                }
                else
                {
                    Rock(x,y,7,4,moss);
                    Rock(x-4,y-1,6,3,moss);Rock(x+5,y+2,5,3,moss);
                }
                if(form==CaveForm.Caps)
                {
                    if(wall)
                    {
                        int d=toward==0?flip:toward;
                        Mushroom(x+2*d,y,5+variant%3,d*3);
                        Mushroom(x+6*d,y+4,3+variant%2,d*2);
                        if(variant>=2)Mushroom(x-4*d,y,4,-d);
                    }
                    else
                    {
                        Mushroom(x-6*flip,y,5+variant,-flip*2);
                        Mushroom(x+3*flip,y-2,variant==0?12:variant==2?8:10,flip*2);
                        Mushroom(x-2*flip,y+4,5+variant%2,-flip);
                        if(variant!=1)Mushroom(x+11*flip,y+4,4,flip);
                        if(variant==2)Mushroom(x-14*flip,y+6,4,-flip);
                    }
                }
                else if(form is CaveForm.Quartz or CaveForm.Spires)
                {
                    bool shine=form==CaveForm.Quartz;
                    int height=wall?14+variant*2:variant switch {0=>29,1=>21,2=>25,_=>18};
                    int lean=toward!=0?toward*(7+variant):flip*(variant+1);
                    if(variant!=0 || !wall)
                        Point(x-6*flip,y+1,wall?3:5,height*(variant==3?5:3)/6,toward*5-flip*3,shine);
                    if(variant!=1)
                        Point(x+5*flip,y,wall?4:5,height*(variant==2?2:3)/4,toward*4+flip*4,shine);
                    Point(x,y+1,wall?4:variant==0?7:5,height,lean,shine);
                    if(!wall)Point(x+7*flip,y+5,3,8+variant,flip*3,shine);
                }
                else
                {
                    for(int i=0;i<7;i++)
                    {
                        int u=x-8+i*3;
                        for(int j=0;j<(i*7+variant)%11+3;j++)
                            Line(u+((j+i)/4&1),y+j,2,j%5==0?0x8eba53:0x486c36);
                    }
                }
                // The ribs of a hanging deposit disappear into the ceiling.
                // A low, irregular scatter follows the foot of a standing one.
                int root=face==CaveFace.North?-1:1;
                Rock(x-6,y+root*(3+variant%3),4,2,moss);
                Rock(x+4,y+root*(6-variant%3),5,2,moss);
                Rock(x-1,y+root*6,3,2,moss);
                if(!wall)
                {
                    Rock(x+14*flip,y+7,3,2,moss);Rock(x-15*flip,y+3,2,1);
                    // Crumbled fragments, tiny offshoots and mineral flecks.
                    for(int i=0;i<6;i++)
                    {
                        int u=x+flip*(i%2==1?-1:1)*(11+(variant*5+i*7)%11);
                        int v=y-2+(i*11+variant*3)%15;
                        Line(u,v,2,stone[0]);Dot(u,v-1,moss?0x6e8c38:stone[2]);
                    }
                    if(form==CaveForm.Caps && variant%2==1)Mushroom(x-14*flip,y+6,3,-flip);
                    if(form==CaveForm.Spires)Point(x-11*flip,y+4,3,8+variant,-2*flip,false);
                    if(variant!=1)Rock(x-11*flip,y+9,3,2,moss);
                    if(form==CaveForm.Quartz && variant%2==0)
                        Point(x-13*flip,y+6,2,7,-2*flip,true);
                }
            }
            return new ModImage(w,h,pixels);
        }
    }
}
