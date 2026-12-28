using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;

internal sealed partial class FieldTerrain
{
    // The cave is a runtime-only, sealed room. Never borrow a quest room,
    // door, key, chest flag, or guardian switch. The origin and treasure
    // are recorded with the current game file, separately for each site.
    private static EntranceId _down;
    private static Cache _returning;
    private const string SourceKey="Grotto.Return";
    private static readonly RoomRelief Crystals=new("crystal",[])
    {
        Growth=[
            new(7,9,CaveForm.Quartz,0),new(22,9,CaveForm.Quartz,2),
            new(6,19,CaveForm.Spires,3),new(24,19,CaveForm.Spires,1),
            new(5,5,CaveForm.Moss,0,CaveFace.North),new(20,5,CaveForm.Moss,2,CaveFace.North)]
    };

    private static ModImage _steps;
    // An inset stone rim, weathered treads fading to black, and a pair
    // of warm glints on the top stones. Leave the underlying biome visible.
    private static ModImage Steps()
    {
        if(_steps!=null)return _steps;
        string[] lines=[
            "...XxxxxxxxXX...","..XgLLllgLLlgX..",".XLGGGGGGGGGlgX.",
            ".XgXssssssssXgX.",".XlXllllllllXlX.",".XgXggggggggXgX.",
            ".XgXssssssssXgX.",".XlXggggggggXlX.",".XgXssssssssXgX.",
            ".XsXxxxxxxxxXgX.",".XgXssssssssXsX.",".XsXxxxxxxxxXsX.",
            ".XsXXXXXXXXXXsX.",".XxxXXXXXXXXxxX.","..XXssssssssXX..",
            "....XXXXXXXX...."];
        uint[] px=new uint[256];
        for(int i=0;i<px.Length;i++)px[i]=lines[i/16][i%16] switch
        {
            'X'=>0xff251623u,'x'=>0xff2c2433u,'s'=>0xff443847u,'g'=>0xff506477u,
            'l'=>0xff769bbeu,'L'=>0xff94daffu,'G'=>0xff342838u,_=>0u
        };
        return _steps=new ModImage(16,16,px);
    }

    private static void ShowSteps(Cache s)=>
        Game.World.Tiles.AdvanceBank(s.World,s.Plant.X*16,s.Plant.Y*16,Steps(),0);

    private static void PrepareVault(EventBook events)
    {
        var rooms=Game.World.Rooms;
        var taken=rooms.Changed.Select(r=>(int)r.Id).ToHashSet();
        var used=events.Events.Select(e=>e.Map).ToHashSet();
        int id=-1;
        for(int i=0x7f00;i>=0x200;i-=0x100)
            if(rooms.IsNewRoomId(i) && !taken.Contains(i) && !RoomBook.IsMade(i) &&
                !used.Contains(EventBook.MapKey(true,i)) && rooms.BigRoomOf(i)==null){id=i;break;}
        if(id<0)return;
        try
        {
            var old=rooms[RoomId.OldMansCaveUpper].Original;
            var d=new RoomDefinition {Layout=RoomLayout.FourQuarters,Floor1=old.Floor1,Floor2=old.Floor2};
            d.CopyLookFrom(old);
            d.Objects[0].Add(new RoomObject(RoomSingleObject.TorchLit,9,9));
            d.Objects[0].Add(new RoomObject(RoomSingleObject.TorchLit,21,9));
            foreach(int x in new[]{6,24})foreach(int y in new[]{12,18})d.Objects[0].Add(RoomObject.Pot(x,y));
            rooms[(RoomId)id].Set(d);
            _down=Game.World.Entrances.AddLike(EntranceId.OldMansCaveUpper,id);
            RoomArrival.Place((int)_down,id,8,10,true);
            foreach(int x in new[]{7,8})
                Game.World.Tiles.SetPictureInRoom((RoomId)id,x*16,12*16,Steps(),0,TileLayer.Ground,TileBehavior.Floor);
            _vault=id;
        }
        catch(Exception ex){Game.Log.Error("Terrain","Hidden chamber unavailable: "+ex.Message);}
    }

    private static bool FreeToWalk()=>link_player_handler_state==0 && flag_is_link_immobilized==0 &&
        link_picking_throw_state==0 && link_state_bits==0 && link_auxiliary_state==0;

    private static void TryEnter(Cache site)
    {
        var p=site.Plant;
        if(((link_x_coord+8)>>4)!=p.X || ((link_y_coord+16)>>4)!=p.Y)
        {
            _returning=null;
            return;
        }
        if(site==_returning || !FreeToWalk())return;
        // Allocate the way back before accepting the player.
        site.Exit??=site.World.AddExit(0,p.X,p.Y-1);
        ModLoader.CoreFileData.Set(SourceKey,site.Map);
        BeginVisit(site);
        Game.World.EnterEntrance(_down);
    }

    private static readonly (int X,int Y,PickupId Item)[] Trove=[
        (8,5,PickupId.RedRupee),(7,6,PickupId.BlueRupee),(9,6,PickupId.BlueRupee),
        (6,7,PickupId.Heart),(10,7,PickupId.Heart)];
    private static void InVault()
    {
        int source=ModLoader.CoreFileData.Get(SourceKey,-1);
        if(WorldBook.WorldOf(source) is not {} w || !Fields.TryGetValue(w,out var f) || f._cache is not {} site)return;
        int left=Game.World.Rooms.WorldX((RoomId)_vault,0),top=Game.World.Rooms.WorldY((RoomId)_vault,0);
        if(_visit?.Site!=site || _visit.File!=ModLoader.CoreFileData.File)BeginVisit(site);
        bool playing=main_module_index==7 && !MapEventRunner.Instance.Holding;
        int tx=(link_x_coord+8-left)>>4,ty=(link_y_coord+16-top)>>4;
        if(playing && tx is 7 or 8 && ty==12 && FreeToWalk())
        {
            _returning=site;
            var p=site.Plant;
            site.Exit??=w.AddExit(0,p.X,p.Y-1);
            Game.World.ModWorlds.Warp(w,site.Exit,Facing.Down);
            return;
        }
        if(!VisitRoom(_visit,left,top,tx,ty,playing) || !playing)return;
        string key=site.Key+".Loot";
        int mask=ModLoader.CoreFileData.Get(key,0),before=mask;
        if(mask==(1<<Trove.Length)-1)return;
        for(int i=0;i<Trove.Length;i++)
        {
            if((mask&(1<<i))!=0)continue;
            var (x,y,item)=Trove[i];
            if(Drop(left+x*16,top+y*16,item))mask|=1<<i;
        }
        if(mask!=before)ModLoader.CoreFileData.Set(key,mask);
    }
}
