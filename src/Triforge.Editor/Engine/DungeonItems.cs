using Triforge.Api;
using Level=Triforge.Editor.Views.MainWindow.DungeonWindow.Level;
using Edge=Triforge.Editor.Engine.DungeonKeys.Edge;
using Chamber=Triforge.Editor.Engine.DungeonDraft.Chamber;

namespace Triforge.Editor.Engine;

// The anchor sits on the far bank, facing away from the entrance to the
// dungeon. A solved crossing stays open in both directions.
internal static class DungeonItems
{
    internal sealed record Gate(ItemId Tool,int Side)
    {
        internal string Name=>Tool==ItemId.Hookshot?"Hookshot gap":"Hammer stakes";
        internal IEnumerable<(RoadTrial t,int x,int y)> Lanes()
        {
            for(int i=0;i<2;i++)
            {
                var t=new RoadTrial(Tool,Side+1,i);
                yield return (t,t.DX==0?15+i:t.DX<0?6:25,t.DY==0?15+i:t.DY<0?6:25);
            }
        }
        internal string Problem(byte[] tiles,(int,int)[] doors,Chamber room)
        {
            var blocked=new HashSet<int>();var stands=new List<(int,int)>();
            foreach(var (t,x,y) in Lanes())
            {
                for(int a=0;a<=t.Gap;a++)
                for(int i=0;i<2;i++)for(int j=0;j<2;j++)
                {
                    int k=2*(x-t.DX*a)+i+64*(2*(y-t.DY*a)+j);
                    if(tiles[k] is not (0 or 9 or 14))return $"Blocked {Name} at {k%64},{k/64} ({tiles[k]:X2}).";
                    blocked.Add(k);
                }
                stands.Add((2*(x-t.DX*(1+t.Gap)),2*(y-t.DY*(1+t.Gap))));
            }
            bool Free(int k)=>!blocked.Contains(k) && tiles[k] is 0 or 9 or 14;
            var reached=new HashSet<(int,int)>();var todo=new Queue<(int,int)>();todo.Enqueue((31,31));
            while(todo.TryDequeue(out var cell))
            {
                var (x,y)=cell;
                if((uint)x>=63 || (uint)y>=63 || reached.Contains(cell))continue;
                int n=x+64*y;
                if(!Free(n) || !Free(n+1) || !Free(n+64) || !Free(n+65))continue;
                reached.Add(cell);
                todo.Enqueue((x-1,y));todo.Enqueue((x+1,y));todo.Enqueue((x,y-1));todo.Enqueue((x,y+1));
            }
            var behind=Side switch {0=>(31,9),1=>(31,53),2=>(8,31),_=>(54,31)};
            if(!doors.Contains(behind))return "The passage has no door.";
            if(reached.Contains(behind))return $"There is a route around the {Name} on side {Side}.";
            if(!doors.Where(p=>p!=behind).Concat(stands).All(reached.Contains))return "The near bank is blocked.";
            if(!room.Shape.Objects[0].Where(RoomObjectBytes.IsChest).All(c=>reached.Contains((c.X,c.Y+2))))return "A passage covers the chest.";
            return null;
        }
    }

    internal static DungeonKeys.Result Proof(DungeonKeys.Graph graph,IReadOnlyList<Level> floors,
        Dictionary<Edge,ItemId> gates,Dictionary<ItemId,int> items)
    {
        var locks=new Dictionary<Edge,RoomDoorType>();var keys=new Dictionary<int,ReceiptId>();
        foreach(var f in floors)
        foreach(var (cell,r) in f.Rooms)
        {
            int id=f.Id(cell);
            if(r.Key is {} k)keys[id]=k;
            else if(r.Prize==ReceiptId.SmallKey || f.Quest?.Runes.ContainsKey(cell)==true)keys[id]=ReceiptId.SmallKey;
            foreach(var d in r.Shape.Doors[2])
                if(d.DoorType is RoomDoorType.SmallKey or RoomDoorType.BigKey)
                    locks[Edge.Between(id,f.Id(DungeonDraft.Next(cell,(int)d.Side)))]=d.DoorType;
        }
        return graph.Verify(locks,keys,gates,items);
    }

    // Reject a candidate if the player could get behind its one-sided post,
    // including by jumping down a chute. Reject it too if a legal order of
    // spending small keys could strand either tool.
    private static void Place(IReadOnlyList<Level> floors,Queue<ItemId> tools,int seed,HashSet<ItemId> carried)
    {
        if(tools.Count==0 || floors.Any(f=>f.Quest?.Problem!=null))return;
        var g=new DungeonKeys.Graph(floors);
        if(g.Rooms.Count<4 || g.Distances(g.Start,-1).Count!=g.Rooms.Count)return;
        var all=floors.SelectMany(f=>f.Rooms.Keys.Select(p=>(id:f.Id(p),f,p))).ToDictionary(v=>v.id);
        var distance=g.Distances(g.Start,-1);
        var rng=new Random(seed);
        bool Safe(int id,bool carrier)
        {
            var (_,f,p)=all[id];var r=g.Rooms[id];
            if(r.Vault.HasValue || r.ToolChest!=null || f.Boss==p || f.Ways.ContainsKey(p) || f.Quest?.Runes.ContainsKey(p)==true ||
                f.Draft.Styles.ContainsKey(p) || r.Trial?.Seals==true ||
                f.Draft.Role(p)==DungeonDraft.Purpose.Rest && r.Key==null)return false;
            if(carrier)return p!=f.Draft.Start && (f.Draft.Role(p)==DungeonDraft.Purpose.Auto ||
                f.Quest?.Keys.ContainsKey(p)==true || f.Quest?.BossKey==p) &&
                r.Trial?.Kind is null or TrialKind.Spikes or TrialKind.Beam or TrialKind.Fire or TrialKind.Ice or TrialKind.Water;
            return r.Trial==null && r.Loot.Count()<2 && r.Prize!=ReceiptId.SmallKey;
        }
        var choices=new List<(Edge edge,int from,int to,HashSet<int> before,int rank)>();
        foreach(var e in g.Doors)
        {
            int from=distance[e.A]<distance[e.B]?e.A:e.B,to=e.A+e.B-from;
            if(!Safe(from,true))continue;
            var before=new HashSet<int>{g.Start};var visit=new Queue<int>();visit.Enqueue(g.Start);
            while(visit.TryDequeue(out int here))
                foreach(int q in g.Near[here])
                    if(Edge.Between(here,q)!=e && before.Add(q))visit.Enqueue(q);
            if(before.Contains(to) || g.Falls.Any(drop=>before.Contains(drop.From)!=before.Contains(drop.To)))continue;
            bool locked=g.Rooms[from].Shape.Doors[2].Any(d=>d.DoorType!=RoomDoorType.Normal &&
                DungeonDraft.Next(from&255,(int)d.Side)==(to&255));
            int behind=g.Rooms.Count-before.Count;
            int rank=(locked?0:24)+(behind>=2?15:0)+Math.Min(5,distance[from])+rng.Next(8);
            choices.Add((e,from,to,before,rank));
        }
        var gates=new Dictionary<Edge,ItemId>();var items=new Dictionary<ItemId,int>();
        var carriers=new HashSet<int>();
        foreach(var c in choices.OrderByDescending(a=>a.rank))
        {
            if(tools.Count==0)break;
            if(carriers.Contains(c.from) || items.ContainsValue(c.from))continue;
            var tool=tools.Peek();
            var steps=g.Distances(c.from,-1);
            int[] sites=carried.Contains(tool)?[g.Start]:c.before.Where(id=>id!=c.from && Safe(id,false) && !items.ContainsValue(id) &&
                !carriers.Contains(id) && distance[id]<=distance[c.from]+1)
                .OrderByDescending(id=>(id==g.Start?-25:0)+(g.Near[id].Count==1?9:0)+
                    (g.Rooms[id].Loot.Any()?0:5)-3*Math.Abs(steps[id]-2)+rng.Next(4)).ToArray();
            gates.Add(c.edge,tool);
            foreach(int chest in sites)
            {
                items[tool]=chest;
                if(Proof(g,floors,gates,items).Error!=null){items.Remove(tool);continue;}
                var (_,src,p)=all[chest];var (_,dest,k)=all[c.from];
                var r=src.Rooms[p];var target=dest.Rooms[k];
                int side=Enumerable.Range(0,4).Single(s=>DungeonDraft.Next(k,s)==(c.to&255));
                if(!carried.Contains(tool))src.Rooms[p]=r with {Gear=tool};
                dest.Rooms[k]=target with {Passage=new Gate(tool,side)};
                carriers.Add(c.from);tools.Dequeue();break;
            }
            if(!items.ContainsKey(tool))gates.Remove(c.edge);
        }
    }

    internal static void Populate(IReadOnlyList<Level> levels,int mode,int size,DungeonDraft.Settings options,List<DungeonDraft.Patrol> patrols,
        IEnumerable<ItemId> reserved=null,IReadOnlyList<ItemId> campaign=null,IEnumerable<ItemId> required=null)
    {
        foreach(var group in levels.GroupBy(l=>l.Chapter))
        {
            var floors=group.ToList();
            int seed=unchecked(options.Seed+group.Key*1009);
            ItemId[] order=mode switch
            {
                1=>[ItemId.Hookshot],2=>[ItemId.Hammer],3=>[],
                _=>(seed&1)==0?[ItemId.Hookshot,ItemId.Hammer]:[ItemId.Hammer,ItemId.Hookshot]
            };
            // A future road or boss reward must never be given away by an
            // unrelated chest. Only count equipment required to get here.
            var carried=required?.ToHashSet()??new HashSet<ItemId>();
            if(campaign!=null)carried.UnionWith(campaign.Take(group.Key+1));
            var heldBack=reserved?.ToHashSet()??new HashSet<ItemId>();
            if(campaign!=null)heldBack.UnionWith(campaign);
            var tools=new Queue<ItemId>(order.Where(t=>!heldBack.Contains(t) || carried.Contains(t)));
            if(floors[0].Quest==null)Place(floors,tools,seed,carried);
            else foreach(var f in floors)Place([f],tools,seed+f.Bank,carried);
            foreach(var f in floors)DungeonRooms.Arrange(f,size,options,patrols);
        }
    }
}
