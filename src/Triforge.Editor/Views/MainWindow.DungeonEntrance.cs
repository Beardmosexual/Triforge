using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Triforge.Editor.Controls;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class DungeonWindow
    {
        internal DungeonSite Site;
        internal PixelPoint? Door;
        internal readonly Dictionary<int,Facade> Facades=new();
        private int[] Layout(DungeonSite site,PixelPoint p,List<PixelPoint> doors,out bool[,] walk)
        {
            walk=site.Walk;
            if(!Campaign)return [site.Arch?Cave?CutAt(site,p).Width:BestFront(site,p):0];
            var home=_owner._project.Start;
            return PlanFronts(site,new(home.X,home.Y),doors,Tools,out walk);
        }
        internal readonly CheckBox Outside=new(){Content="Overworld entrance"};
        internal readonly Button MoveEntrance=new(){HorizontalAlignment=HorizontalAlignment.Stretch};
        internal bool Linked=>!_extend && Outside.IsChecked==true && Site!=null && Door.HasValue;
        internal GateWindow Picker;
        private void EntranceTools(StackPanel column)
        {
            var maps=_owner.GateMaps();
            Outside.IsEnabled=MoveEntrance.IsEnabled=maps.Count>0 && !_owner._bookBroken && !_owner._worldBroken;
            if(Outside.IsEnabled)
            {
                var map=maps[0];
                Site=_owner.GateSite(map,true,cave:Cave);
                if(Site.Suggested==null && Site.Arch)Site=_owner.GateSite(map,false);
                Door=Site.Suggested;
                Outside.IsChecked=Door!=null;
            }
            void Caption()
            {
                MoveEntrance.Content=new TextBlock{Text=Door is {} d?$"{Site.Map.Name}  ·  {d.X}, {d.Y}   ›":"Choose entrance…",
                    TextTrimming=TextTrimming.CharacterEllipsis};
                ToolTip.SetTip(MoveEntrance,"Preview the entrance or click a new spot on the map.");
            }
            _caption=Caption;
            Caption();
            Outside.IsCheckedChanged+=(_,_)=>{
                if(_mute)return;
                if(Outside.IsChecked==true && Door==null){Outside.IsChecked=false;Pending=Choose();}
                else Refresh();
            };
            MoveEntrance.Click+=(_,_)=>Pending=Choose();
            async Task Choose()
            {
                if(_busy || Picker!=null)return;
                var dlg=Picker=new GateWindow(_owner,Campaign?[Site.Map]:maps,Site,Door,Cave,Campaign?this:null,InteriorTheme);
                try
                {
                    await dlg.ShowDialog(this);
                    if(!dlg.Accepted)return;
                    Site=dlg.Site;Door=dlg.Door;if(Campaign)_manualPortal=dlg.Pinned;
                    _mute=true;Outside.IsChecked=true;_mute=false;
                    Caption();Refresh();
                }
                finally{Picker=null;}
            }
            column.Children.Add(Outside);
            if(Outside.IsEnabled)column.Children.Add(MoveEntrance);
            else column.Children.Add(Note("Create or open an outdoor map to add an entrance."));
        }
        private async Task PrepareEntrance()
        {
            Facades.Clear();
            if(!Linked)return;
            var p=Door.Value;
            var check=_owner.GateSite(Site.Map,Site.Arch,campaign:Campaign,cave:Cave);
            if(Campaign && (PlanPortals(check,_manualPortal,out var actual)!=null || !actual.SequenceEqual(Portals)))
                throw new InvalidOperationException("The route from your start changed. Reopen the campaign preview.");
            if(!check.Spots.Contains(p))
                throw new InvalidOperationException("The entrance is no longer clear. Choose another spot.");
            var widths=Layout(check,p,Portals,out _);
            if(widths.Any(w=>w>0))
            {
                var ground=await _owner.MapPictureOf(Site.Script);
                if(Cave)
                {
                    var level=Levels[0];
                    Facades[0]=_owner.FitCave(check,ground,p,CutAt(check,p),InteriorTheme,level.Id(level.Draft.Start));
                    return;
                }
                var parts=widths.Any(w=>w>4)?await ShapeWindow.LoadMasonry():null;
                var small=widths.Contains(4)?await StoneGate():null;
                for(int i=0;i<widths.Length;i++)
                {
                    if(widths[i]==0)continue;
                    var at=Campaign?Portals[i]:p;
                    var level=Levels.First(f=>f.Chapter==i);
                    var art=widths[i]==4?small:ShapeWindow.DungeonFront(parts,widths[i],InteriorTheme,i);
                    Facades[i]=new(at,FitGate(ground,at,art),level.Id(level.Draft.Start));
                }
            }
            if(widths.Contains(0) && !await GameEngine.Run(()=>Triforge.Api.Game.Sprites[Triforge.Api.SpriteId.Whirlpool].Pictures.Walking(Triforge.Api.Facing.Down).Count>0))
                throw new InvalidOperationException("This game data has no portal picture. Select a stone gate instead.");
        }

        internal sealed class GateWindow:Window
        {
            internal readonly PixelGrid CanvasMap=new(){HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            internal readonly ComboBox MapsBox=new(){Width=238};
            internal readonly ComboBox Kind=Pick("Dungeon facade","Portal");
            internal readonly Button Use;
            private readonly TextBlock _label=Note("");
            private readonly MainWindow _main;
            private readonly IReadOnlyList<MapNode> _maps;
            private Picture _ground;
            private uint[][] _art;
            private Dictionary<(int,int),uint[]> _parts;
            private readonly Dictionary<(int,int),uint[][]> _fronts=new();
            private readonly Sanctum _theme;
            private IImage _portal;
            private int _revision;
            private bool _mute;
            internal bool Accepted;
            internal DungeonSite Site;
            internal PixelPoint? Door,Pinned;
            internal Task Pending;
            private readonly CheckBox _showRoutes=new(){Content="Paths",IsChecked=true};
            private readonly DungeonWindow _campaign;
            private readonly bool _cave;
            internal GateWindow(MainWindow main,List<MapNode> maps,DungeonSite site,PixelPoint? door,bool cave=false,DungeonWindow campaign=null,Sanctum theme=null)
            {
                _main=main;_maps=maps;_campaign=campaign;MapsBox.IsEnabled=campaign==null;
                _cave=cave;_theme=theme;
                if(campaign!=null)Kind.ItemsSource=new[]{"Dungeon facade","Auto fit facades"};
                if(cave)Kind.ItemsSource=new[]{"Cliff or outcrop","Portal"};
                Title=cave?"Generate cave  ·  Overworld entrance":"Draw dungeon  ·  Overworld entrance";Width=850;Height=756;MinWidth=630;MinHeight=480;
                Background=Ui.Bg;WindowStartupLocation=WindowStartupLocation.CenterOwner;ShowInTaskbar=false;
                MapsBox.ItemsSource=maps.Select(m=>m.Name).ToArray();MapsBox.SelectedIndex=Math.Max(0,maps.IndexOf(site.Map));
                Kind.SelectedIndex=site.Arch?0:1;
                var suggest=ButtonFor("Suggest",()=>{
                    if(_campaign!=null && _campaign.PlanPortals(Site,null,out var spots)==null)Move(spots[0],true);
                    else if(Site?.Suggested is {} p)Move(p);
                });
                var bar=new WrapPanel{Children={Line(MapsBox,Kind,suggest,ButtonFor("−",()=>CanvasMap.Scale/=1.3),
                    ButtonFor("+",()=>CanvasMap.Scale*=1.3))},Margin=new(0,0,0,10)};
                if(campaign!=null)
                {
                    bar.Children.Add(_showRoutes);
                    _showRoutes.IsCheckedChanged+=(_,_)=>{if(Door is {} p)Move(p,Pinned==null);};
                }
                MapsBox.SelectionChanged+=(_,_)=>{
                    _mute=true;Kind.SelectedIndex=maps[MapsBox.SelectedIndex].Kind==MapKind.Field?0:1;_mute=false;Pending=Load();
                };
                Kind.SelectionChanged+=(_,_)=>{if(!_mute)Pending=Load();};
                CanvasMap.CellPressed+=(p,right)=>{if(!right)Move(p);};
                CanvasMap.CellDragged+=Move;
                var cancel=ButtonFor("Cancel",Close);cancel.IsCancel=true;
                Use=ButtonFor("Use entrance",()=>{if(Use.IsEnabled && Door.HasValue){Accepted=true;Close();}});
                Use.Classes.Add("accent");
                var actions=Line(cancel,Use);DockPanel.SetDock(actions,Dock.Right);
                _label.VerticalAlignment=VerticalAlignment.Center;_label.Margin=new(0,0,10,0);
                var footer=new DockPanel{Margin=new(0,10,0,0),Children={actions,_label}};
                var hint=Note(campaign!=null?"S marks your start. Approach from below.    "+campaign.ToolLegend():cave?"Click a south-facing hill or cliff to inset the opening, or choose clear ground for an outcrop. Green marks the return.":"Click where you want to enter. The green outline marks the return spot, clear of the entrance.");
                hint.Margin=new(0,0,0,10);
                DockPanel.SetDock(bar,Dock.Top);DockPanel.SetDock(hint,Dock.Top);DockPanel.SetDock(footer,Dock.Bottom);
                Content=new DockPanel{Margin=new(18),Children={bar,hint,footer,
                    new Border{Background=Ui.MapBack,CornerRadius=new(8),Padding=new(6),Child=
                        new ScrollViewer{HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                            Content=CanvasMap}}}};
                Closed+=(_,_)=>{_revision++;CanvasMap.Bitmap?.Dispose();};
                Pending=Load(door);
            }
            private async Task Load(PixelPoint? initial=null)
            {
                int token=++_revision;
                Use.IsEnabled=false;Door=null;_ground=null;CanvasMap.IsEnabled=false;
                _label.Foreground=Ui.Muted;_label.Text="Looking for clear ground…";
                try
                {
                    var map=_maps[MapsBox.SelectedIndex];Kind.IsEnabled=_campaign==null && map.Kind==MapKind.Field;
                    var site=_main.GateSite(map,Kind.SelectedIndex==0,campaign:_campaign!=null,cave:_cave);
                    var ground=await _main.MapPictureOf(site.Script);
                    bool fronts=site.Arch || _campaign!=null;
                    var art=fronts && !_cave?await StoneGate():null;
                    var parts=fronts && !_cave?await ShapeWindow.LoadMasonry():null;
                    var portal=fronts?null:await _main.SpritePicture((int)Triforge.Api.SpriteId.Whirlpool);
                    var upper=_main.UpperOf(site.Key);
                    int look=site.Field?_main._project.Map(map.Id).Look:map.Id;
                    var tiles=await GameEngine.UpperTiles(look,upper.Cast<int>());
                    if(token!=_revision)return;
                    var own=site.Field?_main.OwnOf(map.Id)?.Pictures:null;
                    var pic=new Picture(ground.Width,ground.Height);ground.Bgra.CopyTo(pic.Bgra,0);
                    for(int y=0;y<upper.GetLength(0);y++)for(int x=0;x<upper.GetLength(1);x++)
                    {
                        int id=upper[y,x];if(id<0)continue;
                        var a=id>=BookMap.OwnBase?own?.ElementAtOrDefault(id-BookMap.OwnBase):tiles.GetValueOrDefault(id);
                        if(a==null)continue;
                        for(int k=0;k<256;k++)if(a[k]>>24>=128)
                        {
                            int at=((16*y+k/16)*pic.Width+16*x+k%16)*4;
                            pic.Bgra[at]=(byte)(a[k]>>16);pic.Bgra[at+1]=(byte)(a[k]>>8);pic.Bgra[at+2]=(byte)a[k];
                        }
                    }
                    Site=site;_ground=pic;_art=art;_parts=parts;_fronts.Clear();_portal=portal;CanvasMap.Markers=[];CanvasMap.IsEnabled=true;
                    CanvasMap.Scale=Math.Min(3,Math.Min(766.0/pic.Width,546.0/pic.Height));
                    if((initial??site.Suggested) is {} p)Move(p,_campaign!=null && _campaign._manualPortal==null);
                    else
                    {
                        ShowPicture(pic);CanvasMap.Boxes=[];
                        _label.Text=site.Arch?"No clear site for a gate. Try Portal or choose another map.":"No clear approach found. Choose another map.";
                    }
                }
                catch(Exception ex){if(token==_revision){_label.Text=ex.Message;_label.Foreground=Ui.Bad;}}
            }
            private void ShowPicture(Picture pic)
            {
                var old=CanvasMap.Bitmap;CanvasMap.Bitmap=Bitmaps.From(pic);old?.Dispose();
            }
            private static void ShowPaths(Picture pic,List<List<PixelPoint>> paths)
            {
                // Work only on the preview copy. A dark rim keeps the route
                // readable over bright paths and patterned terrain.
                foreach(int radius in new[]{4,2})
                for(int i=paths.Count-1;i>=0;i--)
                {
                    Color color=radius==4?Color.FromRgb(44,26,43):i==0?Colors.Gold:Colors.LightBlue;
                    var path=paths[i];
                    for(int j=1;j<path.Count;j++)
                    {
                        var a=path[j-1];var b=path[j];
                        for(int n=0;n<16;n++)
                        {
                            int x=a.X*16+8+(b.X-a.X)*n,y=a.Y*16+8+(b.Y-a.Y)*n;
                            for(int d=-radius;d<=radius;d++)
                            {
                                int k=4*((y+(a.Y==b.Y?d:0))*pic.Width+x+(a.X==b.X?d:0));
                                pic.Bgra[k]=color.B;pic.Bgra[k+1]=color.G;pic.Bgra[k+2]=color.R;
                            }
                        }
                    }
                }
            }
            private void Move(PixelPoint p)=>Move(p,false);
            private void Move(PixelPoint p,bool automatic)
            {
                if(_ground==null)return;
                if(_cave && Site.Arch)p=CaveSnap(Site,p);
                var points=new List<PixelPoint>();
                bool ok=Site.Spots.Contains(p);
                if(ok && _campaign!=null)
                {
                    Pinned=automatic?null:p;
                    ok=_campaign.PlanPortals(Site,Pinned,out points)==null && points[0]==p;
                }
                Use.IsEnabled=ok;Door=ok?p:null;
                int x=p.X*16,y=p.Y*16,n=Site.Arch?32:16;
                _label.Foreground=ok?Ui.Cream:Ui.Bad;
                if(!ok)
                {
                    ShowPicture(_ground);CanvasMap.Markers=[];CanvasMap.Boxes=[new(x,y,n,16,Colors.IndianRed,true)];
                    _label.Text="Blocked here. Choose clear ground with room to walk up, or use Suggest.";return;
                }
                var pic=new Picture(_ground.Width,_ground.Height);_ground.Bgra.CopyTo(pic.Bgra,0);
                var walk=Site.Walk;
                var cut=_cave && Site.Arch?CutAt(Site,p):default;
                int[] sizes=_campaign!=null?_campaign.Layout(Site,p,points,out walk):[Site.Arch?_cave?cut.Width:BestFront(Site,p):0];
                for(int a=0;a<sizes.Length;a++)
                {
                    int w=sizes[a];
                    if(w==0)continue;
                    var door=_campaign==null?p:points[a];
                    uint[][] source;
                    if(_cave)source=CaveArt(door,cut,_theme);
                    else if(!_fronts.TryGetValue((w,a),out source))
                        _fronts[(w,a)]=source=w==4?_art:ShapeWindow.DungeonFront(_parts,w,_theme,a);
                    var art=FitGate(pic,door,source);
                    foreach(var (i,j,k) in Panels(door,w))
                        if(art[k]!=null)GameEngine.Blit(pic,art[k],16*i,16*j);
                }
                if(_campaign!=null)
                {
                    var home=_main._project.Start;
                    var paths=new List<List<PixelPoint>>();
                    if(_showRoutes.IsChecked==true && Walkable(walk,new(home.X,home.Y),points,paths,_campaign.Tools))ShowPaths(pic,paths);
                    ShowPicture(pic);
                    CanvasMap.Markers=points.Select((k,i)=>new PixelGrid.Marker(k.X,k.Y,i==0?Colors.Gold:Colors.LightBlue,(i+1).ToString()))
                        .Append(new PixelGrid.Marker(home.X,home.Y,Colors.LightGreen,"S")).ToList();
                    _label.Text=$"{sizes.Count(w=>w>0)} facades  ·  {sizes.Count(w=>w==0)} portals   ·   Click to move entrance 1.";
                    CanvasMap.Boxes=[];return;
                }
                ShowPicture(pic);
                CanvasMap.Markers=Site.Arch?[]:[new(p.X,p.Y,Colors.Gold,"◇",Picture:_portal)];
                CanvasMap.Boxes=[new(x,y,n,16,Colors.Gold,true),new(x,y+Site.ReturnGap*16,n,16,Colors.LightGreen,true)];
                _label.Text=$"{(!Site.Arch?"Portal":_cave?$"{cut.Width} × {cut.Rows} {(cut.Inset?"cliff cave":"outcrop")}":$"{sizes[0]} × {FrontDepth(sizes[0])} facade")} at {p.X}, {p.Y}   ·   Return to {p.X}, {p.Y+Site.ReturnGap}";
            }
        }
    }
}
