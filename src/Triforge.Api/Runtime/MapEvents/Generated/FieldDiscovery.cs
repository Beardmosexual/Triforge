using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;

internal sealed partial class MapEventRunner
{
    private ScriptEvent _seal,_stone;
    private bool _revealed,_closing;
    private int _push,_slide,_doorTime;
    private ScriptEvent _opening;
    private readonly List<ScriptEvent> _doors=new();

    private void ClearDiscovery()
    {
        _doors.Clear();_seal=_stone=null;_opening=null;
        _push=_slide=_doorTime=0;_revealed=_closing=false;
    }
    private void EnterDiscovery(string previous)
    {
        if(!_map.StartsWith("map:"))return;
        OpenBorders.Arrived(_map);
        _stone=_live.Select(l=>l.Event).FirstOrDefault(e=>e.StoryStone>0);
        _seal=_live.Select(l=>l.Event).FirstOrDefault(e=>e.Discovery is 1 or 2 or 3);
        if(_seal!=null)
        {
            _revealed=_seal.Discovery==3 || SelfSwitch(_map,_seal.Id,0);
            if(!_revealed)TileRegistry.Instance.RoadCollisions(true);
        }
        // Read the paired doorstep, not the player's current inventory or
        // the building's appearance. Covers existing brush-made homes too.
        foreach(var l in _live)
        {
            var e=l.Event;
            if(e.Name?.StartsWith("Enter · ")!=true || e.Pages.Count!=1 ||
                e.Pages[0].Commands.FirstOrDefault() is not {Op:"transfer"} c ||
                c.Arg(0)!=2 || RoomBook.DungeonOf(c.Arg(1))!=null || RoomBook.RockWalls(c.Arg(1)))continue;
            if(!_live.Any(o=>o.Event.X==e.X+1 && o.Event.Y==e.Y && o.Event.Name==e.Name))continue;
            _doors.Add(e);
            if(previous==EventBook.MapKey(true,c.Arg(1)))
            {_opening=e;_closing=true;_doorTime=18;}
        }
    }

    private List<EventCommand> EntranceCommands(Live l)
    {
        if(_doors.Count==0 || l.Page.Trigger!=EventTrigger.Touch)return l.Page.Commands;
        var e=l.Event;
        var door=_doors.FirstOrDefault(d=>e.Y==d.Y && e.X>=d.X && e.X<=d.X+1 && e.Name==d.Name);
        if(door==null)return l.Page.Commands;
        _opening=door;_doorTime=0;_closing=false;
        Game.Sound.PlayEffect(SoundEffect.DoorOpen);
        if(Trace)Game.Log.Write("Events",$"Door opening {_map} {door.X},{door.Y}");
        if(_day.Doors.Contains(door) && !VillageDay.Trading(VillageDay.Now))
            return [EventCommand.Say("Shop closed.[2]Hours  8 AM to 6 PM.[3]Visitors welcome."),EventCommand.Wait(18),..l.Page.Commands];
        return [EventCommand.Wait(18),..l.Page.Commands];
    }

    private bool DiscoveryInput(Buttons held,Buttons previous)
    {
        if(_seal==null || _revealed || main_module_index!=9 || submodule_index!=0)return false;
        if(_slide>0)return true;
        int dx=16*_seal.X-link_x_coord,dy=16*_seal.Y-8-link_y_coord;
        int face=(link_direction_facing>>1)&3;
        int along=face switch{0=>-dy,1=>dy,2=>-dx,_=>dx};
        Buttons toward=face switch {0=>Buttons.Up,1=>Buttons.Down,2=>Buttons.Left,_=>Buttons.Right};
        bool near=along is >=7 and <=23 && Math.Abs(face<2?dx:dy)<13;
        if(!near || (held&toward)==0)_push=0;
        if(!near || ((held&~previous&Buttons.A)==0 && ((held&toward)==0 || ++_push<14)))return false;
        _slide=1;
        Game.Sound.PlayEffect(SoundEffect.HammerPeg);
        if(Trace)Game.Log.Write("Events",$"Moving cover {_map} {_seal.X},{_seal.Y} design {_seal.Discovery}");
        return true;
    }
    private void DiscoveryFrame()
    {
        if(main_module_index!=9 || !_map.StartsWith("map:"))return;
        if(_closing)
        {
            // Let the fade finish before swinging the door shut behind the player.
            if(submodule_index==0 && --_doorTime<=0){_opening=null;_closing=false;}
        }
        else if(_opening!=null && _doorTime<18)_doorTime++;
        foreach(var door in _doors)
        {
            if(_day.Doors.Contains(door))Homecoming.Draw(door,VillageDay.Trading(VillageDay.Now) &&
                (door.ShopRecovery<=0 || Switch(door.ShopRecovery)));
            else if(door.ShopRecovery>0)Homecoming.Draw(door,Switch(door.ShopRecovery));
            int frame=door==_opening?Math.Min(6,_doorTime/2):0;
            Game.Graphics.DrawWorldStanding(DiscoveryArt.Door(frame),0,door.X*16+4,door.Y*16-21,door.Y*16+1);
        }
        if(_stone!=null)
            LegendStone.Draw(_stone,Switch(_stone.StoryStone));
        if(_seal==null || _seal.Discovery==3)return;
        if(_slide>0 && ++_slide>=20)
        {
            _slide=0;_revealed=true;
            SetSelfSwitch(_map,_seal.Id,0,true);
            Game.Sound.PlayEffect(SoundEffect.Secret);
            if(Trace)Game.Log.Write("Events",$"Warp uncovered {_map} {_seal.X},{_seal.Y}");
        }
        DiscoveryArt.Cover(_seal,_revealed?20:_slide);
    }
}
