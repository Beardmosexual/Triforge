using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;

internal sealed record FormDen(int Kind,int X,int Y,int Seed)
{
    internal bool Crow=>Kind==2;
    internal int Order=>Seed%6;
    internal int Roots=>Seed/6%3;
    internal int Next(int stage)=>FieldTerrain.RuneOrder(Order)[stage];
    internal (int x,int y) Pad(int n)
    {
        int x=n switch{0=>5,1=>8,_=>11};
        if((Seed&16)!=0)x=16-x;
        // The crow must cross the chasm. Wolf targets have room to face
        // either one stone with a bite or two matching roots with one sweep.
        return (x*16+8,(n==1?(Crow?10:9):6)*16+8);
    }
    internal bool Matches(int stage,bool claw,int x,int y,int facing)
    {
        if(Crow || (uint)stage>=3)return false;
        int n=Next(stage);
        if(claw!=(n==Roots))return false;
        var (cx,cy)=Pad(n);
        var (dx,dy)=facing switch{0=>(0,-1),1=>(0,1),2=>(-1,0),_=>(1,0)};
        bool Hit(int px)
        {
            int a=(px-x)*dx+(cy-y)*dy,b=(px-x)*dy-(cy-y)*dx;
            return a>=-3 && a<=(claw?25:31) && Math.Abs(b)<=(claw?24:11);
        }
        return claw?Hit(cx-14) && Hit(cx+14):Hit(cx);
    }
}

internal static partial class FormDens
{
    private sealed class Site(int map,FormDen den,int room,EntranceId door,ModWorld world)
    {
        internal readonly int Map=map,Room=room;
        internal readonly FormDen Den=den;
        internal readonly ModWorld World=world;
        internal readonly EntranceId Door=door;
        internal Exit Return;
        private readonly string _key=$"CharmDen.1.{map}.{den.Kind}.{den.Seed}";
        internal int Stage
        {
            get=>Math.Clamp(ModLoader.EventsFileData.Get(_key,0),0,4);
            set=>ModLoader.EventsFileData.Set(_key,value);
        }
        internal bool Ready=>DarkForms.Current==(DarkForms.Body)Den.Kind && DarkForms.Chosen==Den.Kind &&
            (DarkForms.Owned&Den.Kind)!=0;
        internal int Left=>Game.World.Rooms.WorldX((RoomId)Room,0);
        internal int Top=>Game.World.Rooms.WorldY((RoomId)Room,0);
        internal int X=>link_x_coord+8-Left;
        internal int Y=>link_y_coord+16-Top;
        internal bool ByChest=>Math.Abs(X-128)<26 && Math.Abs(Y-74)<24;
    }
    private static readonly Dictionary<int,Site> Rooms=new();
    private static readonly Dictionary<ModWorld,List<Site>> Fields=new();
    private static Site Inside=>player_is_indoors!=0?Rooms.GetValueOrDefault(dungeon_room_index):null;
    internal static int Field(int room)=>Rooms.TryGetValue(room,out var s)?s.Map:-1;
    private static Site _action;
    private static bool _leave;
    private static string _hint;
    private static ModImage _caption;

    internal static void Load(WorldBook book,EventBook events)
    {
        Rooms.Clear();Fields.Clear();_action=null;_leave=false;
        if(!book.Maps.Any(m=>m.FormDens?.Count>0))return;
        var rooms=Game.World.Rooms;
        var taken=rooms.Changed.Select(r=>(int)r.Id).ToHashSet();
        var used=events.Events.Select(e=>e.Map).ToHashSet();
        int id=0x7f00;
        foreach(var map in book.Maps.Where(m=>m.FormDens!=null).OrderBy(m=>m.Id))
        {
            if(WorldBook.WorldOf(map.Id) is not {} world || (map.Campaign?.Dark??WorldAtlas.Find(map.Id)?.Dark)!=true)continue;
            foreach(var den in map.FormDens)
            {
                if(den.Kind is not (1 or 2) || den.Seed<0 || den.X<1 || den.X>=map.Width-1 ||
                    den.Y<2 || den.Y>=map.Height-1)continue;
                // Skip every authored room, native room, event target and
                // runtime grotto. Without a valid return, expose no entrance.
                while(id>=0x200 && (!rooms.IsNewRoomId(id) || taken.Contains(id) || RoomBook.IsMade(id) ||
                    used.Contains(EventBook.MapKey(true,id)) || rooms.BigRoomOf(id)!=null))id-=0x100;
                if(id<0x200)return;
                int room=id;id-=0x100;
                try
                {
                    var original=rooms[RoomId.OldMansCaveUpper].Original;
                    var d=new RoomDefinition{Layout=RoomLayout.FourQuarters,Floor1=original.Floor1,Floor2=original.Floor2};
                    d.CopyLookFrom(original);
                    foreach(int x in new[]{7,23})d.Objects[0].Add(new RoomObject(RoomSingleObject.TorchLit,x,8));
                    rooms[(RoomId)room].Set(d);
                    var door=Game.World.Entrances.AddLike(EntranceId.OldMansCaveUpper,room);
                    RoomArrival.Place((int)door,room,8,11,true);
                    var site=new Site(map.Id,den,room,door,world){Return=world.AddExit(0,den.X,den.Y-1)};
                    if(den.Crow)for(int x=2;x<=13;x++)
                        Game.World.Tiles.SetPictureInRoom((RoomId)room,x*16,128,Gap(),0,TileLayer.Ground,TileBehavior.Solid);
                    foreach(int x in new[]{7,8})
                        Game.World.Tiles.SetPictureInRoom((RoomId)room,x*16,192,Stairs(),0,TileLayer.Ground,TileBehavior.Floor);
                    Rooms[room]=site;
                    if(!Fields.TryGetValue(world,out var sites))Fields[world]=sites=new();
                    sites.Add(site);
                }
                catch(Exception ex){Game.Log.Error("Charms","Skipped optional room: "+ex.Message);}
            }
        }
    }
    internal static bool FlightCell(int room,int x,int y)=>Rooms.TryGetValue(room,out var s) && s.Den.Crow &&
        (x&511) is >=48 and <208 && (y&511) is >=128 and <144;
    internal static bool OverGap(int room,int y)=>Rooms.TryGetValue(room,out var s) && s.Den.Crow &&
        y-s.Top+16>=128 && y-s.Top+8<144;

    private static Site Near()
    {
        if(main_module_index!=9 || Game.World.ModWorlds.Current is not {} world || !Fields.TryGetValue(world,out var list))return null;
        foreach(var s in list)
            if(Math.Abs(link_x_coord+8-s.Den.X*16-8)<=12 && Math.Abs(link_y_coord+16-s.Den.Y*16-8)<=12)return s;
        return null;
    }
    internal static bool Input(Buttons pressed)
    {
        if(Rooms.Count==0 || submodule_index!=0 || (pressed&(Buttons.A|Buttons.X))==0)return false;
        if(Inside is {} s)
        {
            if(main_module_index!=7)return false;
            _leave=(pressed&Buttons.X)!=0;
            if(_leave || s.ByChest)_action=s;
            return true;
        }
        if((pressed&Buttons.A)==0 || Near() is not {} outside || !outside.Ready)return false;
        _action=outside;_leave=false;
        return true;
    }
    private static void Advance(Site s)
    {
        int stage=s.Stage;
        if(stage>=3 || !s.Ready)return;
        s.Stage=stage+1;
        Game.Sound.PlayEffect(stage==2?SoundEffect.Secret:SoundEffect.Chime);
    }
    internal static void WolfAttack(int dir,bool claw)
    {
        if(Inside is {} s && s.Ready && s.Den.Matches(s.Stage,claw,s.X,s.Y-2,dir))Advance(s);
    }
    private static void Caption(string hint)
    {
        if(_hint!=hint)
        {
            _hint=hint;
            _caption=ModImage.Text(hint,0xff9de5ffu,true);
        }
        Game.Graphics.DrawHud(_caption,0,Math.Max(2,(256-_caption.FrameWidth)/2),204);
    }
    internal static void Frame()
    {
        var action=_action;_action=null;
        if(Rooms.Count==0 || submodule_index!=0 || !Game.World.IsPlaying || MapEventRunner.Instance.Holding)return;
        if(Inside is {} s && main_module_index==7)
        {
            // Return checks precede every form, order or prize check.
            if((action==s && _leave) || (s.X is >=112 and <144 && s.Y is >=192 and <208))
            {
                Game.World.ModWorlds.Warp(s.World,s.Return,Facing.Down);
                return;
            }
            InRoom(s,action==s);
            return;
        }
        if(main_module_index!=9 || Game.World.ModWorlds.Current is not {} world || !Fields.TryGetValue(world,out var list))return;
        foreach(var site in list)
        {
            var d=site.Den;
            if(Math.Abs(link_x_coord-d.X*16)>176 || Math.Abs(link_y_coord-d.Y*16)>160)continue;
            Game.Graphics.DrawGameShadow(Sign(d.Crow,site.Stage==4),d.X*16,d.Y*16,2);
        }
        if(Near() is not {} near)return;
        if(action==near && near.Ready && link_player_handler_state==0 && link_auxiliary_state==0 &&
            link_picking_throw_state==0 && flag_is_link_immobilized==0 &&
            !FieldTerrain.BlocksFeet(near.Den.X*16,near.Den.Y*16-8) && !FieldTerrain.BlocksFeet(near.Den.X*16,near.Den.Y*16-16))
        {
            Game.World.EnterEntrance(near.Door);
            return;
        }
        Caption(near.Ready?(near.Den.Crow?"A  Wind roost":"A  Fang hollow"):
            (DarkForms.Owned&near.Den.Kind)==0?(near.Den.Crow?"Crow charm in Light World":"Wolf charm in Light World"):
            (near.Den.Crow?"Equip the Crow Charm":"Equip the Wolf Charm"));
    }
    private static void InRoom(Site s,bool action)
    {
        int stage=s.Stage;
        var den=s.Den;
        var order=FieldTerrain.RuneOrder(den.Order);
        if(den.Crow && s.Ready && stage<3)
        {
            var (x,y)=den.Pad(order[stage]);
            if(Math.Abs(s.X-x)<=12 && Math.Abs(s.Y-y)<=12){Advance(s);stage=s.Stage;}
        }
        if(action && s.Ready && stage==3 && s.ByChest)
        {
            s.Stage=stage=4;
            Game.Link.Rupees+=100;
            Game.Link.Heal(Game.Link.MaxHealth);
            Game.Sound.PlayEffect(SoundEffect.ItemGet);
        }
        Game.Graphics.DrawHud(GrottoArt.Tablet(den.Order,Math.Min(stage,3),false),0,88,37);
        for(int n=0;n<3;n++)
        {
            var (x,y)=den.Pad(n);
            bool lit=Array.IndexOf(order,n)<stage;
            void Tile(int at)=>Game.Graphics.DrawGameShadow(GrottoArt.Rune(n,lit,false),s.Left+at-11,s.Top+y-11,2);
            if(!den.Crow && n==den.Roots){Tile(x-14);Tile(x+14);}
            else Tile(x);
        }
        Game.Graphics.DrawWorldStanding(Chest(stage==4),0,s.Left+120,s.Top+62,s.Top+78);
        Caption(stage==4?"100 rupees taken   X leave":!s.Ready?"Equip the charm   X leave":
            stage==3?"A  Open chest   X leave":den.Crow?"Fly in order   X leave":
            den.Next(stage)==den.Roots?"Y  Sweep the pair   X leave":"B  Bite one rune   X leave");
    }
}
