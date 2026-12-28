using Avalonia;
using Triforge.Api;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // An entrance is a nonblocking overlay. There is no change to the
    // playable terrain, the main route, or the two-way portal that serves it.
    internal static void CheckFormDens(Continent plan,List<BookMap> night,EventBook script,
        List<HashSet<PixelPoint>> walkable,Dictionary<int,int> chests,bool place)
    {
        foreach(int kind in new[]{1,2})
        {
            int n=chests[kind];
            var map=night[n];
            var chest=plan.Local(n,plan.Sites.Chests.Single(c=>c.Charm==kind).Cell);
            var seen=walkable[n];
            var busy=script.Events.Where(e=>e.Map==EventBook.FieldKey(map.Id)).Select(e=>new PixelPoint(e.X,e.Y)).ToHashSet();
            var portal=plan.Local(n,plan.Sites.Portals[n]);
            for(int i=0;i<=3;i++)busy.Add(new(portal.X,portal.Y+i));
            var reserved=map.FormDens?.Where(d=>d.Kind!=kind).ToArray()??Array.Empty<FormDen>();
            static int Distance(PixelPoint a,PixelPoint b)=>Math.Abs(a.X-b.X)+Math.Abs(a.Y-b.Y);
            bool Free(PixelPoint p)=>seen.Contains(p) && !busy.Contains(p);
            // AddExit puts the player's feet on the square above the marker.
            // Require both squares to be reachable and free of events.
            bool Safe(PixelPoint p)=>p.X>=2 && p.Y>=2 && p.X<map.Width-2 && p.Y<map.Height-2 &&
                Free(p) && Free(new(p.X,p.Y-1)) && reserved.All(d=>Math.Abs(d.X-p.X)+Math.Abs(d.Y-p.Y)>3);
            if(place)
            {
                bool Open(PixelPoint p)=>Free(new(p.X-1,p.Y)) && Free(new(p.X+1,p.Y)) && Free(new(p.X,p.Y+1));
                var spot=seen.Where(Safe).OrderBy(p=>busy.Any(q=>Distance(q,p)<=2)).ThenByDescending(Open)
                    .ThenBy(p=>Distance(p,chest)).ThenBy(p=>p.Y).ThenBy(p=>p.X).FirstOrDefault();
                if(spot==default)throw new InvalidOperationException($"No safe return tile in {map.Name} for a charm secret.");
                int seed=unchecked(plan.Seed*113+kind*83+n*311+spot.X*7+spot.Y*13)&int.MaxValue;
                (map.FormDens??=new()).RemoveAll(d=>d.Kind==kind);
                map.FormDens.Add(new(kind,spot.X,spot.Y,seed));
            }
            if(map.FormDens?.SingleOrDefault(d=>d.Kind==kind) is not {} den || den.Seed<0 || !Safe(new(den.X,den.Y)))
                throw new InvalidOperationException($"Unreachable charm entrance or return tile in {map.Name}.");
        }
        if(night.Sum(m=>m.FormDens?.Count??0)!=2)
            throw new InvalidOperationException("The two charms need separate secret rooms.");
    }
}
