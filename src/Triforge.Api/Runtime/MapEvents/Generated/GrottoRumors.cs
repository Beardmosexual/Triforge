using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;

namespace Triforge.Modding;

internal sealed partial class FieldTerrain
{
    // Rebuilt from the actual stair candidates, never from a chance roll in dialogue.
    private sealed record Tale(Cache Site,string Where,string Place,bool FollowupOnly=false);
    private static readonly Dictionary<ScriptEvent,List<Tale>> Tales=new();

    private static bool TownMenu(EventCommand c)=>c.Op=="choices" && c.T is {} text &&
        text.EndsWith("\nGoodbye",StringComparison.Ordinal) &&
        (text.StartsWith("\nAsk around\n",StringComparison.Ordinal) ||
         text.StartsWith("\nAny leads?\n",StringComparison.Ordinal) ||
         text.StartsWith("\nThe guardians\n",StringComparison.Ordinal) ||
         text.StartsWith("\nLocal news\n",StringComparison.Ordinal));

    internal static void PlanRumors(WorldBook book,EventBook events,Book terrain)
    {
        Tales.Clear();
        ClearNeighborhood();
        if(!events.Events.Any(e=>e.Villager!=null))return;
        var maps=book.Maps.ToDictionary(m=>EventBook.FieldKey(m.Id));
        var grid=OpenBorders.Addresses(book,events);
        var links=OpenBorders.Neighbors().ToHashSet();
        var doors=new Dictionary<int,BookMap>();
        foreach(var e in events.Events)
        {
            if(!maps.TryGetValue(e.Map,out var street))continue;
            bool door=e.Name?.StartsWith("Enter · ",StringComparison.Ordinal)==true;
            bool road=e.RoadGate!=null || e.Name?.StartsWith("Road · ",StringComparison.Ordinal)==true;
            if(!door && !road)continue;
            foreach(var c in e.Pages.SelectMany(p=>p.Commands).Where(c=>c.Op=="transfer"))
            {
                if(door && c.Arg(0)==2)doors.TryAdd(c.Arg(1),street);
                if(road && c.Arg(0)==3)links.Add((street.Id,c.Arg(1)));
            }
        }
        var witnesses=new List<(ScriptEvent Actor,BookMap Home)>();
        foreach(var e in events.Events)
        {
            if(e.Villager==null || !e.Pages.Any(p=>p.Trigger==EventTrigger.Action && p.Commands.Any(TownMenu)))continue;
            if(!maps.TryGetValue(e.Map,out var home) &&
                (e.Map!=EventBook.MapKey(true,e.Villager.Home) || !doors.TryGetValue(e.Villager.Home,out home)))continue;
            witnesses.Add((e,home));
        }

        PlanNeighborhood(witnesses,grid,links,events);
        if(_vault<0)return;
        var extras=new Dictionary<ScriptEvent,List<Tale>>();
        // One witness per site. Let a lone villager carry a second story
        // on another visit if nobody else has a way to get there.
        foreach(var m in book.Maps)
        {
            if(WorldBook.WorldOf(m.Id) is not {} w || !Fields.TryGetValue(w,out var field) ||
                field._cache is not {} site)continue;
            int Distance(BookMap from)
            {
                if(from.Id==m.Id)return 0;
                if(!grid.TryGetValue(from.Id,out var a) || !grid.TryGetValue(m.Id,out var b) ||
                   a.Group!=b.Group || Dark(from)!=Dark(m))return -1;
                if(links.Contains((from.Id,m.Id)))return 1;
                return links.Any(edge=>edge.From==from.Id && grid.TryGetValue(edge.To,out var mid) &&
                    mid.Group==a.Group && links.Contains((edge.To,m.Id)))?2:-1;
            }
            var candidates=witnesses.Select(p=>(p.Actor,p.Home,Hops:Distance(p.Home),Count:Tales.GetValueOrDefault(p.Actor)?.Count??0))
                .Where(p=>p.Hops>=0 && p.Count<2).OrderBy(p=>p.Count).ThenBy(p=>p.Hops)
                .ThenBy(p=>p.Actor.RescuedFrom>0).ThenBy(p=>Rank(m.Id,p.Actor.Id,site.Plant.X,site.Plant.Y,9)).ToList();
            if(candidates.Count==0)continue;
            string cover=site.Plant.Native==527?"a rock":"a bush";
            string landmark=Landmark(m,site.Plant,terrain);
            if(landmark.Length==0)landmark=Landscape(m);
            foreach(var pick in candidates)
            {
                string direction="";
                if(pick.Home.Id!=m.Id)
                {
                    var a=grid[pick.Home.Id];var b=grid[m.Id];
                    string way=(b.Row<a.Row?"north":b.Row>a.Row?"south":"")+
                        (b.Column<a.Column?"west":b.Column>a.Column?"east":"");
                    if(way.Length==0)continue;
                    direction=", "+way+" of here";
                }
                // An alternate account is only available after reporting a
                // discovery. Its directions start at this speaker's own home.
                bool extra=pick.Actor!=candidates[0].Actor;
                var group=extra?extras:Tales;
                if(!group.TryGetValue(pick.Actor,out var list))group[pick.Actor]=list=new();
                list.Add(new(site,"under "+cover+landmark+direction,Meeting(pick.Actor,pick.Home,grid),extra));
            }
        }
        foreach(var (actor,list) in Tales)
            if(list.Count==1 && extras.TryGetValue(actor,out var more))list.AddRange(more);
    }

    private static bool Dark(BookMap m)=>m.Campaign?.Dark??(m.Look==0x6c);
    private static string TerrainName(BookMap home)
    {
        string name=home.Name??"";
        int dot=name.IndexOf(" · ",StringComparison.Ordinal);
        if(dot is 2 or 3 && char.IsDigit(name[1]))name=name[(dot+3)..];
        return name;
    }

    private static string Landscape(BookMap m)=>TerrainName(m) switch
    {
        "Strand"=>" on the strand","The Mire"=>" in the mire","Thornwood"=>" in Thornwood",
        "Crystal Fen"=>" in Crystal Fen","Ash Peaks"=>" in the Ash Peaks","Volcanic badlands"=>" in the badlands",
        "Woods" or "Highlands" or "Meadows" or "Crags" or "Dunes" or "Ruins" or "Reedbeds" or "Field" =>
            " in the "+TerrainName(m).ToLowerInvariant(),
        _=>""
    };

    private static string Meeting(ScriptEvent e,BookMap home,Dictionary<int,RegionAddress> grid)
    {
        string spot=e.Map.StartsWith("map:")?e.Villager.Role=="Wayfarer"?"Roadside":"Outdoors":
            e.Villager.Role=="Shopkeeper"?"Shop":"House";
        string name=TerrainName(home);
        if(grid.TryGetValue(home.Id,out var a) && name.Length>0)
        {
            var group=grid.Values.Where(b=>b.Group==a.Group).ToList();
            int x=2*a.Column-group.Min(b=>b.Column)-group.Max(b=>b.Column);
            int y=2*a.Row-group.Min(b=>b.Row)-group.Max(b=>b.Row);
            string sector=(y<0?"north":y>0?"south":"")+(x<0?"west":x>0?"east":"");
            if(sector.Length>0)name=sector+" "+name.ToLowerInvariant().Replace("the mire","mire");
        }
        return spot+(name.Length==0?"":" · "+name)+(Dark(home)?" · Dark World":"");
    }

    private static string Landmark(BookMap m,Liftable plant,Book terrain)
    {
        var marks=terrain?.Depth?.GetValueOrDefault($"{0x100000+m.Id}/0/{m.Width}/{m.Height}");
        if(marks==null)return "";
        var tiles=m.GetTiles();
        int water=0,trees=0,hills=0,path=0;
        for(int dy=-5;dy<=5;dy++)for(int dx=-5;dx<=5;dx++)
        {
            int x=plant.X+dx,y=plant.Y+dy;
            if(dx*dx+dy*dy>25 || (uint)x>=m.Width || (uint)y>=m.Height ||
               !marks.TryGetValue(y<<16|x,out var mark) || mark==null || mark.Tile!=tiles[y*m.Width+x])continue;
            switch(mark.Terrain)
            {
                case "auto:lake":water++;break;
                case "wild:tree":trees++;break;
                case "auto:hill":case "pass:ridge":case "auto:cliff":hills++;break;
                case "auto:path":path++;break;
            }
        }
        if(water>=4)return " by the lake";
        if(hills>=5)return " near the ridge";
        if(path>=3)return " beside the path";
        if(trees>=4)return " by the trees";
        return "";
    }

    internal static List<EventCommand> GrottoTalk(ScriptEvent actor,List<EventCommand> original)
    {
        if(!Tales.TryGetValue(actor,out var tales))return original;
        int menu=original.FindIndex(TownMenu);
        if(menu<0)return original;
        var added=new List<EventCommand>();
        if(!OfferReport(actor,tales,added))
        {
            var tale=tales.FirstOrDefault(t=>!t.FollowupOnly && Unheard(t));
            if(tale==null)return original;
            AddTale(actor,tale,added);
        }
        // Leave every answer, conditional, quest and merchant transaction
        // in the project's original page intact.
        var result=new List<EventCommand>(original);
        result.InsertRange(menu,added);
        return result;
    }

    private static bool Unheard(Tale tale)
    {
        var file=ModLoader.CoreFileData;
        string key=tale.Site.Key;
        return !file.Get(key,false) && !file.Has(key+".Loot") && !file.Has(key+".Chamber");
    }

    private static void AddTale(ScriptEvent actor,Tale tale,List<EventCommand> added)
    {
        var kind=PeekChamber(tale.Site);
        SayToLink(added,Story(actor,tale,kind).Spoken);
        added.Add(new("grottoTale",tale.Site.Key,(int)kind));
    }

    private static void SayToLink(List<EventCommand> added,string text)
    {
        string line="";
        var lines=new List<string>();
        foreach(string word in text.Split(' ',StringSplitOptions.RemoveEmptyEntries))
        {
            if(line.Length>0 && line.Length+word.Length+1>18){lines.Add(line);line="";}
            line+=(line.Length==0?"":" ")+word;
        }
        if(line.Length>0)lines.Add(line);
        // Split four remaining lines into two pairs. A price or punchline
        // shouldn't need a separate box for just the last word.
        for(int i=0;i<lines.Count;)
        {
            int count=lines.Count-i==4?2:Math.Min(3,lines.Count-i);
            added.Add(EventCommand.Say(lines[i]+(count>1?"[2]"+lines[i+1]:"")+
                (count>2?"[3]"+lines[i+2]:"")));
            i+=count;
        }
    }

    internal static void HeardGrotto(ScriptEvent actor,EventCommand command)
    {
        if(actor==null || !Tales.TryGetValue(actor,out var tales) || command.Arg(0) is <0 or >3 ||
            tales.FirstOrDefault(t=>t.Site.Key==command.T) is not {} tale)return;
        var file=ModLoader.CoreFileData;
        if(file.Get(tale.Site.Key,false) || file.Has(tale.Site.Key+".Chamber"))return;
        var kind=(Chamber)command.Arg(0);
        var story=Story(actor,tale,kind);
        TravelJournal.NoteGrotto(new(tale.Site.Key,story.Title,Speaker(actor).Name,tale.Place,story.Note,0,0,0));
        file.Set(tale.Site.Key+".Witness",actor.Id);
        KeepChamber(tale.Site,kind);
    }

    private static (string Title,string Spoken,string Note) Story(ScriptEvent actor,Tale tale,Chamber kind)
    {
        var speaker=Speaker(actor);
        string who=speaker.Name;
        var traits=speaker.Traits??[];
        bool wary=traits.Any(t=>t is "Shy" or "Superstitious" or "Careful" or "Hushed");
        bool trade=speaker.Role=="Shopkeeper" || traits.Contains("Frugal");
        string where=tale.Where;
        string there=where.Replace(" of here"," of where we met");
        return kind switch
        {
            Chamber.Spring=>("A song below",
                $"I swear I heard singing {where}. "+(wary?"It knew my name. I never sang it.":
                    trade?"I lost count of my change. Twice.":"I joined in. It changed keys."),
                $"{who} heard singing {there}. I wonder if it would answer a whistle."),
            Chamber.Dealer=>("A kettle underground",
                $"A kettle whistled {where}. "+(trade?"Then a voice asked for eight rupees.":
                    wary?"I whispered 'Tea?' Someone whispered 'Shh!'":
                    traits.Contains("Dreamy")?"I brought a cup. Forgot my nerve.":"I asked who's there. It said, 'Milk or sugar?'"),
                $"{who} heard a kettle {there}. I'll bring a few rupees, just in case."),
            Chamber.Runes=>("Three little notes",
                $"Three notes rang out {where}. "+(wary?"I played them back wrong. It hissed.":"I tapped them back. Order matters, I think."),
                $"{who} heard three notes {there}. If I hear them, I'll pay attention to the order."),
            _=>("Loose change",
                $"I heard coins clinking {where}. "+(trade?"I counted twice. Different sum each time.":"I checked my purse. Still empty."),
                $"{who} heard coins rattling {there}. I should have a listen myself.")
        };
    }
}

internal static partial class TravelJournal
{
    internal static void NoteGrotto(Entry note)
    {
        var rows=Read();
        if(!Record(rows,note))return;
        Game.Scripts.SavedValues.Set(Key,rows);
        Page.Reset();
    }
}
