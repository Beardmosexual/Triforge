using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal bool VanillaOnly => _project?.VanillaTilesOnly == true;
    private bool NativeAuthoringTile(int tile) => tile == -1 || tile >= 0 && BookMap.GameTile(tile) < _tiles.GameCount;
    private bool AllowedBrush(int[,] brush) => !VanillaOnly || brush.Cast<int>().All(NativeAuthoringTile);

    internal void SetAuthoringStyle(bool vanilla)
    {
        if (vanilla == VanillaOnly || _painting || PaintingOnMap || Shapes != null || _clipboardBusy) return;
        var step = Begin("Authoring style: " + (vanilla ? "Vanilla tiles only" : "Expanded"), new[] { "world" });
        _project.VanillaTilesOnly = vanilla;
        End(step);
        if (!AllowedBrush(_brush)) SetBrush(new[,] { { AreaGround(LookArea) } });
        if (vanilla && _tool == PaintTool.Surface) SetTool(PaintTool.Pencil);
        _recent.Clear();
        BuildPalette();
        _state.Text = (vanilla ? "Vanilla tiles only: new edits use native tiles. Corners may show seams. " : "Expanded painting enabled. ") +
            "Existing artwork retained; no map tiles converted. Ctrl+Z undoes the setting.";
    }

    private Control AuthoringStyleControl()
    {
        var mode = Combo(new[] { "Expanded (default)", "Vanilla tiles only" }, VanillaOnly ? 1 : 0);
        mode.Name = "AuthoringStyle";
        mode.SelectionChanged += (_, _) => { if (mode.SelectedIndex >= 0) SetAuthoringStyle(mode.SelectedIndex == 1); };
        var panel = new StackPanel { Spacing = 4, Margin = new Thickness(4, 2, 4, 6) };
        panel.Children.Add(Head("Tile style")); panel.Children.Add(mode);
        var neighbors = new CheckBox { Content = "Show neighboring edges · N", IsChecked = _showBeside };
        neighbors.IsCheckedChanged += (_, _) => SetBesideView(neighbors.IsChecked == true);
        panel.Children.Add(neighbors);
        var library = new Button { Content = "All-game tile library…", HorizontalAlignment = HorizontalAlignment.Stretch };
        library.Click += (_, _) => _ = OpenTileLibrary(); panel.Children.Add(library);
        panel.Children.Add(Muted(VanillaOnly ? "Retain existing expanded tiles. New edits use native tiles; corner seams are possible." :
            "Original blends, biomes, Paint Shapes and Paint with tools."));
        if (VanillaOnly)
        {
            var generate = new Button { Content = "Preview native field…", HorizontalAlignment = HorizontalAlignment.Stretch };
            generate.Click += (_, _) => StartNativeField(); panel.Children.Add(generate);
        }
        return panel;
    }

    private void StartNativeField()
    {
        if (!OpenPaints || UpperPainting || Shapes != null) return;
        StartPaint("Native field");
        Shapes?.PreviewNativeField();
    }

    internal sealed partial class ShapeWindow
    {
        internal void PreviewNativeField()
        {
            Material.SelectedItem = "Native field";
            _instant.IsChecked = false;
            _mask = (from y in Enumerable.Range(0, _height) from x in Enumerable.Range(0, _width) select new PixelPoint(x, y)).ToHashSet();
            Refresh();
        }

        internal readonly ComboBox NativeLandscape=Options("Mixed countryside","Mountain country","Coast and lakes","Wetland","Settlement");
        internal readonly CheckBox NativeWater=new(){Content="Lake and coast",IsChecked=true};
        internal readonly CheckBox NativeCliffs=new(){Content="Cliffs",IsChecked=true};
        internal readonly CheckBox NativePaths=new(){Content="Paths",IsChecked=true};
        internal readonly CheckBox NativeVegetation=new(){Content="Vegetation",IsChecked=true};
        internal readonly CheckBox NativeBuildings=new(){Content="Native building stamps"};
        private readonly TextBlock _nativeInfo=Muted("");
        private StackPanel _nativeControls;
        private bool _nativeChanging;
        private readonly Dictionary<(ushort,ushort,ushort,ushort),int> _nativeCorners=new();
        private readonly HashSet<(ushort,ushort,ushort,ushort)> _nativeApproximate=new();
        private bool _nativeApproxUsed;
        private int[] _nativeLocalIds;
        private bool NativeWaterAvailable=>_w.LakeAvailable && _water.Contains(717);

        private Control NativeFieldControls()
        {
            NativeLandscape.SelectedIndex=0;
            _nativeControls=new StackPanel{Spacing=4,Children={Head("Native landscape"),NativeLandscape,
                Row(NativeWater,NativeCliffs),Row(NativePaths,NativeVegetation),NativeBuildings,
                Muted("Uses the map's native graphics and whole tiles. Wetlands use the current map's look. Buildings are visual stamps, not linked interiors."),_nativeInfo}};
            NativeLandscape.SelectionChanged+=(_,_)=>{
                _nativeChanging=true;
                NativeWater.IsChecked=NativeLandscape.SelectedIndex is not (1 or 4);
                NativeCliffs.IsChecked=NativeLandscape.SelectedIndex is 0 or 1;
                NativePaths.IsChecked=NativeLandscape.SelectedIndex is not (2 or 3);
                NativeVegetation.IsChecked=true;NativeBuildings.IsChecked=NativeLandscape.SelectedIndex==4;
                _nativeChanging=false;if(ApplyButton!=null && Style=="Native field")Refresh();
            };
            foreach(var box in new[]{NativeWater,NativeCliffs,NativePaths,NativeVegetation,NativeBuildings})
                box.IsCheckedChanged+=(_,_)=>{if(!_nativeChanging && ApplyButton!=null && Style=="Native field")Refresh();};
            return _nativeControls;
        }
        private void NativeFieldSettings()
        {
            if(_nativeControls==null)return;
            _nativeControls.IsVisible=Style=="Native field" && _w.VanillaOnly;
            NativeWater.IsEnabled=NativeWaterAvailable;
        }
        private void PlanNativeField()
        {
            var reserved = _w._events.Select(e => new PixelPoint(e.X, e.Y)).ToHashSet();
            if(_w._project.Start is {Room:null} start && start.Map==_w._open.Id)reserved.Add(new(start.X,start.Y));
            var old=SourceMarks??new();var top=SourceTop;
            bool Keep(PixelPoint p) => reserved.Contains(p) || top[p.Y,p.X]>=0 || !_w.NativeAuthoringTile(SourceMap[p.Y,p.X]) ||
                old.ContainsKey(p.X|(p.Y<<16)) && _protect.IsChecked==true || _protect.IsChecked == true && !_ground.Contains(SourceMap[p.Y,p.X]);
            var free=_mask.Where(p=>!Keep(p)).ToHashSet();
            var floor = _local.Where(_w.NativeAuthoringTile).Prepend(_base).Where(_w.NativeAuthoringTile).Distinct().ToArray();
            foreach (var p in free)Output[p] = new(floor[Noise(p.X, p.Y) % floor.Length], 0);
            var warnings=new List<string>();_nativeApproxUsed=false;
            void Layer(string tag,HashSet<PixelPoint> shape)
            {
                if(shape.Count==0)return;
                // Keep existing features out of the generator's new footprint and leave each pass transactional.
                var before=new Dictionary<PixelPoint,DecorBook.Mark>(Output);
                try{PlanTerrain(nativeTag:tag,nativeMask:shape);free.ExceptWith(shape);}
                catch(InvalidOperationException){Output.Clear();foreach(var (k,m) in before)Output[k]=m;warnings.Add(tag[5..]+": no matching native corner in this layout");}
            }
            int profile=NativeLandscape.SelectedIndex;
            double scale=Math.Max(3,Math.Min(_width,_height)/4.0);
            if(NativeWater.IsChecked==true && NativeWaterAvailable)
            {
                var water=Patches(free,profile is 2 or 3?.34:.20,582,scale,.12,7,cleanupOverride:40);
                if(profile==2)
                {
                    int depth=Math.Max(2,_width/5);
                    water.UnionWith(free.Where(p=>p.X<=depth+(int)(2*Math.Sin(p.Y*.35+_seed))));
                }
                Layer("auto:lake",water);
            }
            else if(NativeWater.IsChecked==true)warnings.Add("water: select a look with native water graphics");
            if(NativeCliffs.IsChecked==true)
            {
                var cliffs=Patches(free,profile==1?.46:.23,15,scale*1.1,.16,7,cleanupOverride:35);
                Layer("auto:cliff",cliffs);
            }
            if(NativePaths.IsChecked==true)
            {
                int mid=_height/2;
                var paths=free.Where(p=>Math.Abs(p.Y-mid-(int)(2*Math.Sin(p.X*.25+_seed)))<=1).ToHashSet();
                Layer("auto:path",paths);
            }
            var occupied = new HashSet<PixelPoint>();
            void Scatter(List<int[,]> stamps,int probability,string tag,int salt,bool forceOne=false)
            {
                if(stamps.Count==0)return;int placed=0;
                foreach(var p in free.OrderBy(p=>Noise(p.X,p.Y,salt)))
                {
                    if((!forceOne || placed>0) && Noise(p.X,p.Y,salt+1)>=probability)continue;
                    var stamp=stamps[Noise(p.X,p.Y,salt+2)%stamps.Count];
                    var cells=(from y in Enumerable.Range(0,stamp.GetLength(0)) from x in Enumerable.Range(0,stamp.GetLength(1)) select new PixelPoint(p.X+x,p.Y+y)).ToArray();
                    if(cells.Any(q=>!free.Contains(q)||occupied.Contains(q)))continue;
                    placed++;string key=$"native:{salt}:{_seed}:{p.X}:{p.Y}";
                    foreach(var q in cells)
                    {
                        occupied.Add(q);int tile=stamp[q.Y-p.Y,q.X-p.X];if(tile<0)continue;
                        Output[q]=new(tile,p.Y+stamp.GetLength(0),tag,key,Under:Output[q].Tile);
                    }
                }
            }
            if(NativeBuildings.IsChecked==true)
            {
                var houses=_objects.Where(k=>k.Key.StartsWith("Buildings & doors")).Select(k=>k.Value).Where(_w.AllowedBrush).Where(a=>a.Length>=9).ToList();
                if(houses.Count==0)warnings.Add("buildings: no whole native building available in this look");
                Scatter(houses,Math.Min(240,(int)_density.Value*4),"native:building",211,true);
            }
            if(NativeVegetation.IsChecked==true)Scatter(_trees.Concat(_shrubs).Where(_w.AllowedBrush).ToList(),(int)_density.Value*14,"native:vegetation",93);
            if(_nativeApproxUsed)warnings.Add("Some missing corners use the closest whole native tile; check collision at seams.");
            _nativeInfo.Text=warnings.Count==0?"Native terrain and object recipes only; no expanded graphics generated.":string.Join("; ",warnings);
        }

        private static int NativeCollisionClass(int type)=>type switch
        {
            0 or 4 or 5 or 6 or 7 or 0x40 or 0x48 or 0x4a => 0,
            0x08 or 0x09 => 1,
            0x01 or 0x02 or 0x03 or 0x26 or 0x27 or 0x43 or >=0x10 and <=0x13 => 2,
            >=0x18 and <=0x1b or >=0x28 and <=0x2f=>3,
            _=>100+type // never introduce unrelated special behaviors
        };
        private int NativeCorner(ushort[] words)
        {
            // Prefer exact behavior in every quadrant, then whole native pieces with matching
            // water/ledge/wall families. Never allocate an invented tile for a missing corner.
            var model=_w._tiles;var key=(words[0],words[1],words[2],words[3]);
            if(_nativeCorners.TryGetValue(key,out var known)){_nativeApproxUsed|=_nativeApproximate.Contains(key);return known;}
            var wanted=words.Select(w=>model.TypeOf(w)).ToArray();var families=wanted.Select(NativeCollisionClass).ToArray();
            // Only tiles the actual source look uses. This is crucial: a native ID may depict a
            // different object in another graphics bank even when its collision type matches.
            _nativeLocalIds??=_w._openPicture.PaletteIds.Where(t=>t>=0 && t<model.GameCount).Distinct().ToArray();
            int best=-1,score=int.MinValue;bool approximate=false;
            foreach(int t in _nativeLocalIds)
            {
                int matches=0,graphics=0,types=0,behavior=0,common=0;
                int[] actual=Enumerable.Range(0,4).Select(q=>model.TypeOf(model.Square(t,q))).ToArray();
                var classes=actual.Select(NativeCollisionClass).ToArray();
                if(classes.Any(c=>!families.Contains(c) && !(c is 2 or 3 && families.Any(f=>f is 2 or 3))))continue;
                // Preserve water, wall and ledge counts where the reference has them. A missed
                // native shape may round off a corner, never replace a whole lake with grass.
                if(families.Contains(1) && !classes.Contains(1))continue;
                if(families.Any(c=>c is 2 or 3) && !classes.Any(c=>c is 2 or 3))continue;
                if(families.Where(c=>c>=100).Distinct().Any(c=>!classes.Contains(c)))continue;
                for(int q=0;q<4;q++)
                {
                    ushort sq=model.Square(t,q);
                    if(sq==words[q])matches++;else if((sq&511)==(words[q]&511))graphics++;
                    if(actual[q]==wanted[q])types++;if(classes[q]==families[q])behavior++;
                }
                foreach(int c in families.Distinct())common+=Math.Min(classes.Count(v=>v==c),families.Count(v=>v==c));
                // Every exact behavior vector wins over all approximations. Whole native art
                // and in-map palette availability break ties inside each family.
                int rank=matches*4096+graphics*1024+behavior*128+common*32+types*8+(types==4?16:0);
                if(rank>score){best=t;score=rank;approximate=types!=4;}
                if(types==4&&matches==4&&Has(t))break;
            }
            if(best<0)throw new InvalidOperationException("No compatible native tile fits this corner. Adjust the shape or use Expanded.");
            if(approximate){_nativeApproxUsed=true;_nativeApproximate.Add(key);}
            return _nativeCorners[key]=best;
        }

    }
}
