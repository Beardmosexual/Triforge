using Avalonia;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // Audit the encoded tiles and the script we will actually save. A dry
    // centreline in the initial plan alone does not prove a playable world.
    internal static void CheckAdventure(Continent plan,List<BookMap> maps,WorldBook world,EventBook events,
        RoomBook rooms,DecorBook decor,WorldBatch shadow=null,bool placeDens=false)
    {
        var sites=plan.Sites;
        var flags=new int[sites.Chapters.Count];
        var required=new int[flags.Length];
        var keys=new List<(int map,int item)>();
        var charms=new Dictionary<int,int>();
        var links=new List<(int from,int to,int item)>();
        var reachable=new List<HashSet<PixelPoint>>();
        static void Require(bool valid,string reason)
        {
            if(!valid)throw new InvalidOperationException("World not applied. "+reason);
        }
        static IEnumerable<PixelPoint> Neighbors(PixelPoint p)
        {
            yield return new(p.X-1,p.Y);yield return new(p.X+1,p.Y);
            yield return new(p.X,p.Y+1);yield return new(p.X,p.Y-1);
        }
        void Inspect(Continent land,List<BookMap> fields,bool dark)
        {
            reachable.Clear();
            for(int n=0;n<fields.Count;n++)
            {
                var map=fields[n];
                if(flags.Length>0)Require(map.Campaign?.Home==maps[plan.Home].Id && map.Campaign.Dark==dark,
                    "Missing route guide in "+map.Name);
                var lower=map.GetTiles();
                var sheet=world.Tilesets.Single(t=>t.Id==map.Tileset);
                Require(map.Width==land.Wide(n) && map.Height==land.Tall(n),"Map size changed in "+map.Name);
                var marks=decor.Depth[$"{FieldKey(map.Id)}/0/{map.Width}/{map.Height}"];
                if(land.Regional)
                {
                    foreach(var cell in land.Cells(n).Where(p=>land.Faults.ContainsKey(p) && !land.Water.Contains(p)))
                    {
                        var q=land.Local(n,cell);
                        int index=lower[q.Y*map.Width+q.X]-BookMap.OwnBase;
                        Require((uint)index<sheet.Types.Length && (sheet.Types[index]==1 ||
                            marks.GetValueOrDefault(q.Y<<16|q.X) is { Terrain:"dark:pool",Surface:0x1111 }),
                            "A break in the frontier at "+map.Name);
                    }
                }
                var local=events.Events.Where(e=>e.Map==EventBook.FieldKey(map.Id)).ToArray();
                var stop=local.Where(e=>e.Encounter==null && e.Pages.Any(p=>p.Trigger==EventTrigger.Touch || p.Priority==EventPriority.Same))
                    .Select(e=>new PixelPoint(e.X,e.Y)).ToHashSet();
                // All spans stay solid until solved. Do not count a gap
                // as part of the route to an item or another exit.
                foreach(var l in local.Where(v=>v.RoadGate is {Gap:>0,Valid:true}))
                    for(int i=1;i<=l.RoadGate.Gap;i++)stop.Add(new(l.X-i*l.RoadGate.DX,l.Y-i*l.RoadGate.DY));
                bool Stand(PixelPoint p)
                {
                    if((uint)p.X>=map.Width || (uint)p.Y>=map.Height)return false;
                    int index=lower[p.Y*map.Width+p.X]-BookMap.OwnBase;
                    var m=marks.GetValueOrDefault(p.Y<<16|p.X);
                    return (uint)index<sheet.Types.Length && sheet.Types[index]==0 && (m?.Surface??-1)<=0 &&
                        m?.Terrain is not ("auto:lake" or "dark:pool");
                }
                var queue=new Queue<PixelPoint>();
                queue.Enqueue(land.Local(n,land.Hubs[n]));
                var seen=new HashSet<PixelPoint>();
                while(queue.TryDequeue(out var p))
                {
                    if(stop.Contains(p) || !Stand(p) || !seen.Add(p))continue;
                    foreach(var q in Neighbors(p))queue.Enqueue(q);
                }
                reachable.Add(seen);
                Require(seen.Count>0,"Blocked clearing in "+map.Name);
                // Check the approach to the obstacle before solving it, and
                // audit the guarded corridor below. Identify the exit by its
                // physical post, even if it accepts an empty bomb pouch.
                bool BehindPass(ScriptEvent road)=>land.Regional && local.Any(e=>e.RoadGate is {Geographic:true} trial &&
                    e.X+(Continent.Post-1)*trial.DX==road.X && e.Y+(Continent.Post-1)*trial.DY==road.Y);
                foreach(var ev in local.Where(e=>e.RoadGate?.Geographic==true || e.Name.StartsWith("Road · ") && !BehindPass(e) || e.Name.StartsWith("Chest · ") ||
                    e.Name.StartsWith("Dark World · ") || e.Name.StartsWith("Light World · ") || e.Name.StartsWith("Enter · ")))
                {
                    var at=new PixelPoint(ev.X,ev.Y);
                    if(ev.RoadGate is {} t)
                    {
                        Require(t.Valid && local.Count(v=>t.Paired(ev,v))==1,"Missing or misaligned road pair in "+map.Name);
                        // Both lanes need a reachable stance facing the obstacle. For
                        // a span, reserve both cells for the crossing animation.
                        for(int i=1;i<=t.Gap;i++)
                        {
                            var q=new PixelPoint(ev.X-i*t.DX,ev.Y-i*t.DY);
                            Require(Stand(q) && !local.Any(v=>v.X==q.X && v.Y==q.Y),"Obstructed crossing in "+map.Name);
                        }
                        var stance=new PixelPoint(ev.X-(1+t.Gap)*t.DX,ev.Y-(1+t.Gap)*t.DY);
                        Require(Stand(at) && seen.Contains(stance) && !local.Any(v=>v.X==stance.X && v.Y==stance.Y),
                            "Missing tool approach in "+map.Name);
                    }
                    else Require(Stand(at) && Neighbors(at).Any(seen.Contains),"Cannot reach "+ev.Name+" in "+map.Name);
                }
                if(shadow!=null)
                {
                    var pos=land.Local(n,sites.Portals[n]);
                    int other=(dark?maps:shadow.Fields)[n].Id;
                    Require(marks.GetValueOrDefault(pos.Y<<16|pos.X)?.Terrain=="world:warp" &&
                        seen.Contains(new(pos.X,pos.Y+1)) && seen.Contains(new(pos.X,pos.Y+3)) &&
                        local.Any(e=>e.X==pos.X && e.Y==pos.Y && (dark?e.Discovery==3:e.Discovery is 1 or 2) &&
                        e.Pages.Any(page=>page.Trigger==EventTrigger.Touch && page.Commands.Any(c=>c.Op=="transfer" &&
                            c.Arg(0)==3 && c.Arg(1)==other && c.Arg(2)==pos.X && c.Arg(3)==pos.Y+3))),
                        "Portal or landing unavailable at "+map.Name);
                }
                for(int i=0;i<sites.Chapters.Count;i++)
                {
                    var chapter=sites.Chapters[i];
                    if(chapter.Dark==dark && chapter.Lot.Region==n)
                        CheckChapter(i,chapter,land,map,seen,rooms,events,local,flags,required,sites);
                }
                if(dark)continue;
                foreach(var chest in sites.Chests.Where(c=>c.Region==n))
                {
                    var at=plan.Local(n,chest.Cell);
                    var ev=local.Single(e=>e.X==at.X && e.Y==at.Y);
                    Require(ev.Pages.Count==2 && ev.Pages[0].Commands.Count>0 &&
                        Neighbors(at).Any(seen.Contains),"Unreachable chest in "+map.Name);
                    var reward=ev.Pages[0].Commands[0];
                    Require(ev.Pages[0].Trigger==EventTrigger.Action && (chest.Tool is {Family:>0} magic?
                        reward.Op=="relic" && reward.Arg(0)==plan.Seed && reward.Arg(1)==90000+magic.Family &&
                        reward.Arg(2)==magic.Family && reward.Arg(3)==0 :
                        chest.Charm>0?
                        chest.Tool==null && reward.Op=="charm" && reward.Arg(0)==chest.Charm && ev.Pages.Last().SelfSwitch=="A" :
                        chest.Relic>=0?
                        chest.Tool==null && reward.Op=="relic" && reward.Arg(0)==plan.Seed && reward.Arg(1)==chest.Relic &&
                        reward.Arg(2)==0 && reward.Arg(3)==sites.ReservedFamilies && ev.Pages.Last().SelfSwitch=="A" :
                        reward.Op=="item" && reward.Arg(0)==(int)chest.Prize),"Wrong chest reward in "+map.Name);
                    if(chest.Charm!=0)
                    {
                        var page=ev.Pages[0];
                        Require(chest.Charm is 1 or 2 && charms.TryAdd(chest.Charm,n) &&
                            page.Item<0 && page.GearFamily==0 && page.Switch1==0 && page.Switch2==0 &&
                            page.Variable==0 && string.IsNullOrEmpty(page.SelfSwitch) &&
                            page.Commands is [_,var spent] && spent.Op=="selfswitch" && spent.Arg(0)==0 && spent.Arg(1)==1,
                            "A charm is missing, duplicated or requires another item.");
                    }
                    if(chest.Tool!=null)
                    {
                        var closed=ev.Pages[0];var empty=ev.Pages[1];
                        Require(closed.Commands.Count==1 && closed.Item<0 && closed.GearFamily==0 &&
                            closed.Switch1==0 && closed.Switch2==0 && closed.Variable==0 && string.IsNullOrEmpty(closed.SelfSwitch) &&
                            empty.Item==chest.Tool.PageItem && empty.GearFamily==chest.Tool.Family,
                            "Tool chest can close too early or requires an item.");
                        keys.Add((n,chest.Tool.Key));
                    }
                }
                foreach(var lot in sites.Lots.Where(l=>l.Region==n))
                {
                    var p=plan.Local(n,lot.Door);
                    for(int k=0;k<=1;k++)
                    {
                        var front=local.Single(e=>e.X==p.X+k && e.Y==p.Y);
                        var enter=front.Pages.Single().Commands.Single();
                        Require(enter.Op=="transfer" && enter.Arg(0)==2 && rooms.Room(enter.Arg(1))!=null,
                            "Missing interior at "+lot.Name);
                        if(k==0 && lot.Floors>1)
                            Require(ConnectedHome(rooms,events,enter.Arg(1),lot),"Disconnected staircase at "+lot.Name);
                        var returnTo=new PixelPoint(p.X+k,p.Y+1);
                        Require(seen.Contains(returnTo) && events.Events.Any(e=>e.Map==EventBook.MapKey(true,enter.Arg(1)) &&
                            e.Pages.Any(page=>page.Trigger==EventTrigger.Touch && page.Commands.Any(c=>c.Op=="transfer" &&
                                c.Arg(0)==3 && c.Arg(1)==map.Id && c.Arg(2)==returnTo.X && c.Arg(3)==returnTo.Y))),
                            "Missing return path at "+lot.Name);
                    }
                }
            }
            foreach(var edge in land.Links)foreach(bool forward in new[]{true,false})for(int k=0;k<=1;k++)
            {
                int from=forward?edge.A:edge.B,to=forward?edge.B:edge.A;
                int face=edge.East?(forward?4:3):(forward?2:1);
                int departure=sites.ExitInset(from,to,face);
                var here=land.Local(from,land.Gate(edge,forward,departure,k));
                int inset=sites.ReturnInset(to,from,((face-1)^1)+1);
                var there=land.Local(to,land.Gate(edge,!forward,inset,k));
                var road=events.Events.Single(e=>e.Map==EventBook.FieldKey(fields[from].Id) && e.X==here.X && e.Y==here.Y);
                var pass=road.Pages.Last();
                var c=pass.Commands.Single();
                var tool=sites.Lock(from,to);
                if(land.Regional && tool!=null)
                {
                    var gate=land.Local(from,land.Gate(edge,forward,Continent.Post,k));
                    var trial=events.Events.SingleOrDefault(e=>e.Map==road.Map && e.X==gate.X && e.Y==gate.Y);
                    Require(trial?.RoadGate==new RoadTrial(tool.Item,face,k,tool.Family){Geographic=true} &&
                        trial.Pages.Count==2 && trial.Pages.All(v=>v.Trigger==EventTrigger.Call && v.Commands.Count==0) &&
                        trial.Pages[0].Priority==EventPriority.Same && trial.Pages[1].SelfSwitch=="A" &&
                        trial.Pages[1].Priority==EventPriority.Below,"Broken pass at "+fields[from].Name);
                    Require(road.RoadGate==null && road.Pages.Count==1 && pass.Item==tool.PageItem && pass.GearFamily==tool.Family &&
                        pass.Trigger==EventTrigger.Touch && pass.Priority==EventPriority.Below && string.IsNullOrEmpty(pass.SelfSwitch) &&
                        pass.Switch1==0 && pass.Switch2==0 && pass.Variable==0 && c.Op=="transfer" && c.Arg(0)==3 &&
                        c.Arg(1)==fields[to].Id && c.Arg(2)==there.X && c.Arg(3)==there.Y && c.Arg(4)==face &&
                        reachable[to].Contains(there),"Invalid road beyond pass.");
                    // Audit the entire walk from the takeoff point to the
                    // transition, as well as the side cliffs at every step.
                    var source=fields[from];
                    var stamps=decor.Depth[$"{FieldKey(source.Id)}/0/{source.Width}/{source.Height}"];
                    var lower=source.GetTiles();
                    var types=world.Tilesets.Single(s=>s.Id==source.Tileset).Types;
                    for(int d=0;d<=Continent.Landing;d++)
                    {
                        var q=land.Local(from,land.Gate(edge,forward,d,k));
                        int id=lower[q.Y*source.Width+q.X]-BookMap.OwnBase;
                        Require((uint)id<types.Length && types[id]==0 &&
                            stamps.GetValueOrDefault(q.Y<<16|q.X) is {Surface:<=0} &&
                            !events.Events.Any(v=>v.Map==road.Map && v.X==q.X && v.Y==q.Y && v!=trial && v!=road),
                            "Obstructed pass in "+source.Name);
                        if(d>=Continent.Post)continue;
                        var wall=land.Local(from,land.Gate(edge,forward,d,k==0?-1:2));
                        int index=lower[wall.Y*source.Width+wall.X]-BookMap.OwnBase;
                        Require(!reachable[from].Contains(q) && (uint)index<types.Length && types[index]==1,
                            "Open side route around "+source.Name);
                    }
                    if(!dark)links.Add((from,to,tool.Key));
                    continue;
                }
                Require(pass.Trigger==EventTrigger.Touch && c.Op=="transfer" && c.Arg(0)==3 && c.Arg(1)==fields[to].Id &&
                    c.Arg(2)==there.X && c.Arg(3)==there.Y && reachable[to].Contains(there) &&
                    reachable[from].Contains(land.Local(from,land.Gate(edge,forward,departure+(tool?.Span==true?3:1),k))),"Blocked road to "+fields[to].Name);
                Require(pass.Item==(tool?.PageItem??-1) && pass.GearFamily==(tool?.Family??0) && road.Pages.Count==(tool==null?1:2) &&
                    pass.Priority==EventPriority.Below && pass.Switch1==0 && pass.Switch2==0 && pass.Variable==0 &&
                    (tool==null ? road.RoadGate==null && string.IsNullOrEmpty(pass.SelfSwitch) :
                        road.RoadGate==new RoadTrial(tool.Item,face,k,tool.Family) &&
                        road.RoadGate.Face==c.Arg(4) && pass.SelfSwitch=="A" &&
                        road.Pages[0].Trigger==EventTrigger.Action && road.Pages[0].Commands.All(t=>t.Op=="say" || t.Op=="text")),
                    "Unprotected shortcut to "+maps[to].Name);
                if(!dark)links.Add((from,to,tool?.Key??-1));
            }
        }
        Inspect(plan,maps,false);
        // Each portal joins two walkable hubs of the same progression band.
        // The light route must work on its own, even with no portal access.
        if(shadow!=null)Inspect(shadow.Plan,shadow.Fields,true);
        Require(flags.Distinct().Count()==flags.Length,"Two guardians share a completion switch.");
        for(int i=0;i<flags.Length;i++)
            Require(flags[i]>0 && required[i]==(i==0?0:flags[i-1]),$"Incorrect guardian order at dungeon {i+1}.");
        // Start with empty pockets. No assumed shop purchases, chest rolls,
        // combat wins, or abilities from a previous game.
        var inventory=new HashSet<int>();
        var visited=new HashSet<int>{plan.Home};
        int chapterIndex=0;
        bool changed;
        do
        {
            changed=false;
            foreach(var key in keys)if(visited.Contains(key.map))changed|=inventory.Add(key.item);
            // Portals between worlds are independently checked above.
            // Advance only after reaching the actual field AND obtaining
            // its tool. Never assume a later victory to open an earlier road.
            while(chapterIndex<sites.Chapters.Count && visited.Contains(sites.Chapters[chapterIndex].Lot.Region) &&
                (sites.EntryTool(chapterIndex) is not {} need || inventory.Contains((int)need.Item)))
            {
                chapterIndex++;changed=true;
                if(chapterIndex<sites.Chapters.Count && sites.ChapterTools[chapterIndex] is {} prize)
                    inventory.Add((int)prize.Item);
            }
            foreach(var road in links)
                if(visited.Contains(road.from) && (road.item<0 || inventory.Contains(road.item)))
                    changed|=visited.Add(road.to);
        }while(changed);
        Require(chapterIndex==sites.Chapters.Count && visited.Count==maps.Count && sites.Keys.All(k=>inventory.Contains(k.Key)),
            "A tool or region would be locked behind its own requirement.");
        var back=new HashSet<int>{plan.Home};
        do
        {
            changed=false;
            foreach(var road in links)if(road.item<0 && back.Contains(road.to))changed|=back.Add(road.from);
        }while(changed);
        Require(back.Count==maps.Count,"A return road would require an item.");
        // The entire adventure above was solved without collecting a charm
        // or visiting a den. Each secret sits across its own chest's verified
        // two-way portal, never on an approach to another required item.
        if(shadow!=null && charms.Count!=0)
        {
            Require(charms.Count==2 && charms.Values.All(n=>visited.Contains(n) && back.Contains(n)),
                "Both Light World charm chests must be reachable independently.");
            CheckFormDens(plan,shadow.Fields,events,reachable,charms,placeDens);
        }
    }
}
