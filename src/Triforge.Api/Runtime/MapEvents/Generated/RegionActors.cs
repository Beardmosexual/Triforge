using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;
using Camera = Triforge.ZeldaGame.ZeldaRtl;

namespace Triforge.Modding;

internal sealed partial class MapEventRunner
{
    // One record per authored event, even when its monster has left its home.
    // A distant actor never owns a native slot or runs an event interpreter.
    private sealed class BorderActor
    {
        internal ScriptEvent Site;
        internal EventPage Page;
        internal int Home, Map, X, Y, HP;
        internal EventActorType.State Pose;
        internal EncounterVisit Visit;
        internal Sprite Body;
        internal bool Pending, Suppress;
        internal Queue<(int X,int Y)> Trail;
        internal int To, OffsetX, OffsetY;
        internal Func<int,int,bool> Stand;
    }

    private readonly Dictionary<int,ScriptEvent[]> _borderEvents=new();
    private readonly Dictionary<string,int> _borderIds=new();
    private readonly Dictionary<ScriptEvent,BorderActor> _borderActors=new();
    private readonly HashSet<(int Map,int X,int Y)> _reserved=new();
    // Enter runs after this frame's native drawing. Cover exactly that
    // frame with the same pose until the new sprite's first update.
    private readonly List<BorderActor> _firstFrame=new();
    private static readonly FieldEncounter PlainEnemy=new();
    private readonly Dictionary<(int Map,int X,int Y),ScriptEvent> _borderGates=new();
    private string _enteringBorder;
    private int _here=-1;

    internal void IndexBorderActors(Dictionary<int,RegionAddress> addresses)
    {
        ClearBorderActors();
        _reserved.Clear();
        _borderEvents.Clear(); _borderIds.Clear(); _borderGates.Clear();
        foreach(int id in addresses.Keys)if(RegionScroll.Linked(id))_borderIds[EventBook.FieldKey(id)]=id;
        foreach(var group in _book.Events.Where(e=>e.Map!=null && _borderIds.ContainsKey(e.Map)).GroupBy(e=>e.Map))
        {
            int map=_borderIds[group.Key];
            _borderEvents[map]=group.Where(e=>e.Pages.Any(p=>p.Sprite is >=0 and <=0xf2)).ToArray();
            foreach(var e in group)
            {
                if(e.Pages.Any(p=>p.Sprite>=0 || p.Trigger==EventTrigger.Touch))_reserved.Add((map,e.X,e.Y));
                if(e.RoadGate is {Valid:true} gate)
                    for(int i=0;i<=gate.Gap;i++)_borderGates[(map,e.X-i*gate.DX,e.Y-i*gate.DY)]=e;
            }
        }
        ClearBorderPictures();
    }

    internal void ClearBorderActors()
    {
        foreach(var a in _borderActors.Values)
            if(a.Map!=a.Home && OwnsBody(a))a.Body.Remove();
        _firstFrame.Clear();
        _borderActors.Clear();
        _enteringBorder=null;
        _here=-1;
    }

    private void ArriveBorder(string map)
    {
        if(_enteringBorder!=map)ClearBorderActors(); // doors, teleports, plane changes, resets
        _enteringBorder=null;
        _here=_borderIds.GetValueOrDefault(map,-1);
        if(_here<0 || _borderActors.Count==0)return;
        var current=WorldBook.WorldOf(_here);
        foreach(var a in _borderActors.Values.ToArray())
        {
            if(a.Trail!=null && a.To!=_here)
            {
                // Turned around before the last follower reached its landing.
                // Rebase to whichever side its feet occupy, then resume there.
                var w=WorldBook.WorldOf(a.Map);
                if((uint)(a.X+8)>=w.PixelWidth(0) || (uint)(a.Y+12)>=w.PixelHeight(0))
                {
                    a.Map=a.To; a.X-=a.OffsetX; a.Y-=a.OffsetY;
                    w=WorldBook.WorldOf(a.Map);
                }
                a.X=Math.Clamp(a.X,0,w.PixelWidth(0)-16);
                a.Y=Math.Clamp(a.Y,0,w.PixelHeight(0)-16);
                a.Trail=null;
                a.Pose=Patrol(a.Visit,a.X,a.Y,a.Site.Id);
            }
            if(a.Map!=_here && !RegionScroll.Near(current,a.Map))
            {
                // A chase left behind out of sight ends. No copies left in a
                // third region when the player turns around two borders later.
                _borderActors.Remove(a.Site);
            }
        }
    }

    private static bool NativePerson(ScriptEvent e,EventPage p) =>
        e.Pages.Count==1 && e.Encounter==null && p is {GameBehavior:true,Sprite:>=0 and <=0xf2} &&
        p.Commands.Count==0 && Enum.IsDefined((NpcId)p.Sprite);

    private void ResumePerson(ScriptEvent e,EventPage p,ref int x,ref int y)
    {
        if(!NativePerson(e,p) || !_borderActors.Remove(e,out var a) || a.Page!=p)return;
        if(!FieldTerrain.BlocksFeet(a.X,a.Y)){x=a.X;y=a.Y;_firstFrame.Add(a);}
    }

    private FieldEncounter EncounterFor(ScriptEvent e,EventPage p)
    {
        if(e.Encounter!=null)return e.Encounter;
        // Simple enemy placements use a blank behavior page. Leave
        // scripted foes, dungeon bosses and special actors to their events.
        return p is {GameBehavior:true,Sprite:>=0,Trigger:EventTrigger.Action or EventTrigger.Call} &&
            _borderIds.ContainsKey(e.Map) && MobileType((SpriteId)p.Sprite) ? PlainEnemy : null;
    }

    private EventActorType.State WalkingState(ScriptEvent e,EventPage p,int x,int y)
    {
        var st=EventActorType.Create(p.Sprite,p,x,y);
        SetVillageWalk(e,p,st);
        return st;
    }

    private BorderActor Remember(ScriptEvent e,EventPage p,int id,EncounterVisit visit=null)
    {
        if(_borderActors.TryGetValue(e,out var a) && a.Page==p &&
            (visit==null || a.Visit==visit))return a;
        int x=e.X*16,y=e.Y*16;
        a=new BorderActor {Site=e,Page=p,Map=id,Home=id,X=x,Y=y,Visit=visit};
        if(p.GameBehavior && !NativePerson(e,p))
        {
            a.Visit??=new EncounterVisit(EncounterFor(e,p),p.Sprite,e);
            a.Pose=Patrol(a.Visit,x,y,e.Id);
        }
        else a.Pose=WalkingState(e,p,x,y);
        a.Stand=(u,v)=>CanStand(a,u,v);
        a.Pose.Walk?.Day?.Place(a.Pose,ref a.X,ref a.Y,VillageDay.Now,a.Stand);
        _borderActors[e]=a;
        return a;
    }

    private static EventActorType.State Patrol(EncounterVisit visit,int x,int y,int id) =>
        new(){Look=visit.Type,Move=(int)EventMove.Random,HomeX=x,HomeY=y,
            Speed=visit.Rule.Traits?.Build==Build.Slow?1:visit.Rule.Rank is 2 or 3 ||
                visit.Rule.Traits?.Build==Build.Speedy?3:2,Timer=1+(id&15),Step=id&31};

    private bool ClearTile(int map,int x,int y)
    {
        if(!OpenBorders.Floor(map,x,y) || FieldTerrain.PlantAt(WorldBook.WorldOf(map),x,y))return false;
        return !_borderGates.TryGetValue((map,x,y),out var e) || SelfSwitch(e.Map,e.Id,0);
    }

    private bool CanStand(BorderActor a,int x,int y)
    {
        if(x<0 || y<0 || !ClearTile(a.Map,(x+3)>>4,(y+9)>>4) || !ClearTile(a.Map,(x+12)>>4,(y+9)>>4) ||
            !ClearTile(a.Map,(x+3)>>4,(y+15)>>4) || !ClearTile(a.Map,(x+12)>>4,(y+15)>>4))return false;
        if(a.Visit?.Routine==true && FieldTerrain.Town(WorldBook.WorldOf(a.Map))?.Street((x+8)>>4,(y+12)>>4)==true)return false;
        if(a.Pose.Hidden || a.Pose.Priority!=(int)EventPriority.Same)return true;
        int tx=(x+8)>>4,ty=(y+12)>>4;
        if(a.Visit!=null && (tx!=a.Site.X || ty!=a.Site.Y) && _reserved.Contains((a.Map,tx,ty)))return false;
        foreach(var other in _borderActors.Values)
        {
            if(other==a || a.Map!=other.Map || other.Suppress || other.Visit?.Spent==true ||
                other.Pose.Hidden || other.Pose.Through || other.Pose.Priority!=(int)EventPriority.Same)continue;
            if(Math.Abs(x-other.X)<14 && Math.Abs(y-other.Y)<14)return false;
        }
        return true;
    }

    private Sprite ResumeWalker(ScriptEvent e,EventPage p,int x,int y)
    {
        if(_borderActors.TryGetValue(e,out var a) && a.Page==p && a.Visit==null)
        {
            var body=EventActorType.Put(p.Sprite,p,a.X,a.Y,a.Pose);
            if(body!=null){_firstFrame.Add(a);_borderActors.Remove(e);}
            return body;
        }
        _borderActors.Remove(e);
        var pose=WalkingState(e,p,x,y);
        if(pose.Walk?.Day is {} trip)
            trip.Place(pose,ref x,ref y,VillageDay.Now,(u,v)=>
                (Math.Abs(Game.Link.X-u)>=16 || Math.Abs(Game.Link.Y+8-v)>=16) &&
                !_live.Any(l=>l.Sprite is {IsAlive:true} other && Math.Abs(other.X-u)<16 && Math.Abs(other.Y-v)<16));
        return EventActorType.Put(p.Sprite,p,x,y,pose);
    }

    private EncounterVisit ResumeEncounter(ScriptEvent e,EventPage p) =>
        _borderActors.TryGetValue(e,out var a) && a.Page==p ? a.Visit : null;

    private static bool OwnsBody(BorderActor a) => a.Body is {Exists:true} body &&
        a.Visit!=null && (int)body.GameType==a.Visit.Type && FieldEncounters.Owns(body,a.Visit);

    private static int Distance(int x,int y,int u,int v) => Math.Max(Math.Abs(x-u),Math.Abs(y-v));

    // Invoked only after the travel rules approved a dry edge or an open
    // road, immediately before the old map's sprite table is recycled.
    internal void DepartBorder(ModWorld from,RegionScroll.Neighbor next,int x,int y,int endX,int endY)
    {
        if(_here<0 || WorldBook.WorldOf(_here)!=from)return;
        _enteringBorder=EventBook.FieldKey(next.Map.Id);
        foreach(var l in _live)
        {
            if(l.Page is not {Sprite:>=0 and <=0xf2} p || l.Erased)continue;
            if(l.Visit!=null)
            {
                if(l.Visit.Routine && FieldTerrain.Town(from)?.Quiet(l.Event.X,l.Event.Y)==true)continue;
                var a=Remember(l.Event,p,_here,l.Visit);
                if(a.Map==_here)a.Body=l.Sprite;
            }
            else if(NativePerson(l.Event,p) && l.Sprite is {IsAlive:true} native)
            {
                var a=Remember(l.Event,p,_here);
                a.X=native.X; a.Y=native.Y;
                a.Pose.Facing=(int)native.Facing;
            }
            else if(!p.GameBehavior && l.Sprite is {IsAlive:true} s && s.ModType==EventActorType.Instance)
            {
                var a=Remember(l.Event,p,_here);
                a.Pose=s.Data<EventActorType.State>();
                a.X=s.X; a.Y=s.Y;
            }
        }
        int following=0;
        foreach(var a in _borderActors.Values.Where(a=>a.Map==_here && a.Visit!=null)
                     .OrderBy(a=>a.Body is {Exists:true} s?Distance(s.X,s.Y,x,y+8):int.MaxValue))
        {
            var visit=a.Visit;
            bool owns=OwnsBody(a);
            var s=a.Body;
            a.Body=null;
            if(!owns)continue;
            if(s.State is >=SpriteState.Falling and <=SpriteState.Burning || s.Health<=0)
            {
                visit.Defeat();
                a.Pending=false;
                continue;
            }
            if(s.State is not (SpriteState.Active or SpriteState.Stunned) || s is Enemy ally && Relics.Ally(ally))
            {a.Suppress=true;continue;}
            a.HP=s.Health;
            a.X=s.X; a.Y=s.Y;
            a.Pose=Patrol(visit,a.X,a.Y,a.Site.Id);
            a.Pose.Facing=(int)s.Facing;
            a.Pending=true;
            // A named hunt defends its story site. Its one-time reward lives
            // on this field, so it must never die across a region boundary.
            if(visit.Rule.DefeatSwitch>0 || s.State!=SpriteState.Active || visit.Spent || !Mobile(visit) ||
                following>=3 || Distance(a.X,a.Y,x,y+8)>112)continue;
            if(TraceExit(a,from,next,x,y,endX,endY))following++;
        }
    }

    private static bool Mobile(EncounterVisit visit) => MobileType((SpriteId)visit.Type);
    private static bool MobileType(SpriteId type) => type is
        SpriteId.Octorok or SpriteId.OctorokFourWay or SpriteId.Snapdragon or SpriteId.Buzzblob or
        SpriteId.Raven or SpriteId.Moblin or SpriteId.Pikit or SpriteId.Crab or SpriteId.Tektite or
        SpriteId.Vulture or SpriteId.MiniMoldorm or SpriteId.Lynel or SpriteId.Leever or SpriteId.Geldman or
        SpriteId.Poe or SpriteId.Hinox or SpriteId.Gibdo or SpriteId.Stalfos or SpriteId.BlueBari or
        SpriteId.RedBari or SpriteId.Blob or SpriteId.GreenSwordSoldier or SpriteId.BlueSwordSoldier or
        SpriteId.GreenSpearSoldier;

    private static readonly (int X,int Y)[] BorderDirections=[(1,0),(-1,0),(0,1),(0,-1)];

    private bool TraceExit(BorderActor a,ModWorld from,RegionScroll.Neighbor next,int x,int y,int endX,int endY)
    {
        int width=from.PixelWidth(0)/16,height=from.PixelHeight(0)/16;
        int dx=Math.Sign(next.X),dy=Math.Sign(next.Y);
        var start=((a.X+8)>>4,(a.Y+12)>>4);
        var exit=(Math.Clamp((x+8)>>4,0,width-1),Math.Clamp((y+16)>>4,0,height-1));
        var goal=(((endX+8)>>4)+next.X/16,((endY+16)>>4)+next.Y/16);
        // Roads may walk several tiles past a gate. Use exactly that lane;
        // never follow a straight line through a mountain or a closed gate.
        if(dx!=0)exit.Item2=goal.Item2;else exit.Item1=goal.Item1;
        int length=(goal.Item1-exit.Item1)*dx+(goal.Item2-exit.Item2)*dy;
        bool ClearLane(int id,int u,int v)=>ClearTile(id,u,v) && (!a.Visit.Routine ||
            FieldTerrain.Town(WorldBook.WorldOf(id))?.Street(u,v)!=true);
        if(length is <=0 or >18 || !ClearLane(a.Map,start.Item1,start.Item2))return false;
        var queue=new Queue<(int,int)>();
        var prev=new Dictionary<(int,int),(int,int)>{{start,start}};
        queue.Enqueue(start);
        while(queue.Count>0 && !prev.ContainsKey(exit))
        {
            var cell=queue.Dequeue();
            foreach(var (u,v) in BorderDirections)
            {
                var t=(cell.Item1+u,cell.Item2+v);
                if(prev.ContainsKey(t) || Distance(t.Item1,t.Item2,exit.Item1,exit.Item2)>8 ||
                    !ClearLane(a.Map,t.Item1,t.Item2))continue;
                prev[t]=cell;
                queue.Enqueue(t);
            }
        }
        if(!prev.ContainsKey(exit))return false;
        var route=new List<(int,int)>();
        for(var t=exit;;t=prev[t])
        {
            route.Add((t.Item1*16,t.Item2*16));
            if(t==start)break;
        }
        if(route.Count>13)return false;
        route.Reverse();
        for(int i=1;i<=length;i++)
        {
            int u=exit.Item1+i*dx,v=exit.Item2+i*dy;
            bool inside=(uint)u<width && (uint)v<height;
            if(!(inside?ClearLane(a.Map,u,v):ClearLane(next.Map.Id,u-next.X/16,v-next.Y/16)))return false;
            route.Add((u*16,v*16));
        }
        a.Trail=new(route);
        a.OffsetX=next.X; a.OffsetY=next.Y; a.To=next.Map.Id;
        return true;
    }

    // The home interpreter still owns the event even when the actor moved
    // away. Never let the spawn timer create a second copy behind the player.
    private bool BorderEncounter(Live l)
    {
        if(!_borderActors.TryGetValue(l.Event,out var a) || a.Visit!=l.Visit)return false;
        if(a.Suppress || a.Map!=_here)return true;
        if(!a.Pending || a.Visit.Spent)
        {
            _borderActors.Remove(a.Site);
            return false;
        }
        if(l.Sprite==null)l.Sprite=Materialize(a);
        if(l.Sprite!=null)_borderActors.Remove(a.Site);
        return true;
    }

    private Sprite Materialize(BorderActor a)
    {
        if(a.Visit.Spent || a.Trail!=null || !InView(a.X,a.Y,32) || ActivePage(a.Site)!=a.Page ||
            Distance(a.X,a.Y,Game.Link.X,Game.Link.Y+8)<26 ||
            FieldTerrain.BlocksFeet(a.X,a.Y) || BlocksRoad(a.X+8,a.Y+12) ||
            !FieldEncounters.RoomAt(a.X,a.Y))return null;
        if(_live.Any(l=>l.Sprite is {IsAlive:true} body && body.ModType==EventActorType.Instance &&
            Distance(a.X,a.Y,body.X,body.Y)<14))return null;
        try
        {
            int hp=a.HP;
            var visit=a.Visit;
            var sprite=Game.Sprites[(SpriteId)visit.Type].SpawnAt(a.X,a.Y,s=>{
                FieldEncounters.Prepare(s,visit);
                if(hp>0)s.Health=Math.Min(s.Health,hp);
            },register:false);
            if(sprite!=null)
            {
                a.Pending=false;
                _firstFrame.Add(a);
            }
            return sprite;
        }
        catch(Exception ex)
        {
            a.Suppress=true;
            Game.Log.Write("Borders",$"Skipped {a.Site.Name}: {ex.Message}");
            return null;
        }
    }

    private static bool InView(int x,int y,int margin)
    {
        if(Camera.RegionView is not {} c)return false;
        int dx=x-c.X,dy=y-c.Y;
        return dx>=-margin-Triforge.ZeldaGame.ViewReach.Left && dx<=256+margin+Triforge.ZeldaGame.ViewReach.Right &&
            dy>=-margin-Triforge.ZeldaGame.ViewReach.Top && dy<=224+margin+Triforge.ZeldaGame.ViewReach.Bottom;
    }

    private void AdvanceTrail(BorderActor a)
    {
        var p=a.Pose;
        p.Step++;
        while(a.Trail.TryPeek(out var t))
        {
            int dx=t.X-a.X,dy=t.Y-a.Y;
            if(dx==0 && dy==0){a.Trail.Dequeue();continue;}
            p.Walking=true; p.Facing=EventRoute.Toward(dx,dy);
            // At ordinary walking pace the last follower should still be
            // visible when it reaches the landing. Faster builds gain ground.
            int step=p.Speed==3?2:p.Speed==1?1:1+(p.Step&1);
            int x=a.X+Math.Clamp(dx,-step,step),y=a.Y+Math.Clamp(dy,-step,step);
            int u=x-a.OffsetX,v=y-a.OffsetY;
            if(Distance(u,v,Game.Link.X,Game.Link.Y+8)<22)return;
            // The full route has already been checked on both maps. Check
            // live obstacles too as soon as the whole footprint is across.
            var field=WorldBook.WorldOf(_here);
            if(u>=0 && v>=0 && u+16<=field.PixelWidth(0) && v+16<=field.PixelHeight(0) &&
                (FieldTerrain.BlocksFeet(u,v) || BlocksRoad(u+8,v+12)))return;
            foreach(var l in _live)
                if(l.Sprite is {IsAlive:true} s && s.ModType==EventActorType.Instance && Distance(u,v,s.X,s.Y)<14)return;
            foreach(var b in _borderActors.Values)
                if(b!=a && (b.Map==_here && b.Body is {Exists:true} body && Distance(u,v,body.X,body.Y)<16 ||
                    b.Map==_here && b.Pending && b.Visit is {Spent:false} && Distance(u,v,b.X,b.Y)<16 ||
                    b.Map==a.Map && b.Trail!=null && Distance(x,y,b.X,b.Y)<14 &&
                    Distance(x,y,b.X,b.Y)<Distance(a.X,a.Y,b.X,b.Y)))return;
            a.X=x; a.Y=y;
            return;
        }
        a.Map=a.To; a.X-=a.OffsetX; a.Y-=a.OffsetY;
        a.Trail=null;
        a.Pose=Patrol(a.Visit,a.X,a.Y,a.Site.Id);
        a.Pose.Facing=p.Facing;
    }

    private void StageNeighbors(RegionScroll.Neighbor n)
    {
        if(!_borderEvents.TryGetValue(n.Map.Id,out var events))return;
        foreach(var e in events)
        {
            if(!InView(n.X+e.X*16,n.Y+e.Y*16,88))continue;
            var p=ActivePage(e);
            if(p is not {Sprite:>=0 and <=0xf2} || p.GameBehavior && !NativePerson(e,p) &&
                (p.Commands.Count!=0 || e.Pages.Count!=1 || EncounterFor(e,p)==null))continue;
            if(FieldTerrain.Town(n.World)?.Quiet(e.X,e.Y)==true && SettlementSpace.Routine(e))continue;
            var a=Remember(e,p,n.Map.Id);
            if(a.Visit is {Spent:false,HasSpawned:false})a.Pending=true;
        }
    }

    private static bool Offset(List<RegionScroll.Neighbor> view,int id,out int dx,out int dy)
    {
        foreach(var n in view)
            if(n.Map.Id==id){dx=n.X;dy=n.Y;return true;}
        dx=dy=0;
        return false;
    }

    private void TrackFollower(BorderActor a,bool run)
    {
        if(a.Body!=null)
        {
            if(a.Body.Exists)
            {
                if(a.Body.State is >=SpriteState.Falling and <=SpriteState.Burning && OwnsBody(a))
                    a.Visit.Defeat();
                return;
            }
            a.Body=null;
            // Normal off-screen despawn or defeat. Future respawns belong
            // to the original spawner, never the field it followed us into.
            a.Map=a.Home; a.Pending=false; a.HP=0;
            a.X=a.Site.X*16; a.Y=a.Site.Y*16;
            a.Pose=Patrol(a.Visit,a.X,a.Y,a.Site.Id);
            return;
        }
        if(run && a.Pending && !RegionScroll.Walking)a.Body=Materialize(a);
    }

    internal void BorderFrame()
    {
        if(_here<0 || !Active || RegionScroll.Visible is not {} view || Camera.RegionView is not {} c ||
            WorldBook.WorldOf(_here)!=ModWorldRegistry.Instance.Current){_firstFrame.Clear();return;}
        bool run=Game.World.IsPlaying && Game.Memory.main_module_index==9 &&
            Game.Memory.submodule_index==0 && !Holding;
        foreach(var n in view)
        {
            if(n.X-c.X>560 || n.Y-c.Y>416 || n.X+n.Map.Width*16-c.X< -304 ||
                n.Y+n.Map.Height*16-c.Y< -192)continue;
            StageNeighbors(n);
        }
        foreach(var a in _borderActors.Values)
        {
            if(a.Suppress || a.Page!=ActivePage(a.Site))continue;
            if(a.Trail!=null && run)AdvanceTrail(a);
            if(a.Map==_here)
            {
                if(a.Home!=_here)TrackFollower(a,run);
                if(a.Map==_here && a.Pending && a.Visit is {Spent:false} && InView(a.X,a.Y,32))
                    DrawBorderActor(a,a.X,a.Y);
                continue;
            }
            if(!Offset(view,a.Map,out int dx,out int dy))continue;
            if(a.Visit is {Spent:true} visit)
            {
                if(!run || !visit.Ready(Random.Shared))continue;
                a.HP=0; a.Pending=true;
                a.X=a.Site.X*16; a.Y=a.Site.Y*16;
                a.Pose=Patrol(visit,a.X,a.Y,a.Site.Id);
            }
            if(!InView(dx+a.X,dy+a.Y,64))continue;
            if(run && a.Trail==null)
            {
                if(a.Visit==null || Mobile(a.Visit))
                    EventActorType.MoveDistant(a.Pose,ref a.X,ref a.Y,c.X+120-dx,c.Y+104-dy,a.Stand);
                else a.Pose.Step++;
            }
            if(InView(dx+a.X,dy+a.Y,32))
            {
                if(a.Visit!=null)a.Pending=true;
                DrawBorderActor(a,dx+a.X,dy+a.Y);
            }
        }
        foreach(var a in _firstFrame)
            if(a.Map==_here && InView(a.X,a.Y,32) && a.Page==ActivePage(a.Site))
                DrawBorderActor(a,a.X,a.Y);
        _firstFrame.Clear();
    }
}
