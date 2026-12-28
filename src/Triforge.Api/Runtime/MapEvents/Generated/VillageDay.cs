using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;
using Cell=(int X,int Y);

namespace Triforge.Modding;

// A person always owns one saved event. Alternate addresses exist only in
// the runtime index. Dialogue, self switches, rescues and jobs use Source.
internal sealed class VillageDay
{
    internal const int Open=8*60,Close=18*60;
    internal static bool Trading(int minute)=>minute>=Open && minute<Close;
    internal static int Minute(double hour)=>(int)Math.Floor((hour%24+24)%24*60+1e-7)%1440;
    internal static int Now=>Minute(SceneryAudio.SceneHour);
    internal static bool ShelfChange(HashSet<ScriptEvent> stocked,ScriptEvent shelf,bool open,bool page,bool taking)
    {
        if(taking)return false;
        return open && page?stocked.Add(shelf):stocked.Remove(shelf);
    }
    internal sealed record Shift(int Wake,int Leave,int Return,int Sleep)
    {
        internal bool Away(int m)=>m>=Leave && m<Return;
        internal bool Asleep(int m)=>m<Wake || m>=Sleep;
        internal static Shift For(ScriptEvent e,bool goesOut)
        {
            int seed=unchecked(e.Id*997+e.Villager.Home*53)&0x7fffffff;
            var (wake,depart,back,bed)=e.Villager.Role switch {
                "Woodworker"=>(345,435,960,1240),
                "Shopkeeper"=>(375,0,0,1300),
                "Neighbor"=>(370,455,1090,1280),
                _=>(405,555,820,1290)};
            return new(wake+seed%31,goesOut?depart+seed%51:0,
                goesOut?back+seed%65:0,bed+seed%58);
        }
    }

    internal sealed record Assignment(ScriptEvent Source,ScriptEvent Street,ScriptEvent Inside,
        Shift Hours,Cell Porch,Cell Entry,Cell[] Beds,int[] Commute)
    {
        internal int Field {get;init;}
        internal readonly VillageShelter Shelter=new();
        internal readonly VillageWords Words=new();
        internal bool Present(ScriptEvent site,int m)=>Hours.Away(m)?site==Street:site==Inside;
    }
    internal readonly Dictionary<ScriptEvent,Assignment> People=new();
    internal readonly Dictionary<int,VillageShelter> ByPerson=new();
    internal readonly Dictionary<string,List<ScriptEvent>> Visits=new();
    internal readonly HashSet<ScriptEvent> Doors=new(),Shelves=new(),Keepers=new();
    internal readonly Dictionary<string,HashSet<Cell>> Reserved=new();
    internal HashSet<Cell> Space(string key)
    {
        if(!Reserved.TryGetValue(key,out var tiles))Reserved[key]=tiles=new();
        return tiles;
    }

    // The 4 x 5 bed is measured in 8-pixel room objects. Select a reachable
    // floor beside it later, once the game has drawn the room and its doors.
    internal static Cell[] Beds(RoomDefinition room)=>room.Objects.SelectMany(l=>l)
        .Where(o=>o.SingleId==(RoomSingleObject)0x28).Select(o=>((o.X+2)/2,(o.Y+2)/2)).Distinct().ToArray();

    internal static bool Stock(ScriptEvent e)=>e.Villager is {Home:>0,Role:"Neighbor" or "Resident" or "Shopkeeper" or "Woodworker"}
        && e.Pages is [var p] && p.Sprite>=0 && !p.Through && VillageWalks.Eligible(e,p)
        && !p.Commands.Any(c=>c.Op is "transfer" or "route" or "move" or "erase" or "setlocation");

    internal static VillageDay Build(EventBook book,Dictionary<int,Cell[]> homes,Func<int,int,int,bool> floor)
    {
        var day=new VillageDay();
        if(book==null || homes.Count==0)return day;
        var residents=book.Events.Where(Stock).ToLookup(e=>e.Villager.Home);
        var maps=book.Events.Where(e=>!string.IsNullOrEmpty(e.Map)).ToLookup(e=>e.Map);
        foreach(var e in book.Events)
        {
            if(string.IsNullOrEmpty(e.Map))continue;
            var busy=day.Space(e.Map);
            busy.Add((e.X,e.Y));
            if(e.RoadGate is {Valid:true} gate)
                for(int i=1;i<=gate.Gap;i++)busy.Add((e.X-i*gate.DX,e.Y-i*gate.DY));
            foreach(var c in e.Pages.SelectMany(p=>p.Commands))
            {
                if(c.Op=="displayware")busy.Add((e.X,e.Y+1));
                if(c.Op!="transfer" || c.Arg(0) is not (2 or 3))continue;
                day.Space(c.Arg(0)==2?EventBook.MapKey(true,c.Arg(1)):EventBook.FieldKey(c.Arg(1))).Add((c.Arg(2),c.Arg(3)));
            }
        }
        var doorsteps=book.Events.Where(e=>e.Map?.StartsWith("map:")==true && e.Name?.StartsWith("Enter · ")==true &&
            e.Pages is [{Trigger:EventTrigger.Touch,Commands:[{Op:"transfer"} c]}] && c.Arg(0)==2)
            .GroupBy(e=>e.Pages[0].Commands[0].Arg(1));
        foreach(var pair in doorsteps)
        {
            int home=pair.Key;
            if(!homes.TryGetValue(home,out var beds) || !residents.Contains(home))continue;
            var gates=pair.OrderBy(e=>e.X).ToArray();
            if(gates.Length!=2 || gates[0].Map!=gates[1].Map || gates[0].Y!=gates[1].Y ||
               gates[1].X!=gates[0].X+1 || gates[0].Name!=gates[1].Name)continue;
            var door=gates[0];var enter=door.Pages[0].Commands[0];
            string room=EventBook.MapKey(true,home),field=door.Map;
            if(!int.TryParse(field.AsSpan(4),System.Globalization.NumberStyles.HexNumber,null,out int id))continue;
            if(!maps[room].Any(e=>e.Pages.Any(p=>p.Trigger==EventTrigger.Touch &&
                p.Commands.Any(c=>c.Op=="transfer" && c.Arg(0)==3 && c.Arg(1)==id))))continue;
            Cell entry=(enter.Arg(2),enter.Arg(3));
            var busy=day.Space(field);
            var shoulders=new Dictionary<Cell,Shift>();
            bool Clear(int x,int y)=>x>0 && y>0 && !busy.Contains((x,y)) && floor(id,x,y);
            foreach(var e in residents[home].OrderBy(e=>e.Id))
            {
                bool neighbor=e.Villager.Role=="Neighbor",shop=e.Villager.Role=="Shopkeeper";
                if(e.Map!=(neighbor?field:room))continue;
                if(shop)
                {
                    day.Keepers.Add(e);
                    day.Doors.UnionWith(gates);
                    foreach(var shelf in maps[room])
                        if(shelf.Name?.StartsWith("For sale · ")==true &&
                           shelf.Pages is [{Trigger:EventTrigger.Enter,Commands:[{Op:"displayware"}]}])
                            day.Shelves.Add(shelf);
                }
                // A separate visitor occupies a safe, temporary site only
                // while its original event is away. Never alter the book.
                ScriptEvent Visit(string map,Cell pos)
                {
                    var guest=new ScriptEvent{Id=e.Id,Name=e.Name,Map=map,X=pos.X,Y=pos.Y,Pages=e.Pages,Villager=e.Villager};
                    if(!day.Visits.TryGetValue(map,out var list))day.Visits[map]=list=new();
                    list.Add(guest);
                    return guest;
                }
                ScriptEvent street=null,inside=e;
                Cell porch=default;
                int[] trip=[];
                if(!shop)
                {
                    // Neither return landing can be an idle stop. Choose a
                    // shoulder of the doorstep, then a short walk to the yard.
                    int side=neighbor && e.X<door.X || !neighbor && (e.Id&1)==0?-1:1;
                    // Prefer a separate side. A second resident may use the
                    // same shoulder at different hours if the other side is
                    // a wall or a border transfer.
                    var hours=Shift.For(e,true);
                    foreach(int offset in new[]{side,-side,2*side,-2*side})
                    {
                        Cell first=(door.X+(offset<0?-1:2),door.Y+1);
                        if(Math.Abs(offset)==1)
                        {
                            if(!Clear(first.X,first.Y))continue;
                        }
                        else if(!shoulders.TryGetValue(first,out var previous) ||
                            Math.Abs(previous.Leave-hours.Leave)<15 || Math.Abs(previous.Return-hours.Return)<15)continue;
                        bool Safe(int x,int y)=>Clear(x,y) || neighbor && x==e.X && y==e.Y && floor(id,x,y);
                        var paths=Reach(first,Safe,12);
                        Cell spot=neighbor?(e.X,e.Y):paths.Keys.Where(q=>
                            Distance(q,first) is >=3 and <=6 && q.Y>door.Y && (q.X<door.X-1 || q.X>door.X+2) &&
                            Clear(q.X-1,q.Y) && Clear(q.X+1,q.Y) && Clear(q.X,q.Y+1) &&
                            !busy.Any(b=>Distance(q,b)<3)).OrderBy(q=>Math.Abs(q.Y-door.Y-3)*3+
                                Math.Abs(q.X-first.X-Math.Sign(offset)*4)).ThenBy(q=>q.X).ThenBy(q=>q.Y).FirstOrDefault();
                        if(spot==default || !paths.ContainsKey(spot))continue;
                        trip=Route(paths,first,spot,true);
                        porch=first;
                        if(!neighbor)street=Visit(field,spot);
                        busy.Add(spot);busy.Add(first);shoulders[first]=hours;
                        break;
                    }
                    if(neighbor)
                    {
                        street=e;
                        inside=Visit(room,entry);
                    }
                }
                var assignment=new Assignment(e,street,inside,Shift.For(e,street!=null),porch,entry,beds,trip){Field=id};
                day.ByPerson[e.Id]=assignment.Shelter;
                day.People[inside]=assignment;
                if(street!=null)day.People[street]=assignment;
            }
        }
        return day;
    }

    // Resolve visits only once the game has drawn this interior. Reserve all
    // the spare spots before the host chooses a bedside or a daytime walk.
    internal void SeatVisitors(string map,Func<int,int,bool> floor)
    {
        var busy=new HashSet<Cell>(Space(map));
        bool Safe(int x,int y)=>x is >=3 and <=12 && y is >=4 and <=11 &&
            !busy.Contains((x,y)) && floor(x,y);
        foreach(var visitor in Visits[map])
        {
            var job=People[visitor];
            var reach=Reach(job.Entry,Safe,16);
            var spot=VillageTrip.RestSite(reach.Keys,Safe,job.Beds,(-1,-1));
            visitor.X=spot.X;visitor.Y=spot.Y;
            if(spot.X>=0)busy.Add(spot);
        }
    }

    internal static List<EventCommand> Greeting(Assignment job,int minute,List<EventCommand> normal)
    {
        bool closed=job.Source.Villager.Role=="Shopkeeper" && !Trading(minute);
        if(job.Hours.Asleep(minute))
            return [new("choices",(closed?"Closed. 8 AM - 6 PM":"Sound asleep.")+"\nLet sleep\nWake up"),
                new("when",null,0),new("when",null,1),..normal,new("end")];
        return closed?[EventCommand.Say("I'm off duty.[2]Come by from 8 AM[3]to 6 PM to shop."),..normal]:normal;
    }

    internal static int Distance(Cell a,Cell b)=>Math.Abs(a.X-b.X)+Math.Abs(a.Y-b.Y);
    // A bounded breadth-first walk keeps a route on one connected floor.
    internal static Dictionary<Cell,Cell> Reach(Cell start,Func<int,int,bool> clear,int limit)
    {
        var from=new Dictionary<Cell,Cell>{{start,start}};
        var pending=new Queue<(Cell,int)>();pending.Enqueue((start,0));
        while(pending.TryDequeue(out var item))
        {
            var ((x,y),d)=item;
            if(d>=limit)continue;
            void Add(Cell next)
            {
                if(!from.ContainsKey(next) && clear(next.X,next.Y))
                {from.Add(next,(x,y));pending.Enqueue((next,d+1));}
            }
            Add((x-1,y));Add((x+1,y));Add((x,y-1));Add((x,y+1));
        }
        return from;
    }
    // Each route starts at the usual work station. The last offset is
    // either its own doorstep or a reachable place near a bed.
    internal static int[] Route(Dictionary<Cell,Cell> paths,Cell root,Cell tip,bool reverse=false)
    {
        if(!paths.ContainsKey(tip))return [];
        var list=new List<Cell>{tip};
        for(var q=tip;q!=root;)list.Add(q=paths[q]);
        if(!reverse)list.Reverse();
        var (x,y)=list[0];
        return list.SelectMany(q=>new[]{(q.X-x)*16,(q.Y-y)*16}).ToArray();
    }
}
