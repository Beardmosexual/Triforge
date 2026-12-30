using Triforge.Api;
using Triforge.ZeldaGame;

namespace Triforge.Editor.Engine;

/// <summary>Trace the original room once, before adding any of Paint's own pieces.</summary>
internal sealed class RoomCarving
{
    private readonly HashSet<int> _available = new(), _blocked = new();
    private readonly bool[] _stone = new bool[4096];
    private readonly int _layer;
    private RoomCarving(int layer) => _layer=layer;

    // Only static masonry. A collision value alone could just as easily be a chest, a shutter or a puzzle.
    private static bool Masonry(RoomObject o) => RoomObjectBytes.Family(o) switch
    {
        1 => RoomObjectBytes.Id(o) is <= 0x20 or 0x3a or 0x3b or 0x3e or 0x4b
            or >= 0x57 and <= 0x5d or >= 0x60 and <= 0x66
            or 0x76 or 0x77 or 0x78 or 0x7b or >= 0x81 and <= 0x84 or 0x8f or 0x90 or 0x91
            or >= 0xa0 and <= 0xa3 or 0xb6 or 0xb7 or 0xc0 or 0xc2,
        2 => RoomObjectBytes.Id(o) <= 0x17,
        _ => false
    };

    // Must run on the engine thread. The owner is the byte offset of the visible piece,
    // including for walls that reach outside their nominal rectangle or are hidden by another layer.
    internal static RoomCarving Read(RoomShape room,int layer,int tileset,HashSet<int> reserved)
    {
        var carving=new RoomCarving(layer);
        var walls=new HashSet<int>();
        var bytes=room.Encode(out _, (offset,l,o)=>{if(l==layer && Masonry(o))walls.Add(offset);});
        if(layer==0)walls.Add(RoomPieces.kLayout);
        var pieces=new RoomPieces();
        ZeldaGame.Dungeon.DrawRoomApart(bytes,tileset,pieces);
        for(int y=0;y<64;y+=4)
        for(int x=0;x<64;x+=4)
        {
            bool wall=false, blocked=x<8 || x>=56 || y<8 || y>=56;
            for(int v=y;v<y+4;v++)
            for(int u=x;u<x+4;u++)
            {
                int tile=v*64+u, owner=pieces.Piece[tile+(layer==1?4096:0)];
                if(reserved.Contains(tile))blocked=true;
                if(walls.Contains(owner))
                {
                    wall=true;
                    carving._stone[tile]=!reserved.Contains(tile);
                }
                else if(owner is not (RoomPieces.kFloor1 or RoomPieces.kFloor2))blocked=true;
            }
            if(wall)(blocked?carving._blocked:carving._available).Add(RoomPaint.Patch(x,y));
        }
        return carving;
    }

    internal int Cut(RoomPaint plan,int x,int y)
    {
        int skipped=0;
        foreach(int patch in Sections(x,y))
        {
            if(_available.Contains(patch))plan.Cuts[patch]=_layer==1?0xdb:0xc4;
            else if(_blocked.Contains(patch))skipped++;
        }
        return skipped;
    }

    internal static IEnumerable<int> Sections(int x,int y)
    {
        int p=RoomPaint.Patch(x/8*8,y/8*8);
        yield return p; yield return p+1; yield return p+16; yield return p+17;
    }

    // Wrap the exposed ends with this room's own faces and corners. Trace actual tiles rather
    // than aligning to the brush grid. A standard partition starts two tiles off that grid.
    internal int[] FinishEdges(RoomPaint plan)
    {
        if(plan.Cuts.Count==0)return [];
        var faces=new List<RoomObject>();
        var corners=new HashSet<RoomObject>();
        for(int line=8;line<=56;line+=4)
        foreach(bool vertical in new[]{false,true})
        foreach(int toward in new[]{-1,1})
        {
            int origin=toward>0?line-4:line;
            int edge=toward>0?line:line-1;
            int X(int along,int across)=>vertical?across:along;
            int Y(int along,int across)=>vertical?along:across;
            bool Open(int a,int b)=>plan.Cuts.ContainsKey(RoomPaint.Patch(X(a,b),Y(a,b)));
            bool Stone(int a,int b)=>_stone[Y(a,b)*64+X(a,b)] && !Open(a,b);
            bool Backed(int a)
            {
                for(int i=0;i<4;i++)if(!Stone(a,origin+i))return false;
                return true;
            }
            bool Exposed(int a)=>Open(a,edge) && Backed(a);
            for(int at=8;at<56;)
            {
                if(!Exposed(at)){at++;continue;}
                int start=at;
                while(at<56 && Exposed(at))at++;
                int end=at;
                void Corner(int a,int side,bool inner)
                {
                    int dir=inner?-side:side;
                    int dx=vertical?toward:dir,dy=vertical?dir:toward;
                    int id=(inner?0:4)+(dx<0?2:0)+(dy<0?1:0);
                    corners.Add(RoomObjectBytes.Make(2,id,X(a,origin),Y(a,origin)));
                }
                // An inward turn shares a corner with the perpendicular run. An outward
                // turn consumes the last four tiles of the run, leaving the passage clear.
                foreach(int side in new[]{-1,1})
                {
                    int adjacent=side<0?start-1:end;
                    if(Stone(adjacent,edge))
                    {
                        int a=side<0?start-4:end;
                        if(Enumerable.Range(a,4).All(j=>Backed(j) && Stone(j,edge)))Corner(a,side,true);
                    }
                    else if(end-start>=4 && !Backed(adjacent))
                    {
                        Corner(side<0?start:end-4,side,false);
                        if(side<0)start+=4;else end-=4;
                    }
                }
                while(end-start>=2)
                {
                    int units=Math.Min(15,(end-start)/2);
                    int id=vertical?(toward>0?0x61:0x62):(toward>0?1:2);
                    faces.Add(RoomObjectBytes.Make(1,id,X(start,origin),Y(start,origin),units/4,units%4));
                    start+=2*units;
                }
            }
        }
        return faces.Concat(corners).Select(RoomPaint.Pack).ToArray();
    }

    // Each layout permits a different set of crossings between quarters. Keep every existing
    // connection and pick the smallest expansion that also lets the camera follow the new openings.
    private static int Crossings(int layout)
    {
        int mask=0;
        for(int q=0;q<2;q++)
        {
            if(RoomTemplates.PartAt(layout,0,q*32)==RoomTemplates.PartAt(layout,32,q*32))mask|=1<<q;
            if(RoomTemplates.PartAt(layout,q*32,0)==RoomTemplates.PartAt(layout,q*32,32))mask|=4<<q;
        }
        return mask;
    }

    internal static RoomPaint.Frame Join(RoomShape room,RoomPaint plan,GameDataFile file)
    {
        if(plan.Cuts.Count==0)return null;
        int old=RoomTemplates.LayoutOf(room.LayoutByte), needed=Crossings(old);
        bool Cut(int x,int y)=>plan.Cuts.ContainsKey(RoomPaint.Patch(x,y));
        for(int i=8;i<56;i+=4)
        {
            if(Cut(28,i) && Cut(32,i))needed|=1<<(i/32);
            if(Cut(i,28) && Cut(i,32))needed|=4<<(i/32);
        }
        if(needed==Crossings(old))return null;
        int layout=RoomTemplates.LayoutOrder.Reverse().First(l=>(Crossings(l)&needed)==needed);
        // The layout draws its walls before the authored room objects. Re-emit the old frame
        // at that same depth so joining the camera leaves every uncut wall and door in place.
        var data=file.Get("kDungeonRoomDefault");
        int at=BitConverter.ToUInt16(file.Get("kDungeonRoomDefaultOffs"),2*old);
        var frame=new List<int>();
        while(BitConverter.ToUInt16(data,at)!=0xffff)
        {
            frame.Add(data[at]<<16 | data[at+1]<<8 | data[at+2]);
            at+=3;
        }
        return new(room.LayoutByte,(byte)(layout<<2 | room.LayoutByte&3),frame.ToArray());
    }
}
