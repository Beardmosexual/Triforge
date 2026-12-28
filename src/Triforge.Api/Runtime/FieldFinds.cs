using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;
using Triforge.ZeldaGame;
using static Triforge.ZeldaGame.Ram;
using G=Triforge.ZeldaGame.Sprite;

namespace Triforge.Modding;

internal sealed partial class FieldTerrain
{
    private static readonly List<LooseFind> Loose=new();
    private sealed record LooseFind(ModWorld World,int X,int Y,PickupId Item)
    {
        internal int Age;
    }
    private static int AfterLift(Liftable obj)=>obj.Native==54?0xdc7:0xdca;

    // The sword reports the cut cell. The carry code reports Link's centre
    // instead, so use the same facing probe as Overworld_GetLinkMap16Coords.
    // The actual map change must still agree when the frame finishes.
    internal static void Broken(int kind,int x,int y)
    {
        if(kind is not (2 or 4) || player_is_indoors!=0 || main_module_index!=9 ||
            ModWorldRegistry.Instance.Current is not {} w || !Fields.TryGetValue(w,out var f))return;
        if(x==link_x_coord+8 && y==link_y_coord+12)
        {
            int dir=(link_direction_facing>>1)&3;
            x=link_x_coord+ZeldaRtl.kGetBestActionToPerformOnTile_x[dir];
            y=link_y_coord+ZeldaRtl.kGetBestActionToPerformOnTile_y[dir];
        }
        if(f._liftables.TryGetValue((x>>4,y>>4),out var obj) && obj.Present &&
           obj.Native==(kind==2?54:527) && !w.Secrets.ContainsKey((0,obj.X,obj.Y)))obj.Broken=true;
    }

    internal static PickupId? Prize(int roll,bool hurt)=>roll switch
    {
        <14=>PickupId.GreenRupee,
        <18=>PickupId.BlueRupee,
        <26=>hurt?PickupId.Heart:PickupId.GreenRupee,
        _=>null
    };

    private void Find(ModWorld world,Liftable obj)
    {
        if(_cache is {} site && site.Plant==obj && _vault>=0 && !site.Open)
        {
            site.Open=true;
            ModLoader.CoreFileData.Set(site.Key,true);
            TravelJournal.Reopen();
            ShowSteps(site);
            sound_effect_2=0x1b;
            return;
        }
        Hearth.Bush(world,obj.X,obj.Y,obj.Native);
        if(Prize(Game.Random.Next(100),link_health_current<link_health_capacity) is {} item)
            Loose.Add(new(world,obj.X*16,obj.Y*16,item));
    }

    // Use the game's physical pickups, including their collection delay,
    // full-wallet rules and expiry. Retry briefly if every slot is in use.
    private static bool Drop(int x,int y,PickupId item)
    {
        int k=G.Sprite_SpawnDynamically(0,(byte)item,out _);
        if(k<0)return false;
        G.Sprite_SetX(k,x);G.Sprite_SetY(k,y);
        sprite_floor[k]=link_is_on_lower_level;
        sprite_z[k]=0;sprite_z_vel[k]=28;sprite_E[k]=0;
        sprite_x_vel[k]=sprite_y_vel[k]=0;
        sprite_ignore_projectile[k]=1;sprite_delay_aux4[k]=16;sprite_stunned[k]=255;
        return true;
    }

    internal static void FindFrame()
    {
        if(Loose.Count==0 && _vault<0)return;
        var w=ModWorldRegistry.Instance.Current;
        bool outside=main_module_index==9 && player_is_indoors==0 && w!=null;
        for(int i=Loose.Count-1;i>=0;i--)
        {
            var p=Loose[i];
            if(w!=p.World || player_is_indoors!=0 || main_module_index<6 ||
                outside && submodule_index==0 && (++p.Age>90 || Drop(p.X,p.Y,p.Item)))
                Loose.RemoveAt(i);
        }
        if(_vault<0)return;
        if(player_is_indoors!=0 && dungeon_room_index==_vault &&
            (main_module_index==7 && submodule_index==0 || main_module_index==0x0e && saved_module_for_menu==7))
        {
            InVault();
            return;
        }
        if(outside && submodule_index==0 && Game.World.IsPlaying && !MapEventRunner.Instance.Holding &&
           Fields.TryGetValue(w,out var f) && f._cache is {Open:true} site)
            TryEnter(site);
    }

    private sealed record Cache(ModWorld World,int Map,Liftable Plant,string Key)
    {
        internal bool Open;
        internal Exit Exit;
    }
    private Cache _cache;
    private static int _vault=-1;
    // A fixed roll for each cell, independent of visit order and runtime
    // randomness. Pick at most one entrance on a field.
    private static uint Rank(int map,int x,int y,int width,int height)
    {
        uint h=unchecked((uint)(map*1000003+x*7919+y*104729+width*337+height*857));
        h=unchecked((h^(h>>16))*0x7feb352du);
        h=unchecked((h^(h>>15))*0x846ca68bu);
        return h^(h>>16);
    }

    internal static void PlanFinds(WorldBook book,EventBook events)
    {
        Loose.Clear();_vault=-1;_returning=null;_visit=null;
        var reserved=new HashSet<(string map,int x,int y)>();
        if(book.Start is {Room:null} s)reserved.Add((EventBook.FieldKey(s.Map),s.X,s.Y));
        foreach(var e in events.Events)
        {
            reserved.Add((e.Map,e.X,e.Y));
            if(e.RoadGate is {Valid:true} gate)
                for(int j=1;j<=gate.Gap;j++)reserved.Add((e.Map,e.X-j*gate.DX,e.Y-j*gate.DY));
            foreach(var cmd in e.Pages.SelectMany(p=>p.Commands))
                if(cmd.Op=="transfer" && cmd.Arg(0)==3)
                    reserved.Add((EventBook.FieldKey(cmd.Arg(1)),cmd.Arg(2),cmd.Arg(3)));
        }
        bool any=false;
        foreach(var m in book.Maps)
        {
            if(WorldBook.WorldOf(m.Id) is not {} w || !Fields.TryGetValue(w,out var f))continue;
            f._cache=null;
            var key=EventBook.FieldKey(m.Id);
            uint best=uint.MaxValue;
            foreach(var p in f._liftables.Values)
            {
                if(!p.Flat || p.X<2 || p.Y<2 || p.X>=m.Width-2 || p.Y>=m.Height-2)continue;
                uint score=Rank(m.Id,p.X,p.Y,m.Width,m.Height);
                if(score>=best || score%1000>=20)continue;
                bool blocked=false;
                for(int j=-1;j<=1;j++)for(int i=-1;i<=1;i++)blocked|=reserved.Contains((key,p.X+i,p.Y+j));
                if(blocked || w.Secrets.ContainsKey((0,p.X,p.Y)))continue;
                best=score;
                f._cache=new(w,m.Id,p,$"Grotto.{m.Id}.{p.X}.{p.Y}.{p.Native}.{score}");
                any=true;
            }
        }
        if(any)PrepareVault(events);
    }

    // Before this field is decoded, restore its per-file discoveries. A
    // cleared entrance is ordinary walkable terrain with an inset staircase.
    internal static void Revisit(ModWorld w)
    {
        if(!Fields.TryGetValue(w,out var f))return;
        foreach(var obj in f._liftables.Values)obj.Broken=false;
        if(_vault<0 || f._cache is not {} s)return;
        var p=s.Plant;
        s.Open=ModLoader.CoreFileData.Get(s.Key,false);
        w.SetTile(0,p.X,p.Y,s.Open?AfterLift(p):p.Native);
        p.Present=!s.Open;
        if(s.Open)ShowSteps(s);
        else Game.World.Tiles.AdvanceBank(w,p.X*16,p.Y*16,p.Frames,0);
    }
}
