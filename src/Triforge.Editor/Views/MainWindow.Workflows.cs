using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Triforge.Editor.Engine;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    private readonly StackPanel _modesRow=new(){Orientation=Orientation.Horizontal,Spacing=5};
    private readonly Border _shelf=new(){Background=Ui.Island,IsVisible=false};
    private ScrollViewer _pinScroll;
    private readonly StackPanel _pinsRow=new(){Orientation=Orientation.Horizontal,Spacing=4};
    internal readonly ToggleButton StampMode=new(){Content="Stamp"}, PaintMode=new(){Content="Paint"}, GenerateMode=new(){Content="Generate"};
    internal readonly ToggleButton LibraryLayout=new(){Content="A · Tool library"}, CanvasLayout=new(){Content="B · Canvas first"};
    private readonly Button _inspectorToggle=new(){Content="Settings"};
    private readonly List<string> _favorites=["Dirt path","Lake","Cliff","Grove","Meadow","Biome brush","Hills & ramps","Bridges & tunnels","Structures"];
    private bool _canvasFirst, _collapsed;
    private Control _recipes;
    internal readonly Dictionary<string,Button> GeneratorButtons=new();
    private void FitGenerator(Window window)
    {
        if(Screens.ScreenFromWindow(this) is not {} screen)return;
        double width=screen.WorkingArea.Width/screen.Scaling-32;
        double height=screen.WorkingArea.Height/screen.Scaling-54;
        if(window.Width>width || window.Height>height)window.WindowState=WindowState.Maximized;
        window.WindowStartupLocation=WindowStartupLocation.CenterOwner;
    }
    private string LayoutFile=>Path.Combine(TerrainFolder,"gd-workspace.txt");
    private bool GeneratorsOpen=>_recipes!=null;
    private void StoreWorkspace()
    {
        if(SelfTesting)return;
        try
        {
            Directory.CreateDirectory(TerrainFolder);
            File.WriteAllLines(LayoutFile,new[]{_canvasFirst?"B":"A"}.Concat(_favorites));
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){ _state.Text=e.Message; }
    }

    private Control WorkflowBar()
    {
        if(!SelfTesting)
        {
            try
            {
                if(File.Exists(LayoutFile))
                {
                    var lines=File.ReadAllLines(LayoutFile);
                    _canvasFirst=lines.FirstOrDefault()=="B";
                    _favorites.Clear();
                    _favorites.AddRange(lines.Skip(1).Where(x=>x.Length>0).Distinct());
                }
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException){ _state.Text=e.Message; }
        }
        StampMode.Click+=(_,_)=>SwitchWorkspace(0);
        PaintMode.Click+=(_,_)=>SwitchWorkspace(1);
        GenerateMode.Click+=(_,_)=>SwitchWorkspace(2);
        LibraryLayout.Click+=(_,_)=>ChangeLayout(false);
        CanvasLayout.Click+=(_,_)=>ChangeLayout(true);
        _inspectorToggle.Click+=(_,_)=>{_collapsed=!_collapsed;ArrangeWorkspace();};
        ToolTip.SetTip(StampMode,"Use the tile palette and sample blocks from the map");
        ToolTip.SetTip(PaintMode,"Paint terrain directly on this map (T)");
        ToolTip.SetTip(GenerateMode,"Choose a generator and review its settings before creating anything");
        foreach(var b in new Button[]{StampMode,PaintMode,GenerateMode,_inspectorToggle}) _modesRow.Children.Add(b);
        var layouts=new StackPanel{Orientation=Orientation.Horizontal,Spacing=4,Children={LibraryLayout,CanvasLayout}};
        var bar=new DockPanel{Margin=new Thickness(10,4),Children={Docked(layouts,Dock.Right),_modesRow}};
        ArrangeWorkspace();
        return new Border{Background=Ui.Head,Child=bar};
    }

    private void ChangeLayout(bool canvas)
    {
        _canvasFirst=canvas;
        _collapsed=false;
        StoreWorkspace();
        ArrangeWorkspace();
    }

    private void SwitchWorkspace(int mode)
    {
        if(_painting || _picking || _committingPaint || Shapes is {Inline:false}){ArrangeWorkspace();return;}
        if(Shapes is {Inline:true} draft)
        {
            if(mode==1){ArrangeWorkspace();return;}
            if(draft.HasDraft)
            {
                _state.Text="Apply or cancel this draft first. You can switch layouts at any time.";
                ArrangeWorkspace();
                return;
            }
            LeavePaint();
        }
        HideGenerators();
        if(mode==1)
        {
            if(!CanPaint && !InRoomObjects || EventsOn || _after || _typesView || _mirrorView)
                _state.Text="Choose a visible tile layer to paint.";
            else StartPaint();
        }
        if(mode==2) ShowGenerators();
        ArrangeWorkspace();
    }

    private void ArrangeWorkspace()
    {
        bool paint=Shapes is {Inline:true};
        StampMode.IsChecked=!paint && !GeneratorsOpen;
        PaintMode.IsChecked=paint;
        GenerateMode.IsChecked=GeneratorsOpen;
        PaintMode.IsEnabled=GenerateMode.IsEnabled=TerrainTools;
        LibraryLayout.IsChecked=!_canvasFirst;
        CanvasLayout.IsChecked=_canvasFirst;
        _inspectorToggle.IsVisible=_canvasFirst && paint;
        _inspectorToggle.Content=_collapsed?"Show settings":"Hide settings";
        bool bottom=_canvasFirst && (paint||GeneratorsOpen);
        _paintHost.IsVisible=!bottom || paint && !_collapsed;
        DockPanel.SetDock(_paintHost,bottom?Dock.Right:Dock.Left);
        _shelf.Child=null;
        _shelf.IsVisible=bottom;
        if(paint)
        {
            Shapes.ArrangePalette(_canvasFirst);
            if(bottom)
            {
                _pinsRow.Children.Clear();
                foreach(string name in _favorites.Where(Shapes.HasMaterial))
                {
                    string style=name;
                    var chip=new ToggleButton{Content=Shapes.Chip(style),IsChecked=style==Shapes.Style};
                    chip.Click+=(_,_)=>{
                        if(Shapes is not {Inline:true} p)return;
                        p.Material.SelectedItem=style;
                        chip.IsChecked=true;
                        _map.Focus();
                    };
                    chip.Tag=style;
                    _pinsRow.Children.Add(chip);
                }
                var more=new Button{Content="+ Brushes"};
                more.Click+=(_,_)=>{_collapsed=false;ArrangeWorkspace();Shapes.Material.IsDropDownOpen=true;};
                _pinsRow.Children.Add(more);
                _shelf.Child=_pinScroll??=new ScrollViewer{Content=_pinsRow,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
                    VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,Margin=new Thickness(8,5)};
            }
        }
        if(GeneratorsOpen)
        {
            _paintHost.Children.Remove(_recipes);
            _recipes.Width=bottom?double.NaN:304;
            _recipes.MaxHeight=bottom?178:double.PositiveInfinity;
            if(bottom)_shelf.Child=_recipes;
            else _paintHost.Children.Add(_recipes);
        }
    }

    private void HideGenerators()
    {
        if(!GeneratorsOpen)return;
        _shelf.Child=null;
        _paintHost.Children.Remove(_recipes);
        GeneratorButtons.Clear();
        _recipes=null;
        _paintBar.Children.RemoveAt(1);
        _paintBar.Children[0].IsVisible=true;
        UpdateGhost();
        UpdateHint();
        _paintHost.Children[0].IsVisible=true;
        ArrangeWorkspace();
    }

    private void ShowGenerators()
    {
        if(!TerrainTools || _open==null || Shapes!=null)return;
        _paintHost.Children[0].IsVisible=false;
        _map.Ghost=null;
        _paintBar.Children[0].IsVisible=false;
        bool fieldReady=_open.Kind==MapKind.Field && CanTerrain && !_worldBroken && !EventsOn;
        var info=new TextBlock{Margin=new Thickness(14,10),TextWrapping=TextWrapping.Wrap,
            Text=fieldReady?"Choose a generator to preview changes.    Esc returns to Stamp.":
            "Terrain, world, village and encounters need an editable project field on the lower layer.    Esc returns to Stamp."};
        _paintBar.Children.Add(info);
        var panel=new WrapPanel{ItemSpacing=6,LineSpacing=6,Margin=new Thickness(8)};
        void Add(string name,(string,bool) icon,string detail,Func<Task> run,bool field=true)
        {
            var button=new Button{Width=256,Padding=new Thickness(12,8),HorizontalContentAlignment=HorizontalAlignment.Left,
                Content=new StackPanel{Spacing=3,Children={Ui.WithText(icon,name,18),
                    new TextBlock{Text=detail,FontSize=12,Opacity=.85,TextWrapping=TextWrapping.Wrap}}}};
            button.Click+=async (_,_)=>{
                if(field && (_open?.Kind!=MapKind.Field || !CanTerrain || _worldBroken || EventsOn))
                {
                    info.Text="Open an editable project field on the lower layer first.";
                    return;
                }
                if(!GeneratorCommit.IsCompleted || Shapes!=null || DungeonTool!=null || WorldDialog!=null)return;
                try
                {
                    panel.IsEnabled=false;
                    await run();
                }
                catch(Exception ex){info.Text=ex.Message;}
                finally
                {
                    panel.IsEnabled=true;
                    if(GeneratorsOpen && Shapes==null)button.Focus();
                }
            };
            button.IsEnabled=!field || fieldReady;
            panel.Children.Add(button);
            GeneratorButtons[name]=button;
        }
        Add("Terrain",Ui.Terrain,"Climate, seed and landscape layers",()=>{OpenGenerator();return Task.CompletedTask;});
        Add("World",Ui.Map,"Regions, roads and optional sites",OpenContinent);
        Add("Village",Ui.LayerUpper,"Streets, homes and linked interiors",()=>ShapePaint("Generate village"));
        Add("Encounters",Ui.LayerEvents,"Place ordinary enemies on clear ground",()=>ShapePaint("Populate enemies"));
        Add("Dungeon",Ui.Grid,"Floors, room roles and locks",()=>{StartDungeonSketch();return DungeonFinished;},false);
        Add("Cave",Ui.LayerLower,"Passages and a field entrance",()=>{StartCaveSketch();return DungeonFinished;},false);
        Add("Wilderness",Ui.Blend,"Open Paint to draw a landscape",()=>{StartPaint("Wilderness");return Task.CompletedTask;});
        _recipes=new ScrollViewer{Content=panel,Background=Ui.Island,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        ArrangeWorkspace();
        UpdateHint();
    }

    internal sealed partial class ShapeWindow
    {
        internal bool HasDraft=>_dragging || _mask.Count>0 || _hillDraft.Count>0 || _regionDraft.Count>0 || _plots.Count>0 || ApplyButton.IsEnabled;
        internal bool HasMaterial(string name)=>_styles.Contains(name);
        private readonly Dictionary<string,(string Path,string Label)> _symbols=new();
        private Grid _library;
        private Button _pin;
        private TextBox _filter;
        private StackPanel _categories;
        private string _category="Terrain";
        private static string GroupOf(string name)=>name switch {
            "Structures"=>"Build",
            "Meadow" or "Grove" or "Wilderness" or "Biome brush" or "Blend biomes" or "Bushes & rocks"=>"Nature",
            _=>"Terrain"
        };
        private void FilterLibrary()
        {
            string query=_filter.Text?.Trim()??"";
            int i=0;
            foreach(var (name,b) in _quick)
            {
                b.IsVisible=query.Length==0?GroupOf(name)==_category:name.Contains(query,StringComparison.OrdinalIgnoreCase);
                if(!b.IsVisible)continue;
                Grid.SetColumn(b,i%3);
                Grid.SetRow(b,i++/3);
            }
            foreach(var b in _categories.Children.OfType<ToggleButton>())b.IsChecked=query.Length==0 && b.Content as string==_category;
        }

        internal void ArrangePalette(bool canvas)
        {
            _library.IsVisible=_filter.IsVisible=_categories.IsVisible=!canvas;
            _pin.Content=_w._favorites.Contains(Style)?"★  Unpin brush":"☆  Pin brush";
            foreach(var button in _w._pinsRow.Children.OfType<ToggleButton>())
                button.IsChecked=button.Tag as string==Style;
        }

        private void LibraryControls(StackPanel tools,Grid quick)
        {
            _library=quick;
            _filter=new TextBox{Watermark="Find a brush…"};
            _filter.TextChanged+=(_,_)=>FilterLibrary();
            _categories=Row();
            foreach(string group in new[]{"Terrain","Nature","Build"})
            {
                var b=new ToggleButton{Content=group,Padding=new Thickness(9,5)};
                b.Click+=(_,_)=>{_category=group;_filter.Text="";FilterLibrary();};
                _categories.Children.Add(b);
            }
            _pin=ActionButton("Pin",()=>{
                if(!_w._favorites.Remove(Style))_w._favorites.Insert(0,Style);
                _w.StoreWorkspace();
                _w.ArrangeWorkspace();
            });
            Material.SelectionChanged+=(_,_)=>{_category=GroupOf(Style);FilterLibrary();ArrangePalette(_w._canvasFirst);};
            tools.Children.Insert(1,_categories);
            tools.Children.Insert(2,_filter);
            tools.Children.Insert(3,quick);
            tools.Children.Insert(5,_pin);
            FilterLibrary();
        }
    }
}
