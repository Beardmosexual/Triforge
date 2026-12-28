using Avalonia;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    private sealed partial class TownBoard
    {
        // Replay the planner against a pre-restoration Legends archive without
        // booting a renderer or modifying the fixture.
        internal static string ReturnArchive(string folder)
        {
            string Read(string key)=>File.ReadAllText(Path.Combine(folder,"zelda3_"+key+".json"));
            var events=EventBook.FromJson(Read("events"));
            var world=WorldBook.FromJson(Read("world"));
            var interiors=RoomBook.FromJson(Read("rooms"));
            var decor=DecorBook.FromJson(Read("objects"));
            var log=new List<string>();
            void Check(bool valid,string label)
            {
                if(!valid)throw new Exception("Village return failed: "+label);
                log.Add("PASS "+label);
            }
            var start=world.Start;
            var districts=world.Maps.Where(m=>m.Region!=null).Select(m=>{
                var gate=events.Events.FirstOrDefault(e=>e.Map==EventBook.FieldKey(m.Id) && e.Discovery>0);
                var hub=m.Id==start.Map?new PixelPoint(start.X,start.Y):
                    gate==null?new PixelPoint(m.Width/2,m.Height/2):new PixelPoint(gate.X,gate.Y+3);
                return new District(m,new(m.Region.Column*32,m.Region.Row*32),hub,"the woods",
                    m.Region.Group!=world.Map(start.Map).Region.Group);
            }).ToList();
            var b=new TownBoard(null,events,interiors,districts,new()){Atlas=[],Hearth=districts.Single(d=>d.Map.Id==start.Map)};
            var index=districts.ToDictionary(d=>d.Key);
            foreach(var d in districts)
            {
                var stone=events.Events.FirstOrDefault(e=>e.Map==d.Key && e.StoryStone>0);
                if(stone!=null)b.Stones[d]=stone;
                b.Places[d]=stone?.Name.Split(" · ").Last()??d.Map.Name.Split(" · ")[0];
                b.AvailableGround(d,world,decor);
            }
            foreach(var gate in events.Events.Where(e=>index.ContainsKey(e.Map) && e.Name.StartsWith("Enter · ")))
            {
                var enter=gate.Pages.SelectMany(p=>p.Commands).FirstOrDefault(c=>c.Op=="transfer" && c.Arg(0)==2);
                if(enter!=null)b.Doors.TryAdd(enter.Arg(1),new(index[gate.Map],new(gate.X,gate.Y)));
            }
            int Flag(string label)=>events.Switches.FindIndex(s=>s.EndsWith(" / "+label))+1;
            foreach(var e in events.Events.Where(e=>e.Villager!=null))
            {
                if(!b.Doors.TryGetValue(e.Villager.Home,out var at) && !index.ContainsKey(e.Map))continue;
                if(index.TryGetValue(e.Map,out var outside))at=new(outside,new(e.X,e.Y));
                var p=new Local(e,at);b.People.Add(p);
                if(p.Shop)b.Shops[e.Id]=Specials[0];
                bool Sets(int f)=>e.Pages[0].Commands.Any(c=>c.Op=="switch" && c.Arg(0)==f);
                if(Sets(Flag("Heard the call")))b.Caller=p;
                if(Sets(Flag("Witness found")))b.Archivist=p;
            }
            foreach(var set in b.People.GroupBy(p=>p.At.Region))
                b.Guides.Add(set.OrderBy(p=>p.Actor.Map!=set.Key.Key).First().Actor.Id);
            foreach(var lead in events.Events.Where(e=>e.Encounter?.DefeatSwitch>0 && !e.Encounter.Escort))
            {
                var drop=events.Events.Single(e=>e.Map==lead.Map && e.Name=="Spoils · "+lead.Name);
                b.Hunts.Add(new(new(index[lead.Map],new(lead.X,lead.Y)),lead.Name,"relic",
                    lead.Encounter.DefeatSwitch,drop.Pages[1].Switch1,"two retainers"));
            }
            foreach(var clue in events.Events.Where(e=>e.Name.StartsWith("Inscription · ")))
            {
                var place=interiors.Room(Convert.ToInt32(clue.Map.Split(':')[1],16)).Place;
                var door=b.Doors.First(pair=>interiors.Room(pair.Key)?.Place==place).Value;
                b.Ruins.Add(new(door,clue.Name.Split(" · ").Last(),clue.Pages[1].Switch1,clue.Name.Contains("Glass")));
            }
            var people=b.People.ToArray();
            var shops=people.Where(p=>p.Shop).ToArray();
            Check(shops.Length>=2 && b.Hunts.Count>0 && b.Ruins.Count>0 && events.Events.All(e=>e.ShopRecovery==0),
                $"{districts.Count} fields, {people.Length} residents, {shops.Length} shops, {b.Hunts.Count} hunts, {b.Ruins.Count} ruins");
            b.PlanReturns([shops[0]],b.OpenGround);
            Check(b.Recoveries.Count==0,"Single-shop world keeps its market");
            b.PlanReturns(people,b.OpenGround);
            Check(b.Recoveries.Count>0 && b.Returning.Count>0 && !b.Recoveries.ContainsKey(b.Hearth) &&
                b.ClosedStores.Count<shops.Length,"Starting market protected and households displaced");
            b.PlanJobs(people.Where(p=>!b.Returning.Contains(p.Actor.Id)).ToArray(),true);
            Check(b.Returning.All(id=>!b.Jobs.ContainsKey(id) && !b.Contacts.ContainsKey(id) &&
                id!=b.Caller?.Actor.Id && id!=b.Archivist?.Actor.Id && !b.Guides.Contains(id)),"Required contacts remain present");
            var saved=EventBook.FromJson(events.ToJson());
            EventPage Page(ScriptEvent e,int flag)=>e.Pages.LastOrDefault(p=>p.Switch1==0 || p.Switch1==flag);
            foreach(var (town,result) in b.Recoveries)
            {
                int flag=result.Story.Flag;
                var keeper=result.Merchant;
                var shelves=saved.Events.Where(e=>e.Map==keeper.Actor.Map && e.Pages.Any(p=>p.Commands.Any(c=>c.Op=="displayware"))).ToList();
                var entrances=saved.Events.Where(e=>e.ShopRecovery==flag).ToList();
                Check(flag>0 && b.Hunts.All(h=>h.Slain!=flag) && (b.Hunts.Any(h=>h.Collected==flag) || b.Ruins.Any(r=>r.Found==flag)) &&
                    entrances.Count==2 && entrances.All(e=>e.Pages.Any(p=>p.Commands.Any(c=>c.Op=="transfer" && c.Arg(1)==keeper.Person.Home))),
                    $"{result.Story.Name} controls both doorway lanes, transfers intact");
                Check(shelves.Count==3 && shelves.All(s=>Page(s,0)==null && Page(s,flag)!=null) && Page(keeper.Actor,0)!=null,
                    "Three shelves change together, keeper remains available");
                var shop=new List<EventCommand>();
                b.ShopStatus(shop,keeper);
                Check(shop[0].Op=="if" && shop[0].Arg(1)==flag && shop[0].Arg(2)==0 && shop[^2].Op=="exit" && shop[^1].Op=="end" &&
                    shop.Any(c=>c.Op=="journal" && c.Arg(1)==900000+flag && c.Arg(2)==flag),"Special sale blocked until recovery, journal linked");
                var shelters=saved.Events.Where(e=>e.Name.StartsWith("Shelter · ") && e.Pages.Last().Switch1==flag).ToList();
                Check(result.Away.Count==shelters.Count && shelters.All(s=>Page(s,0) is {Sprite:>=0,Through:true,Trigger:EventTrigger.Action}
                    && Page(s,flag) is {Sprite:-1,Trigger:EventTrigger.Call}) && result.Away.All(p=>{
                        var home=saved.Events.Single(e=>e.Id==p.Actor.Id);
                        return Page(home,0)==null && Page(home,flag)?.Sprite>=0 && shelters.Any(s=>s.Name=="Shelter · "+p.Name);
                    }),$"{shelters.Count} residents move home once, after serialization");
                foreach(var person in result.Away.Append(keeper))
                {
                    var news=new List<EventCommand>();b.VillageNews(news,person);
                    Check(news[0].Arg(1)==flag && news.Any(c=>c.Op=="selfswitch" && c.Arg(0)==2) &&
                        news.Any(c=>c.Op=="selfswitch" && c.Arg(0)==3) && news.Where(c=>c.Op=="text")
                            .All(c=>c.T.Split(["[2]","[3]"],StringSplitOptions.None).All(line=>line.Length<=18)),
                        "Before and after dialogue fits for "+person.Name);
                }
            }
            var rumor=new List<EventCommand>();
            b.VillageNews(rumor,people.First(p=>!b.Recoveries.ContainsKey(p.At.Region)));
            Check(rumor.Count>0 && b.Recoveries.Values.Any(h=>h.Story.Flag==rumor[0].Arg(1)),"News reaches a different district");
            return string.Join(Environment.NewLine,log)+$"\n{log.Count} checks, {b.Recoveries.Count} markets, {b.Returning.Count} returnees";
        }
    }
}
