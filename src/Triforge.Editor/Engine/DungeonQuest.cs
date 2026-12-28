namespace Triforge.Editor.Engine;

// One floor pays for its own locks. The next staircase (or the final fight)
// must lie beyond all of them. Thus no key has to survive a floor transfer.
internal sealed class DungeonQuest
{
    internal readonly DungeonDraft Layout;
    internal readonly List<int> Locks=new();
    internal readonly Dictionary<int,int> Keys=new(); // room -> its lock, for the editor's guide
    internal readonly Dictionary<int,int[]> Runes=new();
    internal int Goal=-1,BossKey=-1;
    internal string Problem;
    private DungeonQuest(DungeonDraft source)=>Layout=source.Copy();

    internal static DungeonQuest Plan(DungeonDraft source,int seed,int requested,int puzzles,bool boss)
    {
        var q=new DungeonQuest(source);
        var draft=q.Layout;
        DungeonQuest Fail(string message){q.Problem=message;return q;}
        if(draft.Rooms.Count<2 || draft.Distances().Count!=draft.Rooms.Count)
            return Fail("Connect the floor before adding locks.");
        var rng=new Random(seed^0x197ac);
        // Keep every hand-drawn link. Build out a tree, then return every
        // shortcut which doesn't bypass a chosen lock.
        var parent=Enumerable.Range(0,256).ToArray();
        int Root(int p){while(p!=parent[p])p=parent[p];return p;}
        draft.Doors.Clear();
        foreach(int e in source.Doors.Order().OrderBy(_=>rng.Next()).OrderByDescending(source.Drawn.Contains))
        {
            int a=Root(e>>8),b=Root(e&255);
            if(a!=b || source.Drawn.Contains(e))draft.Doors.Add(e);
            parent[a]=b;
        }
        var depth=draft.Distances();
        var cuts=new List<(int edge,HashSet<int> before)>();
        foreach(int e in draft.Doors.Order().ToArray())
        {
            draft.Doors.Remove(e);
            var reach=draft.Distances();
            draft.Doors.Add(e);
            if(reach.Count<draft.Rooms.Count)cuts.Add((e,reach.Keys.ToHashSet()));
        }
        var goals=draft.Rooms.Where(p=>p!=draft.Start && (!boss || draft.Role(p)==DungeonDraft.Purpose.Auto))
            .Where(p=>cuts.Any(c=>!c.before.Contains(p))).Order().OrderBy(_=>rng.Next())
            .OrderByDescending(p=>depth[p]).ToArray();
        if(goals.Length==0)return Fail("Give the floor an automatic room on a branch. A hand-drawn loop bypasses every possible lock.");
        q.Goal=goals[0];
        var path=cuts.Where(c=>!c.before.Contains(q.Goal)).OrderBy(c=>c.before.Count).ToArray();
        // Reserve one more stage for the permanent boss key. A two-room
        // quest has space for the gold gate alone.
        int count=Math.Min(path.Length,Math.Clamp(requested,1,3)+(boss?1:0));
        var stages=new List<HashSet<int>>();
        for(int i=0;i<count;i++)
        {
            var cut=path[(i+1)*path.Length/count-1];
            var previous=stages.LastOrDefault();
            var choices=cut.before.Where(p=>(previous==null || !previous.Contains(p)) &&
                    (p==draft.Start || draft.Role(p)==DungeonDraft.Purpose.Auto) && p!=q.Goal)
                .Order().OrderBy(_=>rng.Next()).OrderByDescending(p=>p!=draft.Start)
                .ThenByDescending(p=>draft.Sides(p).Length==1).ToArray();
            if(choices.Length==0)continue;
            int key=choices[0];
            q.Keys[key]=cut.edge;q.Locks.Add(cut.edge);stages.Add(cut.before);
            // At least one rune puzzle when selected. No random drops, timed
            // actions or expendable combat items are prerequisites.
            if(puzzles==2 || puzzles==1 && q.Locks.Count==1)
                q.Runes[key]=new[]{0,1,2}.OrderBy(_=>rng.Next()).ToArray();
        }
        if(q.Locks.Count==0)return Fail("Leave a room free for a key before the first lock.");
        foreach(int e in source.Doors)
            if(stages.All(c=>c.Contains(e>>8)==c.Contains(e&255)))draft.Doors.Add(e);
        q.Problem=Verify(draft,q.Goal,q.Locks,q.Keys.Keys);
        if(boss && q.Problem==null)
        {
            // The final cut was mandatory in the verified solution. Exchange it
            // for a permanent lock on every face of the arena, preserving the
            // earlier silver stages and their original rune rewards.
            q.BossKey=q.Keys.Single(k=>k.Value==q.Locks[^1]).Key;
            q.Keys.Remove(q.BossKey);q.Runes.Remove(q.BossKey);q.Locks.RemoveAt(q.Locks.Count-1);
        }
        return q;
    }

    // Given an opened-door set, all pickups in its connected component
    // remain available, even if the player skipped some. Pickups never
    // close passages. Check every possible spend, not just a winning order.
    internal static string Verify(DungeonDraft draft,int goal,IReadOnlyList<int> locks,IEnumerable<int> keys)
    {
        var sources=keys.ToHashSet();
        if(locks.Count is <1 or >12 || locks.Distinct().Count()!=locks.Count || !locks.All(draft.Doors.Contains) ||
            sources.Count!=locks.Count || !sources.IsSubsetOf(draft.Rooms) || !draft.Rooms.Contains(goal))
            return "A lock or key is missing.";
        var todo=new Queue<int>();todo.Enqueue(0);
        var visited=new HashSet<int>();
        while(todo.TryDequeue(out int opened))
        {
            if(!visited.Add(opened))continue;
            var floor=draft.Copy();
            for(int i=0;i<locks.Count;i++)if((opened&(1<<i))==0)floor.Doors.Remove(locks[i]);
            var reach=floor.Distances();
            if(opened==(1<<locks.Count)-1)
            {
                if(reach.Count!=draft.Rooms.Count)return "An unlocked room cannot be reached.";
                continue;
            }
            if(reach.ContainsKey(goal))return "A shortcut bypasses a required door.";
            int available=sources.Count(reach.ContainsKey)-System.Numerics.BitOperations.PopCount((uint)opened);
            if(available<=0)return "A key can be stranded behind a locked door.";
            bool next=false;
            for(int i=0;i<locks.Count;i++)
            {
                int e=locks[i];
                if((opened&(1<<i))!=0 || !reach.ContainsKey(e>>8) && !reach.ContainsKey(e&255))continue;
                todo.Enqueue(opened|1<<i);next=true;
            }
            if(!next)return "The next lock has no reachable approach.";
        }
        return null;
    }
}
