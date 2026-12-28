using System;
using System.Collections.Generic;

namespace Triforge.Modding;

// Positions are frozen at the tell. Hit testing, the countdown and the active
// outline use this same set of circles. No tracking after the player dodges.
internal readonly record struct Sigil(int X,int Y,int Radius,int Start,int End)
{
    internal bool Hot(int frame)=>frame>=Start && frame<End;
    internal bool Hits(int frame,int x,int y)=>Hot(frame) &&
        (x-X)*(x-X)+(y-Y)*(y-Y)<=Radius*Radius;
}

internal static class GuardianRites
{
    internal static int Plan(List<Sigil> marks,GuardianStyle style,int sourceX,int sourceY,int x,int y,
        int phase,bool minor,int turn,Func<int,int,bool> open,GuardianPacing pace=default)
    {
        marks.Clear();
        var shape=style.Form(minor,phase,turn);
        // Pair each movement with its partner's inclination and rhythm. A
        // prison lattice closes on different lines from a crystal refraction.
        int partner=(int)(shape==style.Opening?style.Shift:style.Opening);
        double tilt=(partner-5.5)*.095*(minor?-1:1);
        double scale=.94+.035*(partner%5);
        double cos=scale*Math.Cos(tilt),sin=scale*Math.Sin(tilt);
        int tell=(minor?53:47)-5*phase+partner%4+pace.ExtraTell;
        int depth=Math.Min(minor?2:3+phase,pace.Step);
        int rows=minor || pace.Step<3?1:2;
        double a=Math.Atan2(y-sourceY,x-sourceX);
        double dx=Math.Cos(a),dy=Math.Sin(a);
        int sign=(turn&1)==0?1:-1,finish=0;
        void Add(double u,double v,int delay,int radius=11,int length=12)
        {
            int px=x+(int)Math.Round((u-x)*cos-(v-y)*sin);
            int py=y+(int)Math.Round((u-x)*sin+(v-y)*cos);
            if(marks.Count>=32 || !open(px,py))return;
            int start=tell+delay+delay*(partner%3)/10;
            marks.Add(new(px,py,radius,start,start+length));
            finish=Math.Max(finish,start+length);
        }
        // Local coordinates relative to the line of sight.
        void At(double along,double side,int delay,int radius=11,int length=12)=>
            Add(x+along*dx-side*dy,y+along*dy+side*dx,delay,radius,length);
        if(pace.Step==0)
        {
            // One fixed target. Moving out of this circle always clears it.
            At(0,0,0,13);
            return finish;
        }
        switch(shape)
        {
            case Rite.Fault:
                for(int i=-depth;i<=depth;i++)At(19*i,sign*5*Math.Sin(i*1.7),4*(i+depth),13,18);
                break;
            case Rite.Bloom:
                At(0,0,0,15,19);
                for(int i=0;i<depth+3;i++)
                {
                    double t=2*Math.PI*i/(depth+3)+.5*turn;
                    At(39*Math.Cos(t),39*Math.Sin(t),17+i*2,12,22);
                }
                break;
            case Rite.Torrent:
                for(int row=0;row<rows;row++)
                for(int i=-depth;i<=depth;i++)
                    if(i!=sign*(1-row*2))At(row*39,i*20,row*21+2*Math.Abs(i),12,16);
                break;
            case Rite.Halo:
                // An expanding ring with a deliberate escape sector.
                for(int j=0;j<rows;j++)for(int i=-Math.Min(3,depth+1);i<=Math.Min(3,depth+1);i++)
                {
                    double t=i*Math.PI/4;
                    At((26+j*25)*Math.Cos(t),(26+j*25)*Math.Sin(t),j*21,11+j*2);
                }
                break;
            case Rite.Pincer:
                for(int i=depth;i>=0;i--)
                {
                    At(0,20*i,(depth-i)*8,13,15);
                    if(i!=0)At(0,-20*i,(depth-i)*8,13,15);
                }
                break;
            case Rite.Fork:
                for(int i=-depth;i<=depth;i++)
                {
                    At(i*18,i<=0?i%2*6:i*11,(i+depth)*3,12);
                    if(i>0)At(i*18,-i*11,(i+depth)*3,12);
                }
                break;
            case Rite.Vortex:
                for(int i=0;i<=3*depth;i++)
                {
                    double t=i*.66*sign,r=(3*depth-i)*4;
                    At(r*Math.Cos(t),r*Math.Sin(t),i*4,12,16);
                }
                break;
            case Rite.Cinders:
                for(int i=0;i<depth+3;i++)
                {
                    double t=i*2.4*sign;
                    At(9*i*Math.Cos(t),9*i*Math.Sin(t),i*8,14,19);
                }
                break;
            case Rite.Lattice:
                for(int i=-depth;i<=depth;i++)
                {
                    Add(x+i*18,y,0);
                    if(pace.Step>1)Add(x,y+i*18,20);
                }
                break;
            case Rite.Echo:
                At(0,0,0,18);if(pace.Step>1)At(0,0,39,21);
                for(int i=1;i<=depth;i++){At(-16*i,16*i,i*5);At(16*i,-16*i,i*5);}
                break;
            case Rite.Scythe:
                for(int i=-depth;i<=depth;i++)At(-42+42*Math.Cos(.34*i),sign*42*Math.Sin(.34*i),6*(depth+i),12,17);
                break;
            default:
                int width=pace.Step>1?1:0;
                for(int i=-depth;i<=depth;i++)for(int j=-width;j<=width;j++)
                    Add(x+j*24,y+i*20,(depth+i)*6+Math.Abs(j)*3,11,10);
                break;
        }
        return finish;
    }
}
