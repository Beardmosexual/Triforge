using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;
using Region=Triforge.Modding.WorldAtlas.Region;
using Site=Triforge.Modding.WorldAtlas.Site;

namespace Triforge.Modding;

internal static class GuardianDirections
{
    private sealed record Leg(Region From,Region To,int X,int Y,int ArrivalX,int ArrivalY);
    private static string Direction(int x,int y)
    {
        if(Math.Abs(x)*2<Math.Abs(y))x=0;
        if(Math.Abs(y)*2<Math.Abs(x))y=0;
        return (y<0?"north":y>0?"south":"")+(x<0?"west":x>0?"east":"");
    }

    private static string Place(Region r)
    {
        var shop=r.Sites.FirstOrDefault(s=>s.Kind==WorldAtlas.Sign.Shop &&
            s.Name.EndsWith(" shop",StringComparison.OrdinalIgnoreCase));
        return shop==null?r.Field.Name:shop.Name[..^5]+" ("+r.Field.Name+")";
    }

    internal static string Describe(EventBook book,BookMap target,ScriptEvent speaker=null, List<(Region Region,int Cell)> trail=null)
    {
        var goal=WorldAtlas.Find(target.Id);
        var sign=target.Campaign;
        if(goal==null || sign==null)return "";
        var entrance=goal.Sites.FirstOrDefault(s=>s.Y==sign.Y && Math.Abs(s.X-sign.X)<=1 &&
            s.Hidden==0 && s.Kind is WorldAtlas.Sign.Keep or WorldAtlas.Sign.House or WorldAtlas.Sign.Cave);
        if(entrance==null)return "";
        var origin=WorldAtlas.Find(sign.Home);
        var actor=speaker;
        if(actor?.Villager!=null && !actor.Map.StartsWith("map:"))
            actor=book.Events.FirstOrDefault(e=>e.Map.StartsWith("map:") && e.Name.StartsWith("Enter · ") &&
                e.Pages.Any(p=>p.Commands.Any(c=>c.Op=="transfer" && c.Arg(0)==2 && c.Arg(1)==speaker.Villager.Home)));

        if(origin==null)return "";
        var regions=WorldAtlas.ForEnding().ToDictionary(r=>EventBook.FieldKey(r.Field.Id));
        if(actor!=null && regions.TryGetValue(actor.Map,out var speakingRegion))origin=speakingRegion;
        var links=new Dictionary<Region,List<Leg>>();
        foreach(var e in book.Events)
        {
            if(!regions.TryGetValue(e.Map,out var from) || !(e.Name.StartsWith("Road · ") ||
                e.Name.StartsWith("Light World · ") || e.Name.StartsWith("Dark World · ")))continue;
            var transfer=e.Pages.SelectMany(p=>p.Commands).FirstOrDefault(c=>c.Op=="transfer" && c.Arg(0)==3);
            if(transfer==null || WorldAtlas.Find(transfer.Arg(1)) is not {} to)continue;
            if(!links.TryGetValue(from,out var list))links[from]=list=new();
            if(!list.Any(l=>l.To==to))list.Add(new(from,to,e.X,e.Y,transfer.Arg(2),transfer.Arg(3)));
        }
        var queue=new Queue<Region>();queue.Enqueue(origin);
        var visited=new HashSet<Region>{origin};var parent=new Dictionary<Region,Leg>();
        while(queue.TryDequeue(out var r) && r!=goal)
            foreach(var leg in links.GetValueOrDefault(r)??new())
                if((origin.Dark!=goal.Dark || leg.To.Dark==goal.Dark) && visited.Add(leg.To))
                {parent[leg.To]=leg;queue.Enqueue(leg.To);}
        var words=new List<string>();
        int x=actor?.X??origin.Width/2,y=actor?.Y??origin.Height/2;
        if(visited.Contains(goal))
        {
            var legs=new Stack<Leg>();
            for(var r=goal;r!=origin;r=parent[r].From)legs.Push(parent[r]);
            foreach(var leg in legs)
            {
                if(leg.From.Dark!=leg.To.Dark)
                    words.Add($"In {leg.From.Field.Name}, take the world gate to {leg.To.Field.Name}.");
                else
                {
                    string dir=Direction(leg.To.Address.Column-leg.From.Address.Column,leg.To.Address.Row-leg.From.Address.Row);
                    words.Add($"From {Place(leg.From)}, take the {dir} road to {leg.To.Field.Name}.");
                }
                if(trail!=null)
                    trail.AddRange(RoadPath(leg.From,x,y,leg.X,leg.Y).Select(cell=>(leg.From,cell)));
                x=leg.ArrivalX;y=leg.ArrivalY;
            }
            var path=RoadPath(goal,x,y,sign.X,sign.Y+1);
            trail?.AddRange(path.Select(cell=>(goal,cell)));
            if(path.Count>0)
            {
                var marks=goal.Sites.Where(s=>s!=entrance && s.Hidden==0 &&
                    s.Kind is WorldAtlas.Sign.Keep or WorldAtlas.Sign.Cave or WorldAtlas.Sign.Shop)
                    .Select(s=>(s,near:path.Select((cell,i)=>(i,d:Math.Abs(cell%goal.Width-s.X)+Math.Abs(cell/goal.Width-s.Y))).MinBy(a=>a.d)))
                    .Where(t=>t.near.d<=11 && t.near.i>4 && t.near.i<path.Count-5)
                    .OrderBy(t=>t.near.i).ToList();
                int last=-16,count=0;
                foreach(var (s,near) in marks)
                {
                    if(near.i-last<14)continue;
                    words.Add($"Follow the road past {s.Name}.");last=near.i;
                    if(++count==2)break;
                }
                int turn=path[Math.Max(0,path.Count-12)];
                string dir=Direction(sign.X-turn%goal.Width,sign.Y+1-turn/goal.Width);
                if(dir.Length>0)words.Add($"Follow the last stretch {dir}.");
            }
        }
        var corner=Direction(sign.X-target.Width/2,sign.Y-target.Height/2);
        string name=entrance.Name;
        int cut=name.IndexOf(" · ",StringComparison.Ordinal);
        if(cut>0 && int.TryParse(name[..cut],out _))name=name[(cut+3)..];
        words.Add($"In {(corner.Length==0?"central":corner)} {target.Name}, walk onto the front steps of {name}.");
        return string.Join(" ",words);
    }

    private static List<int> RoadPath(Region r,int x,int y,int endX,int endY)
    {
        int Nearest(int px,int py,int limit)
        {
            int best=-1;
            for(int j=Math.Max(0,py-limit);j<=Math.Min(r.Height-1,py+limit);j++)
                for(int i=Math.Max(0,px-limit);i<=Math.Min(r.Width-1,px+limit);i++)
                {
                    int cell=j*r.Width+i,d=Math.Abs(i-px)+Math.Abs(j-py);
                    if(d<=limit && r.Features[cell] is 3 or 6 &&
                        (best<0 || d<Math.Abs(best%r.Width-px)+Math.Abs(best/r.Width-py)))best=cell;
                }
            return best;
        }
        int start=Nearest(x,y,12),end=Nearest(endX,endY,4);
        var path=new List<int>();if(start<0 || end<0)return path;
        var parent=new Dictionary<int,int>{{start,start}};var q=new Queue<int>();q.Enqueue(start);
        while(q.TryDequeue(out int cell) && cell!=end)
        {
            int i=cell%r.Width,j=cell/r.Width;
            void Visit(int next){if(r.Features[next] is 3 or 6 && parent.TryAdd(next,cell))q.Enqueue(next);}
            if(i>0)Visit(cell-1);if(i+1<r.Width)Visit(cell+1);
            if(j>0)Visit(cell-r.Width);if(j+1<r.Height)Visit(cell+r.Width);
        }
        if(!parent.ContainsKey(end))return path;
        for(int c=end;;c=parent[c]){path.Add(c);if(c==start)break;}
        path.Reverse();return path;
    }
}
