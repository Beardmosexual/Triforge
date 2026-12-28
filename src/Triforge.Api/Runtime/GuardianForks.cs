using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;
using Region=Triforge.Modding.WorldAtlas.Region;

namespace Triforge.Modding;

internal static class GuardianForks
{
    internal readonly record struct Arrow(int X,int Y,int Facing);
    private static readonly Dictionary<Region,List<Arrow>> ByRegion=new();
    private static readonly ModImage[] Art=new ModImage[4];
    private static bool _ready;
    private static int _flag;

    internal static void Reset(){_ready=false;_flag=0;ByRegion.Clear();}

    // Count distinct mouths of the road where it leaves a small square.
    // Two adjacent lanes count as one exit. An unconnected nearby road is ignored.
    private static int Exits(Region r,int x,int y,int radius)
    {
        var reached=new HashSet<(int,int)>{(x,y)};
        var q=new Queue<(int,int)>();q.Enqueue((x,y));
        while(q.TryDequeue(out var p))
        {
            void Visit(int i,int j)
            {
                if((uint)i>=r.Width || (uint)j>=r.Height || Math.Abs(i-x)>radius || Math.Abs(j-y)>radius)return;
                if(r.Features[j*r.Width+i] is 3 or 6 && reached.Add((i,j)))q.Enqueue((i,j));
            }
            Visit(p.Item1-1,p.Item2);Visit(p.Item1+1,p.Item2);
            Visit(p.Item1,p.Item2-1);Visit(p.Item1,p.Item2+1);
        }
        var rim=new List<bool>(radius*8);
        for(int i=-radius;i<radius;i++)rim.Add(reached.Contains((x+i,y-radius)));
        for(int j=-radius;j<radius;j++)rim.Add(reached.Contains((x+radius,y+j)));
        for(int i=radius;i> -radius;i--)rim.Add(reached.Contains((x+i,y+radius)));
        for(int j=radius;j> -radius;j--)rim.Add(reached.Contains((x-radius,y+j)));
        int exits=0;
        for(int i=0;i<rim.Count;i++)if(rim[i] && !rim[(i+rim.Count-1)%rim.Count])exits++;
        return exits;
    }

    private static int Heading(int dx,int dy)=>Math.Abs(dx)>Math.Abs(dy)?(dx>0?1:3):(dy>0?2:0);

    internal static List<Arrow> Find(Region r,int[] path)
    {
        var arrows=new List<Arrow>();
        int last=-8;
        for(int i=0;i+1<path.Length;i++)
        {
            int cell=path[i],x=cell%r.Width,y=cell/r.Width;
            int ahead=path[Math.Min(path.Length-1,i+12)],behind=path[Math.Max(0,i-4)];
            int dx=ahead%r.Width-x,dy=ahead/r.Width-y;
            int bx=x-behind%r.Width,by=y-behind/r.Width;
            int soon=path[Math.Min(path.Length-1,i+4)];
            bool corner=(Math.Abs(soon/r.Width-y)>=2 && Math.Abs(bx)>=3 && by==0 && Math.Abs(dy)>Math.Abs(dx) && Math.Abs(dy)>=3) ||
                (Math.Abs(soon%r.Width-x)>=2 && Math.Abs(by)>=3 && bx==0 && Math.Abs(dx)>Math.Abs(dy) && Math.Abs(dx)>=3);
            if(!corner && (Exits(r,x,y,2)<3 || Exits(r,x,y,4)<3))continue;
            if(i-last<5)continue;
            arrows.Add(new(x,y,Heading(dx,dy)));last=i;
        }
        return arrows;
    }

    internal static Arrow? Nearby(Region region,int x,int y)
    {
        if(_flag>0 && Game.Scripts.Switch(_flag))Reset();
        if(!_ready)
        {
            var goal=RoomBook.Chapters().OrderBy(c=>c.Map.Campaign.Gate).FirstOrDefault(c=>!Game.Scripts.Switch(c.Flag));
            if(goal.Map!=null && TravelJournal.RoadPinned(goal.Map))
            {
                _flag=goal.Flag;
                foreach(var group in TravelJournal.PinnedTrail(goal.Map,goal.Flag).GroupBy(t=>t.Region))
                    ByRegion[group.Key]=Find(group.Key,group.Select(t=>t.Cell).ToArray());
            }
            _ready=true;
        }
        Arrow? nearest=null;int best=37;
        if(ByRegion.TryGetValue(region,out var arrows))
            foreach(var a in arrows)
            {
                int dx=a.X-x,dy=a.Y-y,d=dx*dx+dy*dy;
                if(d<best){best=d;nearest=a;}
            }
        return nearest;
    }

    private static ModImage Sprite(int facing)
    {
        string[] shape=["    #    ","   #g#   ","  #gpg#  "," #gpppg# ","##ggpgg##","  #gpg#  ","  #gpg#  ","  #ggg#  ","   ###   "];
        var pixels=new uint[81];
        for(int y=0;y<9;y++)for(int x=0;x<9;x++)
        {
            int i=x,j=y;
            for(int k=0;k<facing;k++)(i,j)=(8-j,i);
            pixels[j*9+i]=shape[y][x] switch {'#'=>0xff263127,'g'=>0xff60c9ff,'p'=>0xffc1efff,_=>0u};
        }
        return new ModImage(9,9,pixels);
    }

    internal static void Draw(Region r,int x,int y)
    {
        if(Nearby(r,x/16,y/16) is not {} a)return;
        Game.Graphics.DrawWorldStanding(Art[a.Facing]??=Sprite(a.Facing),0,a.X*16+4,a.Y*16-1,a.Y*16+14);
    }
}
