using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;

internal enum Spell { Fan, Nova, Crossfire, Minefield, Spiral, Prism, Rebound }
internal sealed record DungeonPowers(int Biome,int Seed,int Chapter=0,int Length=0,int[] Progress=null)
{
    internal sealed record Style(string Name,Hue Hue,Curse Touch,Arm Weapon,Spell First,Spell Second);
    internal Style Theme=>Biome switch
    {
        2=>new("Rockfall",Hue.Amber,Curse.None,Arm.ChargedStrike,Spell.Minefield,Spell.Nova),
        3=>new("Frostwind",Hue.Glacier,Curse.Frozen,Arm.IceRod,Spell.Fan,Spell.Crossfire),
        4=>new("Bog lantern",Hue.Jade,Curse.StealMagic,Arm.Boomerang,Spell.Spiral,Spell.Minefield),
        5=>new("Reed snare",Hue.Jade,Curse.None,Arm.Hookshot,Spell.Rebound,Spell.Fan),
        6=>new("Sun flare",Hue.Amber,Curse.Burning,Arm.FireRod,Spell.Crossfire,Spell.Spiral),
        7=>new("Riptide",Hue.Glacier,Curse.None,Arm.Hookshot,Spell.Nova,Spell.Rebound),
        8=>new("Briar",Hue.Jade,Curse.None,Arm.Bow,Spell.Fan,Spell.Minefield),
        10=>new("Night thorn",Hue.Dusk,Curse.StealMagic,Arm.Dash,Spell.Rebound,Spell.Crossfire),
        11=>new("Cinder rain",Hue.Ember,Curse.Burning,Arm.FireRod,Spell.Minefield,Spell.Spiral),
        12=>new("Will-o'-wisp",Hue.Dusk,Curse.StealMagic,Arm.Boomerang,Spell.Spiral,Spell.Rebound),
        13=>new("Eclipse",Hue.Silver,Curse.StealMagic,Arm.Beam,Spell.Crossfire,Spell.Prism),
        14=>new("Glacial prism",Hue.Glacier,Curse.Frozen,Arm.IceRod,Spell.Prism,Spell.Nova),
        15=>new("Caldera",Hue.Ember,Curse.Burning,Arm.FireRod,Spell.Nova,Spell.Minefield),
        _=>new("Gale",Hue.Amber,Curse.None,Arm.Bow,Spell.Fan,Spell.Rebound)
    };
    // Chapters use their intended position even if tested directly. Side dungeons grow as
    // guardians in this campaign fall. Never read unrelated story or other campaign flags.
    internal int Tier(int cleared)
    {
        int earned=Length>1?Math.Min(3,Math.Max(0,cleared)*3/(Length-1)):Math.Min(3,Math.Max(0,cleared));
        int route=Length>1?Math.Clamp(Chapter-1,0,Length-1)*3/(Length-1):0;
        return Math.Max(earned,route);
    }
    internal int CurrentTier()=>Tier(Progress?.Count(id=>id>0 && id<GameState.First && Game.Scripts.Switch(id))??0);
    internal EncounterTraits Patrol(int room,int index,int tier,bool force=false)
    {
        var rng=new Random(unchecked(Seed*607+room*131+index*499+Biome*11));
        if(!force && index!=0 && rng.Next(100)>=50+tier*10)return null;
        var t=Theme;
        var arm=rng.Next(100)<60?t.Weapon:(Arm)(1+rng.Next(8));
        var hunt=arm switch {
            Arm.Dash=>Hunt.Ambush,Arm.ChargedStrike=>Hunt.Chase,
            _=>rng.Next(5) switch {0=>Hunt.Blink,1=>Hunt.Mirror,2=>Hunt.Native,_=>Hunt.Follow}};
        var curse=arm==Arm.FireRod?Curse.Burning:arm==Arm.IceRod?Curse.Frozen:
            rng.Next(100)<25+tier*12?t.Touch:Curse.None;
        // Unarmed and key-gated starts must always have a counter. No mandatory gear, theft
        // of consumable tools or forced teleport through doors.
        var build=rng.Next(100)<(10+tier*12)?(Build)(1+rng.Next(4)):Build.Native;
        return new(hunt,arm,curse,Ward.None,build,arm==t.Weapon?t.Hue:Hue.Auto);
    }

    internal Spell[] Sequence(int tier,int room)
    {
        var t=Theme;
        var choices=Enum.GetValues<Spell>().Where(s=>s!=t.First && s!=t.Second).ToList();
        var rand=new Random(unchecked(Seed*251+Biome*11+room));
        var pattern=new List<Spell>{t.First,t.Second};
        while(pattern.Count<2+Math.Clamp(tier,0,3)){
            int i=rand.Next(choices.Count);pattern.Add(choices[i]);choices.RemoveAt(i);
        }
        return pattern.ToArray();
    }
}

internal static partial class FieldEncounters
{
    private sealed record DungeonRoom(DungeonPowers Rules,byte[] Types,int Guardian,GuardianStyle Regent,bool Patrols);
    private static readonly Dictionary<int,DungeonRoom> Dungeons=new();
    private static int _inside=-1,_ox,_oy,_danger;
    private static DungeonRoom _chamber;
    private static CampaignDifficulty _roomDifficulty;
    internal static bool HasDungeons=>Dungeons.Count!=0;
    internal static bool Inside=>player_is_indoors!=0 && _chamber!=null && dungeon_room_index==_inside;
    private static bool Running=>player_is_indoors!=0?Inside && main_module_index==7:main_module_index==9;
    internal static void RegisterRooms(RoomBook book)
    {
        Dungeons.Clear();LeaveDungeon();
        foreach(var room in book.Rooms)
        {
            if(book.Place(room.Place) is not {Kind:PlaceKind.Dungeon or PlaceKind.Cave} place)continue;
            var regent=GuardianStyle.Find(room.Regent);
            bool patrols=place.Kind==PlaceKind.Dungeon && place.Powers!=null;
            if(!patrols && regent==null)continue;
            var powers=patrols?place.Powers:new DungeonPowers(regent.Region,room.Id);
            var types=new List<byte>();
            try{
                var data=Convert.FromHexString(room.Sprites??"00FF");
                for(int n=1;n+2<data.Length && data[n]!=255;n+=3)
                    if(data[n+1]<0xe0 && !(data[n+2]==0xe4 && data[n]>=0xfd))types.Add(data[n+2]);
            }catch(FormatException){continue;}
            int guardian=place.BossRoom==room.Id && place.GuardianSwitch>0?place.GuardianType:-1;
            Dungeons[room.Id]=new(powers,types.ToArray(),guardian,regent,patrols);
        }
    }
    private static void LeaveDungeon()
    {
        if(_inside<0)return;
        for(int k=0;k<16;k++)if(Minds[k]?.Room>=0)Forget(k);
        _inside=-1;_chamber=null;ClearCombat();
    }
    private static bool GuardType(int n)=>(SpriteId)n is SpriteId.Rat or SpriteId.Rope or SpriteId.Keese or
        SpriteId.BlueSwordSoldier or SpriteId.GreenSwordSoldier or SpriteId.GreenSpearSoldier or SpriteId.GreenStalfos or SpriteId.Stalfos;
    private static void CheckDungeon()
    {
        if(player_is_indoors==0 || main_module_index is 0 or 1){LeaveDungeon();return;}
        if(main_module_index!=7 || submodule_index!=0)return;
        int room=dungeon_room_index;
        if(room!=_inside)
        {
            LeaveDungeon();
            if(!Dungeons.TryGetValue(room,out var chamber))return;
            ClearCombat();
            _inside=room;_chamber=chamber;
            _ox=(room&15)*512;_oy=Game.World.Rooms.WorldY((RoomId)room,0);
            _roomDifficulty=RoomBook.Difficulty();
            _danger=_roomDifficulty.BossTier(chamber.Rules.CurrentTier());
            if(TraceTraits)Trace($"room {room:X} {chamber.Rules.Theme.Name} tier {_danger} chapter {chamber.Rules.Chapter}/{chamber.Rules.Length}");
        }
        if(_chamber==null || !Awake)return;
        for(int k=0;k<16;k++)
        {
            if(sprite_state[k]!=9 || sprite_health[k]==0 || Sites[k]!=null)continue;
            int type=sprite_type[k],n=sprite_N[k];
            bool boss=_chamber.Guardian==type;
            if(!boss && (!_chamber.Patrols || n>=_chamber.Types.Length || _chamber.Types[n]!=type || !GuardType(type)))continue;
            if(boss && (RoomBook.GuardianGone(room,type) || Array.Exists(Minds,m=>m?.Cast!=null && m.Room==room)))continue;
            if(ActorTable.At(k) is not {} actor)continue;
            var r=_chamber.Rules;
            if (!boss && !_roomDifficulty.CanPatrol(n)) continue;
            var traits=boss?BossTraits(r):_roomDifficulty.Patrol(r.Patrol(room,n,_danger),n,true);
            if(traits==null)continue;
            var visit=new MapEventRunner.EncounterVisit(new FieldEncounter{Traits=traits},type);
            if(boss)
            {
                // The native boss owns its HP, animations, collision, death and progression.
                Sites[k]=visit;visit.MaxHealth=sprite_health[k];StartMind(k,traits);
                GiveCast(k,r,_danger,false,true);
                if(_chamber.Regent!=null)OwnGraphics.Give((SpriteId)type);
            }
            else Prepare(actor,visit,_roomDifficulty);
            if(TraceTraits)Trace($"bound room {room:X} slot {k} native {type} index {n} boss {boss}");
        }
    }

    private static EncounterTraits BossTraits(DungeonPowers rules)
    {
        var theme=_chamber.Regent is {} regent?new DungeonPowers(regent.Region,0).Theme:rules.Theme;
        return new EncounterTraits(Curse:_chamber.Patrols?theme.Touch:Curse.None,Hue:theme.Hue);
    }
    internal static EncounterTraits TrialPowers(int wave,int index,bool leader)
    {
        if(!Inside)return null;
        var r=_chamber.Rules;
        if(leader)return BossTraits(r);
        if(!_chamber.Patrols)return null;
        return r.Patrol(_inside,wave*5+index,_danger,index==0);
    }
    internal static void EmpowerTrial(int slot,bool champion)
    {
        if(Inside && (uint)slot<16 && Minds[slot]!=null)GiveCast(slot,_chamber.Rules,_danger,champion);
    }
    internal static bool HasCast(int slot)=>(uint)slot<16 && Minds[slot]?.Cast!=null;
    private static bool OnFloor(int x,int y)=>x-_ox is >=71 and <=424 && y-_oy is >=71 and <=424 &&
        Game.World.Tiles.BehaviorAt(x,y) is TileBehavior.Floor or TileBehavior.Ice or TileBehavior.ThickGrass;
    private static bool DungeonFeet(int x,int y)=>OnFloor(x+3,y+9) && OnFloor(x+12,y+9) &&
        OnFloor(x+3,y+15) && OnFloor(x+12,y+15);
    private static bool RoomShot(int x,int y)=>x-_ox is >=64 and <448 && y-_oy is >=64 and <448 &&
        Game.World.Tiles.BehaviorAt(x,y) is TileBehavior.Floor or TileBehavior.ThickGrass or TileBehavior.Ice or
           TileBehavior.DeepWater or TileBehavior.ShallowWater or TileBehavior.Spikes or TileBehavior.Pit or TileBehavior.MovingFloor;
}
