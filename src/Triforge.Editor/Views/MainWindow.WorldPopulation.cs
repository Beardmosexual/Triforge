using Avalonia;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    private static string WorldCount(int count,string noun)=>count+" "+(count==1?noun:noun switch
    {
        "enemy"=>"enemies","miniboss"=>"minibosses",_=>noun+"s"
    });

    internal sealed record WorldBatch(Continent Plan,List<BookMap> Fields,WorldRequest[] Requests,int Folder,bool Twist=false);
    // A floor reserves 256 room numbers. On crowded worlds, adjacent villages
    // can use different room numbers on one floor while retaining unique doors.
    private sealed class WorldHomes(string title)
    {
        internal readonly string Title=title;
        internal int Place;
    }
    internal sealed class WorldTally
    {
        internal int Villages,Houses,Caves,Dungeons,Enemies,Bosses,Skipped,Paired,Unpaired;
        internal string Describe()=>$"{WorldCount(Villages,"village")} ({WorldCount(Houses,"building")}), {WorldCount(Caves,"cave")}, "+
            $"{WorldCount(Dungeons,"dungeon")}, {WorldCount(Enemies,"enemy")}, {WorldCount(Bosses,"miniboss")}. "+
            (Paired+Unpaired>0?$"{Paired} paired interiors"+(Unpaired>0?$", {Unpaired} without space":"")+". ":"")+
            (Skipped>0?$"{WorldCount(Skipped,"site")} skipped for space. ":"");
    }
    internal WorldTally WorldResult;

    // Stage the new maps in memory while the modal generator owns the editor.
    // The planners operate on the same terrain, events and collision as manual tools.
    // No individual generator can add a journal step during this transaction.
    private async Task<string> CommitGeneratedWorld(string title,WorldBook world,EventBook script,DecorBook decor,
        Dictionary<int,string> sources,List<WorldBatch> batches,Action<string> progress,RoomBook adventureRooms=null)
    {
        var active=batches.Where(b=>b.Twist || b.Requests?.Any(r=>r.Any)==true).ToList();
        bool rooms=adventureRooms!=null || active.Any(b=>b.Twist || b.Requests.Any(r=>r.Interiors));
        if(rooms && _placesBroken)throw new InvalidOperationException("Restore the rooms file before adding villages, caves or dungeons.");
        var parts=new List<string>{"world","book","decor"};
        if(rooms)parts.Add("rooms");
        // Previously generated fields can have edited layers in memory. The
        // world journal leaves equal-sized maps alone on purpose.
        var existing=active.SelectMany(b=>b.Fields).Where(m=>_project.Map(m.Id)!=null).ToArray();
        var priorPlaces=_places.Places.Select(p=>p.Id).ToHashSet();
        var priorRooms=existing.Length>0?_places.Rooms.Select(r=>r.Id).ToHashSet():null;
        var oldPeople=_book.Events.Where(e=>e.Villager!=null).Select(e=>e.Id).ToHashSet();
        foreach(var map in existing)
        {
            parts.Add("tiles:"+FieldKey(map.Id));
            parts.Add("upper:"+FieldKey(map.Id));
        }
        var step=Begin("Generate "+title,parts,MapNode.None,session:false);
        var original=_open;
        var before=sources.Keys.ToDictionary(id=>id,id=>_tilesetSources.GetValueOrDefault(id));
        foreach(var map in existing)before[map.Tileset]=sources[map.Tileset];
        var total=new WorldTally();
        try
        {
            _project=world;_book=script;_decor=decor;
            RestoreContinentSheets(sources);
            if(adventureRooms!=null)LoadPlacesJson(adventureRooms.ToJson());
            if(active.Count>0)
            {
                FieldsInTree();
                int Cost(WorldBatch b)=>b.Requests?.Sum(r=>(r.Village?2:0)+(r.Cave?1:0)+(r.Dungeon?1:0))??0;
                int requested=active.Sum(Cost);
                if(active.Any(b=>b.Twist))requested+=active.Where(b=>!b.Plan.Dark).Sum(Cost);
                bool groupHomes=rooms && requested>FreeRoomBanks(_places,_book).Count();
                foreach(var batch in active)
                    await PopulateFields(batch,total,progress,groupHomes,batches[0].Plan.Sites);
                if(rooms)
                {
                    // Find the nearest home after both halves are complete.
                    // Existing worlds and their rescue events stay untouched.
                    var fields=batches.SelectMany(b=>b.Fields).Select(f=>EventBook.FieldKey(f.Id)).ToHashSet();
                    await SettleCaptives(_places,_book,null,within:fields,excludeRooms:priorRooms);
                    PlacesInTree();
                }
            }
            if(rooms)AssignDungeonPowers(batches,priorPlaces);
            if(batches.Count>0 && (rooms || batches[0].Plan.Sites?.Keys.Count>0))
            {
                SyncWorldTiles();
                WriteTownLife(batches,oldPeople,existing.Length==0,total);
            }
            // Priority belongs to the generated quests, roads and residents.
            // Populate the remaining wilderness only after they have settled.
            if(active.Any(b=>b.Requests?.Any(r=>r.Enemies>0)==true))
            {
                SyncWorldTiles();
                foreach(var batch in active.Where(b=>b.Requests!=null))
                for(int n=0;n<batch.Fields.Count;n++)
                {
                    var rule=batch.Requests[n];
                    if(rule.Enemies<=0)continue;
                    var field=batch.Fields[n];
                    int goal=PatrolBudget(rule.Enemies,field.Width,field.Height);
                    var hub=batch.Plan.Local(n,batch.Plan.Hubs[n]);
                    var roads=batch.Plan.Cells(n).Where(batch.Plan.Road.Contains).Select(p=>batch.Plan.Local(n,p));
                    int extra=ShapeWindow.FillWilderness(field,_project,_decor,_book,hub,goal,rule.Seed,roads);
                    total.Enemies+=extra;
                    total.Skipped+=goal-rule.Enemies-extra;
                }
            }
            if(batches.Count>0 && batches[0].Plan.Sites is {} sites)
            {
                var main=batches[0];
                CheckAdventure(main.Plan,main.Fields,world,_book,_places,_decor,batches.Count>1?batches[1]:null,placeDens:true);
                total.Villages+=sites.Settlements.Count;
                total.Houses+=sites.Lots.Count(l=>l.Kind<WorldSites.Cavern);
                total.Caves+=sites.Lots.Count(l=>l.Kind==WorldSites.Cavern);
                total.Dungeons+=sites.Lots.Count(l=>l.Kind==WorldSites.Fortress)+sites.Chapters.Count;
            }
            // Include the validated optional rooms in the same undo/redo step.
            foreach(var part in parts)step.After[part]=Capture(part);
            // Village roofs and new entrances append to each field's own sheet.
            // Remember the finished sources, not the initial empty terrain sheets.
            step.Before["continentSheets"]=before;
            step.After["continentSheets"]=sources.Keys.ToDictionary(id=>id,id=>_tilesetSources[id]);
        }
        catch
        {
            RestoreContinentSheets(before);
            foreach(var part in parts)await Put(part,step.Before[part]);
            if(Find(Maps,original.Kind,original.Id) is {} node)await Open(node);
            throw;
        }
        Push(step);
        WorldResult=total;
        return active.Count>0 || batches.FirstOrDefault()?.Plan.Sites!=null?total.Describe():"";
    }

    private async Task PopulateFields(WorldBatch batch,WorldTally total,Action<string> progress,bool groupHomes,WorldSites sites)
    {
        var plan=batch.Plan;
        WorldHomes group=null;
        for(int n=0;n<batch.Fields.Count;n++)
        {
            if(groupHomes && n%plan.Columns==0)group=new($"Row {n/plan.Columns+1} · Village interiors");
            var map=batch.Fields[n];
            var district=batch.Twist?ReadLightDistrict(map.Id):null;
            var request=batch.Requests?[n]??new WorldRequest(plan.ClimateOf(n),1+(int)((uint)(plan.Seed+n*7919)%999998),
                false,false,false,0,false,district?.Homes.Any(l=>l.Resident!=null)==true);
            if(!request.Any && district is not {Count:>0})continue;
            var hub=plan.Local(n,plan.Hubs[n]);
            var roads=plan.Cells(n).Where(plan.Road.Contains).Select(p=>plan.Local(n,p)).ToHashSet();
            var node=Find(Maps,MapKind.Field,map.Id)??throw new InvalidOperationException("Cannot open "+map.Name);
            progress?.Invoke($"Populating {n+1} / {batch.Fields.Count}   ·   {map.Name}");
            await Open(node);
            if(_open?.Id!=map.Id || _open.Kind!=MapKind.Field || _openPicture==null)
                throw new InvalidOperationException("Cannot read "+map.Name);
            bool chapterCountry=Math.Min(map.Width,map.Height)>=56 &&
                sites?.Chapters.Any(c=>c.Dark==plan.Dark && c.Lot.Region==n)==true;
            if(!chapterCountry && (request.Village || district?.Homes.Count>0))
            {
                int count=await PlantVillage(request,batch.Folder,roads,group,district);
                if(district!=null)
                {
                    int mirrored=Math.Min(count,district.Homes.Count);
                    total.Paired+=mirrored;
                    total.Unpaired+=district.Homes.Count-mirrored;
                }
                if(count>0)
                {
                    total.Villages++;total.Houses+=count;
                    if(!plan.Dark)_project.Map(map.Id).Music=(int)MusicTrack.Kakariko;
                }
                else total.Skipped++;
            }
            foreach(bool cave in district?.Dungeons.Any(d=>!d.Cave)==true?new[]{false,true}:new[]{true,false})
            {
                var originals=district?.Dungeons.Where(d=>d.Cave==cave).ToList()??[];
                int wantedSites=Math.Max(originals.Count,(cave?request.Cave:request.Dungeon)?1:0);
                for(int s=0;s<wantedSites;s++)
                {
                    var original=originals.ElementAtOrDefault(s);
                    if(await PlantAdventure(node,hub,roads,batch.Folder,request,cave,original))
                    {
                        if(cave)total.Caves++;else total.Dungeons++;
                        if(original!=null)total.Paired++;
                    }
                    else if(original!=null)total.Unpaired++;
                    else total.Skipped++;
                }
            }
            int wanted=request.Enemies+(request.Boss?1:0);
            if(wanted==0)continue;
            var reachable=ReachableWorldSites(map,hub);
            reachable.ExceptWith(roads);
            // Keep return landings and the central clearing safe even when the
            // project starts elsewhere. Avoid blocking both lanes at a seam.
            void Clear(int x,int y,int radius)=>reachable.RemoveWhere(p=>Math.Max(Math.Abs(p.X-x),Math.Abs(p.Y-y))<=radius);
            Clear(hub.X,hub.Y,2);
            string key=EventBook.FieldKey(map.Id);
            foreach(var ev in _book.Events)
            {
                if(ev.Map==key)Clear(ev.X,ev.Y,3);
                foreach(var cmd in ev.Pages.SelectMany(p=>p.Commands))
                    if(cmd.Op=="transfer" && cmd.Arg(0)==3 && cmd.Arg(1)==map.Id)
                        Clear(cmd.Arg(2),cmd.Arg(3),2);
            }
            var tool=new ShapeWindow(this,encounters:true);
            try
            {
                tool.PlanWorldEnemies(request,reachable);
                foreach(var site in tool.Population)
                {
                    site.Id=_book.NewEventId();_book.Events.Add(site);
                    if(site.Encounter.Rank==4)total.Bosses++;else total.Enemies++;
                }
                total.Skipped+=wanted-tool.Population.Count;
            }
            finally{tool.Close();}
        }
    }

    private HashSet<PixelPoint> ReachableWorldSites(BookMap map,PixelPoint hub)
    {
        var tiles=_work[FieldKey(map.Id)];
        var types=_project.Tilesets.Single(t=>t.Id==map.Tileset).Types;
        var seen=new HashSet<PixelPoint>();
        var todo=new Queue<PixelPoint>();
        var stop=_book.Events.Where(e=>e.Map==EventBook.FieldKey(map.Id) &&
            e.Pages.Any(p=>p.Trigger==EventTrigger.Touch || p.Priority==EventPriority.Same))
            .Select(e=>new PixelPoint(e.X,e.Y)).ToHashSet();
        void Visit(int x,int y)
        {
            PixelPoint p=new(x,y);
            if((uint)x>=map.Width || (uint)y>=map.Height || stop.Contains(p) || seen.Contains(p))return;
            int id=tiles[y,x];
            if(id>=BookMap.OwnBase?types[id-BookMap.OwnBase]!=0:
               id<0 || id>=_tiles.Count || !_tiles.Types(id).All(t=>t is 0 or 0x40 or 0x48 or 0x4a or 0x4b))return;
            seen.Add(p);todo.Enqueue(p);
        }
        Visit(hub.X,hub.Y);
        while(todo.TryDequeue(out var p))
        {
            Visit(p.X+1,p.Y);Visit(p.X-1,p.Y);Visit(p.X,p.Y+1);Visit(p.X,p.Y-1);
        }
        return seen;
    }

    internal sealed partial class ShapeWindow
    {
        private HashSet<PixelPoint> _worldSites;
        internal void PlanWorldEnemies(WorldRequest request,HashSet<PixelPoint> sites)
        {
            _worldSites=sites;
            WildSeed.Value=request.Seed;
            TraitMode.SelectedIndex=request.Rogue?1:0;
            EnemySpacing.Value=3;VisitChance.Value=100;
            BossCount.Value=request.Boss?1:0;
            EnemyCount.Value=request.Enemies+(request.Boss?1:0);
            Replan();
        }
    }

    private async Task<int> PlantVillage(WorldRequest request,int folder,HashSet<PixelPoint> roads,WorldHomes group,LightDistrict district=null)
    {
        int floors=FreeRoomBanks(_places,_book).Take(3).Count();
        if(group?.Place>0)floors+=_places.Place(group.Place).Floors.Count;
        if(floors==0)return 0;
        var tool=new ShapeWindow(this,village:true);
        try
        {
            tool.LightHomes=district?.Homes;
            tool.VillageHeight.SelectedIndex=Math.Min(floors,Math.Max(2,district?.Homes.Select(h=>h.Floors).DefaultIfEmpty().Max()??0))-1;
            tool.WildSeed.Value=request.Seed;
            tool.VillageCount.Value=Math.Max(district?.Homes.Count??0,request.Village?3+request.Seed%3:1);
            tool.VillageTheme.SelectedIndex=request.Biome switch{8 or 4 or 5=>0,2 or 3 or 6=>2,_=>1};
            tool.Streets.SelectedIndex=request.Biome switch{2 or 3 or 6=>1,1 or 4 or 5=>2,_=>request.Seed%3};
            tool.People.IsChecked=request.Residents;
            await tool.Pending;
            if(!tool.ApplyButton.IsEnabled || tool.VillageDoors.Count==0 || tool.HomeLots.Count==0)return 0;
            if(roads.Any(p=>tool.Output.TryGetValue(p,out var mark) && mark.Design!=null))return 0;
            var homes=await PlanHomes(tool,group,deferRescues:true);
            var blend=PrepareBlend(tool);
            if(blend.After!=null)RestoreSheet(blend.After);
            var before=_places.Places.Select(p=>p.Id).ToHashSet();
            _book=EventBook.FromJson(homes.AfterBook);LoadPlacesJson(homes.AfterRooms);
            foreach(var place in _places.Places.Where(p=>!before.Contains(p.Id)))
            {
                place.Folder=folder;
                if(group!=null)group.Place=place.Id;
            }
            foreach(var (from,to) in tool.LinkedFloors)LinkRooms(_open.Id,from,to);
            var marks=_decor.Depth[DepthKey];
            foreach(var (p,m) in tool.Output)
            {
                marks[p.Y<<16|p.X]=m;
                _work[OpenKey][p.Y,p.X]=m.Tile;
            }
            var upper=UpperOf(OpenKey);
            foreach(var (p,id) in tool.Canopy)upper[p.Y,p.X]=id;
            return tool.VillageDoors.Count;
        }
        finally{tool.Close();}
    }
}
