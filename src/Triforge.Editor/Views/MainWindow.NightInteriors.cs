using Avalonia;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;
using PlaceType=Triforge.Modding.PlaceKind;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // A house may share a bank with a dozen neighbours. Only its own low
    // byte belongs to the family. The field pair owns the cross-world links.
    internal sealed record LightHome(int Id,string Name,int Kind,int Finish,int[] Levels,string Resident,int[] Wares)
    {
        internal int Floors=>Levels.Length;
    }
    private sealed record LightDungeon(int Id,string Name,bool Cave);

    internal async Task<int> AddNightInteriors(int field,Action<string> progress=null)
    {
        if(_worldBroken || _bookBroken || _placesBroken || UpperPainting)
            throw new InvalidOperationException("Open the lower layer with readable maps, rooms and events first.");
        var pair=_decor.WorldPairs?.Find(p=>p.Light==field || p.Dark==field);
        if(pair==null || _project.Map(pair.Dark) is not {} old || old.Width<11 || old.Height<11 ||
            _book.Events.FirstOrDefault(e=>e.Id==pair.Return && e.Map==EventBook.FieldKey(pair.Dark)) is not {} portal)
            throw new InvalidOperationException("This pair needs a Dark World return portal first.");
        if(ReadLightDistrict(pair.Dark).Count==0)
        {
            _state.Text="No more unpaired houses, shops, caves or ordinary dungeons here.";
            return 0;
        }
        var world=WorldBook.FromJson(WorldJson());
        var map=world.Map(pair.Dark);
        var sheet=world.Tilesets?.FirstOrDefault(s=>s.Id==map.Tileset);
        if(sheet==null || sheet.Picture!=$"{BookTileset.Folder}/blend-{map.Id}-{sheet.Id}.png" ||
            world.Maps.Any(m=>m.Id!=map.Id && m.Tileset==map.Tileset))
            throw new InvalidOperationException("Use a generated Dark World field with its own terrain sheet.");
        var source=TilesetFile(sheet);
        if(!_blendTemps.Contains(source))
        {
            var temp=BlendTemp();
            File.Copy(source,temp);source=temp;
        }
        var plan=ReadField(map,new(portal.X,portal.Y));
        plan.Dark=true;
        plan.Hubs[0]=new(portal.X,portal.Y+3);
        if((uint)portal.X>=map.Width || (uint)plan.Hubs[0].Y>=map.Height)
            throw new InvalidOperationException("Move the return portal away from the edge first.");
        var result=await CommitGeneratedWorld("dark interiors",world,EventBook.FromJson(_book.ToJson()),
            DecorBook.FromJson(_decor.ToJson()),new(){{sheet.Id,source}},[new(plan,[map],null,map.Folder,true)],progress);
        if(Find(Maps,MapKind.Field,map.Id) is {} node){await Open(node);ShowInTree(node);}
        _state.Text=result+"Right-click a linked room to open its counterpart.";
        return WorldResult.Paired;
    }

    private sealed class LightDistrict
    {
        internal List<LightHome> Homes=new();
        internal List<LightDungeon> Dungeons=new();
        internal int Count=>Homes.Count+Dungeons.Count;
    }

    internal int PairedRoom(int id)
    {
        if(_decor.WorldPairs==null || _places.Room(id)==null)return 0;
        foreach(var fields in _decor.WorldPairs)
        {
            var t=fields.Interiors?.Find(r=>r.Light==id || r.Dark==id);
            if(t!=null && _places.Room(t.Light)?.Place==t.LightPlace && _places.Room(t.Dark)?.Place==t.DarkPlace)
                return t.Light==id?t.Dark:t.Light;
        }
        return 0;
    }
    private void LinkRooms(int field,int from,int to)
    {
        var fields=_decor.WorldPairs?.Find(p=>p.Dark==field);
        if(fields==null || _places.Room(from) is not {} light || _places.Room(to) is not {} dark)return;
        var links=fields.Interiors??=new();
        links.RemoveAll(p=>p.Light==from || p.Dark==to);
        links.Add(new(from,to,light.Place,dark.Place));
    }

    private LightDistrict ReadLightDistrict(int dark)
    {
        var result=new LightDistrict();
        if(_decor.WorldPairs?.Find(p=>p.Dark==dark) is not {} pair || _project.Map(pair.Light) is not {} map)return result;
        string source=EventBook.FieldKey(map.Id);
        var marks=_decor.Depth.GetValueOrDefault($"{FieldKey(map.Id)}/0/{map.Width}/{map.Height}");
        // Only pair real outdoor doors. A two-tile door is one place. Never
        // replay story events, item grants, switches, rescue flags or locks.
        var entrances=_book.Events.Where(e=>e.Map==source && e.Name.StartsWith("Enter · "))
            .SelectMany(e=>e.Pages.Where(p=>p.Trigger==EventTrigger.Touch && p.Commands.Count==1))
            .Select(p=>p.Commands[0]).Where(c=>c.Op=="transfer" && c.Arg(0)==2)
            .Select(c=>c.Arg(1)).Distinct().OrderBy(i=>i);
        foreach(int id in entrances)
        {
            if(_places.Room(id) is not {} r || _places.Place(r.Place) is not {} place ||
                place.GuardianSwitch>0 || PairedRoom(id)>0)continue;
            if(place.Kind is PlaceType.Cave or PlaceType.Dungeon)
            {
                result.Dungeons.Add(new(id,place.Name,place.Kind==PlaceType.Cave));
                continue;
            }
            if(place.Kind!=PlaceType.House || marks?.Values.FirstOrDefault(m=>m.Design?.Home==id)?.Design is not {Kind:0 or 1} b)continue;
            var levels=_places.Rooms.Where(t=>t.Place==r.Place && (t.Id&255)==(id&255) && t.Floor>=0)
                .OrderBy(t=>t.Floor).Take(b.Floors).Select(t=>t.Id).ToArray();
            if(levels.Length==0 || levels[0]!=id)continue;
            string inside=EventBook.MapKey(true,id);
            string person=_book.Events.FirstOrDefault(e=>e.Map==inside && e.Villager?.Home==id)?.Villager.Name;
            int[] goods=_book.Events.Where(e=>e.Map==inside).SelectMany(e=>e.Pages).SelectMany(p=>p.Commands)
                .Where(c=>c.Op=="displayware").Select(c=>c.Arg(0)).ToArray();
            result.Homes.Add(new(id,r.Name,b.Kind,b.Finish,levels,person,goods));
        }
        result.Homes=result.Homes.OrderByDescending(h=>h.Kind==1).ThenBy(h=>h.Id).ToList();
        return result;
    }

    internal sealed partial class ShapeWindow
    {
        internal List<LightHome> LightHomes;
        internal readonly List<(int Light,int Dark)> LinkedFloors=new();
        internal bool NightField=>_w._open?.Kind==MapKind.Field && _w._decor.WorldPairs?.Any(p=>p.Dark==_w._open.Id)==true;
        internal LightHome TwinFor(string stamp)=>LightHomes!=null && stamp!=null && stamp.StartsWith(_villageKey+"-") &&
            int.TryParse(stamp.AsSpan(_villageKey.Length+1),out int n)?LightHomes.ElementAtOrDefault(n):null;

        // Keep shingles, grain, masonry and the original alpha mask. Treat
        // window light separately from the roof, timber and shadow colours.
        internal static void NightStone(uint[] pixels,int tone)
        {
            uint ink=Gem((tone%3) switch {0=>0x583878u,1=>0x204868u,_=>0x702848u});
            for(int i=0;i<pixels.Length;i++)
            {
                uint p=pixels[i];
                if(p>>24==0)continue;
                int r=(int)(p&255),g=(int)(p>>8&255),b=(int)(p>>16&255),v=(r*3+g*6+b)/10;
                if(v<28)continue;
                pixels[i]=r>195 && g>126 && b<102?
                    Tint(p,Gem(0x78fff0),76):
                    Tint(Shade(p,93),v<65?Gem(0x181028):v>167?Gem(0x98a0d8):ink,v<65?38:48);
            }
        }
    }

    // Mirror the actual doors in a connected floor, then grow one optional
    // treasure spur off its far end. New room IDs and trials belong to this
    // world alone. The source room data and progression are read-only.
    private DungeonDraft NightDraft(LightDungeon source,int seed)
    {
        int bank=source.Id>>8;
        int entrance=(source.Id&255)^15;
        var draft=new DungeonDraft(entrance,[],[1]);
        var cells=_places.Rooms.Where(r=>r.Id>>8==bank).Select(r=>r.Id&255).ToHashSet();
        foreach(int p in cells.Order())
        {
            var shape=_ro.Get((bank<<8)|p);
            foreach(var d in shape.Doors.SelectMany(layer=>layer))
            {
                int side=(int)d.Side;
                if(!IsOuterPlace(side,d.Position) || IsExitType(d.Type))continue;
                int q=DungeonDraft.Next(p,side);
                if(!cells.Contains(q))continue;
                draft.Rooms.Add(p^15);draft.Rooms.Add(q^15);
                draft.Doors.Add(DungeonDraft.Edge(p^15,q^15));
            }
        }
        var walk=draft.Distances();
        draft.Rooms.IntersectWith(walk.Keys);
        draft.Doors.RemoveWhere(edge=>!walk.ContainsKey(edge>>8) || !walk.ContainsKey(edge&255));
        foreach(var (from,_) in walk.OrderByDescending(k=>k.Value).ThenBy(k=>k.Key))
        {
            for(int i=0;i<4;i++)
            {
                int side=(seed+i)&3;
                int q=DungeonDraft.Next(from,side);
                if(q<0 || cells.Contains(q^15) || from==entrance && side==1)continue;
                draft.Rooms.Add(q);draft.Doors.Add(DungeonDraft.Edge(from,q));
                draft.Roles[q]=DungeonDraft.Purpose.Treasure;
                return draft;
            }
        }
        return draft;
    }
}
