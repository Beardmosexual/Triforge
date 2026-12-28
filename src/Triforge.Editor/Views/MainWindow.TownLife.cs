using Avalonia;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;
using Kind=Triforge.Modding.PlaceKind;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // Generate ordinary editable commands. Nothing in the runtime needs to
    // parse an English direction, a map name, or a character's job title.
    private static void Tell(List<EventCommand> c,string text)
    {
        var rows=new List<string>();string row="";
        foreach(var word in text.Split(' ',StringSplitOptions.RemoveEmptyEntries))
        {
            if(row.Length>0 && row.Length+word.Length+1>18){rows.Add(row);row="";}
            row+=(row.Length==0?"":" ")+word;
        }
        if(row.Length>0)rows.Add(row);
        foreach(var chunk in rows.Chunk(3))c.Add(EventCommand.Say(chunk[0]+
            (chunk.Length>1?"[2]"+chunk[1]:"")+(chunk.Length>2?"[3]"+chunk[2]:"")));
    }

    private sealed record District(BookMap Map,PixelPoint Origin,PixelPoint Hub,string Land,bool Night)
    {
        internal string Key=>EventBook.FieldKey(Map.Id);
    }
    private sealed record Address(District Region,PixelPoint Point)
    {
        internal int Distance(Address other)=>Math.Abs(Point.X+Region.Origin.X-other.Point.X-other.Region.Origin.X)+
            Math.Abs(Point.Y+Region.Origin.Y-other.Point.Y-other.Region.Origin.Y)+(Region.Night==other.Region.Night?0:64);
        internal static string Compass(int x,int y)
        {
            if(x==0 && y==0)return "here";
            return (Math.Abs(y)*3<Math.Abs(x)?"":y>0?"south":"north")+
                (Math.Abs(x)*3<Math.Abs(y)?"":x>0?"east":"west");
        }
        internal string From(Address here)
        {
            if(here.Region==Region)
            {
                int dx=Point.X-here.Point.X,dy=Point.Y-here.Point.Y;
                if(Math.Abs(dx)+Math.Abs(dy)<2)return "right here";
                return Compass(dx,dy)+" of here";
            }
            int x=Region.Origin.X-here.Region.Origin.X,y=Region.Origin.Y-here.Region.Origin.Y;
            string cross=here.Region.Night==Region.Night?"":Region.Night?"across the mirror in the Dark World, ":"back in the Light World, ";
            var part=Compass(Point.X-Region.Map.Width/2,Point.Y-Region.Map.Height/2);
            string corner=part=="here"?"near the middle":"on the "+part+" side";
            return cross+(x==0 && y==0?"":Compass(x,y)+" of here, ")+corner+" of "+Region.Land;
        }
    }
    private sealed record Local(ScriptEvent Actor,Address At)
    {
        internal VillagePerson Person=>Actor.Villager;
        internal string Name=>Person.Name;
        internal bool Shop=>Person.Role=="Shopkeeper";
    }
    private sealed record Lead(Address At,string What,string Detail,ItemId Item=ItemId.None,string Treasure=null,int RoadKey=-1);
    private sealed record GateStory(Address At,string Title,int Flag,int Order,string Prize);
    private sealed record Stock(ItemId Item,ReceiptId Gift,string Name,string Pitch);
    // None of these can open a campaign road or substitute for a dungeon key.
    private static readonly Stock[] Specials=[
        new(ItemId.FireRod,ReceiptId.FireRod,"Fire Rod","It lights a room. It can also remove a room."),
        new(ItemId.Boomerang,ReceiptId.Boomerang,"Boomerang","Sold it twice. Keeps coming back."),
        new(ItemId.CaneOfByrna,ReceiptId.CaneOfByrna,"Cane of Byrna","A shield you can walk around in. Mind your magic."),
        new(ItemId.BugNet,ReceiptId.BugNet,"Bug Net","I caught a fairy once. She negotiated her release."),
        new(ItemId.Cape,ReceiptId.Cape,"Magic Cape","Fits everybody. Hard to tell once it's on.")];

    private void WriteTownLife(List<WorldBatch> batches,HashSet<int> oldPeople,bool fresh,WorldTally tally)
    {
        var districts=new List<District>();
        foreach(var batch in batches)
        for(int n=0;n<batch.Fields.Count;n++)
        {
            var a=batch.Plan;
            int kind=a.ClimateOf(n);
            string land=kind switch{6=>"the desert",8=>"the woods",12=>"the mire",_=>"the "+Continent.Biome(kind).ToLowerInvariant()};
            districts.Add(new(batch.Fields[n],a.Origin(n),a.Local(n,a.Hubs[n]),land,a.Dark));
        }
        var sites=batches[0].Plan.Sites;
        var board=new TownBoard(this,_book,_places,districts,oldPeople);
        if(fresh && sites!=null)
        {
            foreach(var chest in sites.Chests.Where(c=>c.Tool!=null))
            {
                var at=new Address(districts[chest.Region],batches[0].Plan.Local(chest.Region,chest.Cell));
                var clue=new Lead(at,"a chest","They hid the "+chest.Tool.Label+" there. "+chest.Tool.Barrier+".",chest.Tool.Item,chest.Tool.Label,chest.Tool.Key);
                board.Leads.Add(clue);
                board.Roads.Add(clue);
            }
        }
        if(fresh && batches[0].Plan.Legend>0)
            {
                board.Atlas=batches;
                board.Tally=tally;
            }
            board.Write(fresh,sites,home:batches[0].Fields[batches[0].Plan.Home].Id);
    }

    private void WriteVillageLife(EventBook events,RoomBook rooms,int field,HashSet<int> oldPeople)
    {
        if(_project.Map(field) is not {} map)return;
        var d=new District(map,default,new(map.Width/2,map.Height/2),"the village",_decor.WorldPairs?.Any(p=>p.Dark==field)==true);
        new TownBoard(this,events,rooms,[d],oldPeople).Write(false,null);
    }

    private sealed partial class TownBoard(MainWindow owner,EventBook book,RoomBook rooms,List<District> fields,HashSet<int> oldPeople)
    {
        internal readonly List<Lead> Leads=new();
        internal readonly List<Lead> Roads=new();
        private readonly List<GateStory> Gates=new();
        private int? IceWitness;
        private readonly List<Local> People=new();
        private readonly Dictionary<int,Stock> Shops=new();
        private readonly Dictionary<int,Address> Doors=new();
        private readonly Dictionary<int,Errand> Jobs=new();
        private readonly Dictionary<int,Errand> Contacts=new();
        private readonly HashSet<int> Guides=new();
        private readonly Dictionary<District,List<PixelPoint>> Clearings=new();

        internal int Write(bool fresh,WorldSites sites,bool retrofit=false,int home=-1)
        {
            bool frost=false;
            // The nine shuffled trial tools belong to the dungeons. Never
            // put one on a merchant or in a side cave on a campaign save.
            bool campaign=rooms.Places.Any(p=>p.GuardianSwitch>0);
            var wares=Specials.Where(t=>!campaign || t.Item is ItemId.BugNet or ItemId.CaneOfByrna or ItemId.Cape).ToArray();
            var mapIndex=fields.ToDictionary(f=>f.Key);
            foreach(var e in book.Events)
            {
                if(!mapIndex.TryGetValue(e.Map,out var area) || e.Name?.StartsWith("Enter · ")!=true)continue;
                var transfer=e.Pages.Where(p=>p.Trigger==EventTrigger.Touch).SelectMany(p=>p.Commands)
                    .FirstOrDefault(c=>c.Op=="transfer" && c.Arg(0)==2);
                if(transfer==null || rooms.Room(transfer.Arg(1)) is not {} room || rooms.Place(room.Place) is not {} place)continue;
                var at=new Address(area,new(e.X,e.Y));
                if(!Doors.TryAdd(room.Id,at) || place.Kind==Kind.House)continue;
                if(place.GuardianSwitch>0)
                {
                    int step=area.Map.Campaign?.Gate??0;
                    // Use actual placed chests. Repeat challenges sometimes reuse a
                    // tool from an earlier vault without placing another copy.
                    string prize=null;
                    var keys=rooms.Rooms.Where(r=>r.Place==place.Id).Select(r=>EventBook.MapKey(true,r.Id)).ToHashSet();
                    var cache=book.Events.FirstOrDefault(v=>keys.Contains(v.Map) && v.Name?.StartsWith("Tool chest · ")==true);
                    if(cache!=null && sites!=null && step>0 && step<sites.ChapterTools.Length)
                        prize=sites.ChapterTools[step]?.Label;
                    else if(cache?.Pages.LastOrDefault()?.Item is >0 and var item && Enum.IsDefined((ItemId)item))
                        prize=EventCommands.Spaced(((ItemId)item).ToString());
                    Gates.Add(new(at,place.Name.Split(" · ").Last(),place.GuardianSwitch,step,prize));
                    continue;
                }
                bool cave=place.Kind==Kind.Cave;
                if(cave && !frost && (rooms.Rooms.Any(r=>r.Place==place.Id &&
                    owner._rm.ChestsOf(r.Id).Any(c=>c.Item==(int)ReceiptId.IceRod)) ||
                    fresh && !campaign && HideIceRod(place)))
                {
                    Leads.Insert(0,new(at,"a cave","",ItemId.IceRod));
                    frost=true;
                }
                else
                {
                    var cells=rooms.Rooms.Where(r=>r.Place==place.Id).ToArray();
                    string detail=cells.Any(r=>owner._rm.ChestsOf(r.Id).Count>0)?"There's a chest inside. Someone went to a lot of trouble to keep it there.":
                        cells.Length>1?"There's more than one chamber in there.":"It's a good place to lose a tail.";
                    Leads.Add(new(at,cave?"a cave":"a dungeon",detail));
                }
            }
            Gates.Sort((a,b)=>a.Order.CompareTo(b.Order));
            foreach(var e in book.Events.Where(e=>e.Villager!=null))
            {
                if(!Doors.TryGetValue(e.Villager.Home,out var at))continue;
                if(e.Map==at.Region.Key)at=new(at.Region,new(e.X,e.Y));
                else if(e.Map!=EventBook.MapKey(true,e.Villager.Home))continue;
                People.Add(new(e,at));
            }
            if((fresh || retrofit) && (Gates.Count>0 || sites?.Keys.Count>0))
            {
                // Even a campaign generated without settlements needs someone
                // to ask. Keep the guide away from travel and spawning tiles.
                foreach(var area in fields)
                {
                    var local=People.FirstOrDefault(p=>!oldPeople.Contains(p.Actor.Id) && p.At.Region==area && p.Actor.Map==area.Key && p.Actor.RescuedFrom==0);
                    if(local==null && fresh && (area.Map.Campaign is {Gate:>0} || area.Map.Id==home ||
                        Roads.Any(l=>l.At.Region==area)))
                        local=AddTraveler(area);
                    local??=People.FirstOrDefault(p=>!oldPeople.Contains(p.Actor.Id) && p.At.Region==area && p.Actor.RescuedFrom==0);
                    if(local!=null)Guides.Add(local.Actor.Id);
                }
            }
            var cast=People.Where(p=>!oldPeople.Contains(p.Actor.Id)).ToArray();
            if(cast.Length==0 && Atlas==null)return 0;
            // Keep at least one witness close to the ice cave.
            if(Leads.FirstOrDefault(l=>l.Item==ItemId.IceRod) is {} ice)
                IceWitness=cast.Where(p=>!Guides.Contains(p.Actor.Id) || Gates.Count==0)
                    .MinBy(p=>p.At.Distance(ice.At))?.Actor.Id;
            int counter=0;
            foreach(var p in cast.Where(p=>p.Shop))Shops[p.Actor.Id]=wares[counter++%wares.Length];
            if(Atlas!=null)WriteLegends(cast,home);
            // A resident away from home must never be an errand contact.
            PlanJobs(cast.Where(p=>!Returning.Contains(p.Actor.Id)).ToArray(),fresh || retrofit);
            foreach(var p in cast)WriteLines(p);
            return cast.Length;
        }

        private bool HideIceRod(BookPlace place)
        {
            // Only an ordinary consumable in a brand-new cave. Leave all
            // key slots, big chests, dungeon prizes and existing maps intact.
            foreach(var r in rooms.Rooms.Where(r=>r.Place==place.Id).OrderByDescending(r=>r.Id))
            {
                var list=owner._rm.ChestsOf(r.Id);
                int i=list.FindIndex(c=>!c.Big && (ReceiptId)c.Item is ReceiptId.OneRupee or ReceiptId.FiveRupees
                    or ReceiptId.TwentyRupees or ReceiptId.FiftyRupees or ReceiptId.ThreeBombs or ReceiptId.TenBombs or ReceiptId.TenArrows);
                if(i<0)continue;
                list[i]=list[i] with {Item=(int)ReceiptId.IceRod};
                owner._rm.SetChests(r.Id,list);
                return true;
            }
            return false;
        }

        private Local AddTraveler(District field)
        {
            var free=OpenGround(field);
            var pos=free.FirstOrDefault();
            if(pos==default)return null;
            free.RemoveAll(q=>Math.Abs(q.X-pos.X)+Math.Abs(q.Y-pos.Y)<4);
            NewVillager(book,0,field.Key,pos,"Wayfarer",new Random(field.Map.Id*127+field.Hub.X*47),[],night:field.Night);
            var ev=book.Events.Last();
            ev.Pages[0].Through=true;
            var who=new Local(ev,new(field,pos));People.Add(who);
            return who;
        }

        private List<PixelPoint> OpenGround(District area)=>Clearings.TryGetValue(area,out var ready)?ready:
            AvailableGround(area,owner._project,owner._decor);

        private List<PixelPoint> AvailableGround(District area,WorldBook project,DecorBook decor)
        {
            var map=area.Map;
            var pixels=map.GetTiles();
            var types=project.Tilesets?.FirstOrDefault(t=>t.Id==map.Tileset)?.Types;
            var upper=BookUpper.Decode(map.Upper,map.Width*map.Height);
            var marks=decor.Depth.GetValueOrDefault($"{FieldKey(map.Id)}/0/{map.Width}/{map.Height}");
            var stops=new HashSet<PixelPoint>();
            var near=new HashSet<PixelPoint>();
            void Exclude(int x,int y,int r)
            {
                for(int j=-r;j<=r;j++)for(int i=-r;i<=r;i++)near.Add(new(x+i,y+j));
            }
            foreach(var e in book.Events)
            {
                if(e.Map==area.Key)
                {
                    Exclude(e.X,e.Y,e.Encounter!=null || e.RoadGate!=null || e.Pages.FirstOrDefault()?.Sprite==(int)SpriteId.Whirlpool?4:2);
                    if(e.Pages.Any(p=>p.Trigger==EventTrigger.Touch || p.Priority==EventPriority.Same))stops.Add(new(e.X,e.Y));
                    if(e.RoadGate is {Gap:>0} gate)
                        for(int j=1;j<=gate.Gap;j++)stops.Add(new(e.X-j*gate.DX,e.Y-j*gate.DY));
                }
                foreach(var c in e.Pages.SelectMany(p=>p.Commands))
                    if(c.Op=="transfer" && c.Arg(0)==3 && c.Arg(1)==map.Id)Exclude(c.Arg(2),c.Arg(3),2);
            }
            Exclude(area.Hub.X,area.Hub.Y,2);
            var seen=new HashSet<PixelPoint>();var todo=new Queue<PixelPoint>();
            todo.Enqueue(area.Hub);
            while(todo.TryDequeue(out var p))
            {
                if((uint)p.X>=map.Width || (uint)p.Y>=map.Height || seen.Contains(p) || stops.Contains(p))continue;
                int i=p.Y*map.Width+p.X,t=pixels[i]-BookMap.OwnBase;
                if(types==null || (uint)t>=types.Length || types[t]!=0)continue;
                var m=marks?.GetValueOrDefault(p.Y<<16|p.X);
                if(m?.Surface>0 || m?.WaterArt==true || m?.Crossing!=null)continue;
                seen.Add(p);
                todo.Enqueue(new(p.X-1,p.Y));todo.Enqueue(new(p.X+1,p.Y));
                todo.Enqueue(new(p.X,p.Y-1));todo.Enqueue(new(p.X,p.Y+1));
            }
            // Crowded maps may have no empty six-tile clearing. A story stone
            // has no solid body, so a single reachable, unoccupied tile suffices.
            if(Atlas!=null)
                Fallbacks[area]=seen.Where(p=>p.X>1 && p.Y>1 && p.X<map.Width-2 && p.Y<map.Height-2 &&
                    p!=area.Hub && (seen.Contains(new(p.X,p.Y+1)) || seen.Contains(new(p.X+1,p.Y))) &&
                    marks?.GetValueOrDefault(p.Y<<16|p.X) is {Stamp:null,Rise:0,Terrain:"wild:soil" or "auto:path" or "wild:plant"})
                    .OrderBy(p=>near.Contains(p)).ThenBy(p=>upper[p.Y*map.Width+p.X]>=0)
                    .ThenBy(p=>Math.Abs(p.X-area.Hub.X)+Math.Abs(p.Y-area.Hub.Y)).ThenBy(p=>p.Y).ThenBy(p=>p.X).ToList();
            bool Clear(PixelPoint p)=>seen.Contains(p) && !near.Contains(p) && p.X>=2 && p.Y>=2 &&
                p.X<map.Width-2 && p.Y<map.Height-2 && upper[p.Y*map.Width+p.X]<0 &&
                marks?.GetValueOrDefault(p.Y<<16|p.X) is {Terrain:"wild:soil",Stamp:null,Rise:0};
            return Clearings[area]=seen.Where(p=>Clear(p) && seen.Contains(new(p.X,p.Y+1)) &&
                seen.Contains(new(p.X+1,p.Y)) && seen.Contains(new(p.X-1,p.Y)) && seen.Contains(new(p.X,p.Y-1)) &&
                seen.Contains(new(p.X-1,p.Y+1)) && seen.Contains(new(p.X+1,p.Y+1)))
                .OrderBy(p=>Math.Abs(p.X-area.Hub.X)+Math.Abs(p.Y-area.Hub.Y)).ThenBy(p=>p.Y).ThenBy(p=>p.X).ToList();
        }
    }
}
