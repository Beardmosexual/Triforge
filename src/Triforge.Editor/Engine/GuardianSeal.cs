using Triforge.Api;
using Triforge.Modding;
using Level=Triforge.Editor.Views.MainWindow.DungeonWindow.Level;
using Edge=Triforge.Editor.Engine.DungeonKeys.Edge;

namespace Triforge.Editor.Engine;

internal static class GuardianSeal
{
    // Use only a permanent local item the player already had to use on the
    // way here. Prove keys again and look for bypasses via stairs or drops.
    // Campaign vaults use their own verified item chain and physical seals.
    internal static void Plan(IReadOnlyList<Level> floors)
    {
        if(floors.Count==0 || floors.Any(f=>f.Quest!=null) ||
            !floors.Any(f=>f.Rooms.Values.Any(r=>r.Gear.HasValue)))return;
        var graph=new DungeonKeys.Graph(floors);
        var gates=new Dictionary<Edge,ItemId>();
        var tools=new Dictionary<ItemId,int>();
        foreach(var (id,r) in graph.Rooms)
        {
            if(r.Gear is {} gear && !tools.TryAdd(gear,id))return;
            if(r.Passage is not {} p)continue;
            int to=(id&~255)|DungeonDraft.Next(id&255,p.Side);
            if(!gates.TryAdd(Edge.Between(id,to),p.Tool))return;
        }
        if(gates.Count==0 || DungeonItems.Proof(graph,floors,gates,tools).Error!=null)return;
        // Let a lieutenant teach the item mechanic on some routes. Limit
        // the floor group to one test and never pick an unproven alternative.
        bool teach=graph.Boss>=0 && (uint)graph.Rooms[graph.Boss].Trial.Seed%3==0;
        var preferred=teach?TrialKind.Champion:TrialKind.Boss;
        foreach(var (id,r) in graph.Rooms.OrderByDescending(p=>p.Value.Trial?.Kind==preferred).ThenBy(p=>p.Key))
        {
            if(r.Trial?.Kind is not (TrialKind.Champion or TrialKind.Boss) || r.Trial.Foe<0 ||
                GuardianStyle.Find(r.Regent)==null || r.Ward!=null || r.Gear!=null || r.Passage!=null)continue;
            foreach(var (tool,chest) in tools)
            {
                if(tool is not (ItemId.Hammer or ItemId.Hookshot))continue;
                var reached=ReachWithout(graph,gates,tool);
                if(reached.Contains(id) || !reached.Contains(chest))continue;
                floors.Single(f=>f.Bank==(id>>8)).Rooms[id&255]=r with {Ward=tool,Trial=r.Trial with {Seal=tool}};
                return;
            }
        }
    }
    internal static HashSet<int> ReachWithout(DungeonKeys.Graph graph,Dictionary<Edge,ItemId> gates,ItemId tool)
    {
        var reached=new HashSet<int>{graph.Start};var todo=new Queue<int>();todo.Enqueue(graph.Start);
        while(todo.TryDequeue(out int from))
        {
            foreach(int to in graph.Near[from])
                if(gates.GetValueOrDefault(Edge.Between(from,to))!=tool && reached.Add(to))todo.Enqueue(to);
            foreach(var drop in graph.Falls)
                if(drop.From==from && graph.Rooms.ContainsKey(drop.To) && reached.Add(drop.To))todo.Enqueue(drop.To);
        }
        return reached;
    }
    internal static void Write(EventBook book,int id,DungeonTrial trial)
    {
        if(trial.Kind is not (TrialKind.Champion or TrialKind.Boss) ||
            trial.Seal is not (ItemId.Hookshot or ItemId.Hammer))return;
        var tool=trial.Seal.Value;
        for(int lane=0;lane<2;lane++)
        {
            var e=new ScriptEvent{Id=book.NewEventId(),Map=EventBook.MapKey(true,id),
                Name=trial.Title+" · shield",X=VaultLayout.WardX+lane,Y=VaultLayout.WardY,RoadGate=new(tool,1,lane)};
            var p=e.Pages[0];p.Trigger=EventTrigger.Action;p.Priority=EventPriority.Below;
            p.Commands.Add(EventCommand.Say(tool==ItemId.Hammer?
                "Face north and pound a peg with the Hammer to break the shield.":
                "Face north and cross to the post with the Hookshot to break the shield."));
            e.Pages.Add(new EventPage{Trigger=EventTrigger.Call,Priority=EventPriority.Below,SelfSwitch="A"});
            book.Events.Add(e);
        }
    }
}
