using Avalonia;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Modding;
using PlaceKind=Triforge.Modding.PlaceKind;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    // Offline replay. Supply an archive directory and a separate copy of
    // the assets. Uses the room collision reader without opening a window.
    internal static string PatrolArchive(string folder,string assets)
    {
        string Read(string file)=>File.ReadAllText(Path.Combine(folder,"zelda3_"+file+".json"));
        var world=WorldBook.FromJson(Read("world"));
        var people=EventBook.FromJson(Read("events"));
        var decor=DecorBook.FromJson(Read("objects"));
        var rooms=RoomBook.FromJson(Read("rooms"));
        var report=new List<string>();
        void Require(bool ok,string text){if(!ok)throw new Exception("Patrol failure: "+text);}
        int visible=0,after=0,roads=0,added=0,total=0,fields=0,before=0;
        var original=people.Clone();
        int initial=people.Events.Count;
        foreach(var map in world.Maps.Where(m=>m.Region!=null))
        {
            string key=EventBook.FieldKey(map.Id);
            var local=people.Events.Where(e=>e.Map==key).ToArray();
            var portal=local.FirstOrDefault(e=>e.Discovery>0);
            var marks=decor.Depth[$"{1048576+map.Id}/0/{map.Width}/{map.Height}"];
            var path=marks.Where(t=>t.Value.Terrain=="auto:path" || t.Value.Trail)
                .Select(t=>new PixelPoint(t.Key&65535,t.Key>>16)).ToHashSet();
            PixelPoint hub=map.Id==world.Start.Map?new(world.Start.X,world.Start.Y):
                portal==null?new(map.Width/2,map.Height/2):new(portal.X,portal.Y+3);
            int baseCount=local.Count(e=>e.Encounter is {Rank:<4,DefeatSwitch:0});
            int target=MainWindow.PatrolBudget(baseCount,map.Width,map.Height);
            var common=local.Where(e=>e.Encounter?.Rank==0).Select(e=>new PixelPoint(e.X,e.Y)).ToList();
            int Near()=>path.Count(p=>common.Any(c=>Math.Max(Math.Abs(c.X-p.X),Math.Abs(c.Y-p.Y))<=6));
            before+=common.Count;visible+=Near();roads+=path.Count;
            int first=people.Events.Count;
            Require(MainWindow.ShapeWindow.FillWilderness(map,world,decor,people,hub,0,123,path)==0,"zero density");
            int count=MainWindow.ShapeWindow.FillWilderness(map,world,decor,people,hub,target,123+map.Id,path);
            Require(baseCount+count<=target && people.Events.Count==first+count,"field budget");
            if(count>0)fields++;
            added+=count;total++;
            foreach(var e in people.Events.Skip(first))
            {
                var p=new PixelPoint(e.X,e.Y);
                Require(!path.Contains(p) && e.Encounter is {Rank:0,Chance:100,DefeatSwitch:0,Traits:null} &&
                    e.Pages[0] is {Trigger:EventTrigger.Call,GameBehavior:true,Sprite:>=0},"ordinary site");
                Require(local.All(a=>Math.Max(Math.Abs(a.X-p.X),Math.Abs(a.Y-p.Y))>=(a.Encounter==null?4:5)) &&
                    common.All(a=>Math.Max(Math.Abs(a.X-p.X),Math.Abs(a.Y-p.Y))>=5),"spacing near events");
                common.Add(p);
            }
            after+=Near();
        }
        var reload=EventBook.FromJson(people.ToJson());
        Require(reload.Events.Count==initial+added && reload.Events.Select(e=>e.Id).Distinct().Count()==reload.Events.Count,"event round trip");
        Require(reload.Events.Take(initial).Select(e=>e.Id).SequenceEqual(original.Events.Select(e=>e.Id)),"existing event ids");
        Require(added>0 && after>visible,"more visible ordinary sites");
        report.Add($"PASS {fields}/{total} fields gained ordinary sites, {before} to {before+added}. Path cells within six tiles of one: {visible} to {after} of {roads}.");
        report.Add("PASS density cap, zero setting, five-tile separation, no occupied road cells, original events and restored IDs.");
        var data=new GameDataFile(assets);
        var catalog=MainWindow.NativePatrols(new MapProperties(data),new RoomEvents(data));
        Require(catalog.Count>0,"no native patrol sheets");
        int rows=0;
        foreach(int density in new[]{0,40,100})for(int seed=1;seed<=24;seed++)
        {
            var draft=new DungeonDraft(0x77,[],[1]);draft.Generate(seed,12,55,28);
            var options=new DungeonDraft.Settings(seed,50,density,30,0,0);
            var layout=draft.Furnish(options,0,new byte[14],catalog,_=>1);
            var level=new MainWindow.DungeonWindow.Level(0,2,draft,layout);
            int rolled=layout.Values.Count(c=>c.Guards.Count>0);
            MainWindow.DungeonWindow.PopulateTrials(level,seed,1,catalog,true,-1,density,30,keepPatrols:true);
            Require(density>0 || layout.Values.All(c=>c.Guards.Count==0 && c.Trial?.Combat!=true),"zero indoor density");
            Require(density==0 || layout.Values.Count(c=>c.Trial?.Kind==TrialKind.Boss)==1,"arena priority");
            if(rolled>1)Require(layout.Values.Any(c=>c.Guards.Count>0),"lost every standalone patrol");
            rows++;
        }
        report.Add($"PASS {rows} standalone adventure layouts across three enemy settings, with boss priority and zero respected.");
        GameEngine.Start(assets).GetAwaiter().GetResult();
        foreach(bool cave in new[]{true,false})
        {
            int probed=0,newRooms=0,creatures=0,entries=0,guarded=0,was=0,places=0;
            var species=new HashSet<SpriteId>();
            foreach(var place in rooms.Places.Where(p=>p.Kind==(cave?PlaceKind.Cave:PlaceKind.Dungeon)))
            {
                places++;
                bool had=false,gained=false;
                var fill=new DungeonDraft.AmbientPatrol(801+place.Id,cave,catalog);
                foreach(var r in rooms.Rooms.Where(r=>r.Place==place.Id))
                {
                    if(r.Sprites.Length>4)
                    {
                        if(r.Id!=place.BossRoom)had=true;
                        continue;
                    }
                    bool entry=r.Name=="Entrance";int cell=r.Id&255;
                    var actors=original.Events.Where(e=>e.Map==EventBook.MapKey(true,r.Id)).ToArray();
                    var trial=actors.FirstOrDefault(e=>e.Trial!=null)?.Trial;
                    if(r.Id==place.BossRoom || r.Name.StartsWith("Gold key") || r.Name.StartsWith("Key chest") ||
                        r.Name.StartsWith("Rune puzzle") || actors.Any(e=>e.Name.StartsWith("Tool chest") || e.DungeonGate!=null))continue;
                    var shape=RoomShape.Decode(Convert.FromHexString(r.Data),0,out _);
                    shape.RockWalls=cave;
                    var draft=new DungeonDraft(entry?cell:0x77,[],[]);
                    if(!entry && cell==draft.Start)continue;
                    foreach(var door in shape.Doors.SelectMany(q=>q))
                    {
                        int other=DungeonDraft.Next(cell,(int)door.Side);
                        if(other>=0)draft.Doors.Add(DungeonDraft.Edge(cell,other));
                    }
                    DungeonDraft.Chamber BuildRoom()=>new(r.Name,shape,Convert.FromHexString(r.Header),[],null){Trial=trial};
                    var chamber=BuildRoom();
                    var picture=GameEngine.Room(r.Id,chamber.Header,shape).GetAwaiter().GetResult();
                    Require(picture?.ByTheGame==true,"room renderer "+r.Name);
                    var stops=entry?new (int,int)[]{(15,26),(16,26),(15,28),(16,28)}:[];
                    string originalCheck=draft.CheckPaths(cell,chamber,picture.Attributes,false,stops);
                    if(originalCheck!=null)continue;
                    probed++;
                    Require(draft.CheckPaths(cell,chamber,picture.Attributes,false,stops,fill)==null,"room path validation");
                    var copy=BuildRoom();
                    draft.CheckPaths(cell,copy,picture.Attributes,false,stops,fill);
                    Require(chamber.Guards.SequenceEqual(copy.Guards) && chamber.Header.SequenceEqual(copy.Header),"repeatability");
                    if(trial is {Kind:TrialKind.Boss or TrialKind.Waves or TrialKind.Champion or TrialKind.Prisoner or
                        TrialKind.Reward or TrialKind.Merchant or TrialKind.Runes})Require(chamber.Guards.Count==0,"protected room");
                    if(chamber.Guards.Count==0)continue;
                    newRooms++;if(entry)entries++;
                    gained=true;
                    var check=GameEngine.Room(r.Id,chamber.Header,shape).GetAwaiter().GetResult();
                    Require(check.ByTheGame && draft.CheckPaths(cell,chamber,check.Attributes,false,stops)==null,"changed sheet blocked a door");
                    foreach(var g in chamber.Guards)
                    {
                        Require(catalog.Any(s=>s.Sheet==chamber.Header[3] && s.Types.Contains(g.Type)),"native graphics");
                        Require(!entry || g.Y<14,"safe entrance");
                        Require(g.X is <14 or >17 && g.Y is <14 or >17,"door cross");
                        creatures++;species.Add((SpriteId)g.Type);
                    }
                }
                if(had)was++;
                if(had || gained)guarded++;
            }
            Require(newRooms>0 && creatures>0 && guarded>=was,"patrol coverage");
            report.Add($"PASS {(cave?"caves":"dungeons")} {places} locations, {probed} empty room probes, {creatures} new enemies in {newRooms} rooms ({entries} far ends of entry halls). Locations with non-boss sprites {was} to {guarded}.");
            report.Add("PASS room paths, arrival buffer, protected scripted fights, repeatable placements and native sheets: "+string.Join(", ",species.Order()));
        }
        return string.Join(Environment.NewLine,report);
    }
}
