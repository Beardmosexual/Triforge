using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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
    internal sealed partial class SketchWindow
    {
        private readonly Dictionary<int,WriteableBitmap> _masks=[];
        private readonly HashSet<PixelPoint> _repair=[];
        private readonly List<(PixelPoint Cell,string Text)> _issues=[];
        private readonly Button _jump=new(){IsVisible=false};
        private readonly Button _fix=new(){Content="Protect route",IsVisible=false};
        private int _issueIndex;
        private void AddChecks(WrapPanel bar)
        {
            var collision=new CheckBox{Content="Collision"};
            collision.IsCheckedChanged+=(_,_)=>{View.Collision=collision.IsChecked==true;View.InvalidateVisual();};
            _jump.Click+=(_,_)=>{
                if(_issues.Count==0)return;
                var issue=_issues[_issueIndex++%_issues.Count];
                View.Scale=Math.Max(10,View.Scale);
                View.Offset=new(View.Bounds.Width/2-(issue.Cell.X+.5)*View.Scale,View.Bounds.Height/2-(issue.Cell.Y+.5)*View.Scale);
                View.Zoom(1);_status.Text=issue.Text;
            };
            _fix.Click+=(_,_)=>{
                if(_repair.Count==0)return;
                Current.Protected.UnionWith(_repair);
                Record("Protect original route");
            };
            bar.Children.Add(collision);bar.Children.Add(_jump);bar.Children.Add(_fix);
        }

        // Compare connected components before and after. Equipment-gated paths
        // can be intentional, so only report newly disconnected terminals.
        internal static List<PixelPoint> LostRoute(Picture before,Picture after,IEnumerable<PixelPoint> terminals)
        {
            int w=before.Width,h=before.Height;
            bool Clear(Picture pic,PixelPoint p)=>(uint)p.X<w && (uint)p.Y<h && pic.Bgra[4*(p.Y*w+p.X)+3]==0;
            var points=terminals.Where(p=>Clear(before,p)).Distinct().ToHashSet();
            while(points.Count>0)
            {
                var start=points.First();
                if(!Clear(after,start))return [start];
                var parents=new Dictionary<PixelPoint,PixelPoint>{{start,start}};
                var queue=new Queue<PixelPoint>();queue.Enqueue(start);
                while(queue.TryDequeue(out var p))
                    foreach(var q in Continent.Adjacent(p))if(Clear(before,q) && parents.TryAdd(q,p))queue.Enqueue(q);
                var now=new HashSet<PixelPoint>{start};queue.Enqueue(start);
                while(queue.TryDequeue(out var p))
                    foreach(var q in Continent.Adjacent(p))if(Clear(after,q) && now.Add(q))queue.Enqueue(q);
                foreach(var end in points.Where(parents.ContainsKey))
                {
                    if(now.Contains(end))continue;
                    var path=new List<PixelPoint>{end};
                    while(path[^1]!=start)path.Add(parents[path[^1]]);
                    return path;
                }
                points.ExceptWith(parents.Keys);
            }
            return [];
        }
        private void Validate(int n,Picture mask,Continent a)
        {
            var m=Land.World.Maps[n];var before=m.Coverage;
            if(before==null)return;
            var targets=m.Doors.Select(p=>new PixelPoint((int)p.X,(int)p.Y)).ToList();
            if(Land.Live && Land.Owner._project.Start is {Room:null} start && start.Map==m.Id)targets.Add(new(start.X,start.Y));
            foreach(var p in a.Cells(n))
            {
                var q=a.Local(n,p);
                if(Land.Live && !_patch.Contains(p))
                {
                    int at=(q.Y*mask.Width+q.X)*4;
                    Array.Copy(before.Bgra,at,mask.Bgra,at,4);
                }
                if(Land.Base.Road.Contains(p) && (q.X==0 || q.X==mask.Width-1 || q.Y==0 || q.Y==mask.Height-1))targets.Add(q);
            }
            _masks[m.Id]=Bitmaps.From(mask);
            var lost=LostRoute(before,mask,targets);
            if(lost.Count==0)return;
            var origin=a.Origin(n);
            foreach(var p in lost)_repair.Add(new(p.X+origin.X,p.Y+origin.Y));
            _issues.Add((new(origin.X+lost[0].X,origin.Y+lost[0].Y),m.Title+" · A previously open entrance or route may be blocked. Protect route to restore its original terrain."));
        }
    }
}
