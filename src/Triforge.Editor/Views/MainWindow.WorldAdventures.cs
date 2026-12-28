using Avalonia;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;
using BookKind=Triforge.Modding.PlaceKind;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    private static bool WorldScenery(DecorBook.Mark m)=>m!=null && m.Under>=BookMap.OwnBase &&
        (m.Terrain=="wild:plant" || m.Terrain=="wild:tree" && m.Stamp!=null);

    // Only generated foliage on the new map can be displaced. Restore
    // a whole canopy, roots, foot collision and ground in the same edit.
    private Picture ClearWorldGate(MapNode node,PixelPoint door,int width)
    {
        var marks=_decor.Depth[DepthKey];
        var stamps=new HashSet<string>();
        bool Inside(int x,int y)=>x>=door.X-width/2 && x<=door.X+width/2+1 && y>=door.Y-FrontDepth(width)-1 && y<=door.Y+2;
        foreach(var (key,m) in marks)
            if(Inside(key&65535,key>>16) && WorldScenery(m) && m.Stamp!=null)stamps.Add(m.Stamp);
        var ground=_work[OpenKey];
        var upper=UpperOf(OpenKey);
        foreach(var (key,m) in marks.ToArray())
        {
            int x=key&65535,y=key>>16;
            if(!WorldScenery(m) || !Inside(x,y) && !stamps.Contains(m.Stamp))continue;
            ground[y,x]=m.Under;upper[y,x]=-1;
            marks[key]=m with {Tile=m.Under,Terrain="wild:soil",Foot=-1,Detail=-1,Crown=-1,Plant=0,Stamp=null,Under=-1};
        }
        // Use the current floor pixels after clearing, so no old leaves
        // appear in the transparent edges of a rock or stone gate.
        var art=OwnOf(node.Id).Pictures;
        var pic=new Picture(ground.GetLength(1)*16,ground.GetLength(0)*16);
        foreach(var (x,y,_) in Panels(door,width))
        {
            var pixels=art[ground[y,x]-BookMap.OwnBase];
            for(int i=0;i<256;i++)
            {
                int j=((y*16+i/16)*pic.Width+x*16+i%16)*4;
                uint c=pixels[i];
                pic.Bgra[j]=(byte)(c>>16);pic.Bgra[j+1]=(byte)(c>>8);pic.Bgra[j+2]=(byte)c;pic.Bgra[j+3]=255;
            }
        }
        return pic;
    }

    // The same entrance footprint and floor checks as Draw dungeon. Prefer a
    // full facade beside the road, then a portal if the coast is too narrow.
    private async Task<bool> PlantAdventure(MapNode node,PixelPoint hub,HashSet<PixelPoint> roads,
        int folder,WorldRequest request,bool cave,LightDungeon original=null)
    {
        int bank=FreeRoomBanks(_places,_book).FirstOrDefault(-1);
        var looks=Looks(cave?BookKind.Cave:BookKind.Dungeon);
        if(bank<0 || looks.Count==0)return false;
        bool night=_decor.WorldPairs?.Any(p=>p.Dark==node.Id)==true;
        int seed=request.Seed+(cave?257:511)+(original?.Id??0);
        var marks=_decor.Depth[DepthKey];
        bool Street(int x,int y)=>roads.Contains(new(x,y)) || marks.GetValueOrDefault(y<<16|x)?.Terrain=="auto:path";
        int Distance(PixelPoint a,PixelPoint b)=>Math.Abs(a.X-b.X)+Math.Abs(a.Y-b.Y);
        var script=EventBook.FieldKey(node.Id);
        var entrances=_book.Events.Where(e=>e.Map==script && e.Pages.Any(p=>p.Commands.Any(c=>c.Op=="transfer")))
            .Select(e=>new PixelPoint(e.X,e.Y)).ToList();
        DungeonSite site=null;
        PixelPoint? chosen=null;
        var widths=new Dictionary<PixelPoint,int>();
        int Width(PixelPoint p)
        {
            if(!site.Arch)return 0;
            if(widths.TryGetValue(p,out int size))return size;
            bool Dry(int w)=>Panels(p,w).All(t=>!Street(t.X,t.Y));
            if(cave && CutAt(site,p) is {Inset:true} rock)
                return widths[p]=Dry(rock.Width)?rock.Width:0;
            return widths[p]=(cave?CaveSizes:FrontSizes).FirstOrDefault(w=>FitsFront(site,p,w) && Dry(w));
        }
        foreach(bool arch in new[]{true,false})
        {
            site=GateSite(node,arch,hub,campaign:original!=null && !arch,cave:cave);
            int Score(PixelPoint p)
            {
                int d=roads.Count==0?Distance(p,hub):roads.Min(r=>Distance(r,new(p.X,p.Y+site.ReturnGap)));
                int width=Width(p);
                int plants=arch?Panels(p,width).Count(t=>WorldScenery(marks.GetValueOrDefault(t.Y<<16|t.X))):0;
                return d*50+plants*10-width*104-(arch && cave && CutAt(site,p).Inset?10000:0)+((p.X*823+p.Y*571+seed)%47);
            }
            bool broad=Math.Min(_project.Map(node.Id).Width,_project.Map(node.Id).Height)>=56;
            chosen=site.Spots.Where(p=>Distance(p,hub)>=(broad?24:4) && entrances.All(e=>Distance(e,p)>=(broad?20:5)) &&
                (arch?Width(p)>0:
                !Street(p.X,p.Y) && !Street(p.X-1,p.Y) && !Street(p.X+1,p.Y) &&
                !Street(p.X,p.Y+1) && !Street(p.X,p.Y-1)))
                .OrderBy(Score).ThenBy(p=>p.Y).ThenBy(p=>p.X).Cast<PixelPoint?>().FirstOrDefault();
            if(chosen!=null)break;
        }
        if(chosen is not {} door)return false;
        int look=cave?looks.FirstOrDefault(c=>c.Name.Contains("Cave"),looks[0]).Room:looks[seed%looks.Count].Room;
        var theme=Sanctum.Regional(cave,request.Biome,night,seed);
        int themeLook=theme.LookIndex(looks);
        if(themeLook>=0)look=looks[themeLook].Room;
        var patrols=DungeonPatrols();
        var regulars=new DungeonDraft.AmbientPatrol(seed,cave,patrols);
        if(night)
        {
            var spectral=patrols.Select(g=>new DungeonDraft.Patrol(g.Sheet,g.Types.Where(t=>cave?
                (SpriteId)t is SpriteId.Keese or SpriteId.Rope:
                (SpriteId)t is SpriteId.GreenStalfos or SpriteId.Stalfos).ToArray())).Where(g=>g.Types.Length>0).ToList();
            if(spectral.Count>0)patrols=spectral;
        }
        if(cave)patrols=patrols.Select(g=>new DungeonDraft.Patrol(g.Sheet,g.Types.Where(t=>
            (SpriteId)t is SpriteId.Keese or SpriteId.Rat or SpriteId.Rope).ToArray())).Where(g=>g.Types.Length>0).ToList();
        patrols=theme.Foes(patrols);
        for(int attempt=0;attempt<3;attempt++)
        {
            int roll=seed+attempt*1031;
            var draft=original==null?new DungeonDraft(0x77,[],[1]):NightDraft(original,roll);
            if(original==null)draft.Generate(roll,(cave?3:5)+roll%3,55,35);
            if(night && draft.Distances().OrderByDescending(t=>t.Value).ThenBy(t=>t.Key)
                .FirstOrDefault(t=>t.Key!=draft.Start && draft.Role(t.Key)==DungeonDraft.Purpose.Auto) is {Value:>0} post)
                draft.Roles[post.Key]=DungeonDraft.Purpose.Guard;
            // In a three-room night cave the guard takes one room and a
            // themed hazard can consume the last possible chest. Preserve
            // the guard and let the ordinary path checker test the treasure.
            if(cave && night && draft.Rooms.Count==3 && !draft.Roles.ContainsValue(DungeonDraft.Purpose.Treasure))
                foreach(int cell in draft.Rooms)
                    if(cell!=draft.Start && draft.Role(cell)==DungeonDraft.Purpose.Auto)
                        draft.Roles[cell]=DungeonDraft.Purpose.Treasure;
            var options=new DungeonDraft.Settings(roll,attempt==2?15:58,night?84:cave?32:45,night?60:30,0,attempt==2?0:theme.Style);
            var floor=_ro.Get(look).FloorByte;
            var header=NewHeader(_props.Header(look));
            var rooms=cave?CaveDraft.Carve(draft,options,floor,header,patrols,MiddlePlace,new()):
                draft.Furnish(options,floor,header,patrols,MiddlePlace);
            if(draft.Distances().Count!=rooms.Count)continue;
            if(cave)foreach(var chamber in rooms.Values)chamber.Shape.RockWalls=true;
            var objects=rooms[draft.Start].Shape.Objects[0];
            objects.Add(RoomObjectBytes.Make(1,0xc5,30,54));
            objects.Add(RoomObjectBytes.Make(3,0x2f,27,56));
            objects.Add(RoomObjectBytes.Make(3,0x2f,35,56));
            var level=new DungeonWindow.Level(0,bank,draft,rooms);
            if(!cave || attempt<2)DungeonWindow.PopulateTrials(level,roll,1,patrols,!cave,-1,options.Enemies,options.Treasure,theme);
            if(!cave)
            {
                DungeonArchitecture.Dress(level,roll,options.Style,options.Decor);
                if(DungeonKeys.Apply([level],0,roll).Error!=null)continue;
                DungeonItems.Populate([level],0,0,options,patrols);
            }
            theme.Dress(level,cave,options.Decor);
            if(!cave)GuardianSeal.Plan([level]);
            if(!cave)ChamberDetails.Furnish(level,options,theme);
            var routes=DungeonWindow.PlanRoutes([level],site,door).ToList();
            bool valid=true;
            foreach(var (cell,initial) in rooms.ToArray())
            {
                var room=initial;
                int id=level.Id(cell);
                if(_ro.Has(id) || await GameEngine.RoomTablesFull(id,room.Header,room.Shape)!=null){valid=false;break;}
                var picture=await GameEngine.Room(id,room.Header,room.Shape);
                if(cave)
                {
                    (room,picture)=await CaveGrowth.Fit(level,cell,room,options.Seed,options.Decor,theme,picture);
                    rooms[cell]=room;
                }
                var stops=routes.Where(r=>r.Map==EventBook.MapKey(true,id)).Select(r=>(r.X,r.Y))
                    .Concat(routes.Where(r=>r.Type==2 && r.To==id).Select(r=>(r.TX,r.TY)));
                if(picture?.ByTheGame!=true || draft.CheckPaths(cell,room,picture.Attributes,false,stops,regulars)!=null)
                {valid=false;break;}
            }
            if(!valid)continue;
            int first=level.Id(draft.Start);
            string name=NewName(original==null?node.Name+(cave?" cave":" dungeon"):
                (cave?"Sunken ":"Hollow ")+original.Name,_places.Places.Select(p=>p.Name));
            var overlay=theme.Sky;
            WriteAdventure(name,folder,null,0,[level],cave,overlay,site,routes,first,null,theme);
            if(night)foreach(int cell in rooms.Keys)
            {
                int id=level.Id(cell);
                if(original!=null)LinkRooms(node.Id,(original.Id&~255)|(cell^15),id);
            }
            if(site.Arch)
            {
                int width=Width(door);
                if(cave)
                {
                    var cut=CutAt(site,door);
                    if(!cut.Inset)cut=new(width,FrontDepth(width),false);
                    var ground=cut.Inset?await MapPictureOf(site.Script):ClearWorldGate(node,door,width);
                    var front=FitCave(site,ground,door,cut,theme,first);
                    var sheet=StampGates(site,[front]);
                    if(sheet.After!=null)RestoreSheet(sheet.After);
                    return true;
                }
                var tiles=width>4?ShapeWindow.DungeonFront(await ShapeWindow.LoadMasonry(),width,theme,bank):await StoneGate();
                if(night && !(width>4 && theme.Warped))
                {
                    tiles=tiles.Select(t=>t?.ToArray()).ToArray();
                    for(int k=0;k<tiles.Length;k++)
                    {
                        // The native steps carry a strip of the old grass.
                        // Feather the bottom edge into this field before fitting it.
                        if(tiles[k]==null)continue;
                        if(!cave && width==4 && k>=12)for(int y=0;y<8;y++)for(int x=0;x<16;x++)
                        {
                            int i=y*16+x;
                            if(y>=4+(x*3+x/4)%3)tiles[k][i]=0;
                            else tiles[k][i]=y switch {0=>0xff302030u,1=>0xff908098u,2=>0xff685870u,_=>0xff403048u};
                        }
                        ShapeWindow.NightStone(tiles[k],bank);
                    }
                }
                var art=FitGate(ClearWorldGate(node,door,width),door,tiles);
                var change=StampGates(site,[new(door,art,first)]);
                if(change.After!=null)RestoreSheet(change.After);
            }
            return true;
        }
        return false;
    }
}
