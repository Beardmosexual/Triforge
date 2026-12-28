using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Triforge.Api;
using Triforge.Editor.Controls;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;
public sealed partial class MainWindow
{
    private async Task CommitPopulation(ShapeWindow w)
    {
        var step=Begin("Populate enemies",new[]{"book"},_open,session:false);
        _book.Events.RemoveAll(e=>e.Map==OpenMapKey && w.ReplaceIds.Contains(e.Id));
        foreach(var e in w.Population)
        {
            e.Id=_book.NewEventId();
            _book.Events.Add(e);
        }
        End(step);
        await LoadEvents(_open);
        _state.Text=$"Placed {w.Population.Count} enemies  ·  {w.ReplaceIds.Count} replaced  ·  one undo step";
    }

    internal sealed partial class ShapeWindow
    {
        internal readonly List<ScriptEvent> Population=new();
        internal readonly HashSet<int> ReplaceIds=new();
        internal ComboBox SpeciesChoice,SpawnMode,PowerMode,HabitatChoice;
        internal ComboBox TraitMode,TraitHunt,TraitArm,TraitCurse,TraitWard,TraitBuild,TraitHue;
        internal CheckBox AllowWards;
        internal Slider TraitRate;
        internal Slider EnemyCount,EnemySpacing,VisitChance,RespawnTime,EnhancedRate,BossCount;
        internal CheckBox AvoidRoads,ReplaceSpawns;
        internal PixelRect? EncounterArea;
        internal readonly Dictionary<PixelPoint,ScriptEvent> EnemyPins=new();
        private readonly HashSet<PixelPoint> _veto=new();
        private bool _removeOnly;
        private TextBlock _populationStatus,_hoverSite,_areaLabel;
        private Button _restoreRoll;
        private static readonly string[] Grades=["Normal","Hardy","Swift","Hypercharged","Miniboss"];
        private static readonly string[] Habitats=["Open grass","Woodland","Wetlands","Rocky heights","Dry ground","Shadow woods","Crystal fen","Roadside"];
        private static readonly SpriteId[][] Residents=[
            [SpriteId.Octorok,SpriteId.OctorokFourWay,SpriteId.Snapdragon,SpriteId.Buzzblob],
            [SpriteId.Raven,SpriteId.Moblin,SpriteId.Snapdragon,SpriteId.Buzzblob,SpriteId.Pikit],
            [SpriteId.Crab,SpriteId.Tektite,SpriteId.Octorok],
            [SpriteId.Tektite,SpriteId.Vulture,SpriteId.MiniMoldorm,SpriteId.Lynel],
            [SpriteId.Vulture,SpriteId.Leever,SpriteId.Geldman,SpriteId.MiniMoldorm],
            [SpriteId.Poe,SpriteId.Moblin,SpriteId.Hinox,SpriteId.Gibdo,SpriteId.Stalfos],
            [SpriteId.BlueBari,SpriteId.RedBari,SpriteId.Blob,SpriteId.Poe],
            [SpriteId.GreenSwordSoldier,SpriteId.BlueSwordSoldier,SpriteId.GreenSpearSoldier,SpriteId.Moblin]];
        // Automatic placement uses the local families above. The explicit
        // picker also allows the game's other enemy types, never NPCs or projectiles.
        internal static readonly SpriteId[] FieldRoster=Enum.GetValues<EnemyId>().Select(t=>(SpriteId)(int)t)
            .Distinct().OrderBy(x=>x.ToString(),StringComparer.Ordinal).ToArray();
        private static string SpeciesName(SpriteId id)=>System.Text.RegularExpressions.Regex.Replace(id.ToString(),@"(?<=[a-z])(?=[A-Z])"," ");

        private void PopulationWindow()
        {
            Title="GD Editor  ·  Populate enemies";Width=1120;Height=822;
            CanvasMap.Scale=Math.Min(3,Math.Min(705.0/_original.Width,581.0/_original.Height));
            if(_w._upperPic is {} upper && upper.Width==_original.Width && upper.Height==_original.Height)
                CanvasMap.Upper=Bitmaps.From(upper);
            _known=new();
            if(_w._decor.Depth.TryGetValue(_w.DepthKey,out var saved))
                foreach(var (key,m) in saved)
                {
                    var p=new PixelPoint(key&65535,key>>16);
                    if(InField(p) && SourceMap[p.Y,p.X]==m.Tile)_known[p]=m;
                }
            var controls=new StackPanel{Spacing=4,Margin=new Thickness(0,0,14,0)};
            void Add(params Control[] items){foreach(var c in items)controls.Children.Add(c);}
            ComboBox Choice(string title,params string[] values)
            {
                var box=Options(values);Add(Head(title),box);box.SelectionChanged+=(_,_)=>Replan();return box;
            }
            Slider DialControl(string title,int value,int min,int max,string unit="")
            {
                var label=Head("");
                var dial=new Slider{Minimum=min,Maximum=max,TickFrequency=1,IsSnapToTickEnabled=true,Value=value,Height=27};
                void Caption()=>label.Text=$"{title}  ·  {(int)dial.Value}{unit}";
                Caption();Add(label,dial);dial.ValueChanged+=(_,_)=>{Caption();Replan();};return dial;
            }
            CheckBox Toggle(string name,bool start)
            {
                var box=new CheckBox{Content=name,IsChecked=start};Add(box);box.IsCheckedChanged+=(_,_)=>Replan();return box;
            }
            _areaLabel=Muted("");_populationStatus=Muted("");_hoverSite=Muted("Hover a marker to inspect its powers. Colored skulls show variants.");
            _hoverSite.TextWrapping=Avalonia.Media.TextWrapping.Wrap;_hoverSite.MaxWidth=710;
            Add(new TextBlock{Text="Populate enemies",Classes={"title"},FontSize=20},_areaLabel,
                Row(ActionButton("Whole field",()=>{EncounterArea=null;EnemyPins.Clear();_veto.Clear();Replan();}),
                    ActionButton("New seed",()=>WildSeed.Value=Random.Shared.Next(10000000))));
            HabitatChoice=Choice("Place near",new[]{"Any habitat"}.Concat(Habitats).ToArray());
            SpeciesChoice=Choice("Enemy",new[]{"Match local habitat"}.Concat(FieldRoster.Select(SpeciesName)).ToArray());
            ToolTip.SetTip(SpeciesChoice,"Automatic picks outdoor families. Some manual enemies need special terrain or a room to behave correctly.");
            SpawnMode=Choice("Spawn rule","Mixed encounters","Once per visit","Random each visit","Timed spawner");
            PowerMode=Choice("Strength",new[]{"Mixed ranks"}.Concat(Grades).ToArray());
            ToolTip.SetTip(PowerMode,"Hardy has double health. Swift moves 55% faster. Charged combines both bonuses at 145% speed. Minibosses have a name, at least 16 HP and 135% speed. Their health bar appears nearby. Stronger ones drop richer local supplies.");
            TraitMode=Choice("Enemy variants","Classic","Roguelike · seeded","Custom loadout");
            var knobs=new List<Control>();
            void Group(Action create)
            {
                int first=controls.Children.Count;
                create();
                knobs.AddRange(controls.Children.Skip(first));
            }
            Group(()=>{
                TraitRate=DialControl("Variant chance",55,0,100,"%");
                AllowWards=Toggle("Allow weapon-only weaknesses",false);
                Add(Muted("Rare wards require the right weapon. Provide it before the encounter."));
            });
            int divider=knobs.Count;
            Group(()=>{
                TraitHunt=Choice("Tactics","Original","Follow at range","Chase","Mirror movement","Blink","Stalk and ambush");
                TraitArm=Choice("Extra attack","None","Bow","Hookshot","Fire rod","Ice rod","Boomerang","Laser beam","Dash","Charged strike");
                TraitCurse=Choice("On hit","None","Burn","Freeze","Steal coins","Steal magic","Teleport target");
                TraitWard=Choice("Damage taken","Normal","Fire only","Ice only","Arrows only");
                TraitBuild=Choice("Build","Original","Speedy","Slow","Strong","Tough","Slow, strong and tough");
                TraitHue=Choice("Palette","Match powers","Ember","Glacier","Jade","Amber","Dusk","Rose","Silver");
                Add(Muted("Fire and ice rods apply their element. A chosen on-hit effect takes priority. Pin a site to keep this loadout."));
            });
            void ShowTraits()
            {
                for(int i=0;i<knobs.Count;i++)knobs[i].IsVisible=TraitMode.SelectedIndex==(i<divider?1:2);
            }
            ShowTraits();TraitMode.SelectionChanged+=(_,_)=>ShowTraits();
            EnemyCount=DialControl("Sites",9,1,80);
            EnemySpacing=DialControl("Minimum spacing",5,2,12," tiles");
            BossCount=DialControl("Minibosses",1,0,6);
            EnhancedRate=DialControl("Enhanced chance",30,0,100,"%");
            VisitChance=DialControl("Random spawn chance",80,5,100,"%");
            RespawnTime=DialControl("Spawner delay",30,3,180," s");
            ToolTip.SetTip(RespawnTime,"Delay after defeat. The spawner waits until you move away and a slot is free.");
            AvoidRoads=Toggle("Keep main paths clear",true);
            ReplaceSpawns=Toggle("Replace generated sites in area",true);
            WildSeed.ValueChanged+=(_,_)=>Replan();
            Add(Head("Layout seed"),WildSeed,Muted("Houses and village streets stay clear. Replace and clear affect only unedited sites in this area and habitat."));
            _restoreRoll=ActionButton("Clear generated sites",()=>{_removeOnly=!_removeOnly;Replan(true);});
            Add(_restoreRoll);
            ApplyButton.Classes.Add("accent");ApplyButton.Content=new TextBlock{Text="Apply enemies",Foreground=Ui.GoldInk,FontWeight=FontWeight.Bold};
            var cancel=ActionButton("Cancel",Close);cancel.IsCancel=true;
            var sidebar=new DockPanel{Width=313,Margin=new Thickness(0,0,12,0),Children={
                Docked(new Border{Padding=new Thickness(0,8,0,0),Child=Row(cancel,ApplyButton)},Dock.Bottom),
                new ScrollViewer{Content=controls,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled}}};
            var grid=new CheckBox{Content="Grid"};grid.IsCheckedChanged+=(_,_)=>CanvasMap.ShowGrid=grid.IsChecked==true;
            var bar=new DockPanel{Margin=new Thickness(0,0,0,7),Children={
                Docked(Row(grid,ActionButton("−",()=>CanvasMap.Scale/=1.3),ActionButton("+",()=>CanvasMap.Scale*=1.3)),Dock.Right),
                Head(_w._open.Name+"  ·  Encounter preview")}};
            var info=new StackPanel{Spacing=2,Children={
                _populationStatus,_hoverSite,
                Muted("Drag an area. Click to pin a site with the current settings. Right-click to exclude a site."),
                Muted("Ivory  normal    ·    Rust  hardy    ·    Blue  swift    ·    Violet  charged    ·    Gold  miniboss    ·    Brackets  spawner")}};
            Content=new DockPanel{Margin=new Thickness(18),Children={Docked(sidebar,Dock.Left),Docked(bar,Dock.Top),
                Docked(info,Dock.Bottom),new Border{Background=Ui.MapBack,Padding=new Thickness(8),CornerRadius=new CornerRadius(10),
                Child=new ScrollViewer{Content=CanvasMap,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
                    VerticalScrollBarVisibility=ScrollBarVisibility.Auto}}}};
            CanvasMap.CellPressed+=(p,right)=>{
                _dragging=!right;_anchor=p;
                if(right){EnemyPins.Remove(p);_veto.Add(p);Replan();}
            };
            CanvasMap.CellDragged+=p=>{if(_dragging)DrawSites(Span(_anchor,p));};
            CanvasMap.CellReleased+=p=>{
                if(!_dragging)return;_dragging=false;
                if(p!=_anchor){EncounterArea=Span(_anchor,p);EnemyPins.Clear();_veto.Clear();Replan();return;}
                _veto.Remove(p);EnemyPins.Remove(p);Replan(false,p);
            };
            CanvasMap.HoverChanged+=p=>{
                var e=p is {} pos?Population.FirstOrDefault(e=>e.X==pos.X && e.Y==pos.Y)??
                    _w._book.Events.FirstOrDefault(e=>e.Map==_w.OpenMapKey && e.Encounter!=null && e.X==pos.X && e.Y==pos.Y && !ReplaceIds.Contains(e.Id)):null;
                _hoverSite.Text=e==null?PopulationHint():SiteInfo(e);
            };
            Closed+=(_,_)=>{(CanvasMap.Overlay as IDisposable)?.Dispose();(CanvasMap.Upper as IDisposable)?.Dispose();CanvasMap.Bitmap?.Dispose();};
            Replan();
        }

        private string PopulationHint()=>SpeciesChoice.SelectedIndex>0 && !Residents.Any(a=>a.Contains(FieldRoster[SpeciesChoice.SelectedIndex-1]))
            ?"Manual species. Check its terrain and room requirements in Test play.":TraitMode.SelectedIndex==0?"Hover a marker to inspect it.":
                $"Variants  {Population.Count(e=>e.Encounter.Traits!=null)}  ·  Colored skulls show powers. Hover for details.";
        private static string SiteInfo(ScriptEvent e)
        {
            var r=e.Encounter;
            string label=r.Rank==4 && e.Pages.Count>0?SiteTitle(4,e.Pages[0].Sprite,Minibosses.Title(r,e,e.Pages[0].Sprite)):e.Name;
            if(r.Traits!=null)return $"{label} · {r.Traits.Describe()} · {r.Chance}%"+(r.Seconds>0?$" · {r.Seconds}s":"");
            return $"{label}  ·  {r.Habitat}  ·  {(r.Seconds>0?$"{r.Seconds}s after defeat":r.Pool!=null?"random each visit":"once per visit")}  ·  {r.Chance}%";
        }

        private void DrawSites(PixelRect? area)
        {
            int size=Math.Clamp(2048/Math.Max(_width,_height),8,16);
            var pic=new Picture(_width*size,_height*size);
            void Put(int x,int y,uint color)
            {
                if((uint)x>=pic.Width || (uint)y>=pic.Height)return;
                int i=(y*pic.Width+x)*4;
                pic.Bgra[i]=(byte)color;pic.Bgra[i+1]=(byte)(color>>8);pic.Bgra[i+2]=(byte)(color>>16);pic.Bgra[i+3]=255;
            }
            if(area is {} a)
            {
                for(int i=a.X*size;i<a.Right*size;i++){Put(i,a.Y*size,0xffcf71);Put(i,a.Bottom*size-1,0xffcf71);}
                for(int j=a.Y*size;j<a.Bottom*size;j++){Put(a.X*size,j,0xffcf71);Put(a.Right*size-1,j,0xffcf71);}
            }
            foreach(var e in Population.Concat(_w._book.Events.Where(e=>e.Map==_w.OpenMapKey && e.Encounter!=null && !ReplaceIds.Contains(e.Id))))
            {
                var r=e.Encounter;
                uint color=r.Rank switch{1=>0xff8054,2=>0x65dfff,3=>0xe09cff,4=>0xffd04a,_=>0xffefcf};
                int px=e.X*size,py=e.Y*size;
                for(int j=0;j<size;j++)for(int i=0;i<size;i++)
                {
                    int x=i*16/size,y=j*16/size;
                    int d=(x*2-15)*(x*2-15)+(y*2-15)*(y*2-15);
                    bool skull=y>=4 && y<=9 && x>=4 && x<=11 || y>=10 && y<=11 && x>=5 && x<=10 && x!=7;
                    bool eye=y>=7 && y<=8 && (x==5 || x==6 || x==9 || x==10);
                    bool crown=r.Rank==4 && y<=4 && (x>=2 && x<=13 && y>=3 || y>=1 && (x==2 || x==7 || x==8 || x==13));
                    bool bracket=r.Seconds>0 && (x is 0 or 15 && y>=3 && y<=12 || y is 3 or 12 && (x<=2 || x>=13));
                    if(d<=187 || crown || bracket)
                        Put(px+i,py+j,crown || bracket || d>=146?color:skull && !eye?r.Traits?.Color??color:0x2a1728);
                }
                if(EnemyPins.ContainsKey(new(e.X,e.Y)))for(int i=2;i<size-2;i++)Put(px+i,py+size-1,0xffffff);
            }
            var prior=CanvasMap.Overlay;CanvasMap.Overlay=Bitmaps.From(pic);(prior as IDisposable)?.Dispose();
        }
    }
}
