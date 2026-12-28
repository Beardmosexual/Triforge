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
        int climate=plan.ClimateOf(n);
        map.Overlay=BiomeSkies.Region(climate,plan.Seed,n,plan.Dark);
        map.Music=(int)TravelSong(climate,plan.Dark,plan.Sites?.Settlements.ContainsKey(n)==true);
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

    internal sealed partial class Continent { internal int Outing; }

    internal async Task<int[]> MakeContinent(Continent plan,string title,bool moveStart,int density,Action<string> progress=null,
        WorldRequest[] requests=null,Continent night=null,WorldRequest[] darkRequests=null,bool twist=true,bool openBorders=true)
    {
        if(_worldBroken || _bookBroken || _open?.Kind!=MapKind.Field || UpperPainting)
            throw new InvalidOperationException("Open the lower layer of a project field with a readable world and event book.");
        var world=WorldBook.FromJson(WorldJson());
        var script=EventBook.FromJson(_book.ToJson());
        var decor=DecorBook.FromJson(_decor.ToJson());
        var journey=new ChapterRooms[plan.Sites?.Chapters.Count??0];
        bool interiors=plan.Sites?.Lots.Count>0 || journey.Length>0;
        if(interiors && _placesBroken)throw new InvalidOperationException("Restore the project's room data before generating an adventure.");
        var rooms=interiors?RoomBook.FromJson(RoomsJson()):null;
        if(journey.Length>0 && FreeRoomBanks(rooms,script).Count()<journey.Length)
            throw new InvalidOperationException("Choose fewer campaign dungeons. Each needs one free dungeon floor.");
        var combat=journey.Length==0?null:(_sprites??await GameSprites.Load(_data.DataPath));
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
                    .Select(n=>plan.Sites?.Portals?[n]??PortalPoint(plan,night,n)).ToArray();
                for(int g=0;g<gates.Length;g++)
                {
                    var p=gates[g];
                    for(int j=-1;j<=3;j++)for(int i=-1;i<=1;i++)land.Reserve.Add(new(p.X+i,p.Y+j));
                    land.Reserve.UnionWith(DiscoveryTrail(p,land.Hubs[g]));
                }
                await canvas.DrawContinent(land,density,t=>progress?.Invoke((land.Dark?"Dark World  ·  ":"")+t));
                for(int n=0;n<land.Hubs.Length;n++)
                    regions.Add(world.AddMap(land.Name(n),group.Id,land.Wide(n),land.Tall(n),look,52));
                foreach(var field in regions)field.Outing=plan.Outing;
                if(roadGroup==0)roadGroup=regions[0].Id;
                for(int n=0;n<regions.Count;n++)
                    regions[n].Region=new RegionAddress(regions[0].Id,n%land.Columns,n/land.Columns,openBorders,land.District[n],
                        Route:roadGroup,Stage:!plan.Regional && plan.Sites is {} s?Math.Min(s.Depth[n],s.Keys.Count):0);
                if(land.Regional)canvas.DrawPasses(land,plan.Sites);
                if(land.Sites!=null)
                    await PopulateWorld(land,regions,rooms,script,canvas,group.Id,progress);
                for(int i=0;i<journey.Length;i++)
                {
                    var chapter=plan.Sites.Chapters[i];
                    if(chapter.Dark!=land.Dark)continue;
                    progress?.Invoke($"Building {chapter.Side} World dungeon  ·  {chapter.Lot.Name}");
                    var slot=journey[i]=await BuildChapter(rooms,script,group.Id,land,regions[chapter.Lot.Region],
                        chapter,i,plan.Sites.Journey,combat,plan.Sites);
                    await canvas.DrawWorldLot(chapter.Lot,slot.Level.Id(slot.Level.Draft.Start),i+1,land.Dark);
                }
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
                int inset=plan.Sites?.ExitInset(from,to,face)??1;
                var cell=land.Local(from,land.Gate(link,forward,inset,k));
                // A reverse journey can reach an unsolved gap through another road.
                int landing=plan.Sites?.ReturnInset(to,from,((face-1)^1)+1)??3;
                var arrival=land.Local(to,land.Gate(link,!forward,landing,k));
                var ev=new ScriptEvent {Id=script.NewEventId(),Name="Road · "+regions[to].Name,
                    Map=EventBook.FieldKey(regions[from].Id),X=cell.X,Y=cell.Y};
                ev.Pages[0].Priority=EventPriority.Below;
                ev.Pages[0].Trigger=EventTrigger.Touch;
                ev.Pages[0].Commands.Add(new EventCommand("transfer",null,3,regions[to].Id,arrival.X,arrival.Y,face,1));
                script.Events.Add(ev);
                if(plan.Sites?.Lock(from,to) is {} tool)
                {
                    if(land.Regional)PlacePass(script,ev,land,link,forward,k,face,tool);
                    else WorldBarrier(ev,plan.Sites,tool,plan,face,k);
                }
            }
            return regions;
        }
        var regions=await Draw(plan,folder);
        var batches=new List<WorldBatch>{new(plan,regions,requests,folder.Id)};
        if(night!=null)
        {
            var twin=world.AddFolder(NewName(folder.Name+" · Dark World",world.Folders.Select(f=>f.Name)),0);
            var shadows=await Draw(night,twin);
            batches.Add(new(night,shadows,darkRequests,twin.Id,twist && (interiors || requests?.Any(r=>r.Interiors)==true)));
            for(int n=0;n<regions.Count;n++)
            {
                var pos=plan.Local(n,plan.Sites?.Portals?[n]??PortalPoint(plan,night,n));
                PairFields(script,decor,regions[n],shadows[n],pos,pos,1+((plan.Seed+n)&1));
            }
        }
        int home=regions[plan.Home].Id;
        if(journey.Length>0)LinkChapters(plan,script,journey,combat,home,batches);
        var spawn=plan.Local(plan.Home,plan.Hubs[plan.Home]);
        if(moveStart || world.Start==null)world.Start=new BookStart{Map=home,X=spawn.X,Y=spawn.Y};
        var results=await CommitGeneratedWorld(folder.Name,world,script,decor,sources,batches,progress,rooms);
        _treeOpen.Add("own:"+folder.Id);
        FieldsInTree();
        if(Find(Maps,MapKind.Field,home) is {} node){await Open(node);ShowInTree(node);}
        _state.Text=night==null?
            $"{folder.Name}  ·  {regions.Count} maps, {plan.Links.Count} two-way roads. "+results+"Ctrl+Z undoes the world.":
            $"{folder.Name}  ·  {regions.Count} map pairs. Push the lone statue or center stone, then step onto the warp tile. "+results+"Ctrl+Z undoes both worlds.";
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
        internal readonly ComboBox Outings=new(){HorizontalAlignment=HorizontalAlignment.Stretch,
            ItemsSource=new[]{"Classic  ·  No hunger","Adventure  ·  Light appetite","Survival  ·  Pack for the road","Hardcore  ·  Hunger costs hearts"},SelectedIndex=1};
        internal readonly Button Generate=new(){Content="Create world",Classes={"accent"}};
        internal readonly NumericUpDown Seed=new(){Minimum=1,Maximum=999999,Increment=1,FormatString="0",Value=Random.Shared.Next(1,999999)};
        internal readonly ComboBox Across=new(){ItemsSource=new[]{"2 wide","3 wide","4 wide","5 wide"},SelectedIndex=1,MinWidth=110};
        internal readonly ComboBox Down=new(){ItemsSource=new[]{"2 tall","3 tall","4 tall","5 tall"},SelectedIndex=1,MinWidth=110};
        internal readonly ComboBox Extent=new(){ItemsSource=new[]{"Classic  ·  32 × 32","Varied  ·  40–72 tiles","Vast  ·  56–88 tiles","Expansive  ·  128 × 128"},SelectedIndex=1,HorizontalAlignment=HorizontalAlignment.Stretch};
        internal readonly CheckBox Move=new(){Content="Start new games here"};
        internal readonly TextBox TitleBox=new(){Watermark="World name",MaxLength=54};
        internal readonly CheckBox Pair=new(){Content="Also create Dark World",IsChecked=true};
        internal readonly CheckBox WalkEdges=new(){Content="Open borders",IsChecked=true};
        internal readonly CheckBox Twist=new(){Content="Twist houses and dungeons",IsChecked=true};
        internal readonly CheckBox Adventure=new(){Content="Adventure route"};
        internal readonly CheckBox Campaign=new(){Content="World campaign"};
        internal readonly NumericUpDown ChapterCount=new(){Minimum=2,Maximum=12,Value=4,Increment=1,FormatString="0",Width=120};
        internal readonly NumericUpDown ChapterRoomsCount=new(){Minimum=5,Maximum=14,Value=8,Increment=1,FormatString="0",Width=120};
        internal readonly CheckBox ChapterTools=new(){Content="Tool puzzles and entrances",IsChecked=true};
        internal readonly CheckBox ChapterRewards=new(){Content="Guardian upgrades",IsChecked=true};
        internal readonly CheckBox Towns=new(){Content="Towns, shops & landmarks",IsChecked=true};
        internal readonly CheckBox Depths=new(){Content="Caves & dungeons",IsChecked=true};
        internal readonly CheckBox Puzzles=new(){Content="Enchanted road puzzles",IsChecked=true};
        internal readonly CheckBox Gear=new(){Content="Enchanted gear",IsChecked=true};
        internal readonly CheckBox Loot=new(){Content="Bonus treasure chests",IsChecked=true};
        internal readonly CheckBox Locks=new(){Content="Use tools on roads",IsChecked=false};
        internal readonly CheckBox Locals=new(){Content="House residents"};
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
            Move.IsChecked=w._project.Start==null;Move.IsEnabled=w._project.Start!=null;
            settings.Children.Add(Head("New world"));
            settings.Children.Add(TitleBox);
            settings.Children.Add(new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Children={Across,Down}});
            settings.Children.Add(Label("Region size"));
            settings.Children.Add(Extent);
            settings.Children.Add(WalkEdges);
            settings.Children.Add(Locks);
            ToolTip.SetTip(Extent,"Widths vary by column, heights by row. Matching roads and rivers meet at each border.");
            settings.Children.Add(Label("Seed"));
            Seed.Width=145;
            settings.Children.Add(new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Children={Seed,shuffle}});
            ToolTip.SetTip(WalkEdges,"Walk across adjoining dry land. If tool puzzles are enabled, solve the puzzle to enter a protected region. Turn off for road exits only.");
            settings.Children.Add(Pair);
            settings.Children.Add(Twist);
            ToolTip.SetTip(Twist,"Build altered counterparts of Light World homes, shops, caves and dungeons where space allows. Dark biome rates can add other sites.");
            ToolTip.SetTip(Pair,"On the Light side, push the statue or center stone in the clearing to uncover a warp. The return tile is open on the Dark side.");
            settings.Children.Add(Move);
            settings.Children.Add(Campaign);
            var routeHelp=Label("");
            var chapters=new StackPanel{Spacing=4,Margin=new Thickness(10,0,0,4),IsVisible=false,Children={
                new DockPanel{Children={Docked(ChapterCount,Dock.Right),Label("Dungeons")}},
                new DockPanel{Children={Docked(ChapterRoomsCount,Dock.Right),Label("Rooms each")}},
                ChapterTools,ChapterRewards,routeHelp}};
            settings.Children.Add(chapters);
            ToolTip.SetTip(ChapterTools,"Use the dungeon item to reach the gold key, break the boss shield and open the next entrance.");
            ToolTip.SetTip(ChapterRewards,"Gain health and compatible sword upgrades after guardian battles.");
            ToolTip.SetTip(Campaign,"Numbered dungeons across the maps. Defeat the last guardian to finish the game.");
            settings.Children.Add(Adventure);
            settings.Children.Add(Head("Expeditions"));
            settings.Children.Add(Outings);
            settings.Children.Add(Label("Change anytime in Trail. Hunger pauses for dialogue and bosses."));
            var storyPanel=new StackPanel{Spacing=4,Children={Head("World legends"),Legends,
                Label("Local tales, reading stones and optional hunts. Ask villagers about the realm.")}};
            settings.Children.Add(storyPanel);
            var features=new StackPanel{Spacing=0,Margin=new Thickness(12,0,0,0),IsVisible=false,
                Children={Loot,Gear,Puzzles,Towns,Locals,Depths}};
            ToolTip.SetTip(Puzzles,"Freeze water with Ice Arrows and solve other crossings. Required gear is placed before its first use. Aimed puzzle shots cost no magic.");
            ToolTip.SetTip(Gear,"Extra chests with weapons, spells and charms. Move right past the original items in the item menu. Each new game rolls new powers. Required gear has its own guaranteed chest.");
            ToolTip.SetTip(Locks,"Leave off for free travel. Turn on to protect one or two outer regions with a mountain pass or broken bridge. Classic uses road puzzles with Adventure route.");
            settings.Children.Add(features);
            ToolTip.SetTip(Adventure,"Plan settlements, treasure and a verified route through both worlds.");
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
                bool regional=Extent.SelectedIndex>0 && Locks.IsChecked==true;
                Locks.Content=Extent.SelectedIndex>0?"Require tools at mountain passes":"Tool roads with Adventure";
                ChapterTools.Content=regional?"Find tools in dungeons":"Earn tools for the next dungeon";
                ToolTip.SetTip(ChapterTools,regional?"Use each dungeon tool for the gold key and boss shield. Some also open mountain passes.":
                    "Use each dungeon tool for the gold key, the boss shield and the next entrance.");
                try
                {
                    Plan=maker.PlanContinent(Across.SelectedIndex+2,Down.SelectedIndex+2,(int)value,(int)_sea.Value,(int)_extra.Value,
                        scale:Extent.SelectedIndex,passes:regional,landscape:ReadLandscape());
                }
                catch(InvalidOperationException error){status.Text=error.Message;return;}
                Night=null;
                features.IsVisible=Adventure.IsChecked==true;
                chapters.IsVisible=Campaign.IsChecked==true;
                storyPanel.IsVisible=features.IsVisible || chapters.IsVisible;
                Plan.Outing=Outings.SelectedIndex;
                Plan.Legend=storyPanel.IsVisible?Legends.SelectedIndex:0;
                Puzzles.IsEnabled=Gear.IsChecked==true && Locks.IsChecked==true;
                Locals.IsEnabled=Towns.IsChecked==true;
                if(features.IsVisible || chapters.IsVisible || regional)
                {
                    if(Pair.IsChecked==true)Night=maker.PlanNight(Plan);
                    if(chapters.IsVisible)
                    {
                        int cap=Math.Min(12,Plan.Hubs.Length*(Night==null?1:2));
                        routeHelp.Text=(Night==null?"One per map. ":"Alternates Light and Dark. ")+
                            $"Up to {cap}. Each guardian opens the next gate. The last ends the game.";
                        ChapterCount.Maximum=cap;
                        if(ChapterCount.Value>cap){ChapterCount.Value=cap;return;}
                        if(ChapterCount.Value is not decimal count || count<2 || count%1!=0 ||
                            ChapterRoomsCount.Value is not decimal length || length<5 || length>14 || length%1!=0)
                        {status.Text="Enter whole numbers for dungeons and rooms.";return;}
                    }
                    try
                    {
                        var options=features.IsVisible?new WorldOptions(Towns.IsChecked==true,Depths.IsChecked==true,
                            Loot.IsChecked==true,Locks.IsChecked==true,Locals.IsChecked==true,Gear.IsChecked==true,Puzzles.IsChecked==true):new(false,false,false,regional,false);
                        Plan.Sites=new WorldSites(Plan,options with {Crossings=_crossings},Night,chapters.IsVisible?
                            new JourneyOptions((int)ChapterCount.Value.Value,(int)ChapterRoomsCount.Value.Value,ChapterRewards.IsChecked==true,ChapterTools.IsChecked==true):null);
                    }
                    catch(InvalidOperationException error){status.Text=error.Message;return;}
                }
                Generate.IsEnabled=true;
                ShowPlan();
            }
            void ShowPlan()
            {
                if(Busy || _adjusting || Plan==null || !Generate.IsEnabled)return;
                ShowNight.IsVisible=Pair.IsChecked==true;
                Twist.IsVisible=ShowNight.IsVisible;
                if(ShowNight.IsVisible)Night??=maker.PlanNight(Plan);else Night=null;
                ReportLandscape();
                var pic=Shown.Overview();
                PreviewPopulation(pic);
                UpdateCrossing();
                if(Plan.Sites!=null)AdventureMarkers(pic,Shown,Plan.Sites);
                if(Plan.Sites?.Chapters.Count>0)CampaignMarkers(pic,Shown,Plan.Sites);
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
                    "V  Village     C  Cave     D  Dungeon     E  Enemies     M  Miniboss\nClick a map to edit population for its biome. Crowded maps may skip sites to keep routes open.";
                status.Text=Requests==null?$"Central map  ·  {Shown.Name(Shown.Home)}":PlannedSummary();
                if((Adventure.IsChecked==true || Plan.Regional) && Plan.Sites is {} sites)
                {
                    if(Adventure.IsChecked==true)summary.Text+="\n"+sites.Summary;
                    legend.Text="Red · item gate    White · tool    Yellow · treasure    Mint · gear    Teal · shop\nOrange · building    Violet · cave    Rose · dungeon    Diamond · clearing";
                    if(Requests!=null)
                    {
                        legend.Text+="\nExtra sites    V  Village    C  Cave    D  Dungeon    E  Enemies    M  Miniboss";
                        status.Text="Extra sites   ·   "+PlannedSummary();
                    }
                    if(Plan.Regional)
                    {
                        if(Adventure.IsChecked!=true)legend.Text="Red · pass     White square · tool chest     Diamond · clearing     Gold · road";
                        string passes=string.Join("   ·   ",sites.Keys.Select(t=>t.Family>0?t.Barrier:t.Item==ItemId.Hookshot?"Broken bridge over lava":t.Item==ItemId.Hammer?"Boulder pass":t.Label+" · "+t.Barrier));
                        status.Text=Requests==null?passes:status.Text+"\n"+passes;
                        legend.Text=legend.Text.Replace("Red · item gate","Red · pass");
                    }
                    else if(sites.Keys.Count>0)
                    {
                        string route="Tool route  ·  "+string.Join("  →  ",sites.Keys.Select(t=>t.Label+" "+
                            (sites.RoadRewards.TryGetValue(t.Item,out int chapter)?$"D{chapter}":Plan.Name(sites.Chests.Single(c=>c.Tool==t).Region).Split(' ')[0])));
                        status.Text=Requests==null?route:status.Text+"\n"+route;
                    }
                }
                if(Plan.Sites is {Chapters.Count:>0} itinerary)
                {
                    summary.Text+="\nCampaign   ·   "+string.Join("  →  ",itinerary.Chapters.Select((c,i)=>$"{i+1} {c.Side} {c.Code(Plan)}"+(itinerary.EntryTool(i) is {} t?" ("+t.Label+")":"")));
                    if(Move.IsChecked!=true)legend.Text+="\nYour existing start stays in place. Link it to the new world to begin the campaign.";
                }
                if(WalkEdges.IsChecked==true)
                {
                    legend.Text=legend.Text.Replace("Follow roads to cross between maps. ","");
                    legend.Text+="\nWalk across shared dry land. "+(Plan.Regional?"Mountain passes still guard the frontier.":Adventure.IsChecked==true && Locks.IsChecked==true?
                        "Solve each new road puzzle to open its region.":"Water and cliffs still block travel.");
                }
            }
            map.PointerMoved+=(_,e)=>SkyTip(map,e.GetPosition(map));
            Outings.SelectionChanged+=(_,_)=>{if(Plan!=null)Plan.Outing=Outings.SelectedIndex;};
            Legends.SelectionChanged+=(_,_)=>Preview();
            Twist.IsCheckedChanged+=(_,_)=>ShowPlan();
            map.PointerPressed+=(_,e)=>SelectBiome(map,e.GetPosition(map));
            Pair.IsCheckedChanged+=(_,_)=>
            {
                // Only a joint site plan needs the daylight landmass rebuilt.
                if(Plan==null || Plan.Regional || Campaign.IsChecked==true || Adventure.IsChecked==true)Preview();
                else ShowPlan();
            };
            foreach(var option in new[]{Adventure,Towns,Depths,Loot,Gear,Puzzles,Locks,Locals,Campaign,ChapterTools,ChapterRewards})option.IsCheckedChanged+=(_,_)=>Preview();
            ChapterCount.ValueChanged+=(_,_)=>Preview();ChapterRoomsCount.ValueChanged+=(_,_)=>Preview();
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
                        Twist.IsChecked == true, WalkEdges.IsChecked == true);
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
