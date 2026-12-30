using System;
using System.Linq;
using Triforge.Modding;

namespace Triforge.Api;

// A threshold occupies a four-by-four opening in a native partition. Along
// a horizontal wall the traveller walks north or south, otherwise east/west.
internal sealed record HomeThreshold(int X,int Y,bool Horizontal)
{
    internal bool Near(int x,int y)
    {
        int dx=Math.Abs(x-X*8-16),dy=Math.Abs(y-Y*8-16);
        return Horizontal?dx<=16 && dy<=30:dx<=30 && dy<=16;
    }
    internal int Cell(int n)=>(Y+n/4)*64+X+n%4;
}

internal sealed record HomePassages(HomeThreshold[] Doors,bool Arches,int Lock,int KeyX,int KeyY)
{
    internal bool Valid=>Doors is {Length:>0 and <=8} && Doors.All(d=>d is {X:>=0 and <=60,Y:>=0 and <=60})
        && Lock>=-1 && Lock<Doors.Length && (Lock<0 || !Arches && (uint)KeyX<=62 && (uint)KeyY<=62);
    internal bool Collect(int x,int y)=>Lock>=0 && Math.Abs(x-KeyX*8-8)<=12 && Math.Abs(y-KeyY*8-8)<=12;
    internal bool Reserved(int u,int v)=>Valid && (Lock>=0 && Math.Abs(u-KeyX)<=1 && Math.Abs(v-KeyY)<=1 ||
        Doors[0].X==28 && u>=19 && u<=27 && v is >=17 and <20 ||
        Doors.Any(d=>u>=d.X-(d.Horizontal?2:3) && u<d.X+(d.Horizontal?6:8) &&
                     v>=d.Y-(d.Horizontal?4:2) && v<d.Y+(d.Horizontal?8:6)));
    internal int Approach(int opened,bool key,int x,int y)
    {
        for(int i=0;i<Doors.Length;i++)
            if(Arches || (i!=Lock || key) && Doors[i].Near(x,y))opened|=1<<i;
        return opened;
    }

    private static readonly ModImage Brass=Key();
    internal void Draw(int tick,Action<ModImage,int,int> put,int opened=0,bool collected=false,int[] motion=null)
    {
        for(int i=0;i<Doors.Length;i++)
        {
            var door=Doors[i];
            int phase=Arches?6:motion!=null?motion[i]:(opened&1<<i)!=0?6:0;
            // Generated partitions use the top and left wall pieces (01/61).
            var face=door.Horizontal?HouseWall.North:HouseWall.West;
            var stamp=HomeDoorArt.Pose(face,phase,i==Lock && (opened&1<<i)==0);
            put(stamp,door.X*8,door.Y*8);
        }
        if(Lock>=0 && !collected)put(Brass,KeyX*8,KeyY*8-((tick>>4)&1));
    }
    private static uint Color(int c)=>0xff000000u|(uint)((c&255)<<16|c&0xff00|c>>16);
    private static ModImage Key()
    {
        string[] rows=["..0000.....1...",".022220...121..","02333220...1...","02300220.......","02200220.......",".0222220.......","..0000220......",".....02320.....","......02220....",".......02220...","......0222220..",".......0022220.",".........02220.","..........000.."];
        var p=new uint[256];
        int[] gold=[0x391c2a,0xffffff,0xf1a82d,0xfff79b];
        for(int y=0;y<rows.Length;y++)for(int x=0;x<rows[y].Length;x++)if(rows[y][x]!='.')p[16*y+x]=Color(gold[rows[y][x]-'0']);
        return new(16,16,p);
    }
}
