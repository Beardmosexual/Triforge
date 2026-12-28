using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;

internal static partial class Hearth
{
    private static RoomBook _rooms;
    private static string _lastMap;
    internal sealed record Patch(int Field,int X,int Y,int Food)
    {
        internal string Key=>Field+"."+X+"."+Y;
    }
    private sealed record Loose(int Field,int X,int Y,int Food){internal int Age;}
    internal static readonly Dictionary<int,List<Patch>> Plants=new();
    private static readonly List<Loose> _loose=new();
    private static readonly Random HarvestRoll=new();
    private static int _message,_icon;
    private static long Now=>DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    internal static void BindRooms(RoomBook rooms)
    {
        Reset();ResetLand();_rooms=rooms;Houses.Clear();ByRoom.Clear();ByField.Clear();Plants.Clear();_starter=null;
    }
    internal static void BindFields(WorldBook world,EventBook events,FieldTerrain.Book terrain)
    {
        Houses.Clear();ByRoom.Clear();ByField.Clear();Plants.Clear();_starter=null;
        ResetLand();
        if(events==null || _rooms==null)return;
        _defaultMode=world.Maps.FirstOrDefault(m=>m.Id==world.Start?.Map)?.Outing??0;
        if(_defaultMode is <0 or >3)_defaultMode=0;
        var maps=world.Maps.ToDictionary(m=>EventBook.FieldKey(m.Id));
        var groups=events.Events.ToLookup(e=>e.Map);
        var doors=events.Events.Where(e=>maps.ContainsKey(e.Map) && e.Name?.StartsWith("Enter · ",StringComparison.Ordinal)==true &&
            e.Pages is [{Trigger:EventTrigger.Touch,Commands:[{Op:"transfer"} c]}] && c.Arg(0)==2)
            .ToLookup(e=>e.Pages[0].Commands[0].Arg(1));
        foreach(var room in _rooms.Rooms)
        {
            if(room.Floor!=0 || room.Cottage is <0 or >3)continue;
            string map=EventBook.MapKey(true,room.Id);
            var local=groups[map].ToList();
            var front=HomeExit.Find(room.Id,local,_rooms);
            if(front is not {Centre:128,Threshold:192})continue;
            var pair=doors[room.Id].OrderBy(e=>e.X).ToList();
            if(pair.Count!=2 || pair[0].Map!=pair[1].Map || pair[1].X!=pair[0].X+1 || pair[1].Y!=pair[0].Y)continue;
            var lot=pair[0];var field=maps[lot.Map];
            var leave=local.FirstOrDefault(e=>e.X==7 && e.Y==12 && e.Name?.StartsWith("Leave · ")==true);
            if(leave?.Pages.FirstOrDefault()?.Commands.FirstOrDefault() is not {Op:"transfer"} exit || exit.Arg(0)!=3 ||
                exit.Arg(1)!=field.Id || exit.Arg(2)!=lot.X || exit.Arg(3)!=lot.Y+1 ||
                lot.X<0 || lot.X+1>=field.Width || lot.Y<0 || lot.Y+1>=field.Height)continue;
            bool shop=room.Cottage==3 || local.Any(e=>e.Villager?.Role=="Shopkeeper");
            bool legacy=room.Cottage==0;
            // Once a designer explicitly designates homes, leave all unmarked
            // houses in that project alone. Older empty generated lots still work.
            if(legacy && !shop && _rooms.Rooms.Any(r=>r.Cottage is 1 or 2))continue;
            if(!shop && (local.Any(e=>e.Villager!=null) || legacy && (room.Relief?.Home==null ||
                !lot.Name.Contains("house ",StringComparison.OrdinalIgnoreCase) ||
                local.Any(e=>e.Pages.Count!=1 || e.Pages[0].Commands is not [{Op:"transfer"}]))))continue;
            string title=lot.Name.Substring("Enter · ".Length);
            var a=new Address(room.Id,field.Id,lot.X,lot.Y,title,shop?3:legacy?1:room.Cottage,
                field.Region?.Group??field.Folder,field.Campaign?.Dark??WorldAtlas.Find(field.Id)?.Dark==true,legacy);
            ByRoom[room.Id]=a;Houses.Add(a);
        }
        int start=world.Start?.Map??-1;
        _starter=Houses.Where(a=>a.Role==1).OrderBy(a=>a.Field==start?0:1).ThenBy(a=>a.Dark)
            .ThenBy(a=>a.Legacy).ThenBy(a=>a.Room).FirstOrDefault();
        foreach(var group in Houses.GroupBy(h=>EventBook.FieldKey(h.Field)))ByField[group.Key]=group.ToArray();
        if(!Enabled)return;
        foreach(var m in world.Maps)
        {
            if(terrain?.Depth==null || !terrain.Depth.TryGetValue($"{0x100000+m.Id}/0/{m.Width}/{m.Height}",out var marks))continue;
            var reserved=groups[EventBook.FieldKey(m.Id)].Select(e=>e.Y<<16|e.X).ToHashSet();
            if(world.Start is {Room:null} startAt && startAt.Map==m.Id)
                for(int u=-1;u<=1;u++)for(int v=-1;v<=1;v++)reserved.Add((startAt.Y+v)<<16|(startAt.X+u));
            var lower=m.GetTiles();var upper=BookUpper.Decode(m.Upper,lower.Length);
            IndexLand(m,marks,reserved,lower,upper);
            var crops=new List<Patch>();
            foreach(var (pos,mark) in marks.OrderBy(k=>Hash(k.Key,m.Id)))
            {
                int x=pos&65535,y=pos>>16;
                if(x<2 || y<2 || x>=m.Width-2 || y>=m.Height-2 || mark?.Terrain!="wild:soil" ||
                    mark.Tile!=lower[y*m.Width+x] || upper[y*m.Width+x]>=0 || mark.Crossing!=null ||
                    mark.Surface>0 || reserved.Contains(pos))continue;
                if(crops.Any(p=>Math.Abs(p.X-x)+Math.Abs(p.Y-y)<14))continue;
                bool nearTree=false,nearRoad=false;
                for(int dy=-2;dy<=2;dy++)for(int dx=-2;dx<=2;dx++)
                    if(marks.TryGetValue(((y+dy)<<16)|(x+dx),out var near))
                    {nearTree|=near.Terrain=="wild:tree";nearRoad|=near.Terrain=="auto:path";}
                int f=(int)(Hash(pos^0x5123,m.Id)%5);
                int type=f<2?f:nearTree?2:nearRoad?1:mark.Biome is 1 or 7 or 10?0:f%3;
                crops.Add(new(m.Id,x,y,type));
                if(crops.Count>=Math.Clamp(m.Width*m.Height/850,3,8))break;
            }
            if(crops.Count>0)Plants[m.Id]=crops;
            Scatter(m.Id,crops);
        }
        if(!_registered){Inventory.Instance.AddPage(Page);Inventory.Instance.AddPage(Trails);_registered=true;}
    }
    private static uint Hash(int cell,int field)
    {
        uint x=unchecked((uint)(cell*1103515245+field*12345));x^=x>>16;
        return unchecked(x*2654435761u);
    }
    internal static bool Ready(string key)=>Bag.Picked.GetValueOrDefault(key)<=Now;
    internal static bool Gather(Patch patch)
    {
        if(!Ready(patch.Key) || !Add(patch.Food,Bag.Effect==4?2:1))return false;
        long time=Now;
        foreach(var k in Bag.Picked.Where(p=>p.Value<=time).Select(p=>p.Key).ToArray())Bag.Picked.Remove(k);
        Bag.Picked[patch.Key]=time+900;Got(patch.Food);return true;
    }
    private static void Got(int food)
    {
        Save();_icon=food;_message=55;Game.Sound.PlayEffect(SoundEffect.Blip);
    }
    internal static int MonsterFood(int type,int roll,int rank)
    {
        if(roll>=Math.Min(60,12+rank*8))return -1;
        return (SpriteId)type switch
        {
            SpriteId.Crab or SpriteId.Octorok or SpriteId.OctorokFourWay or SpriteId.FireballZora or SpriteId.WalkingZora=>3,
            SpriteId.Buzzblob or SpriteId.Tektite or SpriteId.MiniMoldorm=>4,
            SpriteId.Moblin or SpriteId.BushHoarder=>2,
            SpriteId.Leever or SpriteId.Geldman=>1,_=>-1
        };
    }
    internal static void Monster(int type,int rank,int x,int y)
    {
        if(!Enabled || Game.World.ModWorlds.Current is not {} world)return;
        int food=MonsterFood(type,HarvestRoll.Next(100),rank);
        if(food>=0)Drop(world,x,y,food);
        if(Trek && (rank>=3 || HarvestRoll.Next(6)==0))Drop(world,x+7,y,MaterialIcon+(rank>=3?4:HarvestRoll.Next(2)+2));
    }
    internal static void Bush(ModWorld world,int x,int y,int native)
    {
        if(!Enabled)return;
        if(native==527 && Trek && HarvestRoll.Next(4)==0)Drop(world,x*16,y*16,MaterialIcon+(HarvestRoll.Next(5)==0?4:1));
        if(native!=54)return;
        if(Trek && HarvestRoll.Next(100)<12)Drop(world,x*16,y*16,MaterialIcon+(HarvestRoll.Next(3)==0?5:0));
        if(HarvestRoll.Next(100)>=8)return;
        Drop(world,x*16,y*16,HarvestRoll.Next(4) switch {0=>2,1=>4,_=>0});
    }
    private static void Drop(ModWorld world,int x,int y,int food)
    {
        if(_loose.Count<24)_loose.Add(new(WorldBook.MapOf(world),x,y,food));
    }
    private static (int X,int Y) Origin(int id)=>((id&15)*512,Game.World.Rooms.WorldY((RoomId)id,0));
    private static bool Close(int x,int y,int radius)
    {
        var (ox,oy)=Origin(dungeon_room_index);
        return Math.Abs(link_x_coord+8-ox-x*8)<=radius && Math.Abs(link_y_coord+16-oy-y*8)<=radius;
    }
    private static void Paint(int icon,int x,int y,int foot)=>Game.Graphics.DrawWorldStanding(icon>=MaterialIcon?TrailArt.Icon(icon-MaterialIcon):HearthArt.Icon(icon),0,x,y,foot);
    internal static readonly (int X,int Y)[] Fixtures=[(9,10),(9,16),(21,10),(22,21)];
    private static int Pot(Address a)=>a.Legacy?15:9;
    // Only the cleared bays of new cottages have dedicated solid furniture.
    // Keep the shop counter, old saves, native walls and stairs untouched.
    private static void Solid(int x,int y)
    {
        for(int v=y-1;v<=y;v++)for(int u=x-1;u<=x;u++)
        {
            int cell=v*64+u;
            if(Get_dung_bg2_attr_table(cell)==0)Set_dung_bg2_attr_table(cell,1);
        }
    }
    internal static void Frame(string map,bool free)
    {
        if(!Enabled || !Game.World.IsPlaying)return;
        if(_lastMap!=map)
        {
            _priorHealth=-1;_lastMap=map;_trailField=false;_lastX=-1;_climate=0;_moving=_effort=false;Page.Reset();
        }
        if(free && flag_is_link_immobilized==0)Digest();
        TrailFrame(free);
        if(_flight is {} flight)
        {
            _flight=null;
            if(SafeToFly() && CanFly(WorldBook.MapOf(Game.World.ModWorlds.Current),flight))
            {
                Game.Sound.PlayEffect(SoundEffect.Secret);
                var target=WorldBook.WorldOf(flight.Field);
                Game.World.ModWorlds.Warp(target,target.AddExit(0,flight.X,flight.Y),Facing.Down);
                return;
            }
        }
        if(_message>0){Paint(_icon,link_x_coord,link_y_coord-19+_message/16,link_y_coord+40);_message--;}
        if(Inside is {} a)
        {
            var (ox,oy)=Origin(a.Room);
            void At(int icon,int u,int v)
            {
                if(!a.Legacy && !a.Shop && icon!=14)Solid(u,v);
                Paint(icon,ox+8*u-8,oy+8*v-8,oy+8*v+7);
            }
            if(a.Shop){At(9,16,22);return;}
            if(!Owned(a)){At(6,Pot(a),a.Legacy?16:10);return;}
            At(5,Pot(a),a.Legacy?16:10);
            if(Fitted(a,0))At(Ready("P"+a.Id)?10:11,a.Legacy?17:9,a.Legacy?19:16);
            if(Fitted(a,1))At(12,a.Legacy?15:21,a.Legacy?14:10);
            if(Fitted(a,2))At(13,a.Legacy?15:22,a.Legacy?19:21);
            if(!a.Legacy && (frame_counter&31)<24)At(14,9,8);
            return;
        }
        if(main_module_index!=9 || Game.World.ModWorlds.Current is not {} w)return;
        int id=WorldBook.MapOf(w);
        if(ByField.TryGetValue(map,out var lots))foreach(var h in lots)
            if(Math.Abs(h.X*16-link_x_coord)<260 && Math.Abs(h.Y*16-link_y_coord)<200)
                Paint(h.Shop?9:Owned(h)?7:6,h.X*16-14,h.Y*16-14,h.Y*16+1);
        if(Trek)DrawSupplies(id,free && submodule_index==0 && flag_is_link_immobilized==0);
        if(Plants.TryGetValue(id,out var herbs))
        foreach(var p in herbs)
        {
            int x=p.X*16,y=p.Y*16;
            if(Math.Abs(x-link_x_coord)>260 || Math.Abs(y-link_y_coord)>200 || !Ready(p.Key))continue;
            Paint(p.Food,x,y,y+13);
            if(free && Math.Abs(link_x_coord-x)<10 && Math.Abs(link_y_coord+8-y)<10)Gather(p);
        }
        for(int i=_loose.Count-1;i>=0;i--)
        {
            var o=_loose[i];
            if(o.Field!=id || o.Food>=MaterialIcon && !Trek || ++o.Age>540){_loose.RemoveAt(i);continue;}
            Paint(o.Food,o.X,o.Y-(o.Age<24?Math.Min(o.Age,24-o.Age):0),o.Y+17);
            if(free && o.Age>12 && Math.Abs(link_x_coord-o.X)<15 && Math.Abs(link_y_coord+8-o.Y)<15 && (o.Food>=MaterialIcon?Collect(o.Food-MaterialIcon):Add(o.Food)))
            {Got(o.Food);_loose.RemoveAt(i);}
        }
    }
    private static void Confirm(string question,string yes,Func<string> action)=>
        Game.Texts.Ask(question,[yes,"Cancel"],i=>{if(i==0)Game.Texts.Show(action());});
    internal static bool Interact(string map)
    {
        if(!Enabled || map!=_lastMap || DarkForms.Restricted)return false;
        if(AtCamp && Inside==null)return FireMenu();
        if(Inside is not {} a)return false;
        if(a.Shop)
        {
            if(!Close(16,22,21))return false;
            Pick("Provisions",Prices.Select((price,i)=>(i==5?"Home Ocarina":Foods[i])+" "+price).ToArray(),
                i=>Confirm("Spend "+Prices[i]+" rupees?","Buy",()=>Shop(i)));
            return true;
        }
        if(Close(Pot(a),a.Legacy?16:10,a.Legacy?15:23))
        {
            if(!Owned(a))Confirm("Vacant cottage. Buy for "+a.Price+" rupees?","Buy house",()=>Buy(a));
            else Game.Texts.Ask("At your hearth",["Cook","Furnish","Cancel"],i=>{
                if(i==0)Pick("Cook a meal",Recipes.Select(t=>t.Name).ToArray(),n=>
                    Confirm(string.Join(" + ",Recipes[n].Need.Select(t=>Foods[t]))+"?","Cook",()=>Cook(n)));
                if(i==1)Pick("Furnish this home",Additions,n=>Confirm(Uses[n]+". "+Costs[n]+" rupees?","Install",()=>Install(a,n)));
            });
            return true;
        }
        if(Fitted(a,0) && Close(a.Legacy?17:9,a.Legacy?19:16,a.Legacy?9:23))
        {
            string key="P"+a.Id;
            if(Ready(key) && Add(0)){Bag.Picked[key]=Now+300;Got(0);Game.Texts.Show("Fresh mint picked.");}
            else Game.Texts.Show("Come back for mint later.");
            return true;
        }
        if(Fitted(a,2) && Close(a.Legacy?15:22,a.Legacy?19:21,a.Legacy?10:23))
        {
            Game.Link.Health=Game.Link.MaxHealth;Game.Link.Magic=Game.Link.Limits.MaxMagic;
            if(Trek){Pack.Food=Pack.Energy=100;Save();}
            Game.Texts.Show("A quiet meal. Hearts and magic restored.");return true;
        }
        return false;
    }
}
