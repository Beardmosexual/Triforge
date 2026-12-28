using System;
using static Triforge.ZeldaGame.Ram;
namespace Triforge.Modding;

internal static partial class FieldEncounters
{
    internal static void DrawVariants(uint[] pixels,int width,int height,int left,long frame)
    {
        if(!VariantsVisible)return;
        int ox=left-BG2HOFS_copy2,oy=-BG2VOFS_copy2;
        const uint ink=0xff201424,white=0xfffff3d3,ice=0xff79e3ff,fire=0xffff8137;
        void P(int x,int y,uint color)
        {
            x+=ox;y+=oy;if((uint)x<width && (uint)y<height)pixels[y*width+x]=color;
        }
        void Dot(int x,int y,uint color,int r=1)
        {
            for(int i=-r;i<=r;i++)for(int j=-r;j<=r;j++)if(i*i+j*j<=r*r)P(x+i,y+j,color);
        }
        void Line(int x,int y,int ex,int ey,uint c,int skip=1,int r=0)
        {
            int dx=ex-x,dy=ey-y,n=Math.Max(1,Max(dx,dy));
            for(int i=0;i<=n && i<300;i+=skip)Dot(x+dx*i/n,y+dy*i/n,c,r);
        }
        void Ring(int x,int y,int radius,uint color,int n=18)
        {
            for(int i=0;i<n;i++)
            {
                double a=i*Math.PI*2/n+frame*.045;
                P(x+(int)Math.Round(radius*Math.Cos(a)),y+(int)Math.Round(radius*.75*Math.Sin(a)),color);
            }
        }
        for(int k=0;k<16;k++)
        {
            if(!LiveMind(k) || !SameLevel(k))continue;
            var m=Minds[k];int x=X(k)+8,y=Y(k)+9;
            if(FieldTerrain.InPassage(k,x-8,y-9))continue;
            int cy=y-(sbyte)sprite_z[k];
            uint c=m.Traits.Color|0xff000000;var arm=Attack(m);
            if(m.Cast!=null)
            {
                if(m.Cast.Style is {} style)
                {
                    c=style.Light(m.Cast.Champion,Math.Max(0,m.Cast.Phase));
                    PaintRite(m.Cast,x,cy,c,frame,Dot);
                }
                PaintCast(m.Cast,c,frame,Dot,Ring);continue;
            }
            if(IsHidden(m))
            {
                // A short-lived smoke puff and a pair of eyes leave a clue during concealment.
                if(m.Hidden>43)Ring(x,cy+4,65-m.Hidden,0xb59780bf,14);
                if(m.Hidden<=16 || frame%42<8){P(x-2,cy-1,0xffe7b9ff);P(x+2,cy-1,0xffe7b9ff);}
                continue;
            }
            var ward=m.Traits.Ward;
            if(ward!=Ward.None)
            {
                int v=cy-15;
                uint w=ward==Ward.Fire?fire:ward==Ward.Ice?ice:white;
                Dot(x,v,ink,5);
                if(ward==Ward.Fire)
                {Dot(x,v+1,w,3);Line(x-1,v,x+1,v-4,w);Dot(x,v+2,white);}
                else if(ward==Ward.Ice)
                {Line(x,v-4,x,v+4,w);Line(x-3,v-2,x+3,v+2,w);Line(x-3,v+2,x+3,v-2,w);}
                else{Line(x-3,v+3,x+3,v-3,w);Line(x,v-3,x+3,v-3,w);Line(x+3,v,x+3,v-3,w);}
                if(m.Blocked>0)Ring(x,v,7+m.Blocked/9,w);
            }
            if(m.Traits.Hunt==Hunt.Blink && m.Blink<=23)Ring(x,cy,6+m.Blink/3,c);
            if(m.Wind>0)
            {
                int dist=arm switch {Arm.Dash=>78,Arm.Beam=>172,Arm.Hookshot=>107,_=>52};
                if(arm==Arm.ChargedStrike)Ring(x,y,38,0xc0ff7e5c,46);
                else for(int j=12;j<dist;j+=6)
                {
                    int u=x+(int)(j*m.AimX),v=y+(int)(j*m.AimY);
                    if(!ShotOpen(u,v))break;
                    P(u,v,m.Wind<8?white:0xb0ffa95a);
                }
                Ring(x,cy,6+m.Wind/3,m.Wind<8?white:c,21);
                for(int j=0;j<4;j++)P(x+10,cy-15+j,white);
                P(x+10,cy-9,c);
            }
            if(m.Flash>0)
            {
                Ring(x,cy,arm==Arm.ChargedStrike?38-m.Flash:22-m.Flash,c);
                if(m.OldX!=0)Ring(m.OldX+8,m.OldY+9,m.Flash,0xccc589ff);
            }
            if(m.Beam>0)
            {
                Line(x,y,m.BeamX,m.BeamY,0xa7fe4d88,1,2);
                Line(x,y,m.BeamX,m.BeamY,0xffff3869,1,1);
                Line(x,y,m.BeamX,m.BeamY,white);
            }
            if(m.Shot is not {} s)continue;
            int px=(int)s.X,py=(int)s.Y,vx=(int)Math.Round(7*s.Vx),vy=(int)Math.Round(7*s.Vy);
            if(s.Kind==Arm.Hookshot)
            {
                Line(x,y,px,py,ink,4,2);Line(x,y,px,py,0xff90a3ba,4,1);
                Dot(px,py,ink,4);Dot(px,py,white,3);Dot(px+vx/4,py+vy/4,ink,2);
            }
            else if(s.Kind==Arm.Bow)
            {
                Line(px-vx,py-vy,px+vx/2,py+vy/2,ink,1,1);
                Line(px-vx,py-vy,px+vx/2,py+vy/2,0xffffc063);
                Dot(px+vx/2,py+vy/2,white,2);
            }
            else if(s.Kind==Arm.Boomerang)
            {
                int u=(int)(Math.Cos(s.Age*.45)*6),v=(int)(Math.Sin(s.Age*.45)*6);
                Line(px+u,py+v,px,py,ink,1,2);Line(px,py,px-v,py+u,ink,1,2);
                Line(px+u,py+v,px,py,0xffffbd53,1,1);Line(px,py,px-v,py+u,white,1,1);
            }
            else
            {
                uint color=s.Kind==Arm.FireRod?fire:ice;
                Dot(px-vx,py-vy,color,1);Dot(px-vx/2,py-vy/2,color,2);
                Dot(px,py,ink,5);Dot(px,py,color,4);Dot(px,py,white,2);
                Ring(px,py,6,color,6);
            }
        }
        DrawGuardianMeter(pixels,width,height,left);
        if(_freeze>0)
        {
            Ring(LX+8,LY+6,11,ice,45);
            for(int i=-2;i<=2;i++)Line(LX+8+4*i,LY+14,LX+8+4*i,LY+8+Math.Abs(i)*2,ice,1,1);
        }
        if(_burn>0)for(int i=0;i<7;i++)
        {
            int t=(int)((i*5+frame/2)%16);
            Dot(LX+2+(i*7%15),LY+12-t,t<8?fire:white,t<8?2:1);
        }
        if(_warp>0)Ring(LX+8,LY+8,_warp/2+5,0xffef9aff);
        if(_pull>0 && LiveMind(_pullSlot))Line(LX+8,LY+9,X(_pullSlot)+8,Y(_pullSlot)+9,0xffb4d1dc,4,1);
    }
}
