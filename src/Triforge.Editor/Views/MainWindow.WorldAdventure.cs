using Avalonia;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;
using PlaceType=Triforge.Modding.PlaceKind;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class ShapeWindow
    {
        internal async Task DrawWorldLot(WorldLot lot,int home,int chapter=0,bool dark=false,Sanctum caveTheme=null)
        {
            var p=lot.Door;
            if(lot.Kind==WorldSites.Cavern)
            {
                var raw=CaveArt(p,new(lot.Width,lot.Depth,false),caveTheme);
                foreach(var (x,y,k) in Panels(p,lot.Width))
                {
                    if(raw[k]==null)continue;
                    var at=new PixelPoint(x,y);
                    var m=Output[at];
                    // The world planner reserved the entire headland. Keep
                    // the cut slopes around the mouth and all clear approaches.
                    var pixels=CaveLayer(raw[k],GroundPixels(m.Tile));
                    int mask=y==p.Y?0:CaveMask(raw[k]);
                    int tile=Variant(pixels,mask==0x1111?1:0);
                    if(m.Detail>=0)Canopy[at]=-1;
                    Output[at]=CaveMark(m,tile,m.Tile,p.Y,home,mask,false);
                }
                return;
            }
            if(lot.Kind==WorldSites.Fortress)
            {
                // The keep already has a full gatehouse. Only compact lots
                // need a separate arch pasted over their foundation.
                if(lot.Width>=8)
                {
                    await Monument(lot,home,dark,chapter);
                    return;
                }
                int size=lot.Width;
                var art=size==6?
                    DungeonFront(_masonry??=await LoadMasonry(),6,null,chapter):await StoneGate();
                foreach(var (x,y,k) in Panels(p,size))
                {
                    if(art[k]==null)continue;
                    var at=new PixelPoint(x,y);
                    var m=Output[at];
                    var pixels=art[k].ToArray();var ground=GroundPixels(m.Tile);
                    if(dark && size==6)NightStone(pixels,home);
                    for(int i=0;i<256;i++)if(pixels[i]>>24<128)pixels[i]=ground[i];
                    // The editor still numbers its overview. In play, carve
                    // a luminous jewel into the lintel above a guardian.
                    if(chapter>0 && size==4)for(int v=-5;v<=5;v++)for(int u=-4;u<=4;u++)
                    {
                        int dx=u+16-(x-p.X)*16,dy=v-35-(y-p.Y)*16;
                        int edge=Math.Abs(u)*5+Math.Abs(v)*4;
                        if(edge>20 || (uint)dx>=16 || (uint)dy>=16)continue;
                        uint color=edge>15?0x251b27u:edge>10?0xb78350u:
                            u<=0 && v<=0?0xfff6ceu:dark?(u>0?0xb36ce1u:0x7442acu):(u>0?0x54e6c6u:0x188492u);
                        pixels[dy*16+dx]=Gem(color);
                    }
                    Output[at]=new(Variant(pixels,k<art.Length-2?1:0),p.Y,"dungeon:gate","dungeon:"+home,m.Tile,
                        Biome:m.Biome,GroundSource:m.GroundSource);
                }
                return;
            }
            _masonry??=await LoadMasonry();
            int roof=lot.Finish is 1 or 2?3:1+Noise(p.X,p.Y,957)%3;
            var h=new House(p.X-(lot.Width-2)/2,p.Y,lot.Width,lot.Depth,lot.Kind,lot.Floors,roof,0,Guid.NewGuid().ToString("N"),lot.Finish);
            var facade=DrawBuilding(h);
            DressStructure(facade,h,h.Finish);
            foreach(var at in h.Cells())
            {
                var m=Output[at];
                var pixels=new uint[256];
                for(int j=0;j<16;j++)Array.Copy(facade,((at.Y-h.Top)*16+j)*h.Width*16+(at.X-h.X)*16,pixels,j*16,16);
                bool solid=at.Y>h.Top && at.Y<h.Front;
                Output[at]=m with{Tile=solid?Variant(GroundPixels(m.Tile),1):m.Tile,Crown=Variant(pixels),Under=m.Tile,
                    Terrain="structure",Stamp=h.Id,Foot=h.Front,Design=new(h.Kind,h.Floors,roof,0,h.Depth,m.Terrain,h.Finish,home)};
            }
        }
    }

    private readonly Dictionary<(ItemId,int,bool),Avalonia.Media.IImage> _roadIcons=new();
    private Avalonia.Media.IImage RoadMarker(ItemId tool,int family,bool geographic)
    {
        if(_roadIcons.TryGetValue((tool,family,geographic),out var image))return image;
        var stamp=family==0?RoadArt.Marker(tool,geographic):EnchantedRoadArt.Marker(family);
        var px=stamp.GetPixels();
        var bgra=new byte[px.Length*4];
        for(int i=0;i<px.Length;i++)
        {
            bgra[i*4]=(byte)(px[i]>>16);
            bgra[i*4+1]=(byte)(px[i]>>8);
            bgra[i*4+2]=(byte)px[i];
            bgra[i*4+3]=(byte)(px[i]>>24);
        }
        return _roadIcons[(tool,family,geographic)]=Controls.Bitmaps.From(bgra,stamp.Width,stamp.Height);
    }

    private static void WorldTreasure(EventBook script,int field,PixelPoint p,WorldChest chest,int seed,int reserved)
    {
        var ev=new ScriptEvent{Id=script.NewEventId(),Name="Chest · "+(chest.Tool?.Label??chest.Prize.ToString()),
            Map=EventBook.FieldKey(field),X=p.X,Y=p.Y};
        var closed=ev.Pages[0];
        closed.Trigger=EventTrigger.Action;closed.Sprite=(int)SpriteId.PurpleChest;closed.FixedFacing=true;
        closed.Stepping=false;
        if(chest.Charm>0)
        {
            ev.Name=chest.Charm==1?"Chest · Wolf Charm":"Chest · Crow Charm";
            closed.Commands.Add(new("charm",null,chest.Charm,1));
        }
        else if(chest.Tool is {Family:>0} key)
            closed.Commands.Add(new("relic",key.Barrier,seed,90000+key.Family,key.Family));
        else if(chest.Relic>=0)
        {
            ev.Name="Chest · Enchanted gear "+(chest.Relic+1);
            closed.Commands.Add(new("relic",null,seed,chest.Relic,0,reserved));
        }
        else closed.Commands.Add(EventCommand.Give(chest.Prize));
        var empty=new EventPage{Priority=EventPriority.Below,Trigger=EventTrigger.Call};
        // A required chest stays available until the inventory confirms
        // receipt. Never seal it on a timed-out or interrupted handoff.
        if(chest.Tool!=null){empty.Item=chest.Tool.PageItem;empty.GearFamily=chest.Tool.Family;}
        else
        {
            closed.Commands.Add(new("selfswitch",null,0,1));
            empty.SelfSwitch="A";
        }
        ev.Pages.Add(empty);
        script.Events.Add(ev);
    }

    private static void WorldBarrier(ScriptEvent ev,WorldSites sites,WorldTool tool,Continent plan,int face,int lane)
    {
        ev.RoadGate=new RoadTrial(tool.Item,face,lane,tool.Family);
        var open=ev.Pages[0];open.Item=tool.PageItem;open.GearFamily=tool.Family;open.SelfSwitch="A";
        var obstacle=new EventPage{FixedFacing=true,Stepping=false,Trigger=EventTrigger.Action};
        Tell(obstacle.Commands,tool.Barrier+". "+(tool.Family>0?tool.Label+" on Y. Free cast.":"Face it and press Y."));
        ev.Pages.Insert(0,obstacle);
        ev.Name+=" · "+tool.Label;
    }

    private static BookPlace WorldPlace(RoomBook rooms,EventBook script,int folder,string name,PlaceType type)
    {
        int bank=FreeRoomBanks(rooms,script).FirstOrDefault(-1);
        if(bank<0)throw new InvalidOperationException("No free room bank. Try a smaller world or turn off caves or towns.");
        int id=Math.Max(rooms.NextPlaceId,rooms.Places.Select(p=>p.Id).DefaultIfEmpty().Max()+1);
        var place=new BookPlace{Id=id,Name=name,Folder=folder,Kind=type,RockWalls=type==PlaceType.Cave};
        place.Floors.Add(new BookFloor{Floor=0,Bank=bank});
        rooms.NextPlaceId=id+1;rooms.Places.Add(place);
        return place;
    }

    private async Task<int> WorldDepth(RoomBook rooms,EventBook script,int folder,WorldLot lot,int seed,WorldSites sites,bool reef,Sanctum theme)
    {
        bool cave=lot.Kind==WorldSites.Cavern;
        var place=WorldPlace(rooms,script,folder,lot.Name,cave?PlaceType.Cave:PlaceType.Dungeon);
        int bank=place.Floors[0].Bank;
        var styles=Looks(place.Kind);
        if(styles.Count==0)throw new InvalidOperationException("No indoor tiles available for "+lot.Name);
        int look=cave?styles.FirstOrDefault(k=>k.Name.Contains("Cave"),styles[0]).Room:styles[0].Room;
        int themedLook=theme.LookIndex(styles);
        if(!reef && themedLook>=0)look=styles[themedLook].Room;
        var native=DungeonPatrols();
        var regulars=new DungeonDraft.AmbientPatrol(seed,cave,native);
        var patrols=reef?native:theme.Foes(native);
        if(cave && !reef)patrols=theme.Foes(native.Select(g=>new DungeonDraft.Patrol(g.Sheet,g.Types.Where(t=>
            (SpriteId)t is SpriteId.Keese or SpriteId.Rat or SpriteId.Rope).ToArray())).Where(g=>g.Types.Length>0).ToList());
        // The south opening belongs to the outside return, never to an
        // adjacent room which would be hidden behind those touch events.
        var draft=new DungeonDraft(0x77,[],[1]);
        draft.Generate(seed,cave?4+seed%3:7+seed%4,55,28);
        if(draft.Distances().Count!=draft.Rooms.Count)throw new InvalidOperationException("Disconnected rooms in "+lot.Name);
        if(!cave && patrols.Count>0)
            draft.Roles[draft.Distances().OrderByDescending(k=>k.Value).ThenBy(k=>k.Key).First().Key]=DungeonDraft.Purpose.Boss;
        // Re-roll fittings before publishing anything. The probe uses the
        // game's actual 8-pixel collision grid, including doors and chests.
        string problem=null;
        for(int attempt=0;attempt<5;attempt++)
        {
            var settings=reef?new DungeonDraft.Settings(seed+attempt*397,attempt<3?64:0,attempt<3?18:0,35,0,0):
                new DungeonDraft.Settings(seed+attempt*397,attempt<3?64:0,attempt<3?(theme.Warped?84:cave?24:38):0,theme.Warped?60:35,0,attempt<3?theme.Style:0);
            var floor=_ro.Get(look).FloorByte;var header=NewHeader(_props.Header(look));
            var layout=cave?CaveDraft.Carve(draft,settings,floor,header,patrols,MiddlePlace,[]):
                draft.Furnish(settings,floor,header,patrols,MiddlePlace,[]);
            if(reef && attempt<3)GuardReef(draft,layout);
            var level=new DungeonWindow.Level(0,bank,draft,layout);
            // The legend keeps its own shield chest, enemy sheet and both guardians.
            if(!reef)DungeonWindow.PopulateTrials(level,settings.Seed,attempt<3?1:0,patrols,false,-1,settings.Enemies,settings.Treasure,theme);
            if(!cave)
            {
                problem=DungeonKeys.Apply([level],0,settings.Seed).Error;
                if(problem!=null)continue;
                DungeonItems.Populate([level],0,0,settings,patrols,
                    reserved:sites.Keys.Concat(sites.ChapterTools).Where(t=>t!=null).Select(t=>t.Item),
                    required:sites.Keys.Take(sites.Depth[lot.Region]).Select(t=>t.Item));
            }
            theme.Dress(level,cave,settings.Decor,artOnly:reef);
            if(!cave)GuardianSeal.Plan([level]);
            if(!cave && !reef)ChamberDetails.Furnish(level,settings,theme);
            var stage=new List<BookRoom>();
            foreach(var (cell,uncarved) in layout.OrderBy(k=>k.Key==draft.Start?-1:k.Key))
            {
                var r=uncarved;
                int id=(bank<<8)|cell;
                r.Shape.RockWalls=cave;
                problem=await GameEngine.RoomTablesFull(id,r.Header,r.Shape);
                if(!string.IsNullOrEmpty(problem))break;
                var pic=await GameEngine.Room(id,r.Header,r.Shape);
                if(cave && !reef)(r,pic)=await CaveGrowth.Fit(level,cell,r,settings.Seed,settings.Decor,theme,pic);
                problem=pic?.ByTheGame==true?draft.CheckPaths(cell,r,pic.Attributes,false,
                    cell==draft.Start?[(15,26),(16,26),(15,28),(16,28)]:null,regulars):"Could not inspect room.";
                if(!string.IsNullOrEmpty(problem))break;
                var sprites=new List<byte>{0};
                foreach(var g in r.Guards){sprites.Add(g.B0);sprites.Add(g.B1);sprites.Add(g.Type);}
                sprites.Add(255);
                var line=new BookRoom{Id=id,Place=place.Id,Music=(int)DepthSong(cave,theme.Motif,theme.Warped),
                    Relief=r.Relief,Regent=r.Regent,Name=cell==draft.Start?"Entrance":r.Name+" "+stage.Count,
                    Header=Convert.ToHexString(r.Header),Data=Convert.ToHexString(r.Shape.Encode(out _)),
                    Sprites=Convert.ToHexString(sprites.ToArray()),Secrets="FFFF"};
                foreach(var prize in r.Loot)line.Chests.Add([(int)prize,0]);
                stage.Add(line);
            }
            if(stage.Count!=draft.Rooms.Count)continue;
            rooms.Rooms.AddRange(stage);
            foreach(var line in stage)rooms.SetOverlay(line.Id,theme.Sky);
            foreach(var (cell,r) in layout)WriteTrial(place,(bank<<8)|cell,r,script);
            return (bank<<8)|draft.Start;
        }
        throw new InvalidOperationException(lot.Name+" · "+problem);
    }

    private async Task PopulateWorld(Continent a,List<BookMap> regions,RoomBook rooms,EventBook script,
        ShapeWindow canvas,int folder,Action<string> progress)
    {
        var sites=a.Sites;
        var neighborhoods=new Dictionary<int,BookPlace>();
        canvas.WildSeed.Value=a.Seed;
        foreach(var chest in sites.Chests)
            WorldTreasure(script,regions[chest.Region].Id,a.Local(chest.Region,chest.Cell),chest,a.Seed,sites.ReservedFamilies);
        void Door(string map,int x,int y,string name,int type,int id,int tx,int ty)
        {
            if(script.Events.FirstOrDefault(e=>e.Map==map && e.X==x && e.Y==y) is {} other)
                throw new InvalidOperationException($"Overlapping entrances at {name} on {map} ({x},{y}) with {other.Name}.");
            var ev=new ScriptEvent{Id=script.NewEventId(),Map=map,X=x,Y=y,Name=name};
            ev.Pages[0].Priority=EventPriority.Below;ev.Pages[0].Trigger=EventTrigger.Touch;
            ev.Pages[0].Commands.Add(new("transfer",null,type,id,tx,ty,type==3?2:1,1));
            script.Events.Add(ev);
        }
        var homes=sites.Lots.Where(l=>l.Kind==0 && sites.Settlements.ContainsKey(l.Region))
            .OrderBy(l=>l.Region==a.Home?0:1).ThenBy(l=>sites.Depth[l.Region]).ToList();
        var starter=homes.FirstOrDefault();
        var available=homes.Skip(1).GroupBy(l=>l.Region).Select(g=>g.First()).ToHashSet();
        foreach(var lot in sites.Lots)
        {
            progress?.Invoke("Checking "+lot.Name+"…");
            int n=lot.Region,field=regions[n].Id,kind=lot.Kind;
            var p=a.Local(n,lot.Door);
            bool dungeon=kind>=WorldSites.Cavern;
            int id;
            Sanctum theme=null;
            if(dungeon)
            {
                bool reef=kind==WorldSites.Cavern && a.Legend>0 &&
                    (a.Legend==3 || a.Legend==1 && a.Seed%2==0) &&
                    lot==sites.Lots.Last(l=>l.Kind==WorldSites.Cavern);
                int seed=a.Seed+n*101+kind*517;
                theme=Sanctum.Regional(kind==WorldSites.Cavern,a.ClimateOf(n),a.Dark,seed);
                id=await WorldDepth(rooms,script,folder,lot,seed,sites,reef,theme);
            }
            else
            {
                if(!neighborhoods.TryGetValue(n,out var place))
                    neighborhoods[n]=place=WorldPlace(rooms,script,folder,sites.Settlements.GetValueOrDefault(n,regions[n].Name)+" · Interiors",PlaceType.House);
                int cottage=kind==1?3:lot==starter?1:available.Contains(lot)?2:kind==0?4:0;
                id=BuildWorldHome(rooms,place,script,lot,a.Seed,cottage);
            }
            await canvas.DrawWorldLot(lot,id,caveTheme:theme);
            for(int k=0;k<=1;k++)
            {
                int x=dungeon?15+k:HomeWidth(kind)/4,y=dungeon?28:HomeHeight(kind)/2-4;
                Door(EventBook.FieldKey(field),p.X+k,p.Y,"Enter · "+lot.Name,2,id,x,y-2);
                Door(EventBook.MapKey(true,id),dungeon?x:x-1+k,y,"Leave · "+lot.Name,3,field,p.X+k,p.Y+1);
            }
            if(!dungeon && rooms.Room(id).Cottage is not (1 or 2) && (kind==1 || sites.Residents))
            {
                var h=new InteriorLot("",p.X,p.Y,kind,lot.Floors,lot.Finish,id,true);
                await PopulateHouse(canvas,script,rooms.Room(id),h,EventBook.FieldKey(field),field);
            }
        }
    }
}
