using System;
using System.Collections.Generic;
using Triforge.Api;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;

internal static partial class FieldEncounters
{
    private sealed class CastCycle
    {
        internal Spell[] Deck;
        internal GuardianPacing Pace;
        internal int ToldPhase,ToldCounter;
        internal int Power,Peak,Counter,Delay=86,Warning,Phase=-1;
        internal double Direction;
        internal int X,Y,TargetX,TargetY;
        internal Spell Current;
        internal bool Native;
        internal string Name,WarningLabel,Health;
        internal int LastHp=-1,Trail,Flash;
        internal bool Champion;
        internal GuardianStyle Style;
        internal readonly List<Sigil> Marks=new(32);
        internal int Beat,End,Turn;
        internal bool NextRite=true;
        internal readonly List<Bolt> Bolts=new();
    }
    private sealed class Bolt
    {
        internal double X,Y,Vx,Vy;
        internal int Time,Life,Delay,Size;
        internal Spell Spell;
        internal bool Bounced;
    }
    private static void CancelCast(Mind m)
    {
        if(m.Cast is not {} c)return;
        c.Warning=0;c.Bolts.Clear();c.Marks.Clear();c.End=0;c.Delay=Math.Max(c.Delay,30);
    }
    private static void GiveCast(int k,DungeonPowers p,int tier,bool champion,bool native=false)
    {
        var c=Minds[k].Cast=new CastCycle{Power=champion?Math.Min(1,tier):tier,Champion=champion,
            Deck=p.Sequence(tier,_inside),Peak=Math.Max(1,(int)sprite_health[k]),Native=native,
            Name=p.Theme.Name.ToUpperInvariant().Replace("\'","")};
        if(_chamber.Regent is {} style)
        {
            c.Style=style;c.Name=style.Title(champion).ToUpperInvariant().Replace("’","");
            c.Deck=new DungeonPowers(style.Region,p.Seed).Sequence(tier,_inside);
            c.Delay=champion?60:48;
        }
        c.Pace=new(_roomDifficulty);
        c.Delay+=3*c.Pace.ExtraTell;
        if(TraceTraits)Trace($"guardian {_inside:X} {p.Theme.Name} hp {c.Peak} tier {c.Power} deck {string.Join("/",c.Deck)}");
    }
    internal static int PhaseFor(int hp,int max)=>hp*4<=max?2:hp*2<=max?1:0;
    internal static int ChoiceCount(int tier,int phase)=>Math.Min(2+tier,1+tier+phase);
    internal static int SpellDelay(int tier,int phase)=>Math.Max(62,137-15*tier-14*phase);
    private static void CastTick(int k,Mind m)
    {
        var c=m.Cast;
        int hp=sprite_health[k];
        c.Peak=Math.Max(c.Peak,hp);
        if(hp!=c.LastHp)
        {
            if(hp<c.LastHp)c.Flash=16;
            c.Trail=Math.Max(c.Trail,hp);c.LastHp=hp;c.Health=$"{hp}/{c.Peak}";
        }
        if(c.Flash>0)c.Flash--;else if(c.Trail>hp)c.Trail--;
        int phase=PhaseFor(sprite_health[k],c.Peak);
        if(phase!=c.Phase)
        {
            int prior=c.Phase;
            c.Phase=phase;
            // Crossing an HP threshold must not cut short the guard-break
            // window, change an advertised volley or stack two early attacks.
            if(prior>=0)
            {
                if(!c.Pace.Active)c.Delay=Math.Min(c.Delay,48);
                c.Counter=c.Pace.Choices(c.Power,phase)-1;
            }
            if(TraceTraits)Trace($"guardian {_inside:X} phase {phase} hp {sprite_health[k]}");
        }
        // Let the player learn the first item seal before adding any casts.
        // The native actor still moves, collides and takes damage as usual.
        if(c.Pace.Step==0 && MapEventRunner.Instance.ShieldedActor(_inside,k,sprite_type[k]))return;
        for(int i=c.Bolts.Count-1;i>=0;i--)
        {
            var b=c.Bolts[i];
            if(b.Delay>0){b.Delay--;continue;}
            if(++b.Time>b.Life){c.Bolts.RemoveAt(i);continue;}
            if(b.Spell!=Spell.Minefield)
            {
                if(b.Spell==Spell.Spiral)
                    (b.Vx,b.Vy)=(b.Vx*.9998-b.Vy*.02,b.Vy*.9998+b.Vx*.02);
                if(!RoomShot((int)(b.X+b.Vx),(int)(b.Y+b.Vy)))
                {
                    if(b.Spell!=Spell.Rebound || b.Bounced){c.Bolts.RemoveAt(i);continue;}
                    if(!RoomShot((int)(b.X+b.Vx),(int)b.Y))b.Vx*=-1;
                    else b.Vy*=-1;
                    b.Bounced=true;
                }
                b.X+=b.Vx;b.Y+=b.Vy;
            }
            else if(b.Time<38)continue;
            double dx=LX+8-b.X,dy=LY+8-b.Y;
            if(dx*dx+dy*dy<=(b.Size+5)*(b.Size+5))
            {
                Strike(k,c.Power>=2?6:4);
                c.Bolts.RemoveAt(i);
            }
        }
        if(c.End>0)
        {
            TickRite(k,c);
            return;
        }
        if(c.Warning>0)
        {
            if(--c.Warning!=0)return;
            Launch(c,c.Current,false);
            // In the late phases a delayed second pattern shares the original aim.
            // Skip an echo on champions and leave a gap to get out of its way.
            int told=c.Pace.Active?c.ToldPhase:c.Phase;
            int counter=c.Pace.Active?c.ToldCounter:c.Counter;
            if(!c.Champion && c.Pace.AllowEcho(told) && c.Power+told>=3 && counter%2==1)
            {
                var extra=c.Deck[counter%c.Deck.Length];
                if(extra==c.Current)extra=c.Deck[(counter+1)%c.Deck.Length];
                Launch(c,extra,true);
                if(TraceTraits)Trace($"echo {_inside:X} {extra}");
            }
            c.Delay=SpellDelay(c.Power,c.Phase)+(c.Champion?38:0)+2*c.Pace.ExtraTell;
            if(TraceTraits)Trace($"cast {_inside:X} {c.Current} phase {c.Phase} projectiles {c.Bolts.Count}");
            return;
        }
        if(c.Delay>0){c.Delay--;return;}
        int x=X(k)+8,y=Y(k)+8;
        if(!RoomShot(x,y) || !TracePath(x,y,LX+8,LY+8,false) || Max(x-LX-8,y-LY-8)>166)return;
        if(c.Pace.Step<4 && c.Bolts.Count!=0)return;
        if(c.Style!=null && (c.NextRite || c.Pace.Step==0))
        {
            BeginRite(c,x,y,LX+8,LY+8);
            return;
        }
        c.NextRite=true;
        c.ToldPhase=c.Phase;
        c.Current=c.Pace.Step<2?Spell.Fan:c.Deck[c.Counter++%c.Pace.Choices(c.Power,c.Phase)];
        c.ToldCounter=c.Counter;
        c.X=x;c.Y=y;c.TargetX=LX+8;c.TargetY=LY+8;
        c.Direction=Math.Atan2(c.TargetY-y,c.TargetX-x);
        c.Warning=43-c.Power*3+c.Pace.ExtraTell;
        c.WarningLabel=c.Pace.Step<2?"AIM":c.Current.ToString().ToUpperInvariant();
        if(TraceTraits)Trace($"tell {_inside:X} {c.Current} {c.Warning} at {x},{y}");
    }
    // Use the same bearings and mine centers for warning marks and impact.
    private static double Bearing(double angle,Spell which,int i,int n)=>angle+(which switch {
        Spell.Fan or Spell.Rebound=>(i-(n-1)*.5)*.34,
        Spell.Prism=>(i-1)*.55,_=>i*2*Math.PI/n});
    private static bool MineCenter(CastCycle c,int i,double vx,double vy,out int x,out int y)
    {
        x=c.TargetX+(i==0?0:(int)(vx*43));y=c.TargetY+(i==0?0:(int)(vy*43));
        return OnFloor(x,y) && TracePath(c.X,c.Y,x,y,false);
    }
    private static void Launch(CastCycle c,Spell which,bool echo)
    {
        double angle=c.Direction+(echo?.48:0);
        int n=c.Pace.Rays(which,c.Power,c.Pace.Active?c.ToldPhase:c.Phase);
        int delay=echo?24:0;
        for(int i=0;i<n && c.Bolts.Count<32;i++)
        {
            double a=Bearing(angle,which,i,n);
            double vx=Math.Cos(a),vy=Math.Sin(a);
            if(which==Spell.Minefield)
            {
                if(MineCenter(c,i,vx,vy,out int x,out int y))
                    c.Bolts.Add(new Bolt{X=x,Y=y,Size=14,Spell=which,Delay=delay+i*7,Life=49});
                continue;
            }
            double speed=(which==Spell.Prism?2.9:1.6)+c.Power*.12;
            int train=c.Pace.Train(which);
            for(int j=0;j<train && c.Bolts.Count<32;j++)
                c.Bolts.Add(new Bolt{X=c.X,Y=c.Y,Vx=vx*speed,Vy=vy*speed,Size=3,Spell=which,
                    Delay=delay+j*6+(which==Spell.Spiral?i*4:0),Life=which==Spell.Rebound?112:86});
        }
    }

    private static void DrawGuardianMeter(uint[] pixels,int width,int height,int left)
    {
        if(!Inside)return;
        for(int k=0;k<16;k++)
        {
            if(Minds[k]?.Cast is not {Native:true,LastHp:>0} c || !LiveMind(k) || !SameLevel(k))continue;
            int y=LY-BG2VOFS_copy2>height-55?50:height-33;
            bool warning=c.Warning>0 || c.End>0;
            bool compact=warning && c.Name.Length+c.WarningLabel.Length>25;
            DrawMeter(pixels,width,height,left+128,y,compact?c.WarningLabel:c.Name,
                warning && !compact?c.WarningLabel:c.Health,c.LastHp,c.Peak,c.Trail,10,c.Flash);
            return;
        }
    }
    private static void PaintCast(CastCycle c,uint color,long frame,
        Action<int,int,uint,int> dot,Action<int,int,int,uint,int> ring)
    {
        const uint ink=0xff211731,lit=0xffffedc2;
        if(c.Warning>0)
        {
            ring(c.X,c.Y,6+c.Warning/2,color,26);
            ring(c.X,c.Y,4+c.Warning/4,lit,12);
            for(int j=0;j<1+c.Power;j++)
            {
                double a=frame*.10+j*Math.PI*2/(1+c.Power);
                dot(c.X+(int)(16*Math.Cos(a)),c.Y+(int)(12*Math.Sin(a)),lit,1);
            }
            // Short spokes for bursts leave the floor visible. The simple
            // aimed shot keeps its full line, including in older arenas.
            int rays=c.Pace.Active?c.Pace.Rays(c.Current,c.Power,c.ToldPhase):1;
            for(int i=0;i<rays;i++)
            {
                double a=c.Pace.Active?Bearing(c.Direction,c.Current,i,rays):c.Direction;
                double vx=Math.Cos(a),vy=Math.Sin(a);
                if(c.Current==Spell.Minefield)
                {
                    if(!c.Pace.Active)ring(c.TargetX,c.TargetY,16,color,28);
                    else if(MineCenter(c,i,vx,vy,out int x,out int y))ring(x,y,16,color,28);
                    continue;
                }
                for(int j=8;j<(rays==1?144:48);j+=6)
                {
                    int u=c.X+(int)(j*vx),v=c.Y+(int)(j*vy);
                    if(!RoomShot(u,v))break;
                    dot(u,v,c.Warning<10?lit:color,0);
                }
            }
        }
        foreach(var b in c.Bolts)
        {
            if(b.Delay>0){if(b.Delay<14)ring((int)b.X,(int)b.Y,b.Delay/2+3,color,9);continue;}
            int u=(int)b.X,v=(int)b.Y;
            if(b.Spell==Spell.Minefield)
            {
                ring(u,v,17,color,32);
                ring(u,v,b.Time<38?Math.Max(1,18-b.Time/2):16,lit,23);
                if(b.Time>=38){dot(u,v,color,12);dot(u,v,lit,7);}
                else dot(u,v,b.Time%9<4?lit:color,2);
                continue;
            }
            int tail=b.Spell==Spell.Prism?5:3;
            for(int j=1;j<=tail;j++)dot(u-(int)(b.Vx*j),v-(int)(b.Vy*j),color,j==1?2:1);
            if(b.Spell==Spell.Prism || b.Spell==Spell.Crossfire)
            {
                for(int j=-4;j<=4;j++){
                    int a=4-Math.Abs(j);
                    dot(u+j,v,ink,a);if(a>0)dot(u+j,v,color,a-1);
                }
                dot(u,v,lit,1);
            }
            else if(b.Spell==Spell.Rebound || b.Spell==Spell.Spiral)
            {
                double turn=frame*.25;
                for(int j=0;j<8;j++){
                    double a=turn+j*.48;
                    int px=u+(int)(Math.Cos(a)*3),py=v+(int)(Math.Sin(a)*3);
                    dot(px,py,ink,2);dot(px,py,j<6?color:lit,1);
                }
            }
            else
            {
                dot(u,v,ink,4);dot(u,v,color,3);dot(u,v,lit,1);
                if(b.Spell==Spell.Nova)ring(u,v,6,color,6);
            }
        }
    }
}
