using System;
using System.Collections.Generic;
using Triforge.Api;

namespace Triforge.Modding;

internal static partial class DarkForms
{
    // Original pixel sprites. The four walk poses share a fixed foot origin
    // with the player. The shadow stays on the ground as the wings lift.
    private static readonly Dictionary<(bool,int,int),ModImage> Frames=new();
    internal static ModImage Art(bool bird,int direction,int pose)
    {
        var key=(bird,direction,pose);
        if(Frames.TryGetValue(key,out var image))return image;
        var g=new FieldInk(48,48);
        bool left=direction==2,side=direction>=2,up=direction==0;
        uint[] ramp=bird
            ? [0x180f2a,0x282044,0x3c376a,0x525c99,0x789cce,0xb1dcdf,0xffbf4f,0xf0806c,0xfff2c2]
            : [0x201829,0x3a2b3d,0x55465d,0x78768c,0x9ca9b7,0xd3d8c8,0xffbc44,0xb06657,0xffefc9];
        void Dot(int x,int y,int c)=>g.Dot(left?47-x:x,y,ramp[c]);
        void Stamp(int x,int y,string[] rows,bool flip=false)
        {
            for(int j=0;j<rows.Length;j++)
            for(int i=0;i<rows[j].Length;i++)
                if(rows[j][i]!='.')Dot(x+(flip?rows[j].Length-1-i:i),y+j,rows[j][i]-'0');
        }
        for(int j=-2;j<=2;j++)for(int i=-9;i<=9;i++)
            if(i*i+13*j*j<78 && ((i+j)&1)==0)g.Dot(24+i,32+j,0x302139);
        bool stride=pose is 1 or 3;
        int bob=stride?1:0;
        if(bird)
        {
            int h=16+(pose==0?-2:pose==2?2:0);
            // Each wing has a dark outline and stepped primary feathers.
            void Wing(int sign,int x,int y,bool back)
            {
                int reach=pose==0?11:pose==2?12:15;
                for(int i=0;i<=reach;i++)
                {
                    int lift=pose==0?-i:pose==2?i*3/4:-i/4;
                    int len=9-i*6/reach+(i%3==1?2:0);
                    for(int k=0;k<=len;k++)
                    {
                        int ink=k==0 || k==len || i==reach?0:k==1?4:k<4?3:i%3==0?1:2;
                        Dot(x+sign*i,y+lift+k,back && ink>1?ink-1:ink);
                    }
                }
            }
            if(side)
            {
                Wing(-1,26,h-4,true);
                Stamp(9,h-4,[".....000......000000","..0003320000003444430","003332222233344333320",
                    ".00111122233322220620","..000111122222221088600","00000111222211111006660",
                    "....001111111111000000","......0001111000",".........0000",".........70.70"]);
                Wing(-1,23,h-3,false);
                Dot(29,h-1,8);Dot(30,h-1,0);Dot(29,h,6);
            }
            else
            {
                Wing(-1,19,h-2,false);Wing(1,28,h-2,false);
                Stamp(18,h-6,["...000000...","..03444430..",".0344334430.",".0332222330.",
                    ".0222222220.","002211112200","012111111210","012233332210",".0122222210.",
                    "..01111110..","..01222210..","..01233210..","..00111100..","...001100...",".....00....."]);
                if(!up)Stamp(19,h-3,[".080..080.",".060..060.","...0660...","...0770...","....00...."]);
                else Stamp(20,h-7,["...00...","..0660..","..0770.."]);
            }
        }
        else
        {
            int l=pose==1?2:pose==3?-2:0, h=19+bob;
            void Paw(int x,int y,int off,bool back=false)=>Stamp(x+off,y,back?
                ["0220","0120","0110","01550","00000"]:["0330","0230","0250","05580","00000"]);
            if(side)
            {
                Paw(16,26,-l,true);Paw(26,26,l,true);
                Stamp(4,h-3+(pose==1?-2:0),["..0000........",".08555000.....","..054444400...",
                    "...003433330..",".....00332330.",".......0022200",".........00000"]);
                Stamp(12,h,["....0000000000000..","..0034444443344430.",".034433333224455430","0343332211223555530",
                    "0333221111122555530","023322222111255530.","01233222222235530..","0122222555555500...",
                    ".0112555555000.....","..000000000........"]);
                Paw(13,28,l);Paw(25,28,-l);
                int hx=pose==4?27:23,hy=h-8+(pose==4?2:0);
                Stamp(hx,hy,["..0.....0......","..00...030.....","..030.0340.....","..03703440.....",
                    ".0333444430....","034443333300...","003333344330...","023432206230...","012332200550000",
                    ".02235555555800","..023555558880.",".023355555000..","..02355550.....","...025550......","....0000......."]);
                if(pose==4)Stamp(hx+7,hy+10,["0555880","007000.","05880..",".000..."]);
            }
            else
            {

                Paw(17,27+Math.Max(0,l),0);Paw(26,27+Math.Max(0,-l),0);
                Stamp(16,h-4,["...000000000....","..03444444430...",".0344333334430..","0343332222334300","0333322112233330",
                    "0233333223333320",".02223333322220.",".01223555532210.","..012555555210..","..025558855520..","...0255555520...","....00000000...."]);
                int head=up?h-12:h-8+(pose==4?3:0);
                Stamp(15,head,["..0............0..","..00..........00..",".0340........0430.",".0374000000004730.",
                    ".0373444444443730.","..03334333343330..",".0343333333333430.","003333222222333300","023332233332233320",
                    ".0233555555553320.","..02555888855520..","...025555555520...","....0000000000...."]);
                if(up)
                    Stamp(19,h+3,["....0000...","...034430..","...033430..","..023430...","..034430...",".034530....","058850.....",".0000......"],pose==3);
                else
                {
                    Stamp(18,head+7,[".000....000.",".060.44.060.","..05555550..","...058850...","...000000...","....0550....",".....00....."]);
                    if(pose==4)Stamp(21,head+12,["000000","087780","007700",".0550.","..00.."]);
                }
            }
            if(pose==5)
            {
                for(int j=-1;j<=1;j++)for(int i=-7;i<=7;i++)
                {
                    int u=15+3*j-(i*i/14);
                    int x=side?24+u:24+i,y=side?23+i:24+(up?-u:u);
                    Dot(x,y,Math.Abs(i)>5?4:j==0?8:5);
                }
            }
        }
        return Frames[key]=new ModImage(48,48,g.Pixels);
    }
}
