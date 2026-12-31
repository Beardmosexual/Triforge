using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Triforge.Editor.Engine;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class ShapeWindow
    {
        internal readonly ComboBox RegionalGeneration=Options(["No regional pieces","Match biome",..RegionNames]);
        internal readonly Slider RegionalAmount=new(){Minimum=0,Maximum=100,Value=55,TickFrequency=5,IsSnapToTickEnabled=true};
        private Control RegionalGenerationOptions(Action refresh)
        {
            var label=Muted("");
            void Sync()
            {
                label.Text=$"Regional features  {(int)RegionalAmount.Value}%";
                RegionalAmount.IsEnabled=RegionalGeneration.SelectedIndex>0;
            }
            RegionalGeneration.SelectionChanged+=(_,_)=>{Sync();refresh();};
            RegionalAmount.ValueChanged+=(_,_)=>{Sync();refresh();};Sync();
            ToolTip.SetTip(RegionalGeneration,"Generate from the same native-art pieces in Build. Existing architecture is kept; all new pieces can be erased and repainted in Build.");
            return new StackPanel{Spacing=3,Children={Head("Regional construction"),RegionalGeneration,label,RegionalAmount,
                Muted("Roads, landmarks and scenery fit clear ground. Decorative facades do not create rooms or elevation.")}};
        }
        private int RegionalDensity=>RegionalGeneration.SelectedIndex>0?(int)RegionalAmount.Value:0;
        private string GeneratorRegion(int climate)=>RegionalGeneration.SelectedIndex>1?RegionalGeneration.SelectedItem as string:
            climate switch {0 or 1 or 2 or 3=>"Lost Woods",4=>"Lake & Wetlands",5=>"Death Mountain",6=>"Desert",7=>"Village",_=>"Dark World"};
        private static string WorldRegion(int biome,bool dark)=>dark?"Dark World":biome switch
        {
            2 or 3=>"Death Mountain",4 or 5=>"Lake & Wetlands",6 or 7=>"Desert",8=>"Lost Woods",_=>"Village"
        };
        private static int PavingKind(string region)=>region switch
        {
            "Castle"=>26,"Village"=>33,"Eastern Ruins"=>38,"Dark World"=>60,_=>-1
        };
        private readonly record struct PlannedModule(int Kind,int X,int Y);
        private static PlannedModule[] Compound(string region)
        {
            var pieces=new List<PlannedModule>();
            if(region=="Castle")
            {
                // A continuous fortress: an intact crenellated keep, side
                // walls, two low front wall wings and an open central gate.
                pieces.Add(new(69,2,0));
                for(int y=5;y<9;y++){pieces.Add(new(28,0,y));pieces.Add(new(65,14,y));}
                for(int x=0;x<6;x++)pieces.Add(new(70,x,9));
                for(int x=10;x<16;x++)pieces.Add(new(70,x,9));
                for(int y=8;y<12;y++)for(int x=6;x<10;x++)pieces.Add(new(26,x,y));
            }
            else if(region=="Eastern Ruins")
            {
                pieces.Add(new(67,4,0));pieces.Add(new(43,1,1));pieces.Add(new(43,10,1));
                pieces.Add(new(41,1,5));pieces.Add(new(41,10,5));
                for(int y=6;y<9;y++)for(int x=4;x<9;x++)pieces.Add(new(38,x,y));
            }
            return pieces.ToArray();
        }

        // All generated modules go through the same art, panel and collision
        // rules as Build. A footprint is never clipped or split across maps.
        private int GenerateRegional(string region,int density,IEnumerable<PixelPoint> cells,
            HashSet<PixelPoint> roads,HashSet<PixelPoint> reserved,bool compounds=true,WalkMap walk=null,PixelPoint? preferred=null)
        {
            if(density<=0 || _masonry==null || string.IsNullOrEmpty(region))return 0;
            var area=cells.Where(InField).ToHashSet();
            var placements=new Dictionary<PixelPoint,PartCell>();
            var source=SourceMap;
            DecorBook.Mark Ground(PixelPoint p)=>RouteMark(p)??new(source[p.Y,p.X],0);
            bool Available(PixelPoint p,bool road=false)
            {
                if(!area.Contains(p)||reserved.Contains(p)||placements.ContainsKey(p))return false;
                if(!road && roads.Contains(p))return false;
                var m=Ground(p);
                if(m.Piece!=null || m.Design!=null || m.Stamp!=null || m.Crossing!=null || m.Cascade!=null ||
                    m.Ramp || m.Surface>0 || m.Crown>=0 || m.Detail>=0 && !road || m.Plant!=0 || m.Rise!=0 ||
                    SourceTop[p.Y,p.X]>=0 || Wet(m) || GroundPixels(m.Tile)==null)return false;
                return road?m.Terrain=="auto:path":
                    m.Terrain=="wild:soil" || m.Terrain==null && OpenSoil(m.Tile);
            }
            bool Place(PixelPoint start,IEnumerable<PlannedModule> modules,bool requireMargin)
            {
                var staged=new Dictionary<PixelPoint,PartCell>();
                foreach(var module in modules)
                {
                    var (w,h,_,_)=Footprint(module.Kind);
                    for(int y=0;y<h;y++)for(int x=0;x<w;x++)
                    {
                        var p=new PixelPoint(start.X+module.X+x,start.Y+module.Y+y);
                        var panel=new PartCell(module.Kind,y*w+x+1);
                        if(!Available(p) && (PieceSolid(panel) || !roads.Contains(p) || !Available(p,true)) || !staged.TryAdd(p,panel))return false;
                    }
                }
                if(staged.Count==0)return false;
                int l=staged.Keys.Min(p=>p.X),r=staged.Keys.Max(p=>p.X),t=staged.Keys.Min(p=>p.Y),b=staged.Keys.Max(p=>p.Y);
                if(requireMargin)
                    foreach(var p in staged.Keys)
                        if(Steps.Any(s=>!area.Contains(Move(p,s))))return false;
                if(walk!=null && !walk.CanBlockCells(staged.Where(k=>PieceSolid(k.Value)).Select(k=>k.Key)))return false;
                foreach(var (p,part) in staged)placements[p]=part;
                return true;
            }
            int Dist(PixelPoint p)=>roads.Count==0?0:roads.Min(q=>Math.Abs(q.X-p.X)+Math.Abs(q.Y-p.Y));
            // Big architectural sites first, close enough to the route to
            // look intentional. In a small clearing use individual sections.
            var candidates=area.Where(p=>Available(p)).OrderBy(p=>Noise(p.X,p.Y,2611)).ToArray();
            var layout=Compound(region);
            bool landmark=false;PixelPoint? landmarkSite=null;int gateX=7,gateY=12;
            if(compounds && density>=30 && layout.Length>0)
            {
                if(preferred is {} site && Place(site,layout,true)){landmark=true;landmarkSite=site;}
                if(!landmark)
                    foreach(var p in candidates.OrderBy(p=>Dist(new(p.X+6,p.Y+9))))
                        if(Place(p,layout,true)){landmark=true;landmarkSite=p;break;}
            }
            if(region=="Castle" && !landmark && compounds)
            {
                var compact=new List<PlannedModule>{new(69,0,0)};
                for(int y=8;y<11;y++)for(int x=4;x<8;x++)compact.Add(new(26,x,y));
                foreach(var p in candidates.OrderBy(p=>Dist(new(p.X+5,p.Y+11))))
                    if(Place(p,compact,true)){landmark=true;landmarkSite=p;gateX=5;gateY=11;break;}
            }
            if(region=="Castle" && landmarkSite is {} castle && roads.Count>0)
            {
                var entrance=new PixelPoint(castle.X+gateX,castle.Y+gateY);
                var previous=new Dictionary<PixelPoint,PixelPoint>();
                var pending=new Queue<PixelPoint>();
                if(Available(entrance) || roads.Contains(entrance)){pending.Enqueue(entrance);previous[entrance]=entrance;}
                PixelPoint? reached=null;
                while(pending.TryDequeue(out var p))
                {
                    if(roads.Contains(p)){reached=p;break;}
                    foreach(var step in Steps)
                    {
                        var q=Move(p,step);
                        if(previous.ContainsKey(q)||(!Available(q)&&!roads.Contains(q))||!area.Contains(q))continue;
                        previous[q]=p;pending.Enqueue(q);
                    }
                }
                if(reached is {} end)
                {
                    for(var p=end;;p=previous[p])
                    {
                        if(!roads.Contains(p) && Available(p))placements[p]=new(26,1);
                        var side=new PixelPoint(p.X+1,p.Y);
                        if(!roads.Contains(side) && Available(side))placements[side]=new(26,1);
                        if(p==entrance)break;
                    }
                }
            }
            var kinds=region switch
            {
                "Castle"=>new[]{36,37},
                "Village"=>new[]{36,37,34,35},
                "Eastern Ruins"=>landmark?new[]{41,42,43}:new[]{41,42,43,67},
                "Death Mountain"=>new[]{45,45,45,68},
                "Lost Woods"=>new[]{50,51,52},
                "Desert"=>new[]{53,54,55},
                "Lake & Wetlands"=>new[]{58,57,59},
                _=>new[]{62,63,64,61}
            };
            int budget=Math.Max(1,area.Count*density/12000);
            int count=0;
            foreach(var p in candidates)
            {
                if(count>=budget)break;
                if(!Available(p))continue;
                // Landmark groups are bounded and do not fill every narrow
                // patch with obstacles. Leave a buffer for actors and paths.
                if(roads.Count>0 && Steps.Any(s=>roads.Contains(Move(p,s))) && region is not "Village")continue;
                int kind=kinds[Noise(p.X,p.Y,2591)%kinds.Length];
                if(Place(p,[new(kind,0,0)],true))count++;
            }
            int paving=PavingKind(region);
            if(paving>=0)
                foreach(var p in roads)
                    if(Available(p,true))placements[p]=new(paving,1);
            foreach(var (p,part) in placements)
            {
                var m=Ground(p);
                var art=PieceArt(part,(dx,dy)=>placements.GetValueOrDefault(new(p.X+dx,p.Y+dy)));
                int crown=Variant(art);
                int tile=PieceSolid(part)?Variant(GroundPixels(m.Tile),1):m.Tile;
                Canopy[p]=crown;
                Output[p]=m with {Tile=tile,Crown=crown,Detail=-1,Stamp=$"piece-{p.X}-{p.Y}",Piece=new(part.Kind,m.Tile,part.Panel)};
            }
            return placements.Count;
        }
        private void ReserveRegionalSite(Landscape plan,HashSet<PixelPoint> free)
        {
            if(RegionalDensity<30)return;
            var region=GeneratorRegion(Climate.SelectedIndex);
            int width=region=="Castle"?16:region=="Eastern Ruins"?13:0;
            int height=region=="Castle"?12:9;
            if(width==0)return;
            foreach(var site in free.OrderBy(p=>Noise(p.X,p.Y,2693)))
            {
                bool fits=true;
                for(int y=-1;y<=height&&fits;y++)for(int x=-1;x<=width;x++)
                    if(!free.Contains(new(site.X+x,site.Y+y))){fits=false;break;}
                if(!fits)continue;
                plan.RegionalSite=site;
                foreach(var module in Compound(region))
                {
                    var (w,h,_,_)=Footprint(module.Kind);
                    for(int j=0;j<h;j++)for(int i=0;i<w;i++)
                        if(PieceSolid(new(module.Kind,j*w+i+1)))plan.RegionalWalls.Add(new(site.X+module.X+i,site.Y+module.Y+j));
                }
                for(int y=-1;y<=height;y++)for(int x=-1;x<=width;x++)free.Remove(new(site.X+x,site.Y+y));
                break;
            }
        }
        private void GenerateTerrainModules(Landscape plan)
        {
            if(RegionalDensity==0)return;
            var keep=new HashSet<PixelPoint>(_landings);
            keep.UnionWith(plan.RouteCells);keep.UnionWith(plan.Plants.Keys);keep.UnionWith(plan.Stone.Keys);
            // Native crossings and ramp ends must not be altered. Paths are
            // merely visually paved and their underlying collision stays put.
            var roads=new HashSet<PixelPoint>(plan.Paths);
            roads.ExceptWith(plan.RouteCells.Where(p=>RouteMark(p)?.Crossing!=null));
            keep.ExceptWith(roads);
            keep.UnionWith(_landings);
            GenerateRegional(GeneratorRegion(Climate.SelectedIndex),RegionalDensity,plan.Ground.Keys,roads,keep,true,new WalkMap(this),plan.RegionalSite);
        }
        private void GenerateWildModules()
        {
            if(RegionalDensity==0 || _refineMode)return;
            var keep=ActorCells();
            ReserveCrossings(keep);
            var area=OpenCells().Where(p=>_whole.IsChecked==true || _mask.Contains(p)).Concat(Output.Keys).Distinct().ToArray();
            var roads=area.Where(p=>Output.GetValueOrDefault(p)?.Terrain=="auto:path").ToHashSet();
            int seed=_seed;
            try{_seed=(int)(WildSeed.Value??0);GenerateRegional(GeneratorRegion(Climate.SelectedIndex),RegionalDensity,area,roads,keep,true,new WalkMap(this));}
            finally{_seed=seed;}
        }
        private void GenerateVillageModules(HashSet<PixelPoint> blocked,HashSet<PixelPoint> occupied)
        {
            if(RegionalDensity==0)return;
            var keep=new HashSet<PixelPoint>(blocked);keep.UnionWith(occupied);
            var area=VillageArea??new PixelRect(0,0,_width,_height);
            var cells=Enumerable.Range(area.Y,area.Height).SelectMany(y=>Enumerable.Range(area.X,area.Width).Select(x=>new PixelPoint(x,y))).ToArray();
            var roads=_villagePaths.Where(p=>InField(p)&&Output.ContainsKey(p)).ToHashSet();
            // Newly laid frontage belongs to the existing connected street,
            // rather than a second disconnected settlement generator.
            string region=RegionalGeneration.SelectedIndex==1?"Village":GeneratorRegion(Climate.SelectedIndex);
            GenerateRegional(region,RegionalDensity,cells,roads,keep,false,new WalkMap(this));
        }
        private HashSet<PixelPoint> GenerateWorldModules(Continent plan)
        {
            var added=new HashSet<PixelPoint>();
            if(plan.Geography.RegionalPieces<=0)return added;
            var keep=new HashSet<PixelPoint>(plan.Reserve);
            keep.UnionWith(plan.Ramps);keep.UnionWith(plan.PortalLandings);
            foreach(var hub in plan.Hubs)keep.UnionWith(Around(hub,2));
            for(int n=0;n<plan.Hubs.Length;n++)
            {
                var cells=plan.Cells(n).Where(p=>{
                    var q=plan.Local(n,p);return q.X>=2&&q.Y>=2&&q.X<plan.Wide(n)-2&&q.Y<plan.Tall(n)-2;
                }).ToArray();
                var roads=cells.Where(p=>plan.Road.Contains(p) && !plan.Ramps.Contains(p) && !plan.PortalLandings.Contains(p) && !plan.Hubs.Any(h=>Math.Abs(p.X-h.X)+Math.Abs(p.Y-h.Y)<=3)).ToHashSet();
                keep.ExceptWith(roads);
                var region=WorldRegion(plan.ClimateOf(n),plan.Dark);
                if(!plan.Dark && region=="Village" && Noise(n,0,864)<3500)region=Noise(n,0,865)<5000?"Castle":"Eastern Ruins";
                GenerateRegional(region,plan.Geography.RegionalPieces,cells,roads,keep);
                foreach(var p in cells)if(Output.GetValueOrDefault(p)?.Piece!=null && plan.Reserve.Add(p))added.Add(p);
            }
            return added;
        }
    }
}
