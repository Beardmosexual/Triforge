using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Modding;

namespace Triforge.Api;

// The opening is aligned with the two actual walk-on events, including on
// older generated houses. A demolished house loses the door with its links.
internal sealed record HomeExit(int Centre,int Threshold)
{
    private static readonly HashSet<int> FrontRooms=new();
    internal static void Load(RoomBook book)
    {
        FrontRooms.Clear();
        var homes=book.Places.Where(p=>p.Kind==Triforge.Modding.PlaceKind.House).Select(p=>p.Id).ToHashSet();
        foreach(var r in book.Rooms)if(r.Floor==0 && homes.Contains(r.Place))FrontRooms.Add(r.Id);
    }
    internal static HomeExit Find(int room,IEnumerable<ScriptEvent> events,RoomBook book=null)
    {
        if(book!=null)
        {
            if(book.Room(room) is not {Floor:0} r || book.Place(r.Place)?.Kind!=Triforge.Modding.PlaceKind.House)return null;
        }
        else if(!FrontRooms.Contains(room))return null;
        string map=EventBook.MapKey(true,room);
        ScriptEvent left=null,right=null;
        foreach(var e in events)
        {
            if(e.Map!=map || e.Y is not (12 or 28) || e.Name?.StartsWith("Leave · ",StringComparison.Ordinal)!=true ||
                e.Pages is not [{Trigger:EventTrigger.Touch,Commands:[{Op:"transfer"} t]}] || t.Arg(0) is not (0 or 3))continue;
            if(e.X is 7 or 15)left=e;
            if(e.X is 8 or 16)right=e;
        }
        if(left==null || right==null || left.X+1!=right.X || left.Y!=right.Y || left.Name!=right.Name)return null;
        var a=left.Pages[0].Commands[0];var b=right.Pages[0].Commands[0];
        if(a.Arg(0)!=b.Arg(0) || a.Arg(1)!=b.Arg(1) || a.Arg(3)!=b.Arg(3))return null;
        return new(right.X*16,left.Y*16);
    }
    internal bool Near(int x,int y)=>Math.Abs(x-Centre)<=23 && y>=Threshold-17 && y<Threshold+28;
    internal void Draw(Action<ModImage,int,int> put,int phase=0)
    {
        // South-facing jambs meet the floor at the upper edge. The entire
        // frame fits inside the 4x4 wall below the two walk-on squares.
        put(HomeDoorArt.Pose(HouseWall.South,phase,street:true),Centre-16,Threshold+16);
    }
}
