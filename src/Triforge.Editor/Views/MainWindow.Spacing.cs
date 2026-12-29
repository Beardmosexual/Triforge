using Avalonia;
using Avalonia.Controls;
using Triforge.Editor.Engine;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class ShapeWindow
    {
        internal readonly CheckBox Thin=new() {Content="Space out bushes and rocks",IsChecked=true};
        internal int Spaced,SpacedCells,Resurfaced,PathHoles;

        // Work with whole footprints. Distinguish soft clumps from large
        // obstacles, and leave a way past each group before accepting it.
        private sealed class Spacing
        {
            private readonly ShapeWindow _owner;
            private readonly HashSet<PixelPoint> _occupied=new(),_stone=new(),_safe=new();
            private readonly Dictionary<PixelPoint,string> _terrain=new();
            private readonly HashSet<PixelPoint> _fixed=new(),_treeBases=new();
            internal void TreeBase(PixelPoint p)=>_treeBases.Add(p);
            private bool Closer=>_owner.ClosePlanting.IsVisible && _owner.ClosePlanting.IsChecked==true &&
                !_owner.Generating && _owner.Style=="Biome brush" && _owner.Species.SelectedIndex is 27 or 28 or 29 or 31;

            internal bool CanPlant(PixelPoint p,int gap)
            {
                if(!CanPlace(p,true,true,true))return false;
                int radius=Closer?1:1+gap/20;
                if(_treeBases.Count==0)return true;
                for(int y=-radius;y<=radius;y++)for(int x=-radius;x<=radius;x++)
                    if(_treeBases.Contains(new(p.X+x,p.Y+y)))return false;
                return true;
            }

            internal Spacing(ShapeWindow w,HashSet<PixelPoint> reconsider=null)
            {
                _owner=w;
                var editor=w._w;
                void Reserve(int x,int y)
                {
                    for(int j=-1;j<=1;j++)for(int i=-1;i<=1;i++)_safe.Add(new(x+i,y+j));
                }
                foreach(var ev in editor._events)Reserve(ev.X,ev.Y);
                if(editor._open?.Kind==MapKind.Field && editor._project.Start is {Room:null} s &&
                    s.Map==editor._open.Id)Reserve(s.X,s.Y);
                var key=$"{editor.OpenKey}/0/{w._width}/{w._height}";
                var ground=w._workingGround??editor._work[editor.OpenKey];
                if((w._workingMarks??editor._decor.Depth.GetValueOrDefault(key)) is {} known)
                    foreach(var (k,m) in known)
                    {
                        var p=new PixelPoint(k&65535,k>>16);
                        if((uint)p.X>=w._width || (uint)p.Y>=w._height || ground[p.Y,p.X]!=m.Tile)continue;
                        if(m.Terrain is "auto:path" or "auto:lake" or "auto:cliff")_terrain[p]=m.Terrain;
                        if(m.Terrain=="dark:pool")_terrain[p]="auto:lake";
                        if(OnHill(m) && !Plateau(m))_terrain[p]=m.Ramp?"auto:path":"auto:cliff";
                        if(reconsider?.Contains(p)==true)continue;
                        if(m.Tile is 54 or 527 or 877 or 878 or 884 or 885 || m.Plant is 4 or 9 or Flint or Bramble)
                            Accept(p,m.Tile!=54 && m.Plant is not (4 or Bramble));
                        if(m.Terrain=="wild:tree" && m.Tile!=m.Under)TreeBase(p);
                        if(m.Foot>0 && m.Stamp!=null && m.Plant is 0 or 19 or 23 or Cap)_fixed.Add(p);
                    }
                foreach(var (p,m) in w.Output)
                {
                    if(m.Terrain is "auto:path" or "auto:lake" or "auto:cliff")_terrain[p]=m.Terrain;
                    if(m.Terrain=="dark:pool")_terrain[p]="auto:lake";
                    if(m.Terrain=="wild:tree" && m.Tile!=m.Under)TreeBase(p);
                    if(m.Terrain=="wild:tree" && m.Tile!=m.Under || m.Tile is 78 or 79)_fixed.Add(p);
                }
            }

            internal void Accept(PixelPoint p,bool rock)
            {
                _occupied.Add(p);
                if(rock)_stone.Add(p);
            }

            internal bool CanPlace(PixelPoint p,bool rock,bool big=false,bool tree=false)
            {
                if(_safe.Contains(p) || _terrain.ContainsKey(p) || _occupied.Contains(p))return false;
                int obstacles=0,close=0,paths=0,shores=0,near=0,rocks=0;
                int sides=0;
                for(int j=-2;j<=2;j++)for(int i=-2;i<=2;i++)
                {
                    if(i==0 && j==0)continue;
                    var q=new PixelPoint(p.X+i,p.Y+j);
                    bool adjacent=Math.Abs(i)+Math.Abs(j)==1;
                    bool around=Math.Abs(i)<=1 && Math.Abs(j)<=1;
                    bool busy=_occupied.Contains(q);
                    if(busy)near++;
                    if(_stone.Contains(q) && !(tree && _treeBases.Contains(q)))rocks++;
                    if(!around)continue;
                    if(!tree && _treeBases.Contains(q))return false;
                    if(busy)close++;
                    var surface=_terrain.GetValueOrDefault(q);
                    if(surface=="auto:path")paths++;
                    if(surface=="auto:lake")shores++;
                    if(adjacent && (busy || _fixed.Contains(q) || surface is "auto:cliff" or "auto:lake" ||
                        (uint)q.X>=_owner._width || (uint)q.Y>=_owner._height))
                    {
                        obstacles++;
                        sides|=i<0?1:i>0?2:j<0?4:8;
                    }
                }
                // Never seal a narrow neck, surround a path or fence off a bank.
                if((sides&3)==3 || (sides&12)==12 || obstacles>=3 || shores>=5 || paths>=5)return false;
                if(Closer)
                    return obstacles<2 && close<2;
                if(paths>=3 && (big || obstacles>0 || _owner.Noise(p.X,p.Y,884)>5700))return false;
                if(rock)return close<=(big?0:1) && rocks==0 && near<(big?4:5) && obstacles<2 && (!big || shores<3);
                return close<3 && near<7 && (close==0 || _owner.Noise(p.X,p.Y,885)<(close==1?7600:3500));
            }
        }

        private void ThinScenery()
        {
            Spaced=SpacedCells=Resurfaced=PathHoles=0;
            if(Thin.IsChecked!=true)return;
            var upper=_w.UpperOf(_w.OpenKey);
            var events=_w._events.Select(e=>new PixelPoint(e.X,e.Y)).ToHashSet();
            // Generated grove pieces record the ground they replaced. A
            // manually painted tile or a partial/edited stamp is never culled.
            var groups=_known.Where(k=>k.Value.Stamp!=null).GroupBy(k=>k.Value.Stamp)
                .Select(g=>g.OrderBy(k=>k.Key.Y).ThenBy(k=>k.Key.X).ToArray())
                .Where(g=>g.All(k=>k.Value.Under>=0 && _ground.Contains(k.Value.Under) &&
                    k.Value.Terrain==null && k.Value.Crown<0 && !events.Contains(k.Key) &&
                    (upper[k.Key.Y,k.Key.X]<0 || upper[k.Key.Y,k.Key.X]==k.Value.Detail)) &&
                    (g.Select(k=>k.Value.Tile).ToArray() is [54] or [54,54] or [527] or [877,878,884,885]))
                .OrderBy(g=>Noise(g[0].Key.X,g[0].Key.Y,891)).ThenBy(g=>g[0].Key.Y).ThenBy(g=>g[0].Key.X).ToArray();
            var cells=groups.SelectMany(g=>g.Select(k=>k.Key)).ToHashSet();
            // Reserve the repaired route before testing neighboring groups.
            // Otherwise applying Polish again can clear a second ring of props.
            RepairPathHoles(events,upper,cells);
            var space=new Spacing(this,cells);
            foreach(var group in groups)
            {
                bool rock=group[0].Value.Tile!=54;
                if(group.All(k=>space.CanPlace(k.Key,rock,group.Length>2)))
                {
                    foreach(var k in group)space.Accept(k.Key,rock);
                    continue;
                }
                foreach(var (p,m) in group)Output.TryAdd(p,new(m.Under,0));
                Spaced++;SpacedCells+=group.Length;
            }
        }

        // Only bridge a hole left by this pass. Never extend a road into
        // empty grass, a deliberate verge or a gap between parallel paths.
        private void RepairPathHoles(HashSet<PixelPoint> events,int[,] upper,HashSet<PixelPoint> cells)
        {
            var paths=_known.Where(k=>k.Value.Terrain=="auto:path").Select(k=>k.Key).ToHashSet();
            if(paths.Count==0 || cells.Count==0)return;
            PixelPoint[] steps=[new(-1,0),new(1,0),new(0,-1),new(0,1)];
            bool Enclosed(PixelPoint p,PixelPoint? partner=null)
            {
                bool paired=partner!=null;
                foreach(var dir in steps)
                {
                    var n=new PixelPoint(p.X+dir.X,p.Y+dir.Y);
                    if(paths.Contains(n) || n==partner)continue;
                    if(paired || !cells.Contains(n) || !Enclosed(n,p))return false;
                    paired=true;
                }
                return true;
            }
            var gaps=cells.Where(p=>Enclosed(p)).ToArray();
            if(gaps.Length==0)return;
            PathHoles=gaps.Length;
            paths.UnionWith(gaps);
            var road=new Contour((x,y)=>paths.Contains(new(x,y)),true);
            var dirty=new HashSet<PixelPoint>();
            foreach(var p in gaps)
                for(int j=-2;j<=2;j++)for(int i=-2;i<=2;i++)
                    if(paths.Contains(new(p.X+i,p.Y+j)))dirty.Add(new(p.X+i,p.Y+j));
            foreach(var p in dirty.OrderBy(p=>p.Y).ThenBy(p=>p.X))
            {
                var m=_known[p];
                if(events.Contains(p) || m.Crown>=0 || m.Tile is 171 or 198 ||
                    (upper[p.Y,p.X]>=0 && upper[p.Y,p.X]!=m.Detail))continue;
                int tile=PathBlend(p,paths,m.Under>=0?m.Under:Fallback,road);
                if(m.Terrain=="auto:path")
                {
                    if(tile==m.Tile)continue;
                    Output[p]=m with {Tile=tile};
                    Resurfaced++;
                }
                else Output[p]=new(tile,-1,"auto:path",Under:m.Under);
            }
        }
    }
}
