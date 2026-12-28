using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;
using Cell=(int X,int Y);

namespace Triforge.Modding;

internal sealed partial class MapEventRunner
{
    internal readonly Dictionary<int,Cell[]> HouseBeds=new();
    private VillageDay _day=new();
    private readonly HashSet<ScriptEvent> _stocked=new();
    private readonly List<Live> _counter=new();
    private readonly HashSet<Cell> _nightStops=new();

    internal void ClearVillageDay()
    {
        HouseBeds.Clear();_day=new();_counter.Clear();_stocked.Clear();
    }

    internal void BindVillageDay(bool enabled)
    {
        _day=enabled?VillageDay.Build(_book,HouseBeds,OpenBorders.Floor):new();
        // Neighbour previews and real field actors use the same projection
        // and page identity. Do not insert a temporary event into the book.
        foreach(var (map,visits) in _day.Visits)
            if(_borderIds.TryGetValue(map,out int id))
            {
                _borderEvents[id]=[.._borderEvents.GetValueOrDefault(id,[]),..visits];
                foreach(var e in visits)_reserved.Add((id,e.X,e.Y));
            }
    }

    private ScriptEvent ResidentSource(ScriptEvent e)=>
        e.Villager!=null && _day.People.TryGetValue(e,out var job)?job.Source:e;

    private IEnumerable<ScriptEvent> VillageEvents(string map)
    {
        _counter.Clear();_stocked.Clear();_nightStops.Clear();
        var visits=_day.Visits.GetValueOrDefault(map);
        if(visits!=null && map.StartsWith("room:"))
            _day.SeatVisitors(map,HouseholdFloor);
        foreach(var e in _book.Events)if(e.Map==map)yield return e;
        if(visits!=null)
            foreach(var visitor in visits)if(visitor.X>=0)yield return visitor;
    }

    private bool WaitForSpace(ScriptEvent site)
    {
        if(site.Villager==null || !_day.People.TryGetValue(site,out var job) || site.Map!=_map)return false;
        var (ox,oy)=Origin(site.Map);
        bool leaving=site==job.Street && job.Shelter.Leaving && job.Commute.Length>2;
        int x=ox+(leaving?job.Porch.X:site.X)*16,y=oy+(leaving?job.Porch.Y:site.Y)*16;
        if(Math.Abs(Game.Link.X-x)<16 && Math.Abs(Game.Link.Y+8-y)<16)return true;
        foreach(var l in _live)
            if(l.Sprite is {IsAlive:true} other && Math.Abs(other.X-x)<16 && Math.Abs(other.Y-y)<16)return true;
        return false;
    }

    private static bool HouseholdFloor(int x,int y)
    {
        if((uint)x>=32 || (uint)y>=32)return false;
        int n=y*128+x*2;
        var m=Game.Memory;
        return m.Get_dung_bg2_attr_table(n)==0 && m.Get_dung_bg2_attr_table(n+1)==0 &&
            m.Get_dung_bg2_attr_table(n+64)==0 && m.Get_dung_bg2_attr_table(n+65)==0;
    }

    private static void ShowWare(ScriptEvent e,EventCommand c,bool open)
    {
        if(e.X is <0 or >=32 || e.Y is <0 or >=32 || c.Arg(0) is <7 or >13 || c.Arg(1) is <0 or >=3)return;
        var (ox,oy)=Origin(e.Map);
        int x=ox+e.X*16,y=oy+e.Y*16;
        if(open)Triforge.ZeldaGame.SpriteMain.PlaceShopWare(c.Arg(1),c.Arg(0),x,y);
        else Triforge.ZeldaGame.SpriteMain.CloseEventShelf(x,y);
    }

    // Check the physical displays even when the player stays indoors across
    // closing time. Reconcile only on a change, so purchases stay sold.
    private void VillageCounterFrame()
    {
        if(_counter.Count==0 || !Game.World.IsPlaying || Game.Memory.main_module_index!=7)return;
        bool taking=Game.Memory.link_pose_for_item!=0 || Game.Memory.link_receiveitem_index!=0;
        bool open=VillageDay.Trading(VillageDay.Now);
        foreach(var l in _counter)
        {
            bool available=l.Page!=null && !l.Erased;
            if(VillageDay.ShelfChange(_stocked,l.Event,open,available,taking))
                ShowWare(l.Event,l.Event.Pages[0].Commands[0],open && available);
        }
    }
}
