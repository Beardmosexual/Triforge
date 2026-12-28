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
        foreach(var e in w.Population)
        {
            e.Id=_book.NewEventId();
            _book.Events.Add(e);
        }
        End(step);
        await LoadEvents(_open);
        _state.Text=$"Placed {w.Population.Count} enemies  ·  one undo step";
    }

    internal sealed partial class ShapeWindow
    {
        internal readonly List<ScriptEvent> Population=new();
        internal readonly Slider EnemyCount=new(){Minimum=0,Maximum=12,TickFrequency=1,IsSnapToTickEnabled=true};
        private void PopulationWindow()
        {
            Title="GD Editor · Place enemies";
            var status=Muted("");
            var cancel=ActionButton("Cancel",Close);
            Content=new DockPanel{Margin=new Thickness(16),Children={
                Docked(new StackPanel{Width=230,Spacing=10,Margin=new Thickness(0,0,14,0),Children={
                    Head("Octoroks"),Muted("Count"),EnemyCount,Muted("Seed"),WildSeed,status,ApplyButton,cancel}},Dock.Left),
                new ScrollViewer{Content=CanvasMap}}};
            void Preview()
            {
                Population.Clear();
                var field=_w._project.Map(_w._open.Id);
                var spawn=_w._project.Start;
                var exclusions=_w._book.Events.Where(e=>e.Map==_w.OpenMapKey).Select(e=>new PixelPoint(e.X,e.Y)).ToList();
                if(spawn?.Map==field.Id)exclusions.Add(new(spawn.X,spawn.Y));
                var ids=_w._work[_w.OpenKey];
                var top=_w.UpperOf(_w.OpenKey);
                var types=_w._project.Tilesets?.FirstOrDefault(t=>t.Id==field.Tileset)?.Types;
                var sites=new List<PixelPoint>();
                _w._decor.Depth.TryGetValue(_w.DepthKey,out var marks);
                for(int y=2;y<_height-2;y++)for(int x=2;x<_width-2;x++)
                {
                    int id=ids[y,x];
                    if(top[y,x]>=0 || marks?.GetValueOrDefault(y<<16|x)?.Terrain=="auto:path")continue;
                    if(id>=BookMap.OwnBase?types?.ElementAtOrDefault(id-BookMap.OwnBase)!=0:
                        id<0 || id>=_w._tiles.Count || !_w._tiles.Types(id).All(t=>t is 0 or 0x40 or 0x48 or 0x4a or 0x4b))continue;
                    sites.Add(new(x,y));
                }
                var rng=new Random((int)(WildSeed.Value??0));
                foreach(var p in sites.OrderBy(_=>rng.Next()))
                {
                    if(Population.Count>=(int)EnemyCount.Value)break;
                    if(exclusions.Any(q=>Math.Max(Math.Abs(q.X-p.X),Math.Abs(q.Y-p.Y))<=3))continue;
                    exclusions.Add(p);
                    Population.Add(EnemyAt(_w.OpenMapKey,p));
                }
                status.Text=$"{Population.Count} of {(int)EnemyCount.Value} on clear ground";
                CanvasMap.Markers=Population.Select(e=>new PixelGrid.Marker(e.X,e.Y,Avalonia.Media.Colors.Gold,"!")).ToList();
                ApplyButton.IsEnabled=Population.Count>0;
            }
            EnemyCount.ValueChanged+=(_,_)=>Preview();
            WildSeed.ValueChanged+=(_,_)=>Preview();
            Preview();
        }
    }
    private static ScriptEvent EnemyAt(string map,PixelPoint point)=>new(){Name="Enemy",Map=map,X=point.X,Y=point.Y,
        Pages=[new EventPage{Sprite=(int)SpriteId.Octorok,GameBehavior=true,Trigger=EventTrigger.Call}]};
}
