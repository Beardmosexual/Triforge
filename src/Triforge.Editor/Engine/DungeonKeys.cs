using System.Numerics;
using Triforge.Api;
using Level=Triforge.Editor.Views.MainWindow.DungeonWindow.Level;

namespace Triforge.Editor.Engine;

// The editor plans on real room ids, so two floors at the same grid coordinates never alias.
// Stairways are free in both directions. A chute is never assumed to be climbable.
internal static class DungeonKeys
{
    internal readonly record struct Edge(int A,int B)
    {
        internal static Edge Between(int a,int b)=>a<b?new(a,b):new(b,a);
    }
    internal sealed record Result(Dictionary<Edge,RoomDoorType> Locks,Dictionary<int,ReceiptId> Chests,int States,string Error=null)
    {
        internal int Small=>Locks.Count(e=>e.Value==RoomDoorType.SmallKey);
        internal int Boss=>Locks.Count-Small;
        internal static Result Empty=>new([],[],1);
    }
    internal sealed class Graph
    {
        internal readonly int Start;
        internal readonly Dictionary<int,DungeonDraft.Chamber> Rooms=new();
        internal readonly Dictionary<int,List<int>> Near=new();
        internal readonly List<Edge> Doors=new();
        internal readonly List<(int From,int To)> Falls=new();
        internal readonly Dictionary<int,int> Distance;
        internal readonly int Boss;
        internal Graph(IReadOnlyList<Level> floors)
        {
            Start=floors[0].Id(floors[0].Draft.Start);
            foreach(var f in floors)
            foreach(var (cell,ch) in f.Rooms)
            {
                int id=f.Id(cell);Rooms.Add(id,ch);Near.Add(id,[]);
                if(ch.Trial is {Kind:TrialKind.Drop,Below:>=0} t)Falls.Add((id,t.Below));
            }
            foreach(var f in floors)
            {
                foreach(int door in f.Draft.Doors.Order())
                {
                    int a=f.Id(door>>8),b=f.Id(door&255);
                    Doors.Add(new Edge(a,b));Near[a].Add(b);Near[b].Add(a);
                }
                foreach(var (cell,to) in f.Ways)if(Near.ContainsKey(to))Near[f.Id(cell)].Add(to);
            }
            Boss=Rooms.Where(r=>r.Value.Trial?.Kind==TrialKind.Boss).Select(r=>r.Key).DefaultIfEmpty(-1).First();
            Distance=Distances(Start,Boss);
        }
        internal Dictionary<int,int> Distances(int from,int skip)
        {
            var dist=new Dictionary<int,int>{{from,0}};var q=new Queue<int>();q.Enqueue(from);
            while(q.TryDequeue(out int p))
                foreach(int n in Near[p])if(n!=skip && dist.TryAdd(n,dist[p]+1))q.Enqueue(n);
            return dist;
        }
        // Each region is freely traversable without a key. Only real doors split regions.
        internal Dictionary<int,int> Regions(Dictionary<Edge,RoomDoorType> gates)
        {
            var regions=new Dictionary<int,int>();var q=new Queue<int>();int region=0;
            foreach(int room in Rooms.Keys)
            {
                if(!regions.TryAdd(room,region))continue;
                q.Enqueue(room);
                while(q.TryDequeue(out int p))
                    foreach(int n in Near[p])
                        if(!regions.ContainsKey(n) && !gates.ContainsKey(Edge.Between(p,n)))
                        {regions[n]=region;q.Enqueue(n);}
                region++;
            }
            return regions;
        }

        // Try EVERY legal order of spending a key, even on a door that a loop now bypasses.
        // Unclaimed chests on reachable floor can always be picked up before the next spend.
        // Boss doors use one permanent key. They therefore cost no branching decisions.
        internal Result Verify(Dictionary<Edge,RoomDoorType> gates,Dictionary<int,ReceiptId> loot,
            IReadOnlyDictionary<Edge,ItemId> obstacles=null,IReadOnlyDictionary<ItemId,int> equipment=null)
        {
            Result Fail(string text)=>new(gates,loot,0,text);
            if(loot.Keys.Any(k=>!Rooms.ContainsKey(k)) || gates.Keys.Any(k=>!Doors.Contains(k)))return Fail("A key or lock has no room.");
            var split=new Dictionary<Edge,RoomDoorType>(gates);
            if(obstacles!=null)
                foreach(var (edge,item) in obstacles)
                {
                    if(!Doors.Contains(edge) || equipment==null || !equipment.TryGetValue(item,out int p) || !Rooms.ContainsKey(p))
                        return Fail("A crossing is missing its item chest.");
                    split.TryAdd(edge,RoomDoorType.Normal);
                }
            var z=Regions(split);
            int count=z.Values.Max()+1;
            var small=gates.Where(k=>k.Value==RoomDoorType.SmallKey).Select(k=>(A:z[k.Key.A],B:z[k.Key.B])).ToArray();
            var big=gates.Where(k=>k.Value==RoomDoorType.BigKey).Select(k=>(A:z[k.Key.A],B:z[k.Key.B])).ToArray();
            if(small.Length>10 || count>30)return Fail("Too many independent locks for one plan.");
            if(loot.Values.Count(k=>k==ReceiptId.SmallKey)!=small.Length ||
                loot.Values.Count(k=>k==ReceiptId.BigKey)!=(big.Length>0?1:0))return Fail("A door is missing its matching key.");
            int root=1<<z[Start],all=(1<<count)-1;
            int[] keys=new int[count];int bossChest=0;
            foreach(var (p,item) in loot)
                if(item==ReceiptId.SmallKey)keys[z[p]]++;else if(item==ReceiptId.BigKey)bossChest|=1<<z[p];
            int[] exits=small.Select(e=>(1<<e.A)|(1<<e.B)).ToArray();
            int[] gold=big.Select(e=>(1<<e.A)|(1<<e.B)).ToArray();
            // A gate may share an edge with a key door. Crossing needs BOTH.
            int Source(Edge e)=>obstacles!=null && obstacles.TryGetValue(e,out var item)?1<<z[equipment[item]]:all;
            int[] silverTools=gates.Where(k=>k.Value==RoomDoorType.SmallKey).Select(k=>Source(k.Key)).ToArray();
            int[] goldTools=gates.Where(k=>k.Value==RoomDoorType.BigKey).Select(k=>Source(k.Key)).ToArray();
            var freeTools=split.Keys.Where(k=>!gates.ContainsKey(k)).Select(k=>
                (Ends:(1<<z[k.A])|(1<<z[k.B]),Chest:Source(k))).ToArray();
            var queue=new Queue<int>();var seen=new HashSet<int>{0};queue.Enqueue(0);
            while(queue.TryDequeue(out int mask))
            {
                int reach=root,old;
                do
                {
                    old=reach;
                    for(int i=0;i<exits.Length;i++)
                        if((mask&(1<<i))!=0 && (reach&exits[i])!=0 && (reach&silverTools[i])!=0)reach|=exits[i];
                    foreach(var (ends,chest) in freeTools)if((reach&ends)!=0 && (reach&chest)!=0)reach|=ends;
                    if((reach&bossChest)!=0)
                        for(int i=0;i<gold.Length;i++)
                            if((gold[i]&reach)!=0 && (goldTools[i]&reach)!=0)reach|=gold[i];
                }while(reach!=old);
                // A fall can be taken before collecting even a visible key. Demand a free route
                // back to the source, not just a key somewhere on the other side of the fall.
                foreach(var (from,to) in Falls)
                    if(!z.ContainsKey(to) || z[from]!=z[to])return Fail("A fall would bypass a locked return route.");
                int left=-BitOperations.PopCount((uint)mask);
                for(int i=0;i<count;i++)if((reach&(1<<i))!=0)left+=keys[i];
                if(left<0)return Fail("This route spends more keys than it can find.");
                bool choice=false;
                if(left>0)for(int i=0;i<exits.Length;i++)
                {
                    int bit=1<<i;
                    if((mask&bit)!=0 || (reach&exits[i])==0 || (reach&silverTools[i])==0)continue;
                    choice=true;if(seen.Add(mask|bit))queue.Enqueue(mask|bit);
                }
                if(!choice && (reach!=all || mask!=(1<<small.Length)-1))
                    return Fail("A legal order of opening doors would strand the player.");
            }
            return new(gates,loot,seen.Count);
        }
        internal Result Assign(Dictionary<Edge,RoomDoorType> gates,int seed)
        {
            var z=Regions(gates);
            Result Fail(string reason)=>new(gates,[],0,reason);
            if(Falls.Any(p=>!z.ContainsKey(p.To) || z[p.To]!=z[p.From]))return Fail("Keep the boss off the only return route from a fall.");
            var loot=new Dictionary<int,ReceiptId>();
            bool Allowed(int p)
            {
                var r=Rooms[p];
                return Distance.ContainsKey(p) && !loot.ContainsKey(p) && r.ExtraLoot.Length==0 &&
                    r.Trial?.Kind is not (TrialKind.Boss or TrialKind.Runes or TrialKind.Dark or TrialKind.Hoard);
            }
            // Prefer an unexplored side room over the square directly in front of its lock.
            int Pick(IEnumerable<int> pool,int gate,bool big)
            {
                var dist=big?Distance:Distances(gate,Boss);
                return pool.Where(Allowed).OrderByDescending(p=>
                    (big?dist.GetValueOrDefault(p)*4:-Math.Abs(dist.GetValueOrDefault(p)-2)*5)+
                    (Near[p].Count==1?6:0)-(p==Start?14:0)-
                    (Rooms[p].Prize.HasValue?2:0)-(Rooms[p].Trial?.Combat==true?3:0))
                    .ThenBy(p=>unchecked((uint)(p*374761393+seed*668265263))).DefaultIfEmpty(-1).First();
            }
            foreach(var (edge,type) in gates)
            {
                if(type!=RoomDoorType.SmallKey)continue;
                int here=Distance[edge.A]<Distance[edge.B]?edge.A:edge.B;
                if(z[edge.A]==z[edge.B])return Fail("A locked door has an open bypass.");
                int key=Pick(Rooms.Keys.Where(p=>z[p]==z[here]),here,false);
                if(key<0)return Fail("There is no free chest on this side of a lock.");
                loot.Add(key,ReceiptId.SmallKey);
            }
            if(gates.ContainsValue(RoomDoorType.BigKey))
            {
                int key=Pick(Rooms.Keys,Start,true);
                if(key<0)return Fail("Leave a reachable room available for the boss key.");
                loot.Add(key,ReceiptId.BigKey);
            }
            return Verify(gates,loot);
        }
    }
    internal static Result Plan(IReadOnlyList<Level> levels,int mode,int seed)
    {
        if(mode==3 || levels.Count==0)return Result.Empty;
        var graph=new Graph(levels);
        if(graph.Distances(graph.Start,-1).Count!=graph.Rooms.Count)return new([],[],0,"Connect the rooms before placing keys.");
        var gates=new Dictionary<Edge,RoomDoorType>();
        foreach(var door in graph.Doors)
            if(door.A==graph.Boss || door.B==graph.Boss)gates.Add(door,RoomDoorType.BigKey);
        var result=graph.Assign(gates,seed);
        if(result.Error!=null || mode==2)return result;
        var dist=graph.Distance;
        var rng=new Random(seed);
        // Try gates on bridges first. In a loop, lock an entire depth boundary and budget
        // a separate key for each way through. Never delete an authored connection.
        var eligible=graph.Doors.Where(e=>dist.ContainsKey(e.A) && dist.ContainsKey(e.B) && dist[e.A]!=dist[e.B]).ToList();
        int Depth(Edge e)=>Math.Max(dist[e.A],dist[e.B]);
        int goal=Math.Clamp((eligible.Count+(mode==1?2:4))/(mode==1?3:5),1,mode==1?10:7);
        int rounds=0;
        var picked=new HashSet<int>();
        while(result.Small<goal && rounds++<=goal)
        {
            var ranked=eligible.Where(e=>!gates.ContainsKey(e))
                .OrderBy(e=>gates.Count(k=>k.Value==RoomDoorType.SmallKey && (k.Key.A>>8)==(e.A>>8)))
                .ThenBy(e=>Depth(e)<=1?2:picked.Any(d=>Math.Abs(d-Depth(e))<=1)?1:0)
                .ThenBy(_=>rng.Next()).ToList();
            bool added=false;
            var cuts=new HashSet<(int,int)>();
            foreach(var edge in ranked)
            {
                if(!cuts.Add((edge.A>>8,Depth(edge))))continue;
                var cut=ranked.Where(e=>Depth(e)==Depth(edge) && (e.A>>8)==(edge.A>>8)).ToArray();
                foreach(var group in cut.Select(e=>new[]{e}).Append(cut))
                {
                    if(group.Length+result.Small>10 || group.Length>Math.Max(2,goal-result.Small))continue;
                    var candidate=new Dictionary<Edge,RoomDoorType>(gates);
                    foreach(var door in group)candidate.Add(door,RoomDoorType.SmallKey);
                    var next=graph.Assign(candidate,seed);
                    if(next.Error!=null)continue;
                    gates=candidate;result=next;added=true;picked.Add(Depth(edge));break;
                }
                if(added)break;
            }
            if(!added)break;
        }
        return result;
    }

    // Quest and campaign floors already have mandatory silver stages with
    // scripted rune rewards. Recheck the final stage with the actual gold doors.
    internal static void FinishQuest(Level f)
    {
        var q=f.Quest;
        var gates=q.Locks.ToDictionary(e=>Edge.Between(f.Id(e>>8),f.Id(e&255)),_=>RoomDoorType.SmallKey);
        var loot=q.Keys.Keys.ToDictionary(f.Id,_=>ReceiptId.SmallKey);
        int key=f.Id(q.BossKey);
        loot.Add(key,ReceiptId.BigKey);
        foreach(int side in f.Draft.Sides(f.Boss))
            gates.Add(Edge.Between(f.Id(f.Boss),f.Id(DungeonDraft.Next(f.Boss,side))),RoomDoorType.BigKey);
        var proof=new Graph([f]).Verify(gates,loot);
        if(proof.Error!=null){q.Problem=proof.Error;return;}
        Stamp([f],new(gates,new(){{key,ReceiptId.BigKey}},proof.States));
    }

    internal static Result Apply(IReadOnlyList<Level> levels,int mode,int seed)
    {
        var plan=Plan(levels,mode,seed);
        if(plan.Error==null)Stamp(levels,plan);
        return plan;
    }
    private static void Stamp(IReadOnlyList<Level> levels,Result plan)
    {
        foreach(var floor in levels)
        foreach(int p in floor.Rooms.Keys.ToArray())
        {
            var r=floor.Rooms[p];int id=floor.Id(p);
            foreach(var list in r.Shape.Doors)
            for(int i=0;i<list.Count;i++)
            {
                var d=list[i];int q=DungeonDraft.Next(p,(int)d.Side);
                if(q>=0 && plan.Locks.TryGetValue(Edge.Between(id,floor.Id(q)),out var type))
                    list[i]=RoomDoor.FromStored(d.Lo,(byte)type);
            }
            if(!plan.Chests.TryGetValue(id,out var key))continue;
            int x=r.Prize.HasValue?30:22;
            r.Shape.Objects[0].Add(RoomObjectBytes.Make(3,0x19,x,20));
            floor.Rooms[p]=r with {Key=key};
        }
    }
}
