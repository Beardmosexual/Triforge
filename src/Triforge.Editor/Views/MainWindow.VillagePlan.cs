using Avalonia;
using Triforge.Editor.Engine;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class ShapeWindow
    {
        private static bool VillageRoad(DecorBook.Mark m)=>m?.Terrain is "auto:path" or "158,159,380,169,198,377,173,165,172" || m?.Trail==true;

        // Plan paths before rendering any tiles. All site clearing is provisional
        // until the house has a reachable front step and a safe foundation.
        private void PlanVillage(HashSet<PixelPoint> blocked,HashSet<PixelPoint> occupied,int[,] upper,
            Dictionary<(PixelPoint,bool),List<PixelPoint>> natural,Dictionary<string,House> present,
            Dictionary<string,SiteWork> sites,Func<House,bool> place,Func<House,IEnumerable<PixelPoint>> reserve,bool adaptive=false)
        {
            VillageDoors.Clear();VillageMain.Clear();_villagePaths.Clear();_villageEntries.Clear();NewStreet=false;
            _seed=(int)(WildSeed.Value??0);
            int goal=(int)VillageCount.Value,theme=VillageTheme.SelectedIndex;
            var bounds=VillageArea??new PixelRect(0,0,_width,_height);
            var focus=_villageCentre??new PixelPoint(bounds.X+bounds.Width/2,bounds.Y+bounds.Height/2);
            int Dist(PixelPoint p)=>Math.Abs(p.X-focus.X)+Math.Abs(p.Y-focus.Y);
            bool paired=LightHomes is {Count:>0};
            int fringe=paired?1:2;
            if(bounds.Width<2+2*fringe || bounds.Height<6)
            {VillageStatus="Allow at least 6 × 6 tiles for a house and its doorway.";return;}
            var map=SourceMap;
            var walk=new WalkMap(this);
            var existing=new HashSet<PixelPoint>();
            var weights=new int[_width*_height];
            int Id(PixelPoint p)=>p.Y*_width+p.X;
            int Cost(PixelPoint p)=>InField(p)?weights[Id(p)]:0;
            int LevelAt(PixelPoint p)=>_known.GetValueOrDefault(p)?.Rise??0;
            var clearing=new Dictionary<PixelPoint,SiteWork>();
            var oldRoads=_known.Where(k=>VillageRoad(k.Value)).Select(k=>k.Key).ToHashSet();
            // A whole stamp can extend beyond the requested lot. Never spend a
            // neighbouring tree's clearing on a road, doorstep or event tile.
            var keep=new HashSet<PixelPoint>(blocked);
            keep.UnionWith(occupied);keep.UnionWith(oldRoads);
            for(int y=0;y<_height;y++)for(int x=0;x<_width;x++)
            {
                var p=new PixelPoint(x,y);
                var m=_known.GetValueOrDefault(p);
                if(occupied.Contains(p) || blocked.Contains(p) || m?.Design!=null || m?.Crossing!=null ||
                   m?.Cascade!=null || m?.WaterArt==true || m?.Surface>0 || Wet(m))continue;
                if(oldRoads.Contains(p))
                {
                    if(walk.Floor.Contains(p) && (upper[y,x]<0 || upper[y,x]==m.Detail))
                    {existing.Add(p);weights[Id(p)]=10;}
                    continue;
                }
                if(m?.Ramp==true)continue;
                if(upper[y,x]<0 && m?.Stamp==null && m?.Detail is not >=0 && m?.Crown is not >=0 && GroundPixels(map[y,x])!=null &&
                    (m?.Terrain=="wild:soil" || m?.Terrain=="auto:hill" && Plateau(m) || m?.Terrain==null && OpenSoil(map[y,x])))
                {weights[Id(p)]=10;continue;}
                if(ClearSite.IsChecked!=true)continue;
                // Clear only recognised scenery. A shared tree stamp is tested
                // once and its full removal is reused whichever edge we touch.
                if(!clearing.TryGetValue(p,out var site))
                {
                    site=new SiteWork();
                    if(!PrepareSite(p,site,natural,upper,keep,false))continue;
                    if(site.Floors.Count==0 && site.Tops.Count==0)continue;
                    clearing[p]=site;
                    foreach(var q in site.Floors.Keys)if(upper[q.Y,q.X]<0 || upper[q.Y,q.X]==_known.GetValueOrDefault(q)?.Crown)
                        clearing.TryAdd(q,site);
                }
                var floor=site.Floors.GetValueOrDefault(p)??m??new DecorBook.Mark(map[y,x],0);
                if(floor.Stamp!=null || floor.Ramp || floor.Surface>0 || floor.Detail>=0 || floor.Crown>=0 ||
                   site.Tops.GetValueOrDefault(p,upper[y,x])>=0 || GroundPixels(floor.Tile)==null ||
                   !(floor.Terrain=="wild:soil" || floor.Terrain=="auto:hill" && Plateau(floor) ||
                     floor.Terrain==null && OpenSoil(floor.Tile)))continue;
                weights[Id(p)]=site.Floors.Count>1 || site.Tops.Count>1?36:17;
            }

            // Start at possible front steps so a long road across a river
            // cannot outrank a shorter, reachable road on this bank.
            var candidates=new List<(PixelPoint step,int clutter)>();
            var reachable=new bool[weights.Length];
            var open=new Queue<PixelPoint>();
            for(int y=bounds.Y+5;y<bounds.Bottom;y++)for(int x=bounds.X+fringe;x<bounds.Right-1-fringe;x++)
            {
                var p=new PixelPoint(x,y);
                var b=new PixelPoint(x+1,y);
                if(Cost(p)==0 || Cost(b)==0 || LevelAt(p)!=LevelAt(b))continue;
                int clutter=0;
                for(int j=y-5;j<=y-1 && clutter>=0;j++)
                for(int i=j==y-1?x:x-fringe;i<(j==y-1?x+2:x+2+fringe);i++)
                {
                    var q=new PixelPoint(i,j);
                    if(Cost(q)==0 || oldRoads.Contains(q) || LevelAt(p)!=LevelAt(q)){clutter=-1;break;}
                    if(j!=y-1)clutter+=Cost(q)-10;
                }
                if(clutter<0)continue;
                candidates.Add((p,clutter));
                reachable[Id(p)]=true;open.Enqueue(p);
            }
            if(candidates.Count==0)
            {
                VillageStatus=ClearSite.IsChecked==true?"No level lot fits. Widen the area or move it away from obstacles.":
                    "No open lots. Try Clear site or choose a wider area.";
                return;
            }
            while(open.TryDequeue(out var cell))foreach(var step in Steps)
            {
                var q=Move(cell,step);
                if(Cost(q)==0 || reachable[Id(q)] || LevelAt(q)!=LevelAt(cell))continue;
                reachable[Id(q)]=true;open.Enqueue(q);
            }
            // Choose one connected road for the whole village.
            var remaining=existing.ToHashSet();
            double best=double.MaxValue;
            foreach(var first in existing)
            {
                if(!remaining.Remove(first))continue;
                var group=new List<PixelPoint>{first};
                for(int i=0;i<group.Count;i++)foreach(var step in Steps)
                {
                    var q=Move(group[i],step);
                    if(remaining.Remove(q))group.Add(q);
                }
                if(!group.Any(p=>reachable[Id(p)]))continue;
                double score=group.Min(Dist)-Math.Min(18,Math.Sqrt(group.Count)*2);
                if(score>=best)continue;
                best=score;VillageMain.Clear();VillageMain.UnionWith(group);
            }
            if(VillageMain.Count==0 && oldRoads.Count>0)
            {VillageStatus="No safe junction on the existing roads. Leave an open stretch beside the village.";return;}
            var district=StreetPlan(bounds,focus,goal,paired || adaptive,Cost,LevelAt,p=>reachable[Id(p)],oldRoads);
            if(VillageMain.Count==0)
            {
                // Roadless field: prefer an east-west main street south of the
                // centre. A short north-south street fits narrow clearings too.
                NewStreet=true;
                int length=Math.Min(13,5+goal*2);
                for(int y=bounds.Y;y<bounds.Bottom;y++)for(int x=bounds.X;x<bounds.Right;x++)
                {
                    var p=new PixelPoint(x,y);
                    if(!reachable[Id(p)] || Dist(p)>best+8)continue;
                    foreach(bool vertical in new[]{false,true})
                    {
                        var run=new List<PixelPoint>{p};
                        for(int side=-1;side<=1;side+=2)for(int i=1;i<=length/2;i++)
                        {
                            var q=vertical?new PixelPoint(x,y+side*i):new PixelPoint(x+side*i,y);
                            if(q.X<bounds.X || q.X>=bounds.Right || q.Y<bounds.Y || q.Y>=bounds.Bottom ||
                               Cost(q)==0 || LevelAt(q)!=LevelAt(p))break;
                            run.Add(q);
                        }
                        if(run.Count<3)continue;
                        double score=Math.Abs(x-focus.X)+Math.Abs(y-Math.Min(bounds.Bottom-1,focus.Y+3))+
                            (length-run.Count)*1.35+run.Sum(q=>Cost(q)-10)*.055+(vertical?2:0);
                        if(score>=best)continue;
                        best=score;VillageMain.Clear();VillageMain.UnionWith(run);
                    }
                }
                if(VillageMain.Count==0){VillageStatus="No room for a main street here. Try a wider clearing.";return;}
            }
            var network=VillageMain.ToHashSet();
            network.UnionWith(district.Paving);
            // Least-cost distance gives the layout a preference for open
            // clearings over a straight cut through an entire forest.
            var distance=new int[weights.Length];Array.Fill(distance,int.MaxValue);
            var flood=new PriorityQueue<PixelPoint,int>();
            foreach(var p in network){distance[Id(p)]=0;flood.Enqueue(p,0);}
            while(flood.TryDequeue(out var here,out int d))
            {
                if(distance[Id(here)]!=d)continue;
                foreach(var step in Steps)
                {
                    var q=Move(here,step);int cost=Cost(q);
                    if(cost==0 || d+cost>=distance[Id(q)] || LevelAt(here)!=LevelAt(q))continue;
                    distance[Id(q)]=d+cost;flood.Enqueue(q,d+cost);
                }
            }

            var options=new List<(int rank,PixelPoint step)>();
            foreach(var (p,clutter) in candidates)
            {
                int dist=distance[Id(p)];
                if(dist==int.MaxValue)continue;
                int rank=Dist(p)*(_villageCentre==null?5:18)+dist/2+clutter/7+Noise(p.X,p.Y,814)/155;
                if(district.Style!=3)
                    rank=FrontageRank(district,p,bounds,rank,clutter,dist);
                options.Add((rank,p));
            }
            options.Sort((a,b)=>a.rank!=b.rank?a.rank.CompareTo(b.rank):Id(a.step).CompareTo(Id(b.step)));
            var lots=new List<House>();
            var reserved=new HashSet<PixelPoint>(occupied);
            var laneClear=new HashSet<PixelPoint>();
            laneClear.UnionWith(district.Paving);
            reserved.UnionWith(district.Lawn);
            int[,] routeCost=new int[_height,_width];
            int[,] visited=new int[_height,_width];
            var previous=new PixelPoint[_height,_width];
            int iteration=0;
            List<PixelPoint> Connect(House h,PixelPoint a,PixelPoint b)
            {
                var pending=new PriorityQueue<PixelPoint,(int score,int seq)>();
                int seq=0;iteration++;
                foreach(var p in new[]{a,b})
                {
                    routeCost[p.Y,p.X]=0;visited[p.Y,p.X]=iteration;previous[p.Y,p.X]=p;
                    pending.Enqueue(p,(0,seq++));
                }
                while(pending.TryDequeue(out var here,out _))
                {
                    if(network.Contains(here))
                    {
                        var lane=new List<PixelPoint>{a,b};
                        for(var p=here;p!=a && p!=b;p=previous[p.Y,p.X])lane.Add(p);
                        return lane;
                    }
                    var from=previous[here.Y,here.X];
                    foreach(var step in Steps)
                    {
                        var q=Move(here,step);
                        if(Cost(q)==0 || LevelAt(here)!=LevelAt(q) || reserved.Contains(q) && !network.Contains(q) ||
                           q.Y>=h.Top && q.Y<=h.Front && q.X>=h.X && q.X<h.X+h.Width)continue;
                        int bend=here==from || here.X-from.X==step.X && here.Y-from.Y==step.Y?0:4;
                        int next=routeCost[here.Y,here.X]+Cost(q)+bend;
                        if(visited[q.Y,q.X]==iteration && routeCost[q.Y,q.X]<=next)continue;
                        visited[q.Y,q.X]=iteration;routeCost[q.Y,q.X]=next;previous[q.Y,q.X]=here;
                        pending.Enqueue(q,(next+(network.Contains(q)?0:Math.Min(120,distance[Id(q)]/2)),seq++));
                    }
                }
                return null;
            }
            bool TryHouse(House h,PixelPoint a,PixelPoint b)
            {
                if(h.X<bounds.X || h.Top<bounds.Y || h.X+h.Width>bounds.Right || h.Front+1>=bounds.Bottom)return false;
                int gap=h.Width==4?1:2;
                if(lots.Any(k=>h.X<k.X+k.Width+gap && k.X<h.X+h.Width+gap && h.Top<=k.Front+gap && k.Top<=h.Front+gap))return false;
                if(h.Cells().Any(p=>Cost(p)==0 || oldRoads.Contains(p) || network.Contains(p) || reserved.Contains(p)))return false;
                if(!place(h))return false;
                var site=sites[h.Id];
                var lane=Connect(h,a,b);
                if(lane!=null)
                {
                    // Account for previously solid trunks which the lot or lane
                    // clears, then ensure this foundation won't divide the field.
                    var opened=new List<PixelPoint>();
                    void Open(SiteWork s)
                    {
                        foreach(var p in s.Floors.Keys)if(walk.Floor.Add(p))opened.Add(p);
                    }
                    Open(site);
                    foreach(var p in lane)if(clearing.TryGetValue(p,out var s))Open(s);
                    if(walk.CanBlock(new(h.X,h.Front-h.Depth+1),h.Width,h.Depth-1))
                    {
                        lots.Add(h);reserved.UnionWith(reserve(h));
                        network.UnionWith(lane);laneClear.UnionWith(lane);
                        VillageDoors.Add(new(a.X,h.Front));
                        _villageEntries.Add(new(a.X,h.Front));_villageEntries.Add(new(b.X,h.Front));
                        return true;
                    }
                    walk.Floor.ExceptWith(opened);
                }
                // Discard the complete transaction if access failed.
                sites.Remove(h.Id);present.Remove(h.Id);occupied.ExceptWith(reserve(h));
                return false;
            }

            // Keep the full facade wherever possible. Only revisit remaining
            // clearings for small cottages if a paired household is still missing.
            for(int pass=0;pass<(paired?2:1);pass++)
            foreach(var (_,a) in options)
            {
                if(lots.Count>=goal)break;
                var b=new PixelPoint(a.X+1,a.Y);
                if(reserved.Contains(a) || reserved.Contains(b))continue;
                int roll=Noise(a.X,a.Y,515),index=lots.Count;
                var twin=LightHomes?.ElementAtOrDefault(index);
                if(pass==1 && twin==null)break;
                bool shop=twin!=null?twin.Kind==1:VillageShop.IsChecked==true && (index==0 || theme==1 && index%4==3);
                int finish=theme switch {
                    0=>shop?3:roll%3==0?1:2,
                    1=>shop?4:roll%2==0?3:0,
                    2=>shop?3:roll%2==0?5:8,
                    _=>shop?3+roll%2:roll%4};
                if(theme==0 && !shop && district.Style!=3 && (index+_seed)%3==1)finish=0;
                int roof=theme==0 && finish!=0?3:1+Noise(a.X,a.Y,27)%3;
                int floors=1+Noise(a.X,a.Y,93)%(VillageHeight.SelectedIndex+1);
                int width=shop || roll%3==0?8:6;
                if(twin!=null)
                {
                    finish=shop?(twin.Finish==4?3:4):twin.Finish==5?8:5;
                    floors=Math.Min(twin.Floors,VillageHeight.SelectedIndex+1);
                    roof=1+(twin.Id+roll)%3;
                }
                var h=new House(a.X-(width-2)/2,a.Y-1,width,4+roll%2,twin?.Kind??(shop?1:0),floors,roof,0,
                    _villageKey+"-"+index,finish);
                if(pass==1)
                {
                    var small=h with {X=a.X-1,Width=4,Depth=4,Roof=2};
                    if(!TryHouse(small,a,b) && floors>1)TryHouse(small with {Floors=1},a,b);
                    continue;
                }
                if(TryHouse(h,a,b))continue;
                if(twin!=null && floors>1 && TryHouse(h with {X=a.X-2,Width=6,Depth=4},a,b))continue;
                if(width!=6 || floors!=1 || h.Depth!=4)
                    TryHouse(h with {X=a.X-2,Width=6,Depth=4,Floors=1},a,b);
            }
            if(lots.Count==0)
            {
                // Nothing has been committed. Retry without the optional
                // square if it left no safe site for the first building.
                if(district.Style!=3)
                {
                    PlanVillage(blocked,occupied,upper,natural,present,sites,place,reserve,true);
                    return;
                }
                VillageStatus=ClearSite.IsChecked==true?"No safe route from a level lot to the road. Move the village or widen its area.":
                    "No open lots with road access. Try Clear site or choose a different area.";
                return;
            }
            TrimStreet(district,network,laneClear);
            if(NewStreet)laneClear.UnionWith(VillageMain);
            foreach(var p in laneClear)
            {
                if(!oldRoads.Contains(p))_villagePaths.Add(p);
                if(!clearing.TryGetValue(p,out var site))continue;
                foreach(var (q,m) in site.Floors)Output[q]=m;
                foreach(var (q,top) in site.Tops)Canopy[q]=top;
            }
            if(FrontGardens.IsChecked==true)
                PlantFronts(lots,bounds,district,network,blocked,reserved,upper,Cost);
            int shops=lots.Count(h=>h.Kind==1);
            VillageStatus=$"{lots.Count} of {goal} buildings  ·  {shops} shop{(shops==1?"":"s")}\n"+
                (district.Style switch{0=>"Village green",1=>"Market street",2=>"Winding lanes",_=>NewStreet?"New main street":"Existing road"})+
                $"  ·  {_villagePaths.Count} new path tiles\nOne undo step";
        }

        // Blend dirt into the transparent areas around the original stepping
        // stones. Keep it on the structure so demolition restores the soil.
        private void DressVillageStep(House h,PixelPoint p,uint[] panel,int floor)
        {
            var ground=GroundPixels(floor);
            int offset=(p.X-h.X-h.Entry)*16;
            for(int y=0;y<16;y++)for(int x=0;x<16;x++)
            {
                int i=y*16+x;
                if(panel[i]>>24!=0)continue;
                double side=Math.Min(x+offset+.5,31.5-x-offset);
                double d=Math.Min(y+.5,side)-Math.Max(0,6-y)*.55;
                if(d>.55)panel[i]=RoadInk(p.X*16+x,p.Y*16+y,d,ground[i]);
            }
        }

        private void PaintVillageRoads(HashSet<PixelPoint> blocked,HashSet<PixelPoint> occupied)
        {
            if(VillageDoors.Count==0)return;
            var network=_known.Where(k=>VillageRoad(k.Value)).Select(k=>k.Key).ToHashSet();
            network.UnionWith(_villagePaths);network.UnionWith(_villageEntries);
            var contour=new Contour((x,y)=>network.Contains(new(x,y)),true);
            var dirty=_villagePaths.ToHashSet();
            // Repaint only the junction with an old road, using its clean base.
            foreach(var p in _villagePaths.Concat(_villageEntries))
                foreach(var n in Around(p,1))
                    if(InField(n) && !blocked.Contains(n) && !occupied.Contains(n) && SourceTop[n.Y,n.X]<0 &&
                       _known.GetValueOrDefault(n) is {Terrain:"auto:path",Under:>=0,Crossing:null,Cascade:null,Design:null,Stamp:null,Detail:<0,Crown:<0})
                        dirty.Add(n);
            var map=SourceMap;
            foreach(var p in dirty.OrderBy(p=>p.Y).ThenBy(p=>p.X))
            {
                var m=RouteMark(p)??new DecorBook.Mark(map[p.Y,p.X],0);
                if(m.Design!=null || m.Crossing!=null || m.Cascade!=null)continue;
                int under=m.Terrain=="auto:path"?m.Under:m.Tile;
                if(under<0 || GroundPixels(under)==null)continue;
                int id=PathBlend(p,network,under,contour,0);
                Output[p]=m.Terrain=="auto:hill"?m with {Tile=id,Trail=true}:
                    m with {Tile=id,Terrain="auto:path",Foot=-1,Under=under};
            }
        }
    }
}
