using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;

namespace Triforge.Editor;
internal static partial class SelfTest
{
    private static void SaplingTest(MainWindow w,string folder,string assets,Action<string> log)
    {
        void Check(bool ok,string what){log((ok?"PASS ":"FAIL ")+what);if(!ok)throw new Exception(what);}
        void Wait()=>Pump(Task.Delay(140));
        void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        w.DecorModel.Depth.Clear();
        var before=(int[,])w.OpenTiles.Clone();
        w.OpenGenerator();var d=w.Shapes;
        void Ready()=>Pump(d.Pending);
        void Image(string label)=>SavePng(d.CanvasMap.Bitmap,Path.Combine(folder,label+".png"));
        Ready();
        const int cell=144,strip=4*cell,height=3*96;
        var sheet=new uint[strip*height];
        var profiles=new HashSet<string>();
        for(int family=0;family<12;family++)
        {
            int left=family%4*cell,top=family/4*96;
            for(int j=0;j<96;j++)for(int i=0;i<cell;i++)
                sheet[(top+j)*strip+left+i]=i==0 || j==0?0xff302828u:family>=8?0xff465043u:d.SourceGrass;
            void Blit(uint[] art,int x,int width,int foot)
            {
                for(int k=0;k<art.Length;k++)if(art[k]!=0)
                    sheet[(top+foot-art.Length/width+k/width)*strip+left+x+k%width]=art[k];
            }
            Blit(d.RegionalProp(family,27,1),8,16,79);
            if(family==11)
            {
                Blit(d.Mushroom(2,0),35,32,84);Blit(d.Mushroom(4,0),74,64,87);
                continue;
            }
            var sap=d.Sapling(family,1);
            Blit(sap,26,48,85);Blit(d.RegionalTree(family,1),74,64,88);
            Check(profiles.Add(Convert.ToBase64String(System.Runtime.InteropServices.MemoryMarshal.AsBytes(sap.AsSpan()))),"Unique sapling "+family);
            for(int v=0;v<4;v++)
            {
                var art=d.Sapling(family,v);
                var points=Enumerable.Range(0,art.Length).Where(k=>art[k]!=0).ToList();
                int width=points.Max(k=>k%48)-points.Min(k=>k%48)+1;
                int size=points.Last()/48-points.First()/48+1;
                Check(width is >=20 and <=46 && size is >=28 and <=48 &&
                    Enumerable.Range(31,9).All(y=>Enumerable.Range(16,16).Any(x=>art[y*48+x]!=0)),
                    "Intermediate size and rooted "+family+"/"+v);
            }
        }
        Controls.Png.Write(Path.Combine(folder,"sizes-1x.png"),sheet,strip,height);
        var scale=new uint[sheet.Length*4];
        for(int j=0;j<height*2;j++)for(int i=0;i<strip*2;i++)scale[j*strip*2+i]=sheet[j/2*strip+i/2];
        Controls.Png.Write(Path.Combine(folder,"sizes.png"),scale,strip*2,height*2);
        var roots=()=>d.Output.Where(k=>k.Value.Terrain=="wild:tree" && k.Value.Tile!=k.Value.Under).Select(k=>k.Key).ToHashSet();
        int Count(string label)
        {
            Ready();
            var set=roots();
            int n=set.Count(p=>!set.Contains(new(p.X-1,p.Y)) && !set.Contains(new(p.X,p.Y-1)));
            int near=set.Count(p=>!set.Contains(new(p.X+1,p.Y)) && set.Contains(new(p.X+2,p.Y)));
            log($"Grove {label} trees={n} close={near} tiles={d.Extra.Count}");
            Check(d.ApplyButton.IsEnabled && d.Output.Values.Where(m=>m.Terrain=="wild:tree").All(m=>m.Foot>0 &&
                m.Crown>=0 && m.Stamp!=null && !m.Ramp && m.Crossing==null && m.Surface<=0),"Sorted, level and off routes "+label);
            Image(label);
            return n;
        }
        d.Climate.SelectedIndex=1;d.CreateHills.IsChecked=false;
        foreach(string key in new[]{"Lake size","Rivers","Connections","Crystals","Rocks","Flowers","Vines","Underbrush","Bare ground"})
            d.Sliders[key].Value=0;
        d.Sliders["Tree density"].Value=95;d.Sliders["Saplings"].Value=0;
        d.Sliders["Tree spacing"].Value=100;
        int far=Count("spacious");
        d.Sliders["Tree spacing"].Value=0;
        int close=Count("close");
        Check(close>far && far>0,"Low spacing fits more mature trees");
        var set=roots();
        Check(d.Output.Values.Any(m=>m.TreeDepth?.Length==256),"Overlapping adult crowns share cells");
        Check(set.All(p=>set.Contains(new(p.X-1,p.Y)) || set.Contains(new(p.X+1,p.Y))),"No saplings at zero");
        d.Sliders["Saplings"].Value=100;
        Check(Count("young")>0,"All young");
        set=roots();
        Check(set.All(p=>!set.Contains(new(p.X-1,p.Y)) && !set.Contains(new(p.X+1,p.Y))),"Only single-cell trunks at full saplings");
        d.Sliders["Saplings"].Value=43;d.Sliders["Tree spacing"].Value=9;
        d.Sliders["Lake size"].Value=25;d.Sliders["Underbrush"].Value=44;d.Sliders["Flowers"].Value=35;
        d.Sliders["Connections"].Value=1;
        Count("mixed");
        var packed=roots();
        Check(packed.Any(p=>packed.Contains(new(p.X-1,p.Y))) &&
            packed.Any(p=>!packed.Contains(new(p.X-1,p.Y)) && !packed.Contains(new(p.X+1,p.Y))),"Mixed ages");
        var groups=d.Output.Where(k=>k.Value.Terrain=="wild:tree").GroupBy(k=>k.Value.Stamp).ToList();
        var depths=d.Output.Where(k=>k.Value.TreeDepth!=null).ToDictionary(k=>k.Key,k=>Convert.ToBase64String(k.Value.TreeDepth));
        int mixedCells=0,stands=0;
        foreach(var group in groups)
        {
            var feet=group.Where(k=>k.Value.Tile!=k.Value.Under).Select(k=>k.Key.Y+1).ToHashSet();
            if(feet.Count<2)continue;
            stands++;
            foreach(var (p,m) in group)
            {
                if(m.TreeDepth?.Length is not (1 or 256))throw new Exception("Missing depth on staggered stand");
                int id=m.Crown-Triforge.Modding.BookMap.OwnBase;
                var px=id<d.Existing.Count?d.Existing[id]:d.Extra[id-d.Existing.Count];
                var layers=Triforge.Modding.FieldTerrain.CrownLayers(px,m.TreeDepth,p.Y,30,-1).ToArray();
                if(layers.Length>1)mixedCells++;
                if(!layers.All(pair=>feet.Contains(pair.baseY/16)))throw new Exception("Orphaned tree depth");
                for(int i=0;i<256;i++)
                {
                    int count=0;
                    foreach(var (baseY,layer) in layers)
                        if(layer[i]!=0)
                        {
                            if(px[i]!=layer[i] || baseY!=(p.Y+m.TreeDepth[m.TreeDepth.Length==1?0:i])*16)
                                throw new Exception("Incorrect layer pixel");
                            count++;
                        }
                    if(count!=(px[i]!=0?1:0))throw new Exception("Duplicate or missing crown pixel");
                }
            }
        }
        log($"Grove stacked groups={stands} split tiles={mixedCells}");
        Check(stands>0 && mixedCells>0,"Each crown sorts at its own trunk, even on shared tiles");
        Check(Triforge.Modding.FieldTerrain.CrownLayers(new uint[256],[255],0,30,128).Single().baseY==128,"Invalid depth falls back to legacy base");
        d.Compare.IsChecked=true;Ready();d.Compare.IsChecked=false;Ready();
        Check(packed.SetEquals(roots()),"Compare preserves trunks");
        d.Locks["Vegetation"].IsChecked=true;d.WildSeed.Value=8021;Ready();
        Check(packed.SetEquals(roots()) && depths.All(k=>d.Output[k.Key].TreeDepth is {} a && Convert.ToBase64String(a)==k.Value),
            "Vegetation lock preserves young trees and depth");
        d.Locks["Vegetation"].IsChecked=false;
        d.Climate.SelectedIndex=3;d.CreateHills.IsChecked=false;
        d.Sliders["Lake size"].Value=12;d.Sliders["Rivers"].Value=0;
        d.Sliders["Tree density"].Value=96;d.Sliders["Saplings"].Value=28;
        d.Sliders["Underbrush"].Value=48;d.Sliders["Tree spacing"].Value=6;
        d.Sliders["Clustering"].Value=54;d.Sliders["Connections"].Value=0;
        Count("forest");
        Check(d.Output.Values.Any(m=>m.TreeDepth?.Length==256) && roots().Count>14,
            "Forest mixes overlapping crowns with giant trees");
        w.FinishGenerator(false);Wait();
        Check(before.Cast<int>().SequenceEqual(w.OpenTiles.Cast<int>()),"No preview edits");

        var action=w.ShapePaint();Wait();d=w.Shapes;d.Material.SelectedItem="Biome brush";d.Shape.SelectedIndex=1;
        d.Species.SelectedIndex=31;d.CanvasMap.TestPress(new(19,15),false);d.CanvasMap.TestDrag(new(21,17));d.CanvasMap.TestRelease(new(21,17));
        for(int f=0;f<12;f++)
        {
            d.GrovePicker.SelectedIndex=f+1;Ready();
            Check(d.ApplyButton.IsEnabled && roots().Count==1 && d.Output.Keys.All(p=>p.X>=19 && p.X<=21 && p.Y>=15 && p.Y<=17),
                "Brush respects patch "+f);
        }
        d.GrovePicker.SelectedIndex=3;Ready();Image("single");
        Check(roots().SetEquals([new(20,17)]),"Centred young cherry trunk");
        Click(d.ApplyButton);Pump(action);Wait();
        var saved=w.DecorModel.ToJson();
        Pump(w.UndoStep(true));Wait();Check(before.Cast<int>().SequenceEqual(w.OpenTiles.Cast<int>()),"Sapling undo");
        Pump(w.UndoStep(false));Wait();Check(saved==w.DecorModel.ToJson(),"Sapling redo");
        Check(w.Save(),"Save sapling");
        var reload=new MainWindow(new GameDataChoice("Test","",assets)){Width=1400,Height=860};
        reload.Show();Pump(reload.Ready);Pump(reload.Open(reload.OpenNode));Wait();
        Check(reload.DecorModel.ToJson()==saved && reload.OpenUpper.Cast<int>().SequenceEqual(w.OpenUpper.Cast<int>()),"Reopen sapling and collision");
        reload.Close();
        action=w.ShapePaint();Wait();d=w.Shapes;d.Material.SelectedItem="Wilderness";d.Climate.SelectedIndex=2;d.Scope.SelectedIndex=2;
        d.YoungTrees.Value=100;d.TreeSpacing.Value=0;Click(d.Improve);Ready();
        set=roots();
        Check(set.Count>0 && set.All(p=>!set.Contains(new(p.X+1,p.Y))),"Refine trees with young cherry setting");
        Image("refined");Snap(d,Path.Combine(folder,"settings.png"));d.Close();Pump(action);
        w.OpenGenerator();d=w.Shapes;d.Climate.SelectedIndex=1;d.CreateHills.IsChecked=false;
        foreach(string key in new[]{"Lake size","Rivers","Connections","Crystals","Rocks","Flowers","Vines","Underbrush","Bare ground","Tree spacing","Saplings"})
            d.Sliders[key].Value=0;
        d.Sliders["Tree density"].Value=100;
        Count("stand-test");
        var trunks=roots();
        var free=new HashSet<PixelPoint>();
        for(int j=0;j<30;j++)for(int i=0;i<30;i++)
            if(!trunks.Contains(new(i,j)) && (i!=20 || j!=17))free.Add(new(i,j));
        var walk=new Queue<PixelPoint>();walk.Enqueue(free.First());
        while(walk.TryDequeue(out var here))
        {
            if(!free.Remove(here))continue;
            walk.Enqueue(new(here.X-1,here.Y));walk.Enqueue(new(here.X+1,here.Y));
            walk.Enqueue(new(here.X,here.Y-1));walk.Enqueue(new(here.X,here.Y+1));
        }
        Check(free.Count==0,"All open floor connects around staggered trunks");
        var gaps=(from a in trunks from b in trunks
            where b.X==a.X+2 && Math.Abs(a.Y-b.Y) is >=1 and <=3 &&
                d.Output[a].Stamp==d.Output[b].Stamp
            let x=a.X+1 let y=(a.Y+b.Y)/2
            where x>=5 && x<25 && y>=6 && y<24 &&
                Enumerable.Range(-4,9).All(j=>!trunks.Contains(new(x,y+j))) &&
                (x!=20 || Math.Abs(y-17)>4)
            orderby Math.Abs(x-15)+Math.Abs(y-15)
            select (x,y,a,b)).ToList();
        Check(gaps.Count>0,"Clear walk through a staggered stand");
        log($"Grove opening {gaps[0].x} {gaps[0].y}, beside {gaps[0].a} and {gaps[0].b}");
        var sharedStands=d.Output.Where(k=>k.Value.Stamp!=null).GroupBy(k=>k.Value.Stamp)
            .Where(g=>g.Any(k=>k.Value.TreeDepth?.Length==256)).Select(g=>g.Select(k=>k.Key).ToArray()).ToList();
        Click(d.ApplyButton);Pump(w.GeneratorCommit);Wait();
        Check(w.Save(),"Save close-packed grove");
        var packedSave=w.DecorModel.ToJson();
        var forest=new MainWindow(new GameDataChoice("Test","",assets)){Width=1400,Height=860};
        forest.Show();Pump(forest.Ready);Pump(forest.Open(forest.OpenNode));Wait();
        Check(forest.DecorModel.ToJson()==packedSave && forest.OpenTiles.Cast<int>().SequenceEqual(w.OpenTiles.Cast<int>()) &&
            forest.OpenUpper.Cast<int>().SequenceEqual(w.OpenUpper.Cast<int>()),"Overlapping crowns and individual trunks survive reopening");
        forest.Close();
        Pump(w.UndoStep(true));Wait();Check(saved==w.DecorModel.ToJson(),"Undo grove keeps existing sapling");
        Pump(w.UndoStep(false));Wait();Check(packedSave==w.DecorModel.ToJson(),"Redo grove restores all shared edges");
        // Exercise the other consumer of tree stamps: a village can touch only
        // the edge of a canopy while clearing all its separately sorted pieces.
        var groundBefore=(int[,])w.OpenTiles.Clone();
        var topsBefore=(int[,])w.OpenUpper.Clone();
        action=w.ShapePaint("Structures");Wait();d=w.Shapes;Ready();
        d.HouseTool.SelectedIndex=4;d.Shape.SelectedIndex=1;
        d.CanvasMap.TestPress(new(0,0),false);d.CanvasMap.TestDrag(new(29,29));d.CanvasMap.TestRelease(new(29,29));Ready();
        var touched=sharedStands.Where(group=>group.Any(p=>d.Output.GetValueOrDefault(p)?.Design!=null)).ToList();
        Check(d.ApplyButton.IsEnabled && touched.Count>0,"Village intersects a staggered stand");
        Check(touched.All(group=>group.All(p=>d.Output.TryGetValue(p,out var m) && m.TreeDepth==null &&
            m.Terrain!="wild:tree" && d.Canopy.ContainsKey(p))),"Clear site removes entire overlapping stands and their depth");
        Click(d.ApplyButton);Pump(action);Wait();
        Pump(w.UndoStep(true));Wait();
        Check(packedSave==w.DecorModel.ToJson() && groundBefore.Cast<int>().SequenceEqual(w.OpenTiles.Cast<int>()) &&
            topsBefore.Cast<int>().SequenceEqual(w.OpenUpper.Cast<int>()),"Undo village restores original staggered grove on both layers");
    }
}
