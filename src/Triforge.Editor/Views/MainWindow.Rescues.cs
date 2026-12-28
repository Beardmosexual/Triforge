using Avalonia;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // Revisit pending rescues when a village is added after the dungeon. Reserve a real
    // floor tile on the editor side. The player's save decides when the tenant appears.
    private async Task SettleCaptives(RoomBook rooms,EventBook events,HashSet<(MapKind,int)> maps,List<int> touched=null,
        HashSet<string> within=null,HashSet<int> excludeRooms=null)
    {
        var reserved=events.Events.Where(e=>e.RescuedFrom>0).Select(e=>e.RescuedFrom).ToHashSet();
        var pending=events.Events.Where(e=>e.Trial?.Kind==TrialKind.Prisoner && !reserved.Contains(e.Id)).ToArray();
        if(pending.Length==0)return;
        var doors=(from e in events.Events where e.Map.StartsWith("map:") || e.Map.StartsWith("area:")
            from p in e.Pages from cmd in p.Commands where cmd.Op=="transfer" && cmd.Arg(0)==2
            let r=rooms.Room(cmd.Arg(1)) where r!=null && r.Floor==0 select (e,r,cmd)).ToList();
        foreach(var captive in pending)
        {
            var prison=rooms.Rooms.FirstOrDefault(r=>EventBook.MapKey(true,r.Id)==captive.Map);
            if(prison==null || excludeRooms?.Contains(prison.Id)==true)continue;
            var start=doors.FirstOrDefault(d=>d.r.Place==prison.Place).e;
            if(within!=null && (start==null || !within.Contains(start.Map)))continue;
            var distance=new Dictionary<string,int>();
            if(start!=null)
            {
                var route=new Queue<string>();route.Enqueue(start.Map);distance[start.Map]=0;
                while(route.TryDequeue(out var field))
                foreach(var c in events.Events.Where(a=>a.Map==field).SelectMany(a=>a.Pages).SelectMany(a=>a.Commands)
                    .Where(c=>c.Op=="transfer" && c.Arg(0) is 0 or 3))
                {
                    var next=c.Arg(0)==3?EventBook.FieldKey(c.Arg(1)):EventBook.MapKey(false,c.Arg(1));
                    if(distance.TryAdd(next,distance[field]+1))route.Enqueue(next);
                }
            }
            var candidates=doors.Where(d=>(within==null || within.Contains(d.e.Map) && distance.ContainsKey(d.e.Map)) &&
                excludeRooms?.Contains(d.r.Id)!=true && rooms.Place(d.r.Place)?.Kind==Triforge.Modding.PlaceKind.House &&
                d.e.Name.StartsWith("Enter · ",StringComparison.Ordinal) && d.r.Data!=null && d.r.Header!=null)
                .DistinctBy(d=>d.r.Id)
                .OrderBy(d=>distance.GetValueOrDefault(d.e.Map,int.MaxValue))
                .ThenBy(d=>events.Events.Any(e=>e.RescuedFrom>0 && e.Villager?.Home==d.r.Id))
                .ThenBy(d=>start==null?0:Math.Abs(start.X-d.e.X)+Math.Abs(start.Y-d.e.Y)).ThenBy(d=>d.r.Id);
            foreach(var (gate,line,arrival) in candidates)
            {
                string home=EventBook.MapKey(true,line.Id);
                var busy=events.Events.Where(a=>a.Map==home).Select(a=>new PixelPoint(a.X,a.Y)).ToHashSet();
                var shape=RoomShape.Decode(Convert.FromHexString(line.Data),0,out _);
                var pic=await GameEngine.Room(line.Id,Convert.FromHexString(line.Header),shape);
                if(pic?.ByTheGame!=true || pic.Attributes==null)continue;
                var origin=new PixelPoint(arrival.Arg(2),arrival.Arg(3));
                bool Free(PixelPoint p)
                {
                    if(p.X<3 || p.X>=29 || p.Y<4 || p.Y>=29 || busy.Contains(p))return false;
                    int i=2*p.X+128*p.Y;
                    return pic.Attributes[i]==0 && pic.Attributes[i+1]==0 && pic.Attributes[i+64]==0 && pic.Attributes[i+65]==0;
                }
                IEnumerable<PixelPoint> Next(PixelPoint p)
                {
                    yield return new(p.X-1,p.Y);yield return new(p.X+1,p.Y);
                    yield return new(p.X,p.Y-1);yield return new(p.X,p.Y+1);
                }
                HashSet<PixelPoint> Walk(PixelPoint avoid)
                {
                    var seen=new HashSet<PixelPoint>();var queue=new Queue<PixelPoint>();queue.Enqueue(origin);
                    while(queue.TryDequeue(out var p))
                    {
                        if(p==avoid || !Free(p) || !seen.Add(p))continue;
                        foreach(var n in Next(p))queue.Enqueue(n);
                    }
                    return seen;
                }
                var open=Walk(default);
                // A resident may not break a corridor, occupy the entrance or hide an existing speaker.
                var spot=open.Where(p=>p.Y<origin.Y && Math.Abs(p.X-origin.X)>=2 &&
                    open.Contains(new PixelPoint(p.X,p.Y+1)) && Next(p).All(n=>!busy.Contains(n)))
                    .OrderBy(p=>Math.Abs(origin.Y-4-p.Y)+Math.Abs(origin.X-p.X)).ThenBy(p=>p.X)
                    .FirstOrDefault(p=>Walk(p).Count==open.Count-1);
                if(spot==default)continue;
                var tenant=NewVillager(events,line.Id,home,spot,"Resident",new Random(captive.Trial.Seed),[]);
                var resident=events.Events.Last();
                resident.RescuedFrom=captive.Id;
                resident.Pages[0].Sprite=captive.Pages[0].Sprite;
                resident.Pages[0].Commands.Insert(0,EventCommand.Say("You got me out of that cell. This is home now!"));
                captive.Name=tenant.Name+" · Prisoner";
                var commands=captive.Pages[0].Commands;
                if(commands.Count==3 && commands[1].Op=="release" && commands[2].T=="I'm free! I'll head for the nearest village.")
                    commands[2]=EventCommand.Say($"I'm {tenant.Name}. Come see me at {line.Name}!");
                maps?.Add((MapKind.Room,line.Id));maps?.Add((MapKind.Room,prison.Id));
                if(touched!=null){if(!touched.Contains(line.Id))touched.Add(line.Id);if(!touched.Contains(prison.Id))touched.Add(prison.Id);}
                break;
            }
        }
    }
}
