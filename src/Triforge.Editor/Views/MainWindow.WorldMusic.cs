using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;
using PlaceType=Triforge.Modding.PlaceKind;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // Keep a small set of recurring themes across the journey. The same
    // region always gets the same slot regardless of its seed or tileset.
    internal static MusicTrack TravelSong(int biome,bool dark,bool village)
    {
        if(dark)return biome is 2 or 3 or 11 or 15?MusicTrack.DeathMountain:MusicTrack.DarkWorld;
        if(village)return MusicTrack.Kakariko;
        return biome switch
        {
            2 or 3 or 11 or 15=>MusicTrack.DeathMountain,
            4 or 5 or 8 or 10 or 12=>MusicTrack.LostWoods,
            _=>MusicTrack.LightWorld
        };
    }

    internal static MusicTrack HomeSong(int kind,bool dark)=>kind switch
    {
        1=>MusicTrack.Shop,
        2=>MusicTrack.HyruleCastle,
        3=>dark?MusicTrack.DarkWorldDungeon:MusicTrack.Sanctuary,
        _=>dark?MusicTrack.FortuneTeller:MusicTrack.Kakariko
    };

    internal static MusicTrack DepthSong(bool cave,string motif,bool warped)
    {
        if(warped || motif is "lava" or "furnace" or "eye")return MusicTrack.DarkWorldDungeon;
        if(cave)return motif is "crystal" or "tide"?MusicTrack.FairyFountain:MusicTrack.Cave;
        return motif switch
        {
            "banner"=>MusicTrack.HyruleCastle,
            "chain" or "shutter"=>MusicTrack.SecretWay,
            "books" or "moon"=>MusicTrack.FortuneTeller,
            _=>MusicTrack.LightWorldDungeon
        };
    }

    internal sealed class MusicPlan
    {
        internal readonly Dictionary<int,MusicTrack> Fields=new(),Rooms=new();
        internal void Apply(WorldBook world,RoomBook places)
        {
            foreach(var map in world.Maps)
                if(map.Music==0 && Fields.TryGetValue(map.Id,out var track))map.Music=(int)track;
            foreach(var r in places.Rooms)
                if(r.Music==0 && Rooms.TryGetValue(r.Id,out var track))r.Music=(int)track;
        }
    }

    // An old field may have been renamed. Use its biome marks then. The road
    // graph and explicit pairs identify the world, never the folder alone.
    internal static MusicPlan PlanMusic(int id,WorldBook world,RoomBook places,EventBook book,DecorBook decor)
    {
        var plan=new MusicPlan();
        var addresses=OpenBorders.Addresses(world,book);
        var pairs=decor.WorldPairs??[];
        var ids=new HashSet<int>{id};
        var groups=new HashSet<int>();
        bool more;
        do
        {
            more=false;
            foreach(var (field,a) in addresses)
                if(ids.Contains(field))more|=groups.Add(a.Group);
            foreach(var (field,a) in addresses)
                if(groups.Contains(a.Group))more|=ids.Add(field);
            foreach(var p in pairs)
                if(ids.Contains(p.Light) || ids.Contains(p.Dark))
                {
                    more|=ids.Add(p.Light);
                    more|=ids.Add(p.Dark);
                }
        }while(more);
        if(groups.Count==0)return plan;

        var nightFields=pairs.Select(p=>p.Dark).Concat(world.Maps.Where(f=>f.Campaign?.Dark==true).Select(f=>f.Id)).ToHashSet();
        var nightGroups=nightFields.Where(addresses.ContainsKey).Select(n=>addresses[n].Group).ToHashSet();
        var events=book.Events.ToLookup(e=>e.Map);
        bool Scripted(string map)=>events[map].Any(e=>e.Pages.Any(p=>p.Trigger==EventTrigger.Enter &&
            p.Commands.Any(c=>c.Op is "music" or "musicfile" or "resumemusic")));
        var byPlace=places.Rooms.ToLookup(r=>r.Place);
        var byId=places.Rooms.ToDictionary(r=>r.Id);
        void Add(BookRoom r,MusicTrack song)
        {
            if(r.Music==0 && !Scripted(EventBook.MapKey(true,r.Id)))plan.Rooms.TryAdd(r.Id,song);
        }
        foreach(var f in world.Maps.Where(f=>ids.Contains(f.Id)))
        {
            string map=EventBook.FieldKey(f.Id);
            bool dark=f.Campaign?.Dark ?? (nightFields.Contains(f.Id) ||
                addresses.TryGetValue(f.Id,out var address) && nightGroups.Contains(address.Group));
            var marks=decor.Depth.GetValueOrDefault($"{FieldKey(f.Id)}/0/{f.Width}/{f.Height}");
            var buildings=marks?.Values.Where(m=>m.Design is {Home:>0}).Select(m=>m.Design)
                .DistinctBy(b=>b.Home).ToDictionary(b=>b.Home)??new();
            int houses=0;
            var entrances=events[map].Where(e=>e.Name?.StartsWith("Enter · ",StringComparison.Ordinal)==true)
                .SelectMany(e=>e.Pages).SelectMany(p=>p.Commands)
                .Where(c=>c.Op=="transfer" && c.Arg(0)==2).Select(c=>c.Arg(1)).Distinct();
            foreach(int entry in entrances)
            {
                if(!byId.TryGetValue(entry,out var first) || places.Place(first.Place) is not {} place)continue;
                var rooms=byPlace[first.Place];
                if(place.Kind==PlaceType.House)
                {
                    // Neighbours can share a place. Only the same slot up the
                    // stairwell belongs to this building.
                    if(!buildings.TryGetValue(entry,out var b))continue;
                    if(b.Kind is 0 or 1)houses++;
                    foreach(var r in rooms.Where(r=>(r.Id&255)==(entry&255) && r.Floor>=0 && r.Floor<b.Floors))
                        Add(r,HomeSong(b.Kind,dark || r.Relief?.Warped==true));
                    continue;
                }
                if(place.Kind is not (PlaceType.Dungeon or PlaceType.Cave))continue;
                var theme=rooms.Select(r=>r.Relief).FirstOrDefault(t=>t!=null);
                var song=DepthSong(place.Kind==PlaceType.Cave,theme?.Motif,dark || theme?.Warped==true);
                foreach(var r in rooms)Add(r,song);
            }
            if(f.Music!=0 || Scripted(map))continue;
            var name=f.Name?.Split(" · ").ElementAtOrDefault(1);
            int climate=Enumerable.Range(1,15).FirstOrDefault(k=>Continent.Biome(k)==name);
            if(climate==0)climate=marks?.Values.Where(m=>m.Biome>0).GroupBy(m=>m.Biome)
                .OrderByDescending(g=>g.Count()).Select(g=>g.Key).FirstOrDefault()??0;
            plan.Fields[f.Id]=TravelSong(climate,dark,houses>=2);
        }
        return plan;
    }

    private async Task OfferWorldMusic(int id)
    {
        if(_painting || _picking || WorldDialog!=null || Shapes!=null || _bookBroken || _placesBroken || _worldBroken)return;
        var plan=PlanMusic(id,_project,_places,_book,_decor);
        int fields=plan.Fields.Count,rooms=plan.Rooms.Count;
        if(fields+rooms==0)
        {
            await Dialogs.Ask(this,"World music","No unassigned tracks found. Choose a region of a generated world, or set individual tracks in Map properties.","Close");
            return;
        }
        if(await Dialogs.Ask(this,"Set world music",
            $"Fill in music for {WorldCount(fields,"region")} and {WorldCount(rooms,"room")} across this world and its paired regions? "+
            "Existing track choices and entry music scripts stay in place. Your active music pack supplies any tracks it replaces.",
            "Set music","Cancel")!=0)return;
        var step=Begin("Set world music",new[]{"world","rooms"},MapNode.None,session:false);
        plan.Apply(_project,_places);
        End(step);
        _state.Text=$"Music set for {WorldCount(fields,"region")} and {WorldCount(rooms,"room")}. Ctrl+Z undoes the change.";
    }
}
