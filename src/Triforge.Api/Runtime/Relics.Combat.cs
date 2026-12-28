using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;
using static Triforge.Modding.RelicKind;

namespace Triforge.Modding;

internal static partial class Relics
{
    private enum Flight { Dart, Pierce, Return, Mine, Shock, Orbit, Arc, Trail, Shard, Ally, Bounce }
    private sealed class Bolt
    {
        internal RelicRoll Gear;
        internal Flight Path;
        internal double X,Y,VX,VY;
        internal int Age,Life,Radius;
        internal readonly HashSet<Enemy> Hit=new();
        internal int CX=>(int)Math.Round(X);
        internal int CY=>(int)Math.Round(Y);
    }
    private sealed record Charm(Enemy Ally,RelicRoll Gear,int Until);
    private sealed record FollowUp(Enemy Target,int When,int Power);
    private static readonly List<Bolt> Bolts=new();
    private static readonly List<Charm> Friends=new();
    private static readonly List<FollowUp> Echoes=new();
    private static readonly List<Enemy> Targets=new();
    private static readonly Dictionary<Enemy,int> Bound=new();
    private static bool _ownedChanged;
    private static RelicRoll _shield;
    private static int _clock,_protection,_veil;
    private static int X=>Game.Link.X+8;
    private static int Y=>Game.Link.Y+14;
    private static int Sq(int x,int y)=>x*x+y*y;
    private static int Distance(Enemy e,int x,int y)=>Sq(e.X+8-x,e.Y+8-y);
    internal static bool Ally(Enemy e)=>Friends.Any(f=>f.Ally==e);
    private static bool Protected(Enemy e)=>e is Boss || FieldEncounters.Rank(e.Slot)>=4;
    private static bool Wall(int x,int y)=>x<0 || y<0 || Game.World.Tiles.BehaviorAt(x,y) is null or TileBehavior.Solid;
    private static bool Visible(Enemy e)=>e.IsAlive && e.State!=SpriteState.Carried && e.Floor==Game.Link.Floor &&
        e.ModType==null && e.Health>0 && !e.Invincible && FieldTerrain.SameRoute(-1,e.Slot) &&
        Math.Abs(e.X-Game.Link.X)<176 && Math.Abs(e.Y-Game.Link.Y)<150;
    private static bool ClearLine(int x,int y,int tx,int ty)
    {
        int steps=Math.Max(Math.Abs(tx-x),Math.Abs(ty-y))/5;
        for(int i=1;i<steps;i++)if(Wall(x+(tx-x)*i/steps,y+(ty-y)*i/steps))return false;
        return true;
    }

    internal static void Clear()
    {
        Bolts.Clear();Friends.Clear();Echoes.Clear();Bound.Clear();Targets.Clear();
        _shield=null;_ownedChanged=true;_protection=_veil=_clock=0;
        ResetGear();
    }
    private static void FindTargets()
    {
        Targets.Clear();
        foreach(var enemy in Game.Actors.Enemies)if(Visible(enemy) && !Ally(enemy))Targets.Add(enemy);
    }

    private static void Launch(RelicRoll r,Flight path,int x,int y,double dx,double dy,int life,int radius=9)
    {
        if(Bolts.Count<72)Bolts.Add(new(){Gear=r,Path=path,X=x,Y=y,VX=dx,VY=dy,
            Life=life,Radius=radius});
    }

    private static void Cast(RelicRoll r,ItemUse use)
    {
        int x=X,y=Y,dx=use.StepX,dy=use.StepY;
        var kind=r.Shape.Kind;
        Trace($"Cast {kind} {r.Rune} at {x},{y} facing {use.Facing}");
        // A focused cast is spent on the obstacle, with no free combat effects.
        if(MapEventRunner.Instance.RoadFocus(1+(int)kind,true))return;
        if(r.Rune==Rune.Guard){_shield=r;_protection=Math.Max(25,_protection);}
        void Fire(Flight path,double speed,double offset=0,int radius=9)
        {
            double vx=speed*(dx*Math.Cos(offset)-dy*Math.Sin(offset));
            double vy=speed*(dy*Math.Cos(offset)+dx*Math.Sin(offset));
            Launch(r,path,x,y,vx,vy,(int)(r.Range/speed),radius);
        }
        void Pulse(int radius)=>Launch(r,Flight.Shock,x,y,0,0,16,radius);
        void WardFor(int ticks){_shield=r;_protection=ticks;}
        Game.Sound.PlayEffect(kind switch {
            IceArrow or LightArrow=>SoundEffect.ArrowShoot,
            IceBoomerang or FrostRod=>SoundEffect.IceRod,EmberRod or Meteors=>SoundEffect.FireRod,
            StoneRod or Mallet or EarthRod=>SoundEffect.HammerPound,Chain=>SoundEffect.Hookshot,
            TameRod or Song or Flask=>SoundEffect.Chime,_=>SoundEffect.CaneMagic});
        switch(kind)
        {
            case IceArrow: Fire(Flight.Dart,5);break;
            case LightArrow: Fire(Flight.Pierce,6,0,11);break;
            case IceBoomerang: Fire(Flight.Return,4,0,11);break;
            case Chain: Fire(Flight.Dart,5);break;
            case Bomb: Launch(r,Flight.Mine,x,y,dx*2,dy*2,34,38);break;
            case Dust: Pulse(r.Range/2);break;
            case StoneRod: Fire(Flight.Dart,3,0,12);break;
            case WindRod: Fire(Flight.Pierce,3,0,21);break;
            case EarthRod: Fire(Flight.Pierce,2,0,15);break;
            case TameRod: Fire(Flight.Dart,4,0,12);break;
            case FrostRod: case EmberRod: case Blade: case Pearl:
                int spread=kind==Blade?2:1;
                for(int i=-spread;i<=spread;i++)Fire(Flight.Pierce,kind==Pearl?5:3,i*(kind==Blade?.32:.22));
                break;
            case Tempest: case Meteors: case Song:
                FindTargets();
                int n=0;
                foreach(var e in Targets.OrderBy(e=>Distance(e,x,y)))
                {
                    if(Distance(e,x,y)>r.Range*r.Range || !ClearLine(x,y,e.X+8,e.Y+8))continue;
                    if(kind==Song)
                    {
                        if(Protected(e))continue;
                        Befriend(e,r);break;
                    }
                    Launch(r,Flight.Arc,e.X+8,e.Y+8,0,0,7+4*n++,kind==Meteors?26:14);
                    if(n>=r.Power+1)break;
                }
                Pulse(21);
                break;
            case Wildroot: Pulse(r.Range);break;
            case Beacon: Pulse(r.Range*3/4);break;
            case Mallet: Launch(r,Flight.Shock,x+dx*13,y+dy*13,0,0,11,38);break;
            case Net: for(int i=-1;i<=1;i++)Launch(r,Flight.Pierce,x,y,dx*2+dy*i,dy*2-dx*i,16,13);break;
            case Book: Ring(r,x,y,8);break;
            case Flask: Game.Link.Heal(4+r.Power);Ring(r,x,y,4);break;
            case Orbit: case Mail:
                for(int i=0;i<3;i++)Launch(r,Flight.Orbit,x,y,i*2.094,0,kind==Mail?60:112,kind==Mail?19:31);
                break;
            case RelicKind.Ward: WardFor(150);Pulse(20);break;
            case Cape: _veil=125;Pulse(16);break;
            case Mirror: WardFor(65);Pulse(57);break;
            case Shield: WardFor(46);Pulse(37);break;
            case Gloves: Pulse(64);break;
            case Boots: Launch(r,Flight.Trail,x,y,0,0,98);break;
            case Fins: Fire(Flight.Pierce,2.5,0,25);break;
            case Pendant: WardFor(80);Pulse(35);break;
        }
    }

    private static void Ring(RelicRoll r,int x,int y,int count)
    {
        for(int i=0;i<count;i++)
        {
            double a=i*2*Math.PI/count;
            Launch(r,Flight.Shard,x,y,Math.Cos(a)*3,Math.Sin(a)*3,r.Range/4);
        }
    }

    private static void Befriend(Enemy e,RelicRoll r)
    {
        if(Protected(e) || Ally(e) || !e.IsActive)return;
        if(Friends.Count>=2)Friends.RemoveAt(0);
        Friends.Add(new(e,r,_clock+300+45*r.Power));
        e.LoseLink(3);
        Trace($"Charmed {e.GameType} slot {e.Slot}");
    }

    private static void FriendsFrame()
    {
        for(int i=Friends.Count-1;i>=0;i--)
        {
            var f=Friends[i];var a=f.Ally;
            if(!a.IsAlive || _clock>=f.Until || a.Floor!=Game.Link.Floor)
            {Friends.RemoveAt(i);continue;}
            a.LoseLink(3);
            DrawHeart(a.X+8,a.Y-6);
            if((_clock+a.Slot*7)%29!=0 || !a.IsActive)continue;
            int x=a.X+8,y=a.Y+8;
            var victim=Targets.Where(e=>Distance(e,x,y)<144*144 && ClearLine(x,y,e.X+8,e.Y+8))
                .MinBy(e=>Distance(e,x,y));
            if(victim==null)continue;
            double length=Math.Max(1,Math.Sqrt(Distance(victim,x,y)));
            Launch(f.Gear,Flight.Ally,x,y,(victim.X+8-x)*4/length,(victim.Y+8-y)*4/length,36,12);
            Trace($"Ally {a.GameType} fires at {victim.GameType}");
        }
    }

    private static bool Reflect(RelicRoll r,bool frontal=false)
    {
        bool reflected=false;
        int radius=_protection>0?32:21;
        foreach(var p in Game.Actors.Projectiles)
        {
            if(!p.IsActive || p.Floor!=Game.Link.Floor || !FieldTerrain.SameRoute(-1,p.Slot) ||
                p.GameType is not (SpriteId.Arrow or SpriteId.OctorokRock or SpriteId.Cannonball or
                    SpriteId.KodongoFire or SpriteId.HelmasaurFireball or SpriteId.MothulaBeam or SpriteId.BunnyBeam))continue;
            int x=p.X+8,y=p.Y+8,vx=p.VelocityX,vy=p.VelocityY;
            if(Sq(x-X,y-Y)>radius*radius || (x-X)*vx+(y-Y)*vy>=0 || Bolts.Count>=72)continue;
            if(frontal && (x-X)*Direction.StepX+(y-Y)*Direction.StepY<=0)continue;
            double speed=Math.Sqrt(Sq(vx,vy));
            Trace($"Reflected {p.GameType} at {x},{y}");
            p.Remove();
            Launch(r,Flight.Bounce,x,y,-vx*4/speed,-vy*4/speed,36,12);
            Game.Sound.PlayEffect(SoundEffect.KeyClink);
            reflected=true;
        }
        return reflected;
    }

    internal static void Frame(bool free)
    {
        if(Cache.Count==0 || !free || !Game.World.IsPlaying || !Game.Link.IsAlive)return;
        RefreshGear();
        _clock++;
        if(_protection>0)_protection--;
        if(_protection>0)Reflect(_shield);
        GearFrame();
        if(Bolts.Count+Friends.Count+Echoes.Count+Bound.Count+_veil+_protection==0)return;
        FindTargets();
        if(_protection>0)Circle(X,Y,22,_shield.Shape.Tint,10);
        if(_veil>0)
        {
            _veil--;
            foreach(var e in Targets)if(!Protected(e))e.LoseLink(3);
            Circle(X,Y,11,0xce87ef,6);
        }
        FriendsFrame();
        foreach(var pair in Bound.ToArray())
        {
            var e=pair.Key;
            if(!e.IsAlive || pair.Value<=_clock){Bound.Remove(e);continue;}
            e.LoseLink(3);
            e.VelocityX=e.VelocityY=0;
            Circle(e.X+8,e.Y+10,8,0xc7ac8c,7);
        }
        for(int i=Echoes.Count-1;i>=0;i--)
        {
            var echo=Echoes[i];
            if(_clock<echo.When)continue;
            Echoes.RemoveAt(i);
            if(Visible(echo.Target) && !Ally(echo.Target) && !Protected(echo.Target))echo.Target.Damage(echo.Power);
        }
        for(int i=Bolts.Count-1;i>=0;i--)if(!Step(Bolts[i]))Bolts.RemoveAt(i);
    }

    private static bool Step(Bolt b)
    {
        b.Age++;
        var r=b.Gear;
        bool burst=false;
        int radius=b.Radius;
        switch(b.Path)
        {
            case Flight.Trail:
                if(b.Age%8==1)Launch(r,Flight.Shock,X,Y,0,0,12,18);
                return b.Age<b.Life;
            case Flight.Shock:
                radius=4+radius*b.Age/b.Life;
                Circle(b.CX,b.CY,radius,r.Shape.Tint,16);break;
            case Flight.Orbit:
                double t=b.VX+b.Age*.12;
                b.X=X+b.Radius*Math.Cos(t);b.Y=Y+b.Radius*Math.Sin(t);
                if(b.Age%32==0)b.Hit.Clear();
                radius=11;break;
            case Flight.Mine:
                if(b.Age<15 && !Wall(b.CX+(int)b.VX,b.CY+(int)b.VY)){b.X+=b.VX;b.Y+=b.VY;}
                if(b.Age<b.Life){DrawMissile(b);return true;}
                burst=true;Ring(r,b.CX,b.CY,6);break;
            case Flight.Arc:
                if(b.Age<b.Life){DrawArc(b);return true;}
                burst=true;break;
            default:
                if(b.Path==Flight.Return && b.Age>b.Life)
                {
                    double distance=Math.Sqrt(Sq(b.CX-X,b.CY-Y));
                    if(distance<=7 || b.Age>b.Life+56)return false;
                    b.VX=(X-b.X)*5/distance;b.VY=(Y-b.Y)*5/distance;
                }
                else if(Wall((int)(b.X+b.VX),(int)(b.Y+b.VY)))
                {
                    if(b.Path!=Flight.Return)return false;
                    b.Age=b.Life;return true;
                }
                b.X+=b.VX;b.Y+=b.VY;break;
        }
        if(burst)Circle(b.CX,b.CY,radius,r.Shape.Tint,14);
        else if(b.Path!=Flight.Shock)DrawMissile(b);
        foreach(var e in Targets)
        {
            if(!e.IsAlive || Ally(e) || b.Hit.Contains(e) || Distance(e,b.CX,b.CY)>radius*radius ||
                !ClearLine(b.CX,b.CY,e.X+8,e.Y+8))continue;
            if(b.Path==Flight.Orbit && !ClearLine(X,Y,e.X+8,e.Y+8))continue;
            b.Hit.Add(e);
            Impact(b,e);
            if(b.Path is Flight.Dart or Flight.Ally or Flight.Bounce)return false;
        }
        return b.Age<b.Life || b.Path==Flight.Return;
    }

    private static void MoveAway(Enemy e,int pixels)
    {
        int dx=e.X+8-X,dy=e.Y+8-Y;
        int x=Math.Abs(dx)>=Math.Abs(dy)?Math.Sign(dx):0,y=x==0?Math.Sign(dy):0;
        for(int i=0;i<Math.Abs(pixels);i++)
        {
            int nx=e.X+x*Math.Sign(pixels),ny=e.Y+y*Math.Sign(pixels);
            if(nx<0 || ny<0 || Wall(nx+3,ny+5) || Wall(nx+13,ny+5) || Wall(nx+3,ny+14) || Wall(nx+13,ny+14))break;
            e.X=nx;e.Y=ny;
        }
    }
    private static void Impact(Bolt b,Enemy e)
    {
        var r=b.Gear;var kind=r.Shape.Kind;
        Trace($"Hit {e.GameType} with {kind} via {b.Path}");
        // Boss phases, scripted kills and invulnerable targets use the
        // game's damage rules. No charm, freeze or displacement for them.
        if(Protected(e)){e.Hurt(Weapon.Arrow);return;}
        if(kind==TameRod && b.Path!=Flight.Ally){Befriend(e,r);return;}
        if(kind==Song && b.Path!=Flight.Ally)return;
        bool frost=kind is IceArrow or IceBoomerang or FrostRod || r.Rune==Rune.Frost;
        bool root=kind is StoneRod or Wildroot or Net;
        if(frost || root || kind is Beacon or Dust)
        {
            if(frost)e.Hurt(Weapon.IceRod);
            if(e.IsActive)
            {
                if(root)Bound[e]=_clock+60+r.Power*16;
                e.LoseLink(60+r.Power*16);
                e.VelocityX=e.VelocityY=0;
                e.StunTimer=60+r.Power*16;
                e.State=SpriteState.Stunned;
                e.IsFrozen=frost;
            }
            if(!e.IsAlive)return;
        }
        int damage=kind is Dust or Beacon or Net or StoneRod or IceBoomerang?0:
            kind is LightArrow or Meteors or Mallet?r.Power+2:r.Power;
        if(kind is WindRod or Shield or Fins || r.Rune==Rune.Gust)MoveAway(e,16);
        if(kind is Chain or Gloves)MoveAway(e,-12);
        if(r.Rune==Rune.Echo)Echoes.Add(new(e,_clock+14,Math.Max(1,r.Power/2)));
        if(r.Rune==Rune.Surge)
        {
            var next=Targets.Where(o=>o!=e && o.IsAlive && !Ally(o) && !Protected(o) &&
                Distance(o,e.X+8,e.Y+8)<48*48 && ClearLine(e.X+8,e.Y+8,o.X+8,o.Y+8)).MinBy(o=>Distance(o,e.X+8,e.Y+8));
            next?.Damage(2);
        }
        if(r.Rune==Rune.Siphon && damage>0 && e.Health<=damage)Game.Link.Heal(2);
        if(damage>0){e.Damage(damage);if(e.IsActive)e.HitFlash=6;}
    }
}
