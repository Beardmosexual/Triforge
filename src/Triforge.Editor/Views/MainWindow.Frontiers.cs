using Avalonia;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class Continent
    {
        internal readonly int[] District;
        internal bool Regional=>District.Any(z=>z>0);
        internal const int Post=6, Landing=10;
        internal readonly HashSet<PixelPoint> Approaches=new();
        internal readonly Dictionary<PixelPoint,int> Faults=new();
        internal IEnumerable<Link> Passes=>Links.Where(e=>District[e.A]!=District[e.B]);

        // Keep one continuous heartland and one or two outlying watersheds.
        // Shape them around distant corners. Distances from home alone can
        // accidentally leave a sealed ring around the starting clearing.
        private int[] DivideLand()
        {
            int count=Hubs.Length;
            var random=new Random(Seed^0x2a159c);
            var cells=Enumerable.Range(0,count).ToArray();
            int basins=count>=12?2:1;
            int budget=(int)Math.Round(count*.36/basins);
            var candidates=new List<(int[] zones,double score)>();
            for(int flip=0;flip<4;flip++)
            for(int w=1;w<=Columns;w++)for(int h=1;h<=Rows;h++)
            {
                if(w*h*basins>count*2/5 || w*h<Math.Max(1,budget-1))continue;
                var zones=new int[count];
                for(int n=0;n<count;n++)
                {
                    int x=n%Columns,y=n/Columns;
                    if((flip&1)!=0)x=Columns-1-x;
                    if((flip&2)!=0)y=Rows-1-y;
                    if(x<w && y<h)zones[n]=1;
                    else if(basins==2 && x>=Columns-w && y>=Rows-h)zones[n]=2;
                }
                if(zones[Home]!=0 || zones.Count(z=>z!=0)!=w*h*basins)continue;
                var open=new HashSet<int>{Home};
                var todo=new Queue<int>(open);
                while(todo.TryDequeue(out int n))
                    foreach(int q in new[]{n-Columns,n+Columns,n-1,n+1})
                        if((uint)q<count && zones[q]==0 &&
                            Math.Abs(q%Columns-n%Columns)+Math.Abs(q/Columns-n/Columns)==1 && open.Add(q))
                            todo.Enqueue(q);
                if(open.Count+basins*w*h!=count)continue;
                candidates.Add((zones,Math.Abs(w*h-budget)+random.NextDouble()));
            }
            if(candidates.Count==0)throw new InvalidOperationException("No connected heartland.");
            return candidates.MinBy(p=>p.score).zones;
        }

        internal void PickPasses(List<Link> choices)
        {
            for(int district=1;district<=District.Max();district++)
            {
                // Pick one crossing on the existing shelf. Both planes obey the
                // same cut even when their roads, portals and coastlines differ.
                var best=choices.Where(e=>District[e.A]+District[e.B]==district &&
                    (District[e.A]==0 || District[e.B]==0))
                    .MinBy(e=>e.Cost+(e.A==Home || e.B==Home?6:0));
                Links.Add(best);
            }
        }

        internal void ReservePasses()
        {
            if(!Regional)return;
            // Continue the divide around the entire drainage basin, including
            // borders without a road. Ocean tiles retain their own shoreline.
            for(int n=0;n<Hubs.Length;n++)foreach(bool east in new[]{false,true})
            {
                int next=n+(east?1:Columns);
                if(next>=Hubs.Length || east && next%Columns==0 || District[n]==District[next])continue;
                int id=Math.Max(District[n],District[next]);
                for(int k=0;k<(east?Tall(n):Wide(n));k++)
                {
                    var border=new Link(n,next,east,k,0);
                    foreach(bool side in new[]{false,true})
                    {
                        var edge=Gate(border,side,0);
                        int span=(int)(3.4+Math.Sin(edge.X*.29+edge.Y*.21+Seed)*1.25+
                            Math.Cos(edge.X*.1-edge.Y*.14+Seed*.39));
                        for(int d=0;d<=span;d++)
                        {
                            var p=Gate(border,side,d);
                            if(Road.Contains(p))continue;
                            Faults.TryAdd(p,id);
                            Reserve.Add(p);
                            Approaches.Add(p);
                        }
                    }
                }
            }
            foreach(var e in Passes)
            {
                bool side=District[e.A]==0;
                for(int d=0;d<=Landing+1;d++)for(int k=-10;k<=11;k++)
                {
                    var p=Gate(e,side,d,k);
                    if(k is >=-4 and <=5 || d<=9-Math.Max(0,Math.Abs(k)-4))
                    {
                        Approaches.Add(p);
                        Reserve.Add(p);
                    }
                }
            }
        }
    }
}
