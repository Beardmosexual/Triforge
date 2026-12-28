using System;
using Triforge.Api;
using G=Triforge.ZeldaGame.Sprite;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;

internal static partial class FieldEncounters
{
    private static void Move(int k,Mind m,double dx,double dy,double speed)
    {
        m.Steer=true;
        double length=Math.Sqrt(dx*dx+dy*dy);
        if(length<.001 || speed<=0 || FieldTerrain.InPassage(k,X(k),Y(k))){m.Steer=false;return;}
        int factor=ModHost.Enemies.SpriteSlotSpeeds?[k]??0;
        if(factor>0 && m.Rush==0)speed*=factor*.01;
        m.StepX+=(int)Math.Round(256*speed*dx/length);
        m.StepY+=(int)Math.Round(256*speed*dy/length);
        int x=X(k),y=Y(k),sx=m.StepX/256,sy=m.StepY/256;
        m.StepX%=256;m.StepY%=256;
        bool Slide(int nx,int ny)=>Clear(nx,ny) && !FieldTerrain.InPassage(k,nx,ny);
        while(sx!=0 || sy!=0)
        {
            int u=Math.Sign(sx),v=Math.Sign(sy);
            if(u!=0 && Slide(x+u,y))x+=u;
            if(v!=0 && Slide(x,y+v))y+=v;
            sx-=u;sy-=v;
        }
        if(X(k)==x && Y(k)==y && speed>=1 && m.Rush==0 && m.Age%9==0)m.Strafe*=-1;
        G.Sprite_SetX(k,x);G.Sprite_SetY(k,y);
    }
    // Evaluate a bounded set of reachable escape points once per retreat.
    // Favor a trunk, wall or other obstacle on the player's side of the hiding place.
    private static void FindCover(int k,Mind m)
    {
        int x=X(k),y=Y(k),best=int.MinValue;
        m.CoverX=-2;
        double a=Math.Atan2(y-LY,x-LX);
        for(int i=-5;i<=5;i++)
        {
            double b=a+i*Math.PI/10;
            for(int r=60;r>=30;r-=15)
            {
                int u=x+(int)Math.Round(Math.Cos(b)*r),v=y+(int)Math.Round(Math.Sin(b)*r);
                int dist=Max(LX-u,LY-v);
                if(dist<44 || dist>146 || !Landing(k,u,v) || !TracePath(x,y,u,v,true))continue;
                bool Screen(int sx,int sy)=>!ShotOpen(sx+8,sy+12) ||
                    !Inside && ModWorldRegistry.Instance.Current!=null && FieldTerrain.BlocksFeet(sx,sy);
                int cover=Screen(u+Math.Sign(LX-u)*13,v+Math.Sign(LY-v)*13)?2:
                    Screen(u+15,v) || Screen(u-15,v) || Screen(u,v+15) || Screen(u,v-15)?1:0;
                if(cover==0)continue;
                int score=cover*65-Math.Abs(dist-78)-Math.Abs(i-2*m.Strafe)*3;
                if(score>best){m.CoverX=u;m.CoverY=v;best=score;}
            }
        }
        if(TraceTraits && m.CoverX>=0)Trace($"cover {k} chosen {m.CoverX},{m.CoverY}");
    }

    private static void Tick(int k,Mind m,int mx,int my)
    {
        var t=m.Traits;int dx=LX-X(k),dy=LY-Y(k),dist=Max(dx,dy);
        m.Age++;
        if(TraceTraits && m.Age%60==12)Trace($"step {k} at {X(k)},{Y(k)} target {LX},{LY} attr {(int?)Game.World.Tiles.BehaviorAt(X(k)+8,Y(k)+12)} clear {Clear(X(k),Y(k))} phase {m.Hidden}/{m.Flee}");
        if(m.Blocked>0)m.Blocked--;
        if(m.Flash>0 && --m.Flash==0)m.OldX=m.OldY=0;
        if(m.Beam>0)m.Beam--;
        if(m.Shot!=null)Fly(k,m);
        if(sprite_hit_timer[k]!=0 || sprite_F[k]!=0){m.Rush=m.Wind=0;m.Wait=Math.Max(17,m.Wait);return;}
        if(m.Rush>0)
        {
            Move(k,m,m.AimX,m.AimY,3.4);
            if(Max(LX-X(k),LY-Y(k))<=14)Strike(k,8);
            if(--m.Rush==0 && t.Hunt==Hunt.Ambush){m.Flee=44;m.CoverX=-1;}
            return;
        }
        if(m.Wind>0)
        {
            m.Steer=true;
            if(--m.Wind==0)Fire(k,m);
            return;
        }
        if(m.Wait>0)m.Wait--;
        if(t.Hunt==Hunt.Ambush && m.Flee>0)
        {
            if(m.CoverX==-1)FindCover(k,m);
            if(m.CoverX>=0)
            {
                int u=m.CoverX-X(k),v=m.CoverY-Y(k);
                if(Max(u,v)<=3){m.Steer=true;m.Flee=1;}
                else Move(k,m,u,v,1.85);
            }
            else Move(k,m,-dx-m.Strafe*dy*.55,-dy+m.Strafe*dx*.55,1.85);
            if(--m.Flee==0){if(TraceTraits && m.CoverX>=0)Trace($"hide {k} at {X(k)},{Y(k)}");m.Hidden=58;m.Wait=49;m.Strafe*=-1;}
            return;
        }
        if(m.Hidden>0)
        {
            m.Steer=true;
            if(--m.Hidden==0 || dist<27){m.Hidden=0;m.Wait=Math.Max(m.Wait,18);}
            return;
        }
        if(t.Hunt==Hunt.Blink && dist<160 && --m.Blink<=0)
        {m.Blink=148;Shift(k,false);return;}
        Arm skill=Attack(m);
        int reach=skill switch{Arm.Dash=>92,Arm.ChargedStrike=>36,Arm.Hookshot=>108,_=>148};
        if(skill!=Arm.Native && m.Shot==null && m.Wait==0 && dist<=reach &&
            TracePath(X(k)+8,Y(k)+9,LX+8,LY+9,false))
        {
            double z=Math.Max(1,Math.Sqrt(dx*dx+dy*dy));
            m.AimX=dx/z;m.AimY=dy/z;
            if(dist==0)m.AimY=1;
            m.Wind=skill switch {Arm.Beam=>46,Arm.ChargedStrike=>36,Arm.Dash=>25,_=>22};
            m.Steer=true;
            if(TraceTraits)Trace($"wind {k} {skill} {m.Wind}");
            return;
        }
        switch(t.Hunt)
        {
            case Hunt.Follow:
                if(dist>61)Move(k,m,dx,dy,.95);
                else if(dist<43)Move(k,m,-dx,-dy,.78);
                else Move(k,m,-m.Strafe*dy,m.Strafe*dx,.55);
                break;
            case Hunt.Chase:if(dist>5)Move(k,m,dx,dy,1.15);break;
            case Hunt.Mirror:
                if(mx==0 && my==0)m.Steer=true;
                else Move(k,m,-mx,-my,Math.Sqrt(mx*mx+my*my));
                break;
            case Hunt.Ambush:
                if(dist>reach)
                    Move(k,m,dx-m.Strafe*dy*.64,dy+m.Strafe*dx*.64,1.13);
                else Move(k,m,-m.Strafe*dy,m.Strafe*dx,.7);
                break;
        }
    }

    private static Arm Attack(Mind m)=>m.Traits.Hunt==Hunt.Ambush && m.Traits.Arm==Arm.Native?Arm.Dash:m.Traits.Arm;
    private static void Fire(int k,Mind m)
    {
        var skill=Attack(m);int x=X(k)+8,y=Y(k)+9;
        if(TraceTraits)Trace($"fire {k} {skill} {x},{y}");
        m.Wait=skill switch{Arm.Beam=>146,Arm.Hookshot=>132,Arm.Dash=>88,Arm.ChargedStrike=>85,_=>100};
        switch(skill)
        {
            case Arm.Dash:m.Rush=23;break;
            case Arm.ChargedStrike:
                m.Flash=16;
                if(Max(LX+8-x,LY+9-y)<=38 && TracePath(x,y,LX+8,LY+9,false))Strike(k,12);
                break;
            case Arm.Beam:
                m.Beam=11;m.BeamX=x;m.BeamY=y;
                for(int i=0;i<=174;i+=2)
                {
                    int xx=x+(int)Math.Round(m.AimX*i),yy=y+(int)Math.Round(m.AimY*i);
                    if(!ShotOpen(xx,yy))break;
                    m.BeamX=xx;m.BeamY=yy;
                    if(Max(xx-LX-8,yy-LY-9)<=7)Strike(k,8);
                }
                break;
            default:
                m.Shot=new Shot{Kind=skill,X=x,Y=y,Vx=m.AimX,Vy=m.AimY};break;
        }
        if(m.Traits.Hunt==Hunt.Ambush && m.Rush==0){m.Flee=44;m.CoverX=-1;}
    }
    private static bool ShotOpen(int x,int y)=>Inside?RoomShot(x,y):ModWorldRegistry.Instance.Current is {} world &&
        x>=0 && y>=0 && x<world.PixelWidth(0) && y<world.PixelHeight(0) &&
        Game.World.Tiles.BehaviorAt(x,y)!=TileBehavior.Solid;
    private static void Fly(int k,Mind m)
    {
        var s=m.Shot;int x=X(k)+8,y=Y(k)+9;
        if(++s.Age>105){m.Shot=null;return;}
        bool returns=s.Kind is Arm.Boomerang or Arm.Hookshot;
        if(returns && (s.Age>29 || s.Hit))s.Returning=true;
        if(s.Returning)
        {
            double dx=x-s.X,dy=y-s.Y,r=Math.Sqrt(dx*dx+dy*dy);
            if(r<6){m.Shot=null;return;}
            s.Vx=dx/r;s.Vy=dy/r;
        }
        int speed=s.Returning?5:s.Kind switch {Arm.Hookshot=>4,Arm.Bow=>3,Arm.Boomerang=>3,_=>2};
        if(s.Kind==Arm.Boomerang && !s.Returning)
            (s.Vx,s.Vy)=(s.Vx*.9998-s.Vy*.02,s.Vy*.9998+s.Vx*.02);
        for(int i=0;i<speed;i++)
        {
            double nx=s.X+s.Vx,ny=s.Y+s.Vy;
            if(!ShotOpen((int)nx,(int)ny))
            {
                if(returns && !s.Returning)s.Returning=true;
                else m.Shot=null;
                return;
            }
            s.X=nx;s.Y=ny;
            if(!s.Hit && Max((int)s.X-LX-8,(int)s.Y-LY-9)<=7)
            {
                s.Hit=true;Strike(k,s.Kind==Arm.Bow?6:4);
                if(!returns)m.Shot=null;
                return;
            }
        }
    }
}
