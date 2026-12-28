using Triforge.Api;

namespace Triforge.Editor.Engine;

// Grid numbers have the same low byte as a room on this floor. Keep the
// proposed doors explicitly, so two adjacent rooms can still have a wall.
internal sealed partial class DungeonDraft
{
    internal enum Purpose { Auto, Guard, Treasure, Rest, SpikePit, Drop, Fire, Spikes, Beam, Runes, Ice, Water, Dark, Waves, Champion, Boss, Merchant, Prisoner, Reward, Hoard }
    internal readonly int Start;
    internal readonly HashSet<int> Protected;
    internal readonly HashSet<int> ClosedSides;
    internal readonly HashSet<int> Rooms=new(), Pinned=new(), Avoid=new();
    internal readonly HashSet<int> Doors=new(), Drawn=new(), Walls=new();
    internal readonly Dictionary<int,int> Styles=new();
    internal readonly Dictionary<int,Purpose> Roles=new();
    internal int Variation;
    internal DungeonDraft(int start,IEnumerable<int> existing,IEnumerable<int> closed)
    {
        Start=start;Protected=new(existing);ClosedSides=new(closed);
        Rooms.Add(Start);Pinned.Add(Start);
    }
    internal DungeonDraft Copy()
    {
        var c=new DungeonDraft(Start,Protected,ClosedSides){Variation=Variation};
        c.Rooms.UnionWith(Rooms);c.Pinned.UnionWith(Pinned);c.Avoid.UnionWith(Avoid);
        c.Doors.UnionWith(Doors);c.Drawn.UnionWith(Drawn);c.Walls.UnionWith(Walls);
        foreach(var (p,v) in Styles)c.Styles[p]=v;
        foreach(var (p,r) in Roles)c.Roles[p]=r;
        return c;
    }
    internal static int Next(int p,int side)=>side switch {
        0 when p>=16=>p-16,1 when p<240=>p+16,2 when p%16>0=>p-1,3 when p%16<15=>p+1,_=>-1};
    internal static int Edge(int a,int b)=>Math.Min(a,b)*256+Math.Max(a,b);
    internal bool Joined(int a,int b)=>b>=0 && Doors.Contains(Edge(a,b));
    internal int[] Sides(int a)=>Enumerable.Range(0,4).Where(s=>Joined(a,Next(a,s))).ToArray();
    private bool Available(int p)=>p>=0 && p<256 && !Protected.Contains(p) && !Avoid.Contains(p);
    private IEnumerable<int> Near(int p)
    {
        for(int s=0;s<4;s++)
        {
            int q=Next(p,s);
            if(!Available(q) || Walls.Contains(Edge(p,q)) || p==Start && ClosedSides.Contains(s) || q==Start && ClosedSides.Contains(s^1))continue;
            yield return q;
        }
    }
    internal Dictionary<int,int> Distances()
    {
        var distances=new Dictionary<int,int>{{Start,0}};
        var todo=new Queue<int>();todo.Enqueue(Start);
        while(todo.TryDequeue(out int a))
            foreach(int b in Near(a))
                if(Rooms.Contains(b) && Joined(a,b) && distances.TryAdd(b,distances[a]+1))todo.Enqueue(b);
        return distances;
    }
    private void Join(int a,int b,bool manual)
    {
        Rooms.Add(a);Rooms.Add(b);Doors.Add(Edge(a,b));
        if(manual){Drawn.Add(Edge(a,b));Pinned.Add(a);Pinned.Add(b);}
    }
    // Find the shortest orthogonal route to the stroke, walking around
    // protected rooms. No partial route is committed if it cannot fit.
    private bool Bridge(int from,IEnumerable<int> targets,bool manual)
    {
        var ends=targets.ToHashSet();
        var track=new Dictionary<int,int>{{from,-1}};
        var queue=new Queue<int>();queue.Enqueue(from);
        while(queue.TryDequeue(out int p))
        {
            if(ends.Contains(p))
            {
                for(int q=p;track[q]>=0;q=track[q])Join(q,track[q],manual);
                return true;
            }
            foreach(int n in Near(p))if(track.TryAdd(n,p))queue.Enqueue(n);
        }
        return false;
    }
    internal bool Paint(int p,int previous,Purpose? role=null)
    {
        if((uint)p>=256 || Protected.Contains(p))return false;
        bool skipped=Avoid.Remove(p);
        if(previous>=0 && previous!=p && Rooms.Contains(previous))
        {
            if(!Bridge(p,[previous],true)){if(skipped)Avoid.Add(p);return false;}
        }
        else if(!Rooms.Contains(p) && !Bridge(p,Rooms,true))
        {
            if(skipped)Avoid.Add(p);return false;
        }
        Pinned.Add(p);
        if(role.HasValue && p!=Start)Roles[p]=role.Value;
        return true;
    }
    internal bool ToggleDoor(int a,int b)
    {
        if(!Rooms.Contains(a) || !Rooms.Contains(b))return false;
        int edge=Edge(a,b);
        if(Doors.Remove(edge))
        {
            Drawn.Remove(edge);Walls.Add(edge);Pinned.Add(a);Pinned.Add(b);
            return true;
        }
        Walls.Remove(edge);
        if(!Near(a).Contains(b))return false;
        Join(a,b,true);return true;
    }
    internal void Erase(int p)
    {
        if(p==Start || Protected.Contains(p) || (uint)p>=256)return;
        Rooms.Remove(p);Pinned.Remove(p);Roles.Remove(p);Styles.Remove(p);Avoid.Add(p);
        foreach(int q in Enumerable.Range(0,4).Select(s=>Next(p,s)).Where(q=>q>=0))
        {
            Doors.Remove(Edge(p,q));Drawn.Remove(Edge(p,q));Walls.Remove(Edge(p,q));
        }
    }
    internal void Clear()
    {
        Rooms.Clear();Pinned.Clear();Doors.Clear();Drawn.Clear();Walls.Clear();Avoid.Clear();Roles.Clear();Styles.Clear();
        Rooms.Add(Start);Pinned.Add(Start);
    }
    internal bool Connect()
    {
        var reachable=Distances();
        while(reachable.Count<Rooms.Count)
        {
            int missing=Rooms.Where(p=>!reachable.ContainsKey(p)).Min();
            if(!Bridge(missing,reachable.Keys,false))return false;
            reachable=Distances();
        }
        return true;
    }
    internal void Generate(int seed,int count,int branching,int loops)
    {
        Rooms.Clear();Rooms.UnionWith(Pinned);Doors.Clear();Doors.UnionWith(Drawn);Variation=0;
        if(!Connect())return;
        var rng=new Random(seed);
        var order=Rooms.OrderBy(p=>p).ToList();
        while(Rooms.Count<count)
        {
            var frontier=order.Where(p=>Near(p).Any(q=>!Rooms.Contains(q))).ToList();
            if(frontier.Count==0)break;
            int a=rng.Next(100)<branching?frontier[rng.Next(frontier.Count)]:frontier[^1];
            var choices=Near(a).Where(n=>!Rooms.Contains(n)).ToArray();
            int b=choices[rng.Next(choices.Length)];
            Join(a,b,false);order.Add(b);
        }
        foreach(int p in Rooms.OrderBy(p=>p))
            foreach(int q in Near(p))
                if(q>p && Rooms.Contains(q) && !Joined(p,q) && rng.Next(100)<loops)Join(p,q,false);
    }

    // Check the footprint against the actual room attributes drawn by the
    // game, not just the plan. A room must fit a full 16 px character.
    internal string CheckPaths(int cell,Chamber room,byte[] tiles,bool existing,IEnumerable<(int x,int y)> landings=null,AmbientPatrol patrol=null)
    {
        // Check every entrance and tool stance with all switches still
        // closed. Solving a step can only add space, never remove it.
        var stations=room.Combination.Where(t=>t.Station!=0)
            .SelectMany(t=>new[]{t,t with {Lane=1}}).ToArray();
        var covered=new HashSet<(int x,int y)>();
        foreach(var t in stations)
        {
            var (px,py)=VaultLayout.Cell(t);
            for(int i=0;i<=t.Gap;i++)covered.Add((px-i*t.DX,py-i*t.DY));
        }
        bool Free(int x,int y)
        {
            if(x<0 || y<0 || x>=63 || y>=63)return false;
            bool At(int k)=>(tiles[k] is 0 or 9 or 14) &&
                (stations.Length==0 || !covered.Contains((k%64/2,k/128))) &&
                (room.Vault is not {} tool || !VaultLayout.Blocks(tool,k%64/2,k/128,false)) &&
                (room.Ward is not {} ward || !VaultLayout.WardBlocks(ward,k%64/2,k/128));
            int k=x+64*y;
            return At(k) && At(k+1) && At(k+64) && At(k+65);
        }
        var doors=Sides(cell).Select(s=>s switch {0=>(31,9),1=>(31,53),2=>(8,31),_=>(54,31)}).ToArray();
        var queue=new Queue<(int x,int y)>();
        queue.Enqueue(doors.Length>0 && (existing || doors.Length==1 && room.Passage==null)?doors[0]:(31,31));
        var reached=new HashSet<(int,int)>();
        while(queue.TryDequeue(out var pos))
        {
            var (x,y)=pos;
            if(!Free(x,y) || !reached.Add(pos))continue;
            queue.Enqueue((x-1,y));queue.Enqueue((x+1,y));queue.Enqueue((x,y-1));queue.Enqueue((x,y+1));
        }
        if(doors.Any(p=>!reached.Contains(p)) || !reached.Any(p=>Math.Abs(p.Item1-31)+Math.Abs(p.Item2-31)<=15))
            return existing?"A wall or obstacle blocks a new doorway. Try another side of the starting room.":"A doorway is blocked. Try another room style.";
        if(landings!=null && landings.Any(t=>!reached.Contains((2*t.x,2*t.y))))
            return "A staircase or entrance is blocked. Try another room style.";
        if(!existing && !room.Vault.HasValue)
            foreach(var box in room.Shape.Objects[0].Where(RoomObjectBytes.IsChest))
                if(!reached.Contains((box.X,box.Y+2)))return "A chest needs a clear approach from the doors.";
        if(room.Passage?.Problem(tiles,doors,room) is {} issue)return issue;
        if(room.ToolChest is {} chest)
        {
            // Leave a clear approach on all sides and avoid traffic through
            // stairs, runes, entrances and the central door-to-door cross.
            bool Space(int x,int y)=>reached.Contains((2*x,2*y)) && reached.Contains((2*x,2*y+2)) &&
                reached.Contains((2*x-2,2*y)) && reached.Contains((2*x+2,2*y)) && reached.Contains((2*x,2*y-2)) &&
                !room.Guards.Any(g=>Math.Abs(g.X-x)+Math.Abs(g.Y-y)<3);
            var spot=(from y in Enumerable.Range(18,6) from x in Enumerable.Range(18,7)
                where Space(x,y) orderby Math.Abs(x-20)+Math.Abs(y-19) select (x,y)).FirstOrDefault();
            if(spot==default)return "Leave a clear approach for the tool chest.";
            (chest.X,chest.Y)=spot;
        }
        if(room.Ward is {} seal)
        {
            int approach=VaultLayout.WardY+1+(seal==ItemId.Hookshot?2:0);
            for(int x=VaultLayout.WardX;x<=VaultLayout.WardX+1;x++)
                if(!reached.Contains((2*x,2*approach)) || !reached.Contains((2*x,2*approach+2)))
                    return "Leave room to approach both boss targets from below.";
        }
        foreach(var t in stations)
        {
            var (x,y)=VaultLayout.Cell(t);
            // Leave the landing, the whole hook span, and room to line up
            // shots clear of walls, pots and neighboring puzzle targets.
            for(int step=0;step<=t.Gap+2;step++)
            {
                int u=2*(x-step*t.DX),v=2*(y-step*t.DY);
                if(step>t.Gap && !reached.Contains((u,v)))
                    return "A side target needs a clear approach from every doorway.";
                for(int j=0;j<2;j++)for(int i=0;i<2;i++)
                    if(tiles[(v+j)*64+u+i] is not (0 or 9 or 14))return "An obstacle covers a vault target.";
            }
        }
        if(room.Vault is {} vault)
        {
            int approach=VaultLayout.Y+1+(vault==ItemId.Hookshot?2:0);
            if(reached.Contains((22,22)) || !reached.Contains((22,2*approach)) || !reached.Contains((24,2*approach)))
                return "The gold key needs a working barrier and two clear approaches.";
            // The only path from the near bank to the chest is the opened pair.
            for(int x=22;x<=24;x+=2)
            for(int y=22;y<=2*approach;y++)
            for(int d=0;d<2;d++)
                if(tiles[y*64+x+d] is not (0 or 9 or 14))return "The path to the gold key is blocked after solving the puzzle.";
        }
        if(room.Trial is {} trial)
        {
            if(trial.Kind==TrialKind.Runes && DungeonTrial.Corners.Any(c=>!reached.Contains((c.X*2,c.Y*2))))
                return "A rune is blocked.";
            if(trial.Kind is TrialKind.Merchant or TrialKind.Prisoner && !reached.Contains((32,30)))
                return "The resident needs a clear approach.";
            for(int i=0;i<room.ExtraLoot.Length;i++)
                if(!reached.Contains((30+i*8,22)))return "A vault chest is blocked.";
        }
        if(patrol!=null && !existing)
            patrol.Place(cell,cell==Start,Role(cell),room,reached,landings);
        if(room.Guards.Any(g=>!reached.Contains((g.X*2,g.Y*2))))return "An enemy starts on blocked ground. Refine this plan.";
        return null;
    }
    internal sealed class ToolSpot(ItemId item)
    {
        internal ItemId Item=>item;
        internal int X=20,Y=19;
    }
    internal sealed record Chamber(string Name,RoomShape Shape,byte[] Header,List<RmSprite> Guards,ReceiptId? Prize)
    {
        internal DungeonTrial Trial {get;init;}
        internal RoomRelief Relief {get;init;}
        internal string Regent {get;init;}
        internal ReceiptId[] ExtraLoot {get;init;}=[];
        internal ReceiptId? Key {get;init;}
        internal ItemId? Gear {get;init;}
        internal DungeonItems.Gate Passage {get;init;}
        internal ItemId? Vault {get;init;}
        internal RoadTrial[] Combination {get;init;}=[];
        internal ItemId? Ward {get;init;}
        internal ToolSpot ToolChest {get;init;}
        internal string Architecture {get;init;}
        internal IEnumerable<ReceiptId> Loot
        {
            get
            {
                if(Prize.HasValue)yield return Prize.Value;
                foreach(var item in ExtraLoot)yield return item;
                if(Key.HasValue)yield return Key.Value;
                if(Gear is {} gear)yield return gear==ItemId.Hookshot?ReceiptId.Hookshot:ReceiptId.Hammer;
            }
        }
    }
    internal sealed record Patrol(byte Sheet,byte[] Types);
    internal sealed record Settings(int Seed,int Decor,int Enemies,int Treasure,int Loot,int Style);
    internal Purpose Role(int p)=>Roles.GetValueOrDefault(p);
    internal Dictionary<int,Chamber> Furnish(Settings settings,byte floor,byte[] header,
        List<Patrol> patrols,Func<int,int> doorSlot,HashSet<int> stairs=null)
    {
        var rooms=new Dictionary<int,Chamber>();
        var distances=Distances();
        int far=distances.Where(q=>q.Key!=Start && Role(q.Key)==Purpose.Auto)
            .OrderByDescending(q=>q.Value).ThenBy(q=>q.Key).Select(q=>q.Key).DefaultIfEmpty(-1).First();
        foreach(int p in Rooms.OrderBy(p=>p))
        {
            int key=unchecked(settings.Seed*17123+p*93827+Variation*38671);
            var rng=new Random(key);var decor=new Random(key^32711);var enemies=new Random(key^97531);
            var shape=new RoomShape{FloorByte=floor,LayoutByte=7<<2};
            var h=(byte[])header.Clone();
            var sides=Sides(p);
            foreach(int s in sides)shape.Doors[2].Add(new RoomDoor((Facing)s,doorSlot(s),RoomDoorType.Normal));
            var pieces=shape.Objects[0];
            var guards=new List<RmSprite>();
            bool entry=p==Start;
            int lootRoll=rng.Next(100),enemyRoll=rng.Next(100);
            bool treasure=Role(p)==Purpose.Treasure || !entry && Role(p)==Purpose.Auto &&
                (p==far && settings.Treasure>0 || lootRoll<settings.Treasure);
            bool patrol=Role(p)==Purpose.Guard || !entry && Role(p)==Purpose.Auto && enemyRoll<settings.Enemies;
            int layout=Styles.GetValueOrDefault(p,settings.Style);
            if(entry || settings.Decor<=0)layout=0;
            else layout=DungeonArchitecture.Choose(layout,key,p,sides);
            int style=layout==0?0:layout-1;
            var masses=DungeonArchitecture.Plan(layout,key,sides,stairs?.Contains(p)==true);
            var barriers=masses.ToList();
            string name=entry?"Entrance":Role(p)==Purpose.Rest?"Sanctuary":treasure?"Treasury":
                patrol?"Guard room":style switch {0=>"Gallery",1=>"Cloister",_=>"Vault"};
            // Use the room's own high wall and ceiling pieces to make
            // solid piers. Their faces look outward into the walkable hall.
            void Piece(int id,int x,int y,int size=0)=>pieces.Add(RoomObjectBytes.Make(1,id,x,y,size/4,size%4));
            void Pot(int x,int y)=>pieces.Add(RoomObjectBytes.Make(3,0x2f,x,y));
            void Pier(int x,int y,int w,int depth)=>DungeonArchitecture.Wall(pieces,new(x,y,w,depth));
            void Runner(int x,int top,int bottom)
            {
                for(int y=top;y<bottom;y+=4)Piece(0x33,x,y,1);
                for(int y=top;y<bottom;y+=16)
                {
                    int len=Math.Min(16,bottom-y);
                    Piece(0x71,x,y,len-4);Piece(0x71,x+7,y,len-4);
                }
                Piece(0x34,x,top,4);Piece(0x34,x,bottom-1,4);
            }
            // Keep the central crossing and the front of the chest clear.
            if(settings.Decor>0 && layout<=3)
            {
                bool mirror=decor.Next(2)==1;
                if(style==0 && !treasure && (entry || settings.Decor>40))
                {
                    int top=sides.Contains(0)?8:20,bottom=sides.Contains(1)?56:44;
                    Runner(28,top,bottom);
                }
                if(treasure && settings.Decor>25)
                    Runner(style==0?19:20,18,26);
                for(int j=0;j<2;j++)
                for(int i=0;i<2;i++)
                {
                    // Reserve an alcove rather than obstructing the north door.
                    if(i==1 && j==0 && stairs?.Contains(p)==true)continue;
                    bool prominent=(i==j)==mirror;
                    int x=i==0?14:48,y=j==0?14:46;
                    bool block=style==1 && (prominent || settings.Decor>=60) || style==2 && prominent;
                    if(block)
                    {
                        int wide=style==1 || i==0 && j==0?12:16;
                        int tall=style==2?12:16;
                        Pier(i==0?8:56-wide,j==0?10:54-tall,wide,tall);
                        if(settings.Decor>35)Piece(0x39,i==0?24:38,j==0?12:48);
                        if(settings.Decor>70 && (i!=0 || j!=0))Pot(i==0?24:38,j==0?21:41);
                        continue;
                    }
                    if(decor.Next(100)<settings.Decor || entry || style==2)
                    {
                        Piece(0x39,x,y);
                        if(settings.Decor>35)Piece(0x39,x,j==0?22:38);
                        if(style==2 || settings.Decor>75)Piece(0x38,i==0?20:42,y);
                    }
                    if(decor.Next(100)<settings.Decor)
                    {
                        int px=i==0?10:52,py=j==0?20:40;
                        Pot(px,py);
                        if(settings.Decor>65)Pot(px+(i==0?2:-2),py);
                    }
                }
            }
            if(layout>=4)
            {
                foreach(var m in masses)DungeonArchitecture.Wall(pieces,m);
                if(settings.Decor>40 && layout is 5 or 7 or 9)Runner(28,26,42);
                if(settings.Decor>35)
                {
                    // Give each plan a focal point away from the crossing and chest.
                    (int x,int y)[] detail=layout switch
                    {
                        4=>[(12,24),(16,24),(46,38),(50,38)],
                        5=>[(14,16),(48,16),(14,46),(48,46)],
                        6=>[(24,44),(38,18)],
                        7=>[(24,14),(38,14),(24,34),(38,34)],
                        8=>[(14,20),(38,36),(48,36)],
                        _=>[(24,12),(24,25)]
                    };
                    foreach(var (x,y) in detail)
                    {
                        if(masses.Any(m=>m.Covers(x-1,y-1,4,4)) || stairs?.Contains(p)==true && x>=36 && y<30)continue;
                        Piece(layout is 4 or 6?0x38:0x39,x,y);
                        barriers.Add(new(x,y,2,4));
                    }
                }
                if(!entry && !treasure && !patrol && Role(p)!=Purpose.Rest)name=DungeonArchitecture.Styles[layout-1];
            }
            ReceiptId? prize=null;
            if(treasure)
            {
                pieces.Add(RoomObjectBytes.Make(3,0x19,22,20));
                ReceiptId[] supplies=[ReceiptId.TwentyRupees,ReceiptId.FiftyRupees,ReceiptId.ThreeBombs,ReceiptId.TenArrows];
                prize=settings.Loot switch {1=>ReceiptId.TwentyRupees,2=>ReceiptId.ThreeBombs,3=>ReceiptId.TenArrows,
                    _=>p==far?ReceiptId.FiftyRupees:supplies[rng.Next(supplies.Length)]};
            }
            if(patrol && patrols.Count!=0)
            {
                var pool=patrols[enemies.Next(patrols.Count)];
                h[3]=pool.Sheet;
                (int x,int y)[] sites=[(18,12),(12,18),(18,18),(13,13),(9,16),(22,15)];
                if(layout>=4)
                    sites=[..sites,(15,14),(16,17),(14,16),(17,15),(15,19),(16,12),(13,11),(20,17)];
                int limit=Math.Min(sites.Length,1+settings.Enemies/25);
                // Keep guards clear of both arrival tiles in a stair chamber.
                foreach(var (x,y) in sites.Where(s=>stairs?.Contains(p)!=true || s.x<18 || s.y>16)
                    .Where(s=>!barriers.Any(m=>m.Covers(s.x*2-1,s.y*2-1,4,4)))
                    .OrderBy(_=>enemies.Next()).Take(enemies.Next(1,limit+1)))
                    guards.Add(new RmSprite((byte)y,(byte)x,pool.Types[enemies.Next(pool.Types.Length)]));
            }
            rooms[p]=new(name,shape,h,guards,prize){Architecture=layout>=4?DungeonArchitecture.Styles[layout-1]:null};
        }
        return rooms;
    }
}
