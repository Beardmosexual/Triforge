using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;

namespace Triforge.Modding;

// Only the generator's stock idle templates get a walk. Keep routes and
// scripted movement owned by the author, and keep the event at its address.
internal static class VillageWalks
{
    internal sealed class Routine
    {
        // Relative pixel offsets, alternating x,y. Serializable with the
        // walker so a save state or a scroll can resume a half-finished step.
        public int[] Stops;
        public int Next, Trip, Seed, Rest;
        public bool Shop;
        public VillageTrip Day;
    }

    internal static bool Eligible(ScriptEvent e,EventPage p)
    {
        if(e.Villager==null || p.GameBehavior || p.FixedFacing || p.Stepping ||
            p.Priority!=EventPriority.Same || p.Trigger!=EventTrigger.Action || e.Encounter!=null)return false;
        if(e.Villager.Role=="Neighbor")
            return p.Move==EventMove.Route && p.Route is [var wait,"Face right" or "Face left","Wait 75","Face Link","Wait 100","Face down","Wait 120"]
                && wait=="Wait "+(60+e.Villager.Home%60);
        return p.Move==EventMove.Fixed && p.Route is not {Count:>0} &&
            e.Villager.Role is "Wayfarer" or "Shopkeeper" or "Resident" or "Woodworker" or "Steward" or "Caretaker";
    }

    // Straight excursions keep the way back as safe as the way out. An
    // occupied tile must leave an approach to the character and a way past.
    internal static Routine Plan(ScriptEvent e,Func<int,int,bool> floor,HashSet<(int X,int Y)> busy,int displayRow)
    {
        bool shop=e.Villager.Role=="Shopkeeper",inside=e.Map.StartsWith("room:");
        int distance=shop?1:inside?2:3;
        int seed=unchecked(e.Id*997+e.X*53+e.Y*659)&0x7fffffff;
        var stops=new List<int>();
        bool Free(int x,int y)=>!busy.Contains((x,y)) && floor(x,y);
        int mid=e.Villager.Role is "Steward" or "Caretaker"?16:8;
        bool Available(int x,int y)=>Free(x,y) && (!inside ||
            x>=3 && x<=mid*2-4 && x!=mid-1 && x!=mid && y>=4 && y<=(e.Villager.Role=="Steward"?28:12));
        foreach(var (dx,dy) in new[]{(-1,0),(1,0),(0,1),(0,-1)})
        {
            if(shop && dy!=0)continue;
            int reach=0;
            for(int d=1;d<=distance;d++)
            {
                int x=e.X+dx*d,y=e.Y+dy*d;
                if(!Available(x,y))break;
                // Never park in a one-tile corridor or the only approach to
                // an item. Prefer stepping along the counter.
                if(!Free(x-dy,y+dx) && !Free(x+dy,y-dx))break;
                reach=d;
            }
            if(reach>0){stops.Add(dx*reach*16);stops.Add(dy*reach*16);}
        }
        // Recessed counters have a wall to one side and the stair landing
        // on the other. Step back into the stall. If the back is walled
        // off, leave a full tile of floor between the clerk and the goods.
        if(stops.Count==0 && shop && Available(e.X,e.Y-1))
            stops.AddRange([0,-16]);
        if(stops.Count==0 && shop && e.Y+3<=displayRow && Available(e.X,e.Y+1) && Free(e.X,e.Y+2))
            stops.AddRange([0,16]);
        if(stops.Count==0 && inside && !shop)
            foreach(int dx in new[]{-1,1})
            {
                // A side alcove with no exit is safe to visit even if both
                // flanks are furniture. No through traffic can be cut off.
                int x=e.X+dx,y=e.Y;
                if(Available(x,y) && !floor(x+dx,y) && !floor(x,y-1) && !floor(x,y+1))
                    stops.AddRange([dx*16,0]);
            }
        if(stops.Count==0)
        {
            // In a recessed stall the entire walkable width may be a single
            // tile. Shift weight within its 3..12 foot box, never beyond it.
            stops.AddRange([-3,0,3,0]);
        }
        return new Routine{Stops=stops.ToArray(),Seed=seed,Next=seed%(stops.Count/2),Shop=shop,
            Rest=8+seed%25};
    }

    internal static void Start(EventActorType.State st,Routine walk)
    {
        st.Route=null;st.RouteDone=true;
        st.Walk=walk;st.Timer=walk.Rest;st.Facing=(int)Facing.Down;
    }

    internal static void Choose(EventActorType.State st,int x,int y,int linkX,int linkY)
    {
        var walk=st.Walk;
        if(walk.Day is {} trip && trip.Choose(st,x,y,VillageDay.Now))return;
        if(Math.Abs(linkX-x)<=24 && Math.Abs(linkY+8-y)<=24 &&
            (Math.Abs(linkX-x)<14 || Math.Abs(linkY+8-y)<14))
        {
            st.Facing=EventRoute.Toward(linkX-x,linkY+8-y);
            return;
        }
        if(--st.Timer>0)
        {
            if(Math.Abs(linkX-x)<35 && Math.Abs(linkY+8-y)<35)
                st.Facing=EventRoute.Toward(linkX-x,linkY+8-y);
            else if(walk.Shop)st.Facing=(int)Facing.Down;
            return;
        }
        int tx=st.HomeX,ty=st.HomeY;
        if(x==tx && y==ty)
        {
            int k=walk.Next*2;
            walk.Next=(walk.Next+1)%(walk.Stops.Length/2);
            tx+=walk.Stops[k];ty+=walk.Stops[k+1];
            walk.Trip++;
        }
        st.ToX=tx;st.ToY=ty;
        st.Fx=st.Fy=0;
        st.Walking=true;
    }

    internal static void Rest(EventActorType.State st,bool blocked)
    {
        var walk=st.Walk;
        st.Fx=st.Fy=0;st.Walking=false;
        if(walk.Day is {Travelling:true} trip){trip.Stop(st,blocked);return;}
        st.Timer=blocked?14:23+(walk.Seed%23+walk.Trip*13+(st.ToX==st.HomeX && st.ToY==st.HomeY?11:0))%32;
        if(walk.Shop)st.Facing=(int)Facing.Down;
    }
}

internal sealed partial class MapEventRunner
{
    // Protect event squares, the tiles the player arrives on, and the
    // customer side of each shop display. Index once per event book.
    private EventBook _walkBook;
    private readonly Dictionary<string,HashSet<(int X,int Y)>> _walkSpace=new();
    private readonly Dictionary<string,int> _displayRows=new();

    private HashSet<(int X,int Y)> VillageSpace(string map)
    {
        HashSet<(int X,int Y)> Space(string key)
        {
            if(!_walkSpace.TryGetValue(key,out var used))_walkSpace[key]=used=new();
            return used;
        }
        if(!ReferenceEquals(_walkBook,_book))
        {
            _walkBook=_book;_walkSpace.Clear();_displayRows.Clear();
            foreach(var e in _book.Events)
            {
                if(string.IsNullOrEmpty(e.Map))continue;
                var set=Space(e.Map);set.Add((e.X,e.Y));
                if(e.RoadGate is {Valid:true} gate)
                    for(int i=1;i<=gate.Gap;i++)set.Add((e.X-i*gate.DX,e.Y-i*gate.DY));
                foreach(var c in e.Pages.SelectMany(p=>p.Commands))
                {
                    if(c.Op=="displayware")
                    {
                        set.Add((e.X,e.Y+1));
                        _displayRows[e.Map]=Math.Min(e.Y,_displayRows.GetValueOrDefault(e.Map,e.Y));
                    }
                    if(c.Op!="transfer" || c.Arg(0) is not (2 or 3))continue;
                    string dest=c.Arg(0)==2?EventBook.MapKey(true,c.Arg(1)):EventBook.FieldKey(c.Arg(1));
                    Space(dest).Add((c.Arg(2),c.Arg(3)));
                }
            }
        }
        return Space(map);
    }

    private void SetVillageWalk(ScriptEvent e,EventPage p,EventActorType.State st)
    {
        if(!VillageWalks.Eligible(e,p))return;
        bool room=e.Map.StartsWith("room:");
        if(!room && !e.Map.StartsWith("map:"))return;
        int map=Convert.ToInt32(e.Map[(e.Map.IndexOf(':')+1)..],16);
        bool Floor(int x,int y)
        {
            if(!room)return x>=1 && y>=1 && ClearTile(map,x,y);
            return HouseholdFloor(x,y);
        }
        var busy=VillageSpace(e.Map);
        if(_day.Visits.TryGetValue(e.Map,out var visits))
        {
            busy=new(busy);
            foreach(var visitor in visits)busy.Add((visitor.X,visitor.Y));
        }
        VillageWalks.Start(st,VillageWalks.Plan(e,Floor,busy,_displayRows.GetValueOrDefault(e.Map)));
        if(_day.People.TryGetValue(e,out var shift))
        {
            if(room && _nightStops.Count!=0){busy=new(busy);busy.UnionWith(_nightStops);}
            var trip=st.Walk.Day=VillageTrip.For(e,shift,Floor,busy);
            if(room)_nightStops.Add((e.X+trip.Path[^2]/16,e.Y+trip.Path[^1]/16));
        }
    }
}
