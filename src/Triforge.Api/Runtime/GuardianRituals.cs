using System;
using Triforge.Api;

namespace Triforge.Modding;

internal static partial class FieldEncounters
{
    internal static string CastCue(int slot)=>(uint)slot<16 && Minds[slot]?.Cast is {Style:not null} c &&
        (c.End>0 || c.Warning>0)?c.WarningLabel:null;
    private static void BeginRite(CastCycle c,int x,int y,int px,int py)
    {
        int phase=c.Pace.PatternPhase(c.Phase);
        var form=c.Style.Form(c.Champion,phase,c.Turn);
        c.Beat=0;
        c.End=GuardianRites.Plan(c.Marks,c.Style,x,y,px,py,phase,c.Champion,c.Turn++,RoomShot,c.Pace);
        c.WarningLabel=c.Pace.Step==0?"DODGE":
            (form==c.Style.Opening?c.Style.Signature:GuardianStyle.Cue(form)).ToUpperInvariant();
        c.NextRite=false;
        if(c.End==0)c.Delay=24;
    }
    private static void TickRite(int k,CastCycle c)
    {
        c.Beat++;
        foreach(var mark in c.Marks)
        {
            if(!mark.Hits(c.Beat,LX+8,LY+8))continue;
            if(Game.Link.Z is 0 or 255)Strike(k,c.Champion?4:c.Phase==2?6:4);
            break;
        }
        if(c.Beat<c.End)return;
        c.Marks.Clear();c.End=0;
        c.Delay=(c.Champion?84:64)-c.Pace.PatternPhase(c.Phase)*10+3*c.Pace.ExtraTell;
    }
    // A broken shield gives a safe counterattack. Clear pending floor damage
    // as well as missiles, without freezing native movement or changing HP.
    internal static void GuardBreak(int room)
    {
        if(!Inside || room!=_inside)return;
        foreach(var mind in Minds)
            if(mind?.Cast is {} c && (c.Style!=null || c.Pace.Active) && mind.Room==room)
            {
                CancelCast(mind);c.Delay=96+2*c.Pace.ExtraTell;
            }
    }

    private static void PaintRite(CastCycle c,int x,int y,uint color,long frame,Action<int,int,uint,int> dot)
    {
        const uint ink=0xff22162d,white=0xfffff4d8;
        // A jewel for a champion, a small crest for a guardian. The accent
        // orbits during the cast. Keep the sprite and hurt flash unobscured.
        int crown=y-(c.Native?23:16);
        int count=c.Champion?1:3;
        for(int i=0;i<count;i++)
        {
            int offset=c.Champion?0:(i-1)*6;
            int tx=x+offset,ty=crown+Math.Abs(offset)/2+(int)(Math.Sin(frame*.09+i)*2);
            dot(tx,ty,ink,3);dot(tx,ty,color,2);dot(tx,ty-1,white,1);
        }
        if(c.End==0)return;
        int preview=46+c.Pace.ExtraTell;
        foreach(var p in c.Marks)
        {
            int until=p.Start-c.Beat;
            if(until>preview || c.Beat>=p.End)continue;
            bool hot=p.Hot(c.Beat);
            int n=hot?32:16;
            uint fill=hot?white:until<10?0xffffcf84:color;
            for(int j=0;j<n;j++)
            {
                double a=j*2*Math.PI/n;
                int u=p.X+(int)Math.Round(p.Radius*Math.Cos(a)),v=p.Y+(int)Math.Round(p.Radius*Math.Sin(a));
                dot(u,v,ink,hot?2:1);dot(u,v,fill,hot?1:0);
            }
            if(!hot)
            {
                int w=Math.Max(1,until*p.Radius/preview);
                dot(p.X,p.Y,ink,2);dot(p.X,p.Y,fill,1);
                dot(p.X-w,p.Y,white,0);dot(p.X+w,p.Y,white,0);
            }
            else
            {
                dot(p.X,p.Y,color,p.Radius-2);
                int d=p.Radius/2;
                for(int j=-d;j<=d;j++){dot(p.X+j,p.Y,white,0);dot(p.X,p.Y+j,white,0);}
                dot(p.X,p.Y,white,2);
            }
        }
    }
}
