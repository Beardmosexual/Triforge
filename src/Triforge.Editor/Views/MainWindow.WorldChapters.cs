using Avalonia;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;
using PlaceType=Triforge.Modding.PlaceKind;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed record JourneyOptions(int Count,int Rooms,bool Rewards,bool Tools=true);
    private static readonly int[] Numerals=[0x7b6f,0x2c97,0x73e7,0x73cf,0x5bc9,0x79cf,0x79ef,0x7249,0x7bef,0x7bcf];
    private static void ChapterBadge(int number,bool dark,Action<int,int,uint> dot)
    {
        string text=number.ToString();
        int radius=text.Length*2+3;
        for(int y=-5;y<=5;y++)for(int x=-radius;x<radius;x++)
        {
            int edge=Math.Min(5-Math.Abs(y),Math.Min(radius+x,radius-1-x));
            if(edge==0 && Math.Abs(y)==5 && (x==-radius || x==radius-1))continue;
            uint color=edge==0?0x191421u:edge==1?(dark?0xd493f4u:0xfac660u):(dark?0x442354u:0x392338u);
            int u=x+text.Length*2-1;
            if(y is >=-2 and <=2 && u>=0 && u/4<text.Length && u%4<3 &&
                (Numerals[text[u/4]-'0'] & (1<<((2-y)*3+2-u%4)))!=0)color=0xfff9dau;
            dot(x,y,color);
        }
    }
    private static void CampaignMarkers(Picture pic,Continent land,WorldSites sites)
    {
        int preferred=Math.Clamp(pic.Width/190,2,4);
        for(int i=0;i<sites.Chapters.Count;i++)
        {
            var chapter=sites.Chapters[i];
            if(chapter.Dark!=land.Dark)continue;
            var at=chapter.Lot.Door;
            KeepOutline(pic,chapter.Lot,land.Dark);
            int scale=Math.Min(preferred,Math.Max(1,chapter.Lot.Depth/3));
            ChapterBadge(i+1,land.Dark,(u,v,c)=>{
                for(int j=0;j<scale;j++)for(int k=0;k<scale;k++)
                {
                    int x=at.X*5+5+u*scale+k,y=at.Y*5-chapter.Lot.Depth*5/2+v*scale+j;
                    if((uint)x>=pic.Width || (uint)y>=pic.Height)continue;
                    int t=(y*pic.Width+x)*4;
                    pic.Bgra[t]=(byte)c;pic.Bgra[t+1]=(byte)(c>>8);pic.Bgra[t+2]=(byte)(c>>16);
                }
            });
        }
    }
    internal sealed record WorldChapter(bool Dark,WorldLot Lot)
    {
        internal string Side=>Dark?"Dark":"Light";
        internal string Code(Continent plan)=>$"{(char)('A'+Lot.Region%plan.Columns)}{1+Lot.Region/plan.Columns}";
        internal string Location(Continent plan)
        {
            var p=plan.Local(Lot.Region,Lot.Door);
            return $"{Side} World, {Code(plan)}.[3]Entrance at {p.X}, {p.Y}.";
        }
    }

    internal sealed partial class WorldSites
    {
        internal readonly List<WorldChapter> Chapters=new();
        internal JourneyOptions Journey;
        internal WorldTool[] ChapterTools=[];
        internal readonly Dictionary<ItemId,int> RoadRewards=new();
        internal int DoorReturn(int i)=>EntryTool(i)?.Item==ItemId.Hookshot?3:1;

        // Road tools taught by a dungeon belong in its chest. Only unrelated
        // road tools may remain in outdoor chests.
        internal void AssignRoadRewards()
        {
            for(int i=1;i<ChapterTools.Length-1 && ChapterTools[i]!=null;i++)
            {
                var tool=ChapterTools[i];
                int road=Keys.FindIndex(t=>t.Item==tool.Item);
                if(road<0 || RoadRewards.ContainsKey(tool.Item))continue;
                if(Chapters.Take(i).Any(c=>Depth[c.Lot.Region]>road))
                    throw new InvalidOperationException("A dungeon tool would be behind its own road.");
                int chest=Chests.FindIndex(c=>c.Tool?.Item==tool.Item);
                if(chest<0)continue;
                RoadRewards.Add(tool.Item,i);
                Chests[chest]=Chests[chest] with {Tool=null,Prize=ReceiptId.FiftyRupees};
            }
        }
        private void PlanChapters(Continent light,Continent dark,Func<Continent,int,string,bool,bool,bool> place)
        {
            int size=light.Hubs.Length;
            if(Journey.Count<2 || Journey.Count>Math.Min(12,size*(dark==null?1:2)))
                throw new InvalidOperationException("Choose up to one campaign dungeon per map.");
            int max=Depth.Values.Max();
            var random=new Random(light.Seed^0x581ca);
            for(int i=0;i<Journey.Count;i++)
            {
                var land=dark!=null && i%2==1?dark:light;
                int target=(int)Math.Round(i*max/(double)(Journey.Count-1));
                // Start near home, move towards the outer roads, and avoid
                // spending two chapters at the same portal pair where possible.
                // A two-dungeon tour can span a dozen regions. Reserve the
                // donor on the near side even if the itinerary prefers a longer hop.
                // Enchanted roads may be interleaved with the dungeon items.
                // Find the first road needing a tool the player has yet to find.
                int limit=Keys.FindIndex(k=>k.Family==0 && ChapterTools.Skip(i+1).Any(t=>t?.Item==k.Item) &&
                    !ChapterTools.Take(i+1).Any(t=>t?.Item==k.Item));
                if(limit<0)limit=max;
                var candidates=Enumerable.Range(0,size).Where(n=>Depth[n]<=limit &&
                    !Chapters.Any(c=>c.Dark==land.Dark && c.Lot.Region==n))
                    .Select(n=>(n,score:Math.Abs(Depth[n]-target)*6+
                        (i==0 && n==light.Home && light.Wide(n)>=56?30:0)+(Chapters.Any(c=>c.Lot.Region==n)?4:0)+
                        (Chapters.LastOrDefault()?.Lot.Region==n?12:0)+random.NextDouble()))
                    .OrderBy(t=>t.score).ToArray();
                string[] names=["Watch","Keep","Vault","Spire","Sanctum","Bastion","Citadel","Refuge","Tower","Hall","Crown","Fort"];
                // Only when every remaining region is too narrow, extend the
                // bank for a foundation and a short causeway to the road.
                bool TrySites(bool shore,bool full)=>candidates.Any(t=>place(land,t.n,$"{i+1:00} · {Continent.Biome(land.ClimateOf(t.n))} {names[i]}",shore,full));
                if(!TrySites(false,true) && !TrySites(true,true) && !TrySites(false,false) && !TrySites(true,false))
                    throw new InvalidOperationException($"No safe site for dungeon {i+1}. Try fewer dungeons or lower the sea level.");
            }
        }
    }

    private sealed record ChapterRooms(BookPlace Place,DungeonWindow.Level Level,BookMap Field,PixelPoint Door);
    private async Task<ChapterRooms> BuildChapter(RoomBook rooms,EventBook script,int folder,Continent land,BookMap field,
        WorldChapter chapter,int index,JourneyOptions options,GameSprites data,WorldSites sites)
    {
        var tools=sites.ChapterTools;
        var place=WorldPlace(rooms,script,folder,chapter.Lot.Name,PlaceType.Dungeon);
        int bank=place.Floors[0].Bank;
        var looks=Looks(place.Kind);
        if(looks.Count==0)throw new InvalidOperationException("No dungeon styles in this project.");
        int seed=land.Seed+index*6473+178;
        int look=looks[seed%looks.Count].Room;
        // The chapter owns its puzzle sequence, guardian and key placement.
        // Apply the regional identity without scheduling extra trials here.
        var identity=Sanctum.Regional(false,land.ClimateOf(chapter.Lot.Region),chapter.Dark,seed);
        var patrols=DungeonPatrols();
        var regulars=new DungeonDraft.AmbientPatrol(seed,false,patrols);
        string problem=null;
        for(int retry=0;retry<8;retry++)
        {
            int roll=seed+retry*1013;
            var original=new DungeonDraft(0x77,[],[1]);
            original.Generate(roll,options.Rooms,55,28);
            var quest=DungeonQuest.Plan(original,roll,options.Rooms>=8?2:1,1,true);
            if(quest.Problem!=null){problem=quest.Problem;continue;}
            var draft=quest.Layout;
            foreach(int cell in quest.Keys.Keys)draft.Roles[cell]=quest.Runes.ContainsKey(cell)?DungeonDraft.Purpose.Rest:DungeonDraft.Purpose.Treasure;
            draft.Roles[quest.Goal]=DungeonDraft.Purpose.Rest;
            draft.Roles[quest.BossKey]=DungeonDraft.Purpose.Rest;
            if(DungeonWindow.VaultTool(tools,index)!=null)draft.Styles[quest.BossKey]=1;
            var settings=new DungeonDraft.Settings(roll,retry<5?52:0,retry<5?38:0,30,0,0);
            var layout=draft.Furnish(settings,_ro.Get(look).FloorByte,NewHeader(_props.Header(look)),patrols,MiddlePlace,[]);
            var level=new DungeonWindow.Level(0,bank,draft,layout){Chapter=index,Quest=quest};
            DungeonWindow.DressQuest(this,level,true,roll,data,tools);
            if(quest.Problem!=null)throw new InvalidOperationException(quest.Problem);
            if(level.Boss<0 || draft.Distances().Count!=layout.Count)continue;
            DungeonArchitecture.Dress(level,roll,settings.Style,settings.Decor);
            DungeonKeys.FinishQuest(level);
            DungeonWindow.PlanVault([level],tools);
            if(quest.Problem!=null){problem=quest.Problem;continue;}
            DungeonItems.Populate([level],0,0,settings,patrols,
                reserved:sites.Keys.Select(k=>k.Item),campaign:tools.Select(t=>t?.Item??ItemId.None).ToArray());
            identity.Dress(level,false,settings.Decor,artOnly:true);
            ChamberDetails.Furnish(level,settings,identity);
            var stage=new List<BookRoom>();
            foreach(var (cell,r) in layout.OrderBy(k=>k.Key==draft.Start?-1:k.Key))
            {
                int id=level.Id(cell);
                problem=await GameEngine.RoomTablesFull(id,r.Header,r.Shape);
                if(!string.IsNullOrEmpty(problem))break;
                var pic=await GameEngine.Room(id,r.Header,r.Shape);
                List<(int,int)> checks=[];
                if(cell==draft.Start)checks.AddRange([(15,26),(16,26),(15,28),(16,28)]);
                if(quest.Runes.ContainsKey(cell))checks.AddRange([(10,15),(15,15),(20,15),(15,20)]);
                problem=pic?.ByTheGame==true?draft.CheckPaths(cell,r,pic.Attributes,false,checks,regulars):"Cannot render room.";
                if(!string.IsNullOrEmpty(problem))break;
                var sprites=new List<byte>{0};
                foreach(var g in r.Guards){sprites.Add(g.B0);sprites.Add(g.B1);sprites.Add(g.Type);}
                sprites.Add(255);
                var line=new BookRoom{Id=id,Place=place.Id,Music=(int)DepthSong(false,identity.Motif,chapter.Dark || identity.Warped),
                    Relief=r.Relief,Regent=r.Regent,Name=cell==draft.Start?"Entrance":r.Name+" "+stage.Count,
                    Header=Convert.ToHexString(r.Header),Data=Convert.ToHexString(r.Shape.Encode(out _)),
                    Sprites=Convert.ToHexString(sprites.ToArray()),Secrets="FFFF"};
                foreach(var item in r.Loot)line.Chests.Add([(int)item,0]);
                stage.Add(line);
            }
            if(stage.Count!=draft.Rooms.Count)continue;
            rooms.Rooms.AddRange(stage);
            foreach(var line in stage)rooms.SetOverlay(line.Id,identity.Sky);
            return new(place,level,field,land.Local(chapter.Lot.Region,chapter.Lot.Door));
        }
        throw new InvalidOperationException(chapter.Lot.Name+" · "+(problem??"Shuffle to try another locked route."));
    }

    private void LinkChapters(Continent plan,EventBook book,ChapterRooms[] built,GameSprites data,int home,List<WorldBatch> batches)
    {
        var sites=plan.Sites;
        var exits=built.Select((b,i)=>new DungeonWindow.QuestExit(3,b.Field.Id,b.Door.X,b.Door.Y+sites.DoorReturn(i))).ToList();
        DungeonWindow.WriteJourney(this,book,built.Select(b=>b.Place).ToList(),built.Select(b=>b.Level).ToList(),
            exits,true,sites.Journey.Rewards,data,sites.ChapterTools);
        for(int i=0;i<built.Length;i++)
        {
            var b=built[i];int first=b.Level.Id(b.Level.Draft.Start);
            foreach(var (cell,room) in b.Level.Rooms)WritePassage(book,b.Level.Id(cell),room.Passage);
            var field=EventBook.FieldKey(b.Field.Id);
            for(int k=0;k<2;k++)
            {
                var enter=new ScriptEvent{Id=book.NewEventId(),Map=field,X=b.Door.X+k,Y=b.Door.Y,Name="Enter · "+b.Place.Name};
                var page=enter.Pages[0];
                if(sites.EntryTool(i) is {} tool)
                {
                    enter.RoadGate=new RoadTrial(tool.Item,1,k);
                    page.Trigger=EventTrigger.Action;page.FixedFacing=true;page.Stepping=false;
                    Tell(page.Commands,$"A seal hums here. {tool.Barrier}. Face north and press Y.");
                    page=new EventPage{Switch1=built[i-1].Place.GuardianSwitch,Item=tool.PageItem,SelfSwitch="A"};
                    enter.Pages.Add(page);
                }
                else if(i>0)
                {
                    page.Priority=EventPriority.Below;page.Trigger=EventTrigger.Action;
                    Tell(page.Commands,"The seal bears the mark of the guardian of "+sites.Chapters[i-1].Lot.Name.Split(" · ").Last()+".");
                    page=new EventPage{Switch1=built[i-1].Place.GuardianSwitch};enter.Pages.Add(page);
                }
                page.Priority=EventPriority.Below;page.Trigger=EventTrigger.Touch;
                page.Commands.Add(new("transfer",null,2,first,15+k,26,1,1));
                book.Events.Add(enter);
                var leave=new ScriptEvent{Id=book.NewEventId(),Name="Leave · "+b.Place.Name,
                    Map=EventBook.MapKey(true,first),X=15+k,Y=28};
                leave.Pages[0].Priority=EventPriority.Below;leave.Pages[0].Trigger=EventTrigger.Touch;
                leave.Pages[0].Commands.Add(new("transfer",null,3,b.Field.Id,b.Door.X+k,b.Door.Y+sites.DoorReturn(i),2,1));
                book.Events.Add(leave);
            }
        }
        foreach(var batch in batches)
        for(int n=0;n<batch.Fields.Count;n++)
        {
            var field=batch.Fields[n];
            int index=Array.FindIndex(built,b=>b.Field.Id==field.Id);
            var chapter=index>=0?built[index]:null;
            var code=$"{(char)('A'+n%plan.Columns)}{1+n/plan.Columns}";
            field.Campaign=new(home,batch.Plan.Dark,code,index+1,chapter?.Door.X??0,chapter?.Door.Y??0){Quiet=sites.Natural};
        }
    }

    // Recheck both halves of each entrance after side sites have been added.
    // Use the saved room IDs and event pages, including the opposite world's returns.
    private static void CheckChapter(int index,WorldChapter chapter,Continent land,BookMap map,HashSet<PixelPoint> seen,
        RoomBook rooms,EventBook events,ScriptEvent[] local,int[] flags,int[] required,WorldSites sites)
    {
        var p=land.Local(chapter.Lot.Region,chapter.Lot.Door);
        void Need(bool ok,string problem)
        {
            if(!ok)throw new InvalidOperationException($"World not applied. {chapter.Lot.Name} · {problem}");
        }
        var place=rooms.Places.SingleOrDefault(q=>q.CampaignMap==map.Id && q.GuardianSwitch>0);
        Need(place!=null && place.Name==chapter.Lot.Name && rooms.Room(place.BossRoom)?.Place==place.Id,
            "Missing guardian or incorrect campaign map.");
        flags[index]=place.GuardianSwitch;
        var tool=sites.EntryTool(index);
        int landing=p.Y+sites.DoorReturn(index);
        Need(map.Campaign is {} mark && mark.Gate==index+1 && mark.X==p.X && mark.Y==p.Y &&
            mark.Dark==chapter.Dark && mark.Region==chapter.Code(land),"Incorrect guide marker.");
        int first=-1;
        for(int k=0;k<2;k++)
        {
            var gate=local.SingleOrDefault(e=>e.X==p.X+k && e.Y==p.Y);
            Need(gate?.Pages.Count==(index==0?1:2) && seen.Contains(new(p.X+k,landing)),"Blocked threshold.");
            var open=gate.Pages.Last();
            if(k==0)required[index]=open.Switch1;
            Need(open.Trigger==EventTrigger.Touch && open.Priority==EventPriority.Below && open.Switch1==required[index] &&
                open.Switch2==0 && open.Variable==0 &&
                (tool==null?gate.RoadGate==null && open.Item<0 && string.IsNullOrEmpty(open.SelfSwitch):
                    gate.RoadGate==new RoadTrial(tool.Item,1,k) && open.Item==tool.PageItem && open.SelfSwitch=="A") &&
                (index==0 || gate.Pages[0].Trigger==EventTrigger.Action && gate.Pages[0].Commands.All(c=>c.Op=="say" || c.Op=="text")),
                "Broken seal.");
            var enter=open.Commands.SingleOrDefault();
            Need(enter?.Op=="transfer" && enter.Arg(0)==2 && rooms.Room(enter.Arg(1))?.Place==place.Id &&
                enter.Arg(2)==15+k && enter.Arg(3)==26 && (k==0 || first==enter.Arg(1)),"Wrong entrance.");
            first=enter.Arg(1);
            Need(events.Events.Any(e=>e.Map==EventBook.MapKey(true,first) && e.X==15+k && e.Y==28 &&
                e.Pages.Any(a=>a.Trigger==EventTrigger.Touch && a.Commands.Any(c=>c.Op=="transfer" && c.Arg(0)==3 &&
                    c.Arg(1)==map.Id && c.Arg(2)==p.X+k && c.Arg(3)==landing))),"Missing walk back to the field.");
        }
        var victory=events.Events.Where(e=>e.Map==EventBook.MapKey(true,place.BossRoom)).SelectMany(e=>e.Pages)
            .SingleOrDefault(a=>a.Trigger==EventTrigger.Autorun && a.Switch1==place.GuardianSwitch);
        bool final=index==flags.Length-1;
        Need(victory!=null && victory.Commands.Any(c=>c.Op=="endgame")==final &&
            (final || victory.Commands.Any(c=>c.Op=="transfer" && c.Arg(0)==3 && c.Arg(1)==map.Id &&
                c.Arg(2)==p.X && c.Arg(3)==landing)),"Incorrect guardian return or ending.");
        DungeonWindow.CheckVault(events,place,sites.ChapterTools,index,
            rooms.Rooms.Where(r=>r.Place==place.Id).Select(r=>r.Id),
            rooms.Rooms.SingleOrDefault(r=>r.Place==place.Id && r.Chests.Any(c=>c[0]==(int)ReceiptId.BigKey))?.Id??-1);
    }
}
