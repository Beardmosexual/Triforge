using Avalonia;
using Triforge.Api;
using Triforge.Editor.Engine;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class ShapeWindow
    {
        private sealed record District(int Style,PixelPoint Centre,HashSet<PixelPoint> Paving,HashSet<PixelPoint> Lawn);

        // A plan is optional. Run the same cost and elevation checks on every
        // square before spending any clearance or touching the existing road.
        private District StreetPlan(PixelRect bounds,PixelPoint focus,int goal,bool paired,
            Func<PixelPoint,int> cost,Func<PixelPoint,int> level,Func<PixelPoint,bool> reachable,
            HashSet<PixelPoint> roads)
        {
            int style=Streets.SelectedIndex;
            District fallback=new(3,focus,[],[]);
            if(style is <0 or >=3 || paired || goal<2 || bounds.Width<14 || bounds.Height<12)return fallback;
            bool fresh=VillageMain.Count==0;
            int reach=Math.Min(Math.Min((bounds.Width-4)/2,12),4+goal*2);
            int side=Noise(focus.X,focus.Y,900)<5000?1:-1;
            var strip=new HashSet<PixelPoint>();
            if(style==0)
            {
                for(int x=-3;x<=3;x++){strip.Add(new(x,-2));strip.Add(new(x,2));}
                for(int y=-1;y<=1;y++){strip.Add(new(-3,y));strip.Add(new(3,y));}
            }
            else if(style==1)
            {
                for(int x=-reach;x<=reach;x++)strip.Add(new(x,0));
                for(int x=-3;x<=3;x++)strip.Add(new(x,1));
            }
            else
            {
                int Row(int x)=>side*(x<-reach/2?-2:x<-2?-1:x<2?0:x<reach/2?1:2);
                for(int x=-reach;x<=reach;x++)
                {
                    strip.Add(new(x,Row(x)));
                    if(x>-reach && Row(x)!=Row(x-1))strip.Add(new(x,Row(x-1)));
                }
            }
            int best=int.MaxValue;
            District plan=fallback;
            // Bound the search even on a continent. Existing roads may only
            // be joined by their reachable component, never by a second cut.
            for(int y=Math.Max(bounds.Y+5,focus.Y-10);y<Math.Min(bounds.Bottom-1,focus.Y+14);y++)
            for(int x=Math.Max(bounds.X+2,focus.X-12);x<Math.Min(bounds.Right-2,focus.X+13);x++)
            {
                var centre=new PixelPoint(x,y);
                int score=12*(Math.Abs(x-focus.X)+Math.Abs(y-focus.Y-1))+Noise(x,y,837)%19;
                if(score>=best)continue;
                int rise=-1,joins=0,clutter=0;
                bool ok=true;
                foreach(var offset in strip)
                {
                    var p=new PixelPoint(x+offset.X,y+offset.Y);
                    if(p.X<bounds.X+1 || p.X>=bounds.Right-1 || p.Y<bounds.Y+1 || p.Y>=bounds.Bottom-1 ||
                       cost(p)==0 || !reachable(p) || roads.Contains(p) && !VillageMain.Contains(p))
                    {ok=false;break;}
                    if(rise<0)rise=level(p);
                    if(level(p)!=rise){ok=false;break;}
                    if(VillageMain.Contains(p))joins++;
                    clutter+=cost(p)-10;
                }
                if(!ok || !fresh && joins==0 || clutter>strip.Count*15)continue;
                var lawn=new HashSet<PixelPoint>();
                if(style==0)
                {
                    for(int j=y-1;j<=y+1;j++)for(int i=x-2;i<=x+2;i++)
                    {
                        var p=new PixelPoint(i,j);
                        if(roads.Contains(p) || level(p)!=rise || cost(p)==0 && _known.ContainsKey(p))ok=false;
                        lawn.Add(p);
                    }
                    if(!ok)continue;
                }
                score+=clutter/3+Math.Max(0,strip.Count-joins)*2;
                if(score>=best)continue;
                best=score;
                plan=new(style,centre,strip.Select(p=>new PixelPoint(x+p.X,y+p.Y)).ToHashSet(),lawn);
            }
            if(plan.Style!=3 && fresh){NewStreet=true;VillageMain.UnionWith(plan.Paving);}
            return plan;
        }

        private int FrontageRank(District plan,PixelPoint door,PixelRect bounds,int rank,int clutter,int distance)
        {
            int x=door.X-plan.Centre.X,y=door.Y-plan.Centre.Y;
            // The door is two tiles wide. Leave shoulders beside the outer
            // walls and prefer short parallel front walks over long doglegs.
            int margin=Math.Min(Math.Min(door.X-bounds.X-2,bounds.Right-door.X-4),
                                Math.Min(door.Y-bounds.Y-5,bounds.Bottom-1-door.Y));
            int setback=Math.Max(0,2-margin)*33;
            int n=Noise(door.X,door.Y,415);
            if(plan.Style==0)
            {
                int dx=Math.Abs(x),side=x<0?-1:1;
                int Offset(int px,int py)=>Math.Abs(x-px)+Math.Abs(y-py);
                int nearest=Math.Min(Offset(0,-2),Math.Min(Offset(side*9,1),Offset(side*5,10)));
                return rank/3+setback+nearest*23+Math.Min(3,dx)*3+n%14;
            }
            int front=Math.Abs(x),row=Math.Abs(front-6);
            if(plan.Style==1)
                return rank/4+setback+Math.Min(Math.Abs(y)*20+front*5,Math.Abs(y-10)*20+row*12+44)+clutter/6+n%7;
            int arc=Math.Min(Math.Abs(y+2)*11+front*3,Math.Abs(y-9)*11+row*6+14);
            return rank/3+setback+arc+Math.Min(30,Math.Abs(distance-20))+n%27;
        }

        // Trim speculative street ends after the doors have found their
        // junctions. A spur that serves no house must not clear a tree.
        private void TrimStreet(District plan,HashSet<PixelPoint> network,HashSet<PixelPoint> lanes)
        {
            if(plan.Style is not (1 or 2) || VillageDoors.Count<2)return;
            var ends=VillageDoors.SelectMany(p=>new[]{new PixelPoint(p.X,p.Y+1),new PixelPoint(p.X+1,p.Y+1)}).ToHashSet();
            var pending=new Queue<PixelPoint>(plan.Paving);
            while(pending.TryDequeue(out var p))
            {
                if(!network.Contains(p) || ends.Contains(p) || !NewStreet && VillageMain.Contains(p))continue;
                var next=Steps.Select(s=>Move(p,s)).Where(network.Contains).ToArray();
                if(next.Length!=1)continue;
                network.Remove(p);lanes.Remove(p);
                if(NewStreet)VillageMain.Remove(p);
                if(plan.Paving.Contains(next[0]))pending.Enqueue(next[0]);
            }
        }

        // Only place removable, non-solid flora on bare soil. Keep every
        // foundation, entry, player start, event and reserved road unmodified.
        private void PlantFronts(List<House> houses,PixelRect bounds,District plan,HashSet<PixelPoint> network,
            HashSet<PixelPoint> blocked,HashSet<PixelPoint> reserved,int[,] upper,Func<PixelPoint,int> cost)
        {
            if(_w._tiles.Count<=226 || _atlas.Colors.Length<6 || _w._tiles.Count+NewTiles.Count+10>=OverworldTiles.MaxTiles)return;
            void Border(PixelPoint p,bool bloom)
            {
                if(p.X<bounds.X || p.X>=bounds.Right || p.Y<bounds.Y || p.Y>=bounds.Bottom ||
                    cost(p)!=10 || blocked.Contains(p) || reserved.Contains(p) && !plan.Lawn.Contains(p) ||
                    network.Contains(p) || upper[p.Y,p.X]>=0 || Output.ContainsKey(p) || Canopy.ContainsKey(p))return;
                var m=_known.GetValueOrDefault(p)??new DecorBook.Mark(SourceMap[p.Y,p.X],0);
                if(m.Terrain is not (null or "wild:soil") || m.Detail>=0 || m.Design!=null || m.Stamp!=null ||
                   m.Plant!=0 || m.Crossing!=null || m.Cascade!=null || m.Rise!=0 || m.Ramp)return;
                int v=Noise(p.X,p.Y,79)%5;
                int type=bloom?NightField?21:5:6;
                int id=Canopy[p]=Variant(type==21?SpectralFlower(type,v):Flora(type,v));
                Output[p]=m with {Terrain="wild:plant",Under=m.Tile,Detail=id,Plant=type};
            }
            foreach(var h in houses)
            {
                int side=Noise(h.X,h.Front,819)%2;
                for(int x=0;x<h.Width;x++)
                {
                    if(h.Step(h.X+x))continue;
                    bool garden=(x<h.Entry?0:1)==side;
                    if(!garden && Noise(h.X+x,h.Front,989)%3!=0)continue;
                    Border(new(h.X+x,h.Front),garden && x%3!=1);
                }
            }
            foreach(var p in plan.Lawn)
                if(Math.Abs(p.X-plan.Centre.X)==2 || Noise(p.X,p.Y,123)%5==0)
                    Border(p,p.Y!=plan.Centre.Y);
        }
    }
}
