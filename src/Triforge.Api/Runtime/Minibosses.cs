using System;
using System.Collections.Generic;
using Triforge.Api;
using G=Triforge.ZeldaGame.Sprite;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;

internal static class Minibosses
{
    private static readonly string[] First=["Av","Bran","Cor","Dus","Eld","Fen","Gor","Hav","Is","Jor","Kael","Lun","Mor","Niv","Or","Rav","Syl","Tal","Ul","Vey","Wyr","Zor"];
    private static readonly string[] Last=["a","an","ath","ek","en","il","in","is","on","ra","ren","ric","un","wyn"];
    private static readonly string[][] Epithets=[
        ["Sunfang","Longstride","Goldmane","Windrider","Redthorn","Dawnscar"],
        ["Thornhide","Briarheart","Oakbreaker","Rootbinder","Mosscloak","Hollowfang"],
        ["Tidecaller","Fenwalker","Bogfang","Stillwater","Reedcloak","Rainbinder"],
        ["Cragborn","Ironhide","Stormpeak","Stonefist","Riftwalker","Slatehorn"],
        ["Dustveil","Sunscorch","Dunereaver","Glassfang","Ashwind","Emberhide"],
        ["Nightbloom","Duskwraith","Shadethorn","Ebonclaw","Hushblade","Darkroot"],
        ["Shardheart","Glasswing","Amethyst","Starshard","Prismfang","Moonstone"],
        ["Waylayer","Roadwarden","Redblade","Tollkeeper","Swiftspur","Goldhand"]];
    private static int Region(string habitat)=>habitat switch {
        "Woodland"=>1,"Wetlands"=>2,"Rocky heights"=>3,"Dry ground"=>4,
        "Shadow woods"=>5,"Crystal fen"=>6,"Roadside"=>7,_=>0};

    internal static string Generate(string map,int x,int y,int type,string habitat,int seed,ISet<string> used=null)
    {
        int index=Region(habitat);
        // Mix the actual coordinates and seed, independent of process hash randomization.
        uint h=2166136261;
        void Mix(int n)=>h=unchecked((h^(uint)n)*16777619);
        foreach(char c in map??"")Mix(c);
        Mix(seed);Mix(x);Mix(y);Mix(type);Mix(index);
        var rng=new Random(unchecked((int)h));
        var pool=Epithets[index];
        int count=First.Length*Last.Length*pool.Length,offset=rng.Next(count);
        for(int i=0;i<count;i++)
        {
            int k=(offset+i)%count;
            string name=First[k%First.Length]+Last[k/First.Length%Last.Length]+" "+pool[k/(First.Length*Last.Length)];
            if(used==null || !used.Contains(name))return name;
        }
        return "Vale "+pool[0];
    }

    // Earlier population saves have no name. Resolve it without writing the player's file.
    internal static string Title(FieldEncounter rule,ScriptEvent site,int primary)=>
        !string.IsNullOrWhiteSpace(rule.BossName)?rule.BossName:
        Generate(site?.Map,site?.X??0,site?.Y??0,primary,rule.Habitat,site?.Id??0);

    // The contact class numbers are not ordered. Compare the actual unarmoured damage.
    internal static int Tier(int hp,int contact)
    {
        int damage=contact is >=0 and <10?G.PlayerDamage(contact,0):0;
        return hp>=48 || damage>=24?3:hp>=24 || damage>=12?2:1;
    }

    internal static PickupId[] Rewards(string habitat,int tier)
    {
        bool upgraded=tier>=2;
        var supply=Region(habitat) switch {
            1=>upgraded?PickupId.Arrows10:PickupId.Arrows5,
            2=>upgraded?PickupId.FullMagic:PickupId.SmallMagic,
            3=>upgraded?PickupId.Bombs8:PickupId.Bombs4,
            4=>upgraded?PickupId.Bombs4:PickupId.Bomb1,
            5=>upgraded?PickupId.FullMagic:PickupId.Heart,
            6=>upgraded?PickupId.FullMagic:PickupId.SmallMagic,
            7=>upgraded?PickupId.RedRupee:PickupId.BlueRupee,
            _=>PickupId.Heart};
        var extra=Region(habitat) switch {
            1 or 4 or 6=>PickupId.RedRupee,2 or 3=>PickupId.Heart,5=>PickupId.Arrows10,
            7=>PickupId.Bombs8,_=>PickupId.FullMagic};
        return tier>=3?[PickupId.RedRupee,supply,extra]:
            [upgraded?PickupId.RedRupee:PickupId.BlueRupee,supply];
    }
}

internal static partial class FieldEncounters
{
    private sealed class Spoils
    {
        internal string Map;
        internal int X,Y,Floor,Tick,Next;
        internal PickupId[] Items;
        internal readonly List<(int x,int y)> Landed=new();
    }
    private static readonly List<Spoils> PendingLoot=new();
    private static bool TraceBoss=>Environment.GetEnvironmentVariable("TF_TRACE_ENCOUNTERS")=="1";

    // Only the game's confirmed kill callback queues rewards. Leaving the
    // camera, entering a building or recycling an actor slot never pays out.
    private static void Reward(int k,MapEventRunner.EncounterVisit visit)
    {
        string map=MapEventRunner.MapNow();
        if(map==null || !map.StartsWith("map:"))return;
        var loot=new Spoils {Map=map,X=G.Sprite_GetX(k),Y=G.Sprite_GetY(k),Floor=sprite_floor[k],
            Items=Minibosses.Rewards(visit.Rule.Habitat,visit.RewardTier)};
        PendingLoot.Add(loot);
        if(TraceBoss)Game.Log.Write("Miniboss",$"Defeated {visit.Title} in {visit.Rule.Habitat}, tier {visit.RewardTier}, bonus {string.Join(", ",loot.Items)}");
    }

    // Disperse the pickups around the poof, leaving the original drop in
    // the centre. Try the closest open ground first for airborne enemies.
    private static readonly (int x,int y)[] Offsets=[
        (-16,0),(16,0),(0,16),(0,-16),(-16,16),(16,16),(-16,-16),(16,-16),
        (-32,0),(32,0),(0,32),(0,-32),(0,0)];
    private static bool Land(Spoils loot)
    {
        int x=0,y=0;
        bool found=false;
        // A flyer can die over a lake. When every nearby tile is blocked,
        // spread the drops on open ground next to the player instead.
        for(int pass=0;pass<2 && !found;pass++)
        foreach(var (dx,dy) in Offsets)
        {
            x=(pass==0?loot.X:link_x_coord)+dx;
            y=(pass==0?loot.Y:link_y_coord+8)+dy;
            if(loot.Landed.Contains((x,y)) || FieldTerrain.BlocksFeet(x,y))continue;
            found=true;break;
        }
        if(!found)return false;
        var item=loot.Items[loot.Next];
        int slot=G.Sprite_SpawnDynamically(0,(byte)item,out _);
        if(slot<0)return false;
        // Native pickup behaviour and expiry, without recording another
        // kill or touching the base enemy's prize pack or quest item.
        G.Sprite_SetX(slot,x);G.Sprite_SetY(slot,y);
        sprite_floor[slot]=(byte)loot.Floor;
        sprite_z[slot]=0;sprite_z_vel[slot]=32;sprite_E[slot]=0;
        sprite_x_vel[slot]=sprite_y_vel[slot]=0;
        sprite_ignore_projectile[slot]=1;sprite_delay_aux4[slot]=21;sprite_stunned[slot]=255;
        loot.Landed.Add((x,y));loot.Next++;
        if(TraceBoss)Game.Log.Write("Miniboss",$"Dropped {item} at {x},{y} slot {slot}");
        return true;
    }

    internal static void UpdateBosses(string map)
    {
        bool active=player_is_indoors==0 && main_module_index==9 && map!=null && map.StartsWith("map:") && Game.World.IsPlaying;
        if(active && submodule_index==0)
        {
            for(int i=PendingLoot.Count-1;i>=0;i--)
            {
                var loot=PendingLoot[i];
                if(loot.Map!=map || ++loot.Tick>300){PendingLoot.RemoveAt(i);continue;}
                // Allow the death animation to start. On a crowded screen,
                // retry as slots free up without overwriting live actors.
                if(loot.Tick>=14+loot.Next*4 && Land(loot) && loot.Next==loot.Items.Length)
                    PendingLoot.RemoveAt(i);
            }
        }
        else if(player_is_indoors!=0 || map!=null && !map.StartsWith("map:") || main_module_index is 0 or 1 or 14)
            PendingLoot.Clear();
        UpdateBar(active && submodule_index==0);
    }
}
