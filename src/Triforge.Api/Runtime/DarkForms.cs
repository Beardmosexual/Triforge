using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;
using Triforge.ZeldaGame;
using Player=Triforge.ZeldaGame.Player;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;

// This state belongs to the project save. It never changes native world bits,
// gear, or the story's Moon Pearl rule just to make an animal playable.
internal static partial class DarkForms
{
    internal enum Body { Human, Wolf, Crow, Bunny }
    private const string Storage="DarkCharms.1";
    private static int Value=>ModLoader.EventsFileData.Get(Storage,0);
    internal static int Owned=>Value&3;
    internal static int Chosen=>Value>>2;
    private static readonly Dictionary<int,int> RoomFields=new();
    private static readonly Dictionary<int,int> RoomPlaces=new();
    private static readonly Dictionary<int,int> Places=new();
    private static Body _body;
    private static bool _bound,_inWorld,_landing=true;
    private static int _attack,_cooldown,_direction,_step,_x,_y;
    private static bool _claw;
    private static readonly CharmPage Page=new();
    internal static Body Current=>_body;
    internal static bool Animal=>_body is Body.Wolf or Body.Crow;
    internal static bool Restricted=>_body!=Body.Human && main_module_index is 7 or 9 && submodule_index==0;
    internal static bool MuteGear=>_body is Body.Wolf or Body.Bunny;
    internal static bool Replacing=>Animal && main_module_index is 7 or 9 && link_visibility_status!=12 &&
        link_timer_tempbunny==0 && link_need_for_poof_for_transform==0 && !ModHost.Player.LinkHidden;
    internal static void Reset()
    {
        _body=Body.Human;_inWorld=false;_landing=true;_attack=_cooldown=_step=0;
        Page.Reset();
    }
    internal static void BindRooms(RoomBook rooms)
    {
        RoomPlaces.Clear();Places.Clear();
        foreach(var p in rooms.Places)if(p.CampaignMap is int map)Places[p.Id]=map;
        foreach(var r in rooms.Rooms)RoomPlaces[r.Id]=r.Place;
    }
    internal static void BindFields(WorldBook book,EventBook script)
    {
        Reset();RoomFields.Clear();
        RegisterPage();
        // The source of a generated house door also identifies its upper floors.
        var fields=book.Maps.ToDictionary(m=>EventBook.FieldKey(m.Id),m=>m.Id);
        foreach(var e in script.Events)
        {
            if(!fields.TryGetValue(e.Map,out int map))continue;
            foreach(var p in e.Pages)foreach(var cmd in p.Commands)
                if(cmd.Op=="transfer" && cmd.Arg(0)==2)RoomFields[cmd.Arg(1)]=map;
        }
        AddLegacyTreasures(book,script);
    }
    private static int Source()
    {
        if(player_is_indoors==0)return WorldBook.MapOf(Game.World.ModWorlds.Current);
        int room=dungeon_room_index;
        int source=FormDens.Field(room);
        if(source>=0)return source;
        if(RoomFields.TryGetValue(room,out int direct))return direct;
        if(!RoomPlaces.TryGetValue(room,out int place))return -1;
        if(Places.TryGetValue(place,out int field))return field;
        foreach(var (door,map) in RoomFields)
            if(RoomPlaces.TryGetValue(door,out int home) && place==home)return Places[place]=map;
        return -1;
    }
    internal static Body Resolve(bool dark,bool pearl,int value)
    {
        if(!dark)return Body.Human;
        int choice=value>>2;
        if(choice is 1 or 2 && (value & choice)!=0)return (Body)choice;
        return pearl?Body.Human:Body.Bunny;
    }
    internal static void RegisterPage()
    {
        if(!_bound){Inventory.Instance.AddPage(Page);_bound=true;}
    }
    internal static string Give(int kind,bool secret=false)
    {
        RegisterPage();
        if(kind is not (1 or 2))return "Unknown charm.";
        ModLoader.EventsFileData.Set(Storage,Value|kind);
        Page.Reset();
        Game.Sound.PlayEffect(SoundEffect.ItemGet);
        return (kind==1?"Wolf Charm":"Crow Charm")+(secret?
            "[2]Equip in Charms. Search this[3]region in the Dark World.":
            "[2]Equip on the Charms page.[3]Works in the Dark World.");
    }
    internal static bool Choose(int kind)
    {
        if(kind is <0 or >2 || (kind!=0 && (Owned&kind)==0))return false;
        if(_body==Body.Crow && !_landing && kind!=2)return false;
        ModLoader.EventsFileData.Set(Storage,Owned|(kind<<2));
        return true;
    }
    internal static void Sync()
    {
        if(MapEventRunner.OutOfPlay){if(_inWorld)Reset();return;}
        if(main_module_index is not (7 or 9) || submodule_index!=0 || link_health_current==0)return;
        int map=Source();
        bool dark=map>=0 && (WorldBook.VisitedField(map)?.Campaign?.Dark??WorldAtlas.Find(map)?.Dark==true);
        // Leave the original game and transient bunny curses entirely to the engine.
        if(map<0 && !_inWorld)return;
        if(link_timer_tempbunny!=0 || link_need_for_poof_for_transform!=0 ||
            link_player_handler_state==Player.kPlayerState_TempBunny)return;
        if(link_player_handler_state is not (Player.kPlayerState_Ground or Player.kPlayerState_PermaBunny) ||
            link_auxiliary_state!=0 || link_picking_throw_state!=0 || link_is_running!=0 ||
            link_position_mode!=0 || link_is_in_deep_water!=0 || flag_is_link_immobilized!=0)return;
        bool pearl=dark && (GameHost.StoryAnswer(GameHost.kStoryMoonPearl,link_item_moon_pearl!=0) ||
            Relics.Wearing(RelicKind.Pearl)!=null);
        var want=Resolve(dark,pearl,dark?Value:0);
        bool ours=_inWorld;
        _inWorld=map>=0;
        if(!dark && !ours && _body==Body.Human)return;
        if(want!=_body){_attack=_cooldown=_step=0;_landing=true;}
        // Restore only a permanent map transformation that this system owns.
        if(want==Body.Bunny)
        {
            if(link_player_handler_state!=Player.kPlayerState_PermaBunny || link_is_bunny==0 || link_is_bunny_mirror==0)
            {
                link_player_handler_state=Player.kPlayerState_PermaBunny;
                link_is_bunny=link_is_bunny_mirror=1;
                LoadGfx.LoadGearPalettes_bunny();
            }
        }
        else if((_body==Body.Bunny || dark) && (link_is_bunny!=0 || link_is_bunny_mirror!=0 ||
            link_player_handler_state==Player.kPlayerState_PermaBunny))
        {
            link_player_handler_state=Player.kPlayerState_Ground;
            link_is_bunny=link_is_bunny_mirror=0;
            LoadGfx.LoadActualGearPalettes();
        }
        _body=want;
    }
    internal static byte Speed(int setting,byte game)
    {
        if(!Restricted || !Animal || link_player_handler_state!=Player.kPlayerState_Ground || setting is not (0 or 1 or 12 or 13))return game;
        // Sixteenths of a pixel per frame with the native diagonal ratio.
        return (byte)(_body==Body.Wolf ? (setting%2==0?48:34) : (setting%2==0?38:27));
    }
    internal static byte Terrain(int x,int y,byte tile)
    {
        if(player_is_indoors!=0)return _body==Body.Crow && FormDens.FlightCell(dungeon_room_index,x,y)?(byte)0:tile;
        if(_body!=Body.Crow || main_module_index!=9 ||
            Game.World.ModWorlds.Current is not {} world || x<0 || y<0 ||
            x>=world.PixelWidth(0) || y>=world.PixelHeight(0))return tile;
        if(MapEventRunner.Instance.BlocksRoad(x,y))return (byte)TileBehavior.Solid;
        // Keep gates, architecture and the map edge solid. Ground checks by
        // other actors never use this override.
        return (TileBehavior)tile is TileBehavior.DeepWater or TileBehavior.ShallowWater or
            TileBehavior.Pit or TileBehavior.Spikes or TileBehavior.ThickGrass or TileBehavior.Ice ||
            FieldTerrain.PlantAt(world,x>>4,y>>4)?(byte)0:tile;
    }
    internal static Buttons FilterTools(Buttons held)=>held & ~(Buttons.Y|Buttons.B);
    internal static int Controls(int inputs,Buttons previous)
    {
        if(!Restricted)return inputs;
        // The event interpreter had first refusal on A (talk, chests and doors).
        // Keep the native menu and map available, even in bunny form.
        if(_cooldown>0)_cooldown--;
        if(_attack>0)_attack--;
        if(_body==Body.Wolf && !MapEventRunner.Instance.Holding && _cooldown==0 &&
            Game.World.IsPlaying && link_player_handler_state==Player.kPlayerState_Ground &&
            link_auxiliary_state==0 && flag_is_link_immobilized==0 && link_health_current>0)
        {
            var pressed=ModHooks.HeldButtons & ~previous;
            if((pressed&(Buttons.B|Buttons.Y))!=0)
            {
                _claw=(pressed&Buttons.Y)!=0;
                _attack=_claw?14:10;_cooldown=_claw?27:16;
                _direction=(link_direction_facing>>1)&3;
                Game.Sound.PlayEffect(_claw?SoundEffect.SwordSwing3:SoundEffect.SwordSwing1);
                FormDens.WolfAttack(_direction,_claw);
                Relics.WolfAttack(_direction,_claw);
            }
        }
        return inputs & ~(int)(Buttons.B|Buttons.Y|Buttons.A);
    }
    internal static void Draw()
    {
        if(!Replacing)return;
        int x=link_x_coord,y=link_y_coord;
        bool crow=_body==Body.Crow;
        if(crow && main_module_index==9 && Game.World.ModWorlds.Current!=null)
            _landing=!FieldTerrain.BlocksFeet(x,y) && !MapEventRunner.Instance.BlocksRoad(x+8,y+13) &&
                Game.World.Tiles.BehaviorAt(x+8,y+14) is TileBehavior.Floor or TileBehavior.ThickGrass or
                    TileBehavior.ShallowWater or TileBehavior.Ice;
        else _landing=!crow || player_is_indoors==0 || !FormDens.OverGap(dungeon_room_index,y);
        if(crow || x!=_x || y!=_y)_step++;else _step=0;
        _x=x;_y=y;
        if(countdown_for_blink!=0 && (countdown_for_blink&2)!=0)return;
        int dir=_attack>0?_direction:(link_direction_facing>>1)&3;
        int pose=_attack>0?(_claw?5:4):(_step/(crow?6:4)&3);
        var pic=Art(crow,dir,pose);
        if(crow)Game.Graphics.DrawWorldInFront(pic,0,x+8-24,y+16-32);
        else Game.Graphics.DrawWorldStanding(pic,0,x+8-24,y+16-32,y+16);
    }
}

internal static partial class Relics
{
    internal static void WolfAttack(int dir,bool claw)
    {
        int x=Game.Link.X+8,y=Game.Link.Y+14;
        var (dx,dy)=dir switch {0=>(0,-1),1=>(0,1),2=>(-1,0),_=>(1,0)};
        FindTargets();
        // A bite catches the nearest foe in front. Claws sweep a wider arc.
        foreach(var e in Targets.OrderBy(t=>Distance(t,x,y)))
        {
            int u=e.X+8-x,v=e.Y+8-y,along=u*dx+v*dy,side=u*dy-v*dx;
            if(along< -3 || along>(claw?25:31) || Math.Abs(side)>(claw?24:11) ||
               !ClearLine(x,y,e.X+8,e.Y+8) ||
               MapEventRunner.Instance.ShieldedActor(dungeon_room_index,e.Slot,sprite_type[e.Slot]))continue;
            if(Protected(e))e.Hurt(Weapon.Beam);
            else {e.Damage(claw?2:4);if(e.IsActive)e.HitFlash=6;}
            if(!claw)break;
        }
    }
}
