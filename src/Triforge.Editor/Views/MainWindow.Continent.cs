using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Triforge.Api;
using Triforge.Editor.Controls;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    private void RestoreContinentSheets(Dictionary<int,string> sources)
    {
        foreach(var (id,source) in sources)
            if(source==null)_tilesetSources.Remove(id);
            else _tilesetSources[id]=source;
    }

    // Store a compact, independent brush sheet on each map. Subsequent
    // painting can extend just that sheet, even after saving and reopening.
    private string WriteRegion(Continent plan,int n,ShapeWindow canvas,BookMap map,WorldBook world,DecorBook decor,int setId)
    {
        int width=map.Width,height=map.Height;
        const int own=BookMap.OwnBase;
        var marks=new Dictionary<int,DecorBook.Mark>();
        var art=new List<uint[]>();
        var kinds=new List<int>();
        var references=new Dictionary<int,int>();
        int Tile(int id)
        {
            if(id<own)return id;
            if(references.TryGetValue(id,out var saved))return saved;
            while(world.UpperSolid?.Contains(own+art.Count)==true)
            {
                art.Add(new uint[256]);kinds.Add(0);
            }
            if(art.Count>=16384)throw new InvalidOperationException("Too many reserved tile numbers on this project.");
            int next=own+art.Count;
            art.Add(canvas.Extra[id-own]);
            kinds.Add(canvas._extraTypes.GetValueOrDefault(id-own));
            references[id]=next;
            return next;
        }
        var lower=new int[width*height];
        var upper=new int[width*height];
        foreach(var p in plan.Cells(n))
        {
            var q=plan.Local(n,p);
            int index=q.Y*width+q.X;
            var m=canvas.Output[p];
            var local=m with {Tile=Tile(m.Tile),Under=Tile(m.Under),Detail=Tile(m.Detail),Crown=Tile(m.Crown),
                HillBase=m.HillBase>0?Tile(m.HillBase-1)+1:0,Foot=m.Foot>0?m.Foot-plan.Origin(n).Y:m.Foot};
            lower[index]=local.Tile;
            upper[index]=local.Detail>=0?local.Detail:local.Crown;
            marks[q.Y<<16|q.X]=local;
        }
        map.SetTiles(lower);map.Upper=BookUpper.Encode(upper);
        decor.Depth[$"{FieldKey(map.Id)}/0/{width}/{height}"]=marks;
        int cols=Math.Min(32,art.Count),rows=(art.Count+cols-1)/cols;
        var pixels=new uint[cols*rows*256];
        var types=new int[cols*rows];
        for(int i=0;i<art.Count;i++)
        {
            types[i]=kinds[i];
            for(int y=0;y<16;y++)Array.Copy(art[i],y*16,pixels,(i/cols*16+y)*cols*16+i%cols*16,16);
        }
        string tmp=BlendTemp();
        Png.Write(tmp,pixels,cols*16,rows*16);
        map.Tileset=setId;
        world.Tilesets.Add(new BookTileset{Id=setId,Types=types,Name="Terrain blends · "+map.Name,
            Picture=$"{BookTileset.Folder}/blend-{map.Id}-{setId}.png"});
        return tmp;
    }

    internal static void ReservePortals(Continent land,PixelPoint[] gates)
    {
        for(int g=0;g<gates.Length;g++)
        {
            var p=gates[g];
            for(int j=-1;j<=3;j++)for(int i=-1;i<=1;i++)land.Reserve.Add(new(p.X+i,p.Y+j));
            land.Reserve.UnionWith(DiscoveryTrail(p,land.Hubs[g]));
        }
    }

    internal async Task<int[]> MakeContinent(Continent plan,string title,bool moveStart,int density,Action<string> progress=null,
        WorldRequest[] requests=null,Continent night=null,WorldRequest[] darkRequests=null,bool openBorders=true)
    {
        if(_worldBroken || _bookBroken || _open?.Kind!=MapKind.Field || UpperPainting)
            throw new InvalidOperationException("Open the lower layer of a project field with a readable world and event book.");
        var world=WorldBook.FromJson(WorldJson());
        var script=EventBook.FromJson(_book.ToJson());
        var decor=DecorBook.FromJson(_decor.ToJson());
        world.Tilesets??=new();
        var folder=world.AddFolder(NewName(string.IsNullOrWhiteSpace(title)?$"World {plan.Seed}":title.Trim(),world.Folders.Select(f=>f.Name)),0);
        var sources=new Dictionary<int,string>();
        int roadGroup=0;
        async Task<List<BookMap>> Draw(Continent land,BookFolder group)
        {
            var regions=new List<BookMap>();
            int look=land.Dark?NightLook:LookArea;
            var canvas=new ShapeWindow(this,studio:true,continent:land);
            try
            {
                var gates=night==null?Array.Empty<PixelPoint>():Enumerable.Range(0,plan.Hubs.Length)
                    .Select(n=>PortalPoint(plan,night,n)).ToArray();
                ReservePortals(land,gates);
                await canvas.DrawContinent(land,density,t=>progress?.Invoke((land.Dark?"Dark World  ·  ":"")+t));
                for(int n=0;n<land.Hubs.Length;n++)
                    regions.Add(world.AddMap(land.Name(n),group.Id,land.Wide(n),land.Tall(n),look,52));
                if(roadGroup==0)roadGroup=regions[0].Id;
                for(int n=0;n<regions.Count;n++)
                    regions[n].Region=new RegionAddress(regions[0].Id,n%land.Columns,n/land.Columns,openBorders,land.District[n],
                        Route:roadGroup,Stage:0);
                if(gates.Length!=0)await canvas.SetWarpTiles(gates);
                int setId=world.Tilesets.Select(t=>t.Id).DefaultIfEmpty().Max()+1;
                for(int n=0;n<land.Hubs.Length;n++)
                {
                    var map=regions[n];
                    sources[setId]=WriteRegion(land,n,canvas,map,world,decor,setId);
                    setId++;
                }
            }
            finally {canvas.CanvasMap.Bitmap?.Dispose();canvas.Close();}
            // Two lanes in each direction. Land several tiles beyond the return
            // trigger, so releasing the key or holding it never bounces the player.
            foreach(var link in land.Links)foreach(bool forward in new[]{true,false})for(int k=0;k<=1;k++)
            {
                int from=forward?link.A:link.B,to=forward?link.B:link.A;
                int face=link.East?(forward?4:3):(forward?2:1);
                int inset=1;
                var cell=land.Local(from,land.Gate(link,forward,inset,k));
                // A reverse journey can reach an unsolved gap through another road.
                int landing=3;
                var arrival=land.Local(to,land.Gate(link,!forward,landing,k));
                var ev=new ScriptEvent {Id=script.NewEventId(),Name="Road · "+regions[to].Name,
                    Map=EventBook.FieldKey(regions[from].Id),X=cell.X,Y=cell.Y};
                ev.Pages[0].Priority=EventPriority.Below;
                ev.Pages[0].Trigger=EventTrigger.Touch;
                ev.Pages[0].Commands.Add(new EventCommand("transfer",null,3,regions[to].Id,arrival.X,arrival.Y,face,1));
                script.Events.Add(ev);
            }
            return regions;
        }
        var regions=await Draw(plan,folder);
        var batches=new List<WorldBatch>{new(plan,regions,requests,folder.Id)};
        if(night!=null)
        {
            var twin=world.AddFolder(NewName(folder.Name+" · Dark World",world.Folders.Select(f=>f.Name)),0);
            var shadows=await Draw(night,twin);
            batches.Add(new(night,shadows,darkRequests,twin.Id));
            for(int n=0;n<regions.Count;n++)
            {
                var pos=plan.Local(n,PortalPoint(plan,night,n));
                PairFields(script,decor,regions[n],shadows[n],pos,pos);
            }
        }
        int home=regions[plan.Home].Id;
        var spawn=plan.Local(plan.Home,plan.Hubs[plan.Home]);
        if(moveStart)world.Start=new BookStart{Map=home,X=spawn.X,Y=spawn.Y};
        var results=await CommitGeneratedWorld(folder.Name,world,script,decor,sources,batches,progress);
        _treeOpen.Add("own:"+folder.Id);
        FieldsInTree();
        if(Find(Maps,MapKind.Field,home) is {} node){await Open(node);ShowInTree(node);}
        _state.Text=night==null?
            $"{folder.Name}  ·  {regions.Count} maps, {plan.Links.Count} two-way roads. "+results+"Ctrl+Z undoes the world.":
            $"{folder.Name}  ·  {regions.Count} map pairs. Step onto the whirlpool to travel. "+results+"Ctrl+Z undoes both worlds.";
        return regions.Select(m=>m.Id).ToArray();
    }

    internal ContinentWindow WorldDialog;
    internal async Task OpenContinent()
    {
        if(WorldDialog!=null || Shapes!=null || !TerrainTools || EventsOn || _painting || _picking || _openPicture==null)return;
        if(_after || _typesView || _mirrorView || _worldBroken || _bookBroken || UpperPainting || _open.Kind!=MapKind.Field)
        { _state.Text="Open a project field in the normal lower-layer view first.";return; }
        var dialog=WorldDialog=new ContinentWindow(this);
        try {FitGenerator(dialog);await dialog.ShowDialog(this);}
        finally {WorldDialog=null;}
    }

    internal sealed partial class ContinentWindow:Window
    {
        internal readonly Button Generate=new(){Content="Create world",Classes={"accent"}};
        internal readonly NumericUpDown Seed=new(){Minimum=1,Maximum=999999,Increment=1,FormatString="0",Value=Random.Shared.Next(1,999999)};
        internal readonly ComboBox Across=new(){ItemsSource=new[]{"2 wide","3 wide","4 wide","5 wide"},SelectedIndex=1,MinWidth=110};
        internal readonly ComboBox Down=new(){ItemsSource=new[]{"2 tall","3 tall","4 tall","5 tall"},SelectedIndex=1,MinWidth=110};
        internal readonly ComboBox Extent=new(){ItemsSource=new[]{"Classic  ·  32 × 32","Varied  ·  40–72 tiles","Vast  ·  56–88 tiles","Expansive  ·  128 × 128"},SelectedIndex=1,HorizontalAlignment=HorizontalAlignment.Stretch};
        internal readonly CheckBox Move=new(){Content="Start new games here"};
        internal readonly TextBox TitleBox=new(){Watermark="World name",MaxLength=54};
        internal readonly CheckBox Pair=new(){Content="Also create Dark World",IsChecked=false};
        internal readonly CheckBox WalkEdges=new(){Content="Open borders",IsChecked=false};
        internal readonly CheckBox ShowNight=new(){Content="Preview Dark World"};
        internal Continent Plan,Night;
        internal Continent Shown=>ShowNight.IsChecked==true && Night!=null?Night:Plan;
        internal bool Busy;
        internal Exception Failure;
        internal ContinentWindow(MainWindow w)
        {
            Title="GD Editor  ·  Generate world";Width=1200;Height=754;MinWidth=950;MinHeight=600;
            ShowInTaskbar=false;WindowStartupLocation=WindowStartupLocation.CenterOwner;
            var maker=new ShapeWindow(w,studio:true);
            var map=new Image{Stretch=Stretch.Uniform};
            RenderOptions.SetBitmapInterpolationMode(map,BitmapInterpolationMode.None);
            var summary=new TextBlock {TextWrapping=TextWrapping.Wrap};
            var status=new TextBlock {TextWrapping=TextWrapping.Wrap};
            var shuffle=new Button{Content="Shuffle"};
            var cancel=new Button{Content="Cancel",IsCancel=true};
            var settings=new StackPanel{Spacing=4,Margin=new Thickness(0,0,8,0)};
            TextBlock Label(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap,FontSize=13};
            TextBlock Head(string text)=>new(){Text=text,Classes={"title"},FontSize=16};
            settings.Children.Add(Head("New world"));
            settings.Children.Add(TitleBox);
            settings.Children.Add(new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Children={Across,Down}});
            settings.Children.Add(Label("Region size"));
            settings.Children.Add(Extent);
            settings.Children.Add(WalkEdges);
            ToolTip.SetTip(Extent,"Widths vary by column, heights by row. Matching roads and rivers meet at each border.");
            settings.Children.Add(Label("Seed"));
            Seed.Width=145;
            settings.Children.Add(new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Children={Seed,shuffle}});
            ToolTip.SetTip(WalkEdges,"Walk across adjoining dry land. Turn off for road exits only.");
            settings.Children.Add(Pair);
            settings.Children.Add(Move);
            settings.Children.Add(Label("Existing maps stay in place. Undo removes the whole world in one step."));
            var right=new Grid{RowDefinitions=new RowDefinitions("Auto,*,Auto,Auto"),RowSpacing=12};
            right.Children.Add(new DockPanel{Children={Docked(ShowNight,Dock.Right),Head("World preview")}});
            Grid.SetRow(map,1);right.Children.Add(map);
            Grid.SetRow(summary,2);right.Children.Add(summary);
            var legend=Label("Pink diamond · central clearing     White · other clearings     Gold · roads\nFollow roads to cross between maps. Scenery is placed when you create the world.");
            Grid.SetRow(legend,3);right.Children.Add(legend);
            var grid=new Grid{ColumnDefinitions=new ColumnDefinitions("258,*,248"),RowDefinitions=new RowDefinitions("*,Auto"),ColumnSpacing=20,RowSpacing=14,Margin=new Thickness(20)};
            var left=WorldPages(settings,Preview);
            grid.Children.Add(left);Grid.SetColumn(right,1);grid.Children.Add(right);
            var options=PopulationOptions(ShowPlan,Preview);
            Grid.SetColumn(options,2);grid.Children.Add(options);
            var buttons=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Children={cancel,Generate}};
            Grid.SetRow(buttons,1);grid.Children.Add(buttons);
            Grid.SetColumn(status,1);Grid.SetColumnSpan(status,2);Grid.SetRow(status,1);grid.Children.Add(status);
            Content=grid;
            void Preview()
            {
                if(Busy || _adjusting)return;
                _geographyTimer.Stop();
                Generate.IsEnabled=false;
                if(Seed.Value is not decimal value || value<1 || value>999999 || Across.SelectedIndex<0 || Down.SelectedIndex<0)return;
                try
                {
                    Plan=maker.PlanContinent(Across.SelectedIndex+2,Down.SelectedIndex+2,(int)value,(int)_sea.Value,(int)_extra.Value,
                        scale:Extent.SelectedIndex,passes:false,landscape:ReadLandscape());
                }
                catch(InvalidOperationException error){status.Text=error.Message;return;}
                Night=null;
                Generate.IsEnabled=true;
                ShowPlan();
            }
            void ShowPlan()
            {
                if(Busy || _adjusting || Plan==null || !Generate.IsEnabled)return;
                ShowNight.IsVisible=Pair.IsChecked==true;
                if(ShowNight.IsVisible)Night??=maker.PlanNight(Plan);else Night=null;
                ReportLandscape();
                var pic=Shown.Overview();
                PreviewPopulation(pic);
                var old=map.Source as WriteableBitmap;
                map.Source=Bitmaps.From(pic);old?.Dispose();
                summary.Text=Night==null?$"{Plan.Hubs.Length} maps of 32 × 32 tiles  ·  {Plan.Links.Count} two-way roads":
                    $"{Plan.Hubs.Length*2} maps  ·  {Plan.Hubs.Length} portal pairs  ·  {Plan.Links.Count} light and {Night.Links.Count} dark roads";
                if(Plan.Scale>0)
                {
                    int open=Plan.District.Count(z=>z==0),total=Plan.Hubs.Length;
                    summary.Text=$"{Plan.Width} × {Plan.Height} tiles   ·   {open} of {total} regions open from the start"+
                        (Night!=null?$"   ·   {total} pairs":"");
                }
                legend.Text=Requests==null?"Pink diamond · central clearing     White · other clearings     Gold · roads\nFollow roads to cross between maps. Scenery is placed when you create the world.":
                    "V  Village     C  Cave     D  Dungeon     E  Enemies\nClick a map to edit population for its biome. Crowded maps may skip sites to keep routes open.";
                status.Text=Requests==null?$"Central map  ·  {Shown.Name(Shown.Home)}":PlannedSummary();
                if(WalkEdges.IsChecked==true)
                {
                    legend.Text=legend.Text.Replace("Follow roads to cross between maps. ","");
                    legend.Text+="Walk across shared dry land. Water and cliffs still block travel.";
                }
            }
            map.PointerMoved+=(_,e)=>SkyTip(map,e.GetPosition(map));
            map.PointerPressed+=(_,e)=>SelectBiome(map,e.GetPosition(map));
            Pair.IsCheckedChanged+=(_,_)=>
            {
                ShowPlan();
            };
            Move.IsCheckedChanged+=(_,_)=>ShowPlan();
            WalkEdges.IsCheckedChanged+=(_,_)=>ShowPlan();
            ShowNight.IsCheckedChanged+=(_,_)=>ShowPlan();
            shuffle.Click+=(_,_)=>Seed.Value=Random.Shared.Next(1,999999);
            Extent.SelectionChanged+=(_,_)=>Preview();
            Across.SelectionChanged+=(_,_)=>Preview();Down.SelectionChanged+=(_,_)=>Preview();
            Seed.ValueChanged+=(_,_)=>Preview();
            cancel.Click+=(_,_)=>Close();
            Closing+=(_,e)=>{if(Busy)e.Cancel=true;};
            Closed+=(_,_)=>{(map.Source as WriteableBitmap)?.Dispose();maker.CanvasMap.Bitmap?.Dispose();maker.Close();};
            Generate.Click+=async (_,_)=>{
                if(Busy || !Generate.IsEnabled)return;
                Busy=true;Failure=null;Generate.IsEnabled=cancel.IsEnabled=left.IsEnabled=options.IsEnabled=ShowNight.IsEnabled=false;
                try
                {
                    await w.MakeContinent(Plan, TitleBox.Text, Move.IsChecked == true, (int)_scenery.Value, t=>status.Text=t,
                        RequestsFor(Plan), Night, Night == null ? null : RequestsFor(Night),
                        WalkEdges.IsChecked == true);
                    Busy=false;Close();
                }
                catch(Exception e)
                {
                    Busy=false;Generate.IsEnabled=cancel.IsEnabled=left.IsEnabled=options.IsEnabled=ShowNight.IsEnabled=true;
                    status.Text=e.Message;
                    Failure=e;
                }
            };
            Preview();
        }
    }
}
