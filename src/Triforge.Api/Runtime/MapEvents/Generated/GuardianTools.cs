using System;
using System.Linq;
using Triforge.Api;
using static Triforge.ZeldaGame.Ram;
using Ancilla=Triforge.ZeldaGame.Ancilla;

namespace Triforge.Modding;

internal sealed partial class MapEventRunner
{
    private bool _ward;
    private int _shieldFlash;
    private int[] _bombPermits;
    private string _guardLine;
    private ModImage _guardHint;

    // Only generated guardians with a matching, still-closed physical seal
    // are protected. A stock boss, a previous campaign or another room
    // never inherits this guard, even when it uses the same sprite type.
    internal bool Shielded(int room,int type)=>_ward && room==_vaultRoom && _trials.Count==2 &&
        (!_trials[0].Open || !_trials[1].Open) && RoomBook.IsGuardian(room,type);

    private bool WaitingForLeader=>_ward && _trial?.Plan.Seal!=null &&
        (!_trial.Plan.Leader(_trial.Wave) || _trial.Foes.Count==0) && !_trial.Done;
    private bool ClosedArenaSeal=>_ward && _trial?.Plan.Seal!=null && _vaultRoom==dungeon_room_index &&
        _trials.Count==2 && (!_trials[0].Open || !_trials[1].Open);
    internal bool ShieldedActor(int room,int slot,int type)
    {
        if(Shielded(room,type))return true;
        if(!ClosedArenaSeal || room!=_vaultRoom || !_trial.Plan.Leader(_trial.Wave))return false;
        foreach(var f in _trial.Foes)
            if(f.Actor.Slot==slot && f.Visit.Type==type && FieldEncounters.Owns(f.Actor,f.Visit))return true;
        return false;
    }

    private void ShowGuard()
    {
        var lane=_trials[0];
        if(WaitingForLeader || (lane.Open && lane.Other.Open && _shieldFlash==0) || _blocking!=null)return;
        string text=_shieldFlash>0?"Guard broken! Attack":lane.T.Tool switch
        {
            ItemId.Hookshot=>"Hookshot - hook post",
            ItemId.Hammer=>"Hammer - pound peg",
            ItemId.Lamp=>"Lamp - light both",
            ItemId.Bow=>"Bow - hit target",
            ItemId.Bombs=>"Bombs - blast cracks",
            ItemId.FireRod=>"Fire Rod - melt ice",
            ItemId.IceRod=>"Ice Rod - freeze fire",
            ItemId.CaneOfSomaria=>"Somaria - set block",
            _=>"Boomerang - hit rotor"
        };
        if(_guardLine!=text)
        {
            _guardLine=text;
            _guardHint=ModImage.Text(text,_shieldFlash>0?0xff89ffa0u:0xff9de5ffu,true);
        }
        Game.Graphics.DrawHud(_guardHint,0,Math.Max(64,(256-_guardHint.FrameWidth)/2),36);
        if(_shieldFlash>0){_shieldFlash--;return;}
        for(int k=0;k<16;k++)
        {
            if(sprite_state[k]<9 || !ShieldedActor(_vaultRoom,k,sprite_type[k]))continue;
            int x=sprite_x_lo[k]|sprite_x_hi[k]<<8;
            int y=(sprite_y_lo[k]|sprite_y_hi[k]<<8)-(sbyte)sprite_z[k];
            Game.Graphics.DrawWorldInFront(RoadArt.Guard,0,x-8,y-23);
        }
    }

    // Give just enough for another attempt at a required obstacle. A bomb
    // count is NOT proof of opening a tool chest. Only the saved discovery
    // flag enables the local refill if the player has spent the whole pouch.
    private bool Supplied(Lane lane)
    {
        if(lane.Other==null || !Unsealed(lane) || !Unsealed(lane.Other))return false;
        return lane.T.Tool==ItemId.Bombs ? _bombPermits?.Any(Switch)==true :
            Game.Items[lane.T.Tool].Has;
    }

    internal int TargetAmmo()
    {
        if(!OnRoad || _blocking!=null || submodule_index!=0)return 0;
        var lane=FacingRoad(72);
        if(lane==null || lane.T.Tool is not (ItemId.Bow or ItemId.Bombs) || !Supplied(lane))return 0;
        return lane.T.Tool==ItemId.Bow?1:2;
    }

    private static void Resupply(ItemId tool)
    {
        switch(tool)
        {
            case ItemId.Bombs when Game.Link.Bombs==0:
                Game.Link.Bombs=1;break;
            case ItemId.Bow when Game.Link.Arrows==0:
                Game.Link.Arrows=1;break;
            case ItemId.FireRod or ItemId.IceRod or ItemId.CaneOfSomaria:
                int index=tool==ItemId.CaneOfSomaria?4:0;
                int cost=ModHost.Items.MagicCost(index,Game.Link.MagicUse,
                    Triforge.ZeldaGame.Player.GameMagicCost(index,Game.Link.MagicUse));
                if(Game.Link.Magic<cost)Game.Link.Magic=cost;
                break;
        }
        // Unlike a weapon, the native bomb pickup only fills a counter.
        // Make the first item usable while leaving an occupied Y slot alone.
        if(hud_cur_item==0 && ModItemRegistry.Instance.Equipped==null && Game.Items[tool].Has)
            Game.Items.Equip(tool);
    }

    private void CheckArsenal()
    {
        if(_blocking!=null || submodule_index!=0)return;
        foreach(var lane in _trials)
        {
            if(lane.Open || lane.T.Family!=0 || lane.T.Tool is ItemId.Hammer or ItemId.Lamp or ItemId.Hookshot ||
                lane.Other==null)continue;
            int lx=link_x_coord+8,ly=link_y_coord+16;
            bool near=lane.Along(lx,ly) is >=5 and <=72 && Math.Abs(lane.Across(lx,ly))<=18;
            if(near && Supplied(lane))Resupply(lane.T.Tool);
            // Check real item effects on the puzzle tile, even after the player
            // backs away or changes equipment. A press, a miss or a lit fuse
            // by itself can never satisfy a seal.
            for(int k=0;k<10;k++)
            {
                var kind=(AncillaId)ancilla_type[k];
                bool matches=lane.T.Tool switch
                {
                    ItemId.Bow=>kind is AncillaId.Arrow or AncillaId.ArrowInTheWall,
                    ItemId.Bombs=>kind==AncillaId.Bomb && ancilla_item_to_link[k] is >=1 and <9,
                    ItemId.FireRod=>kind==AncillaId.FireRodShot,
                    ItemId.IceRod=>kind is AncillaId.IceRodShot or AncillaId.IceRodWallHit,
                    ItemId.CaneOfSomaria=>kind==AncillaId.SomariaBlock && ancilla_K[k]==0,
                    ItemId.Boomerang=>kind==AncillaId.Boomerang,
                    _=>false
                };
                if(!matches || !Supplied(lane) || ancilla_floor[k]!=link_is_on_lower_level)continue;
                int x=Ancilla.Ancilla_GetX(k)+8,y=Ancilla.Ancilla_GetY(k)+8;
                int along=lane.Along(x,y),across=Math.Abs(lane.Across(x,y));
                bool hit=lane.T.Tool switch
                {
                    ItemId.Bombs=>Math.Abs(along)<=28 && across<=24,
                    ItemId.CaneOfSomaria=>along is >=-5 and <=22 && across<=11,
                    _=>along is >=-9 and <=18 && across<=10 && (ancilla_dir[k]&3)+1==lane.T.Face
                };
                if(!hit)continue;
                OpenRoad(lane);OpenRoad(lane.Other);
                _lastCellX=_lastCellY=-1;
                Game.Sound.PlayEffect(SoundEffect.DoorOpen);
                break;
            }
        }
    }
}
