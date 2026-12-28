using Avalonia.Controls;
using Avalonia.Interactivity;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Modding;
using Level=Triforge.Editor.Views.MainWindow.DungeonWindow.Level;
using Edge=Triforge.Editor.Engine.DungeonKeys.Edge;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void KeyTest(MainWindow w,string folder,string assets,Action<string> log)
    {
        void Check(bool ok,string text){log((ok?"PASS ":"FAIL ")+text);if(!ok)throw new Exception(text);}
        void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Wait()=>Pump(Task.Delay(110));
        string FileFor(string name)=>Path.Combine(folder,name+".png");
        Level Floor(DungeonDraft plan,int seed,int bank=2)=>new(2-bank,bank,plan,
            plan.Furnish(new(seed,80,0,40,0,0),0,new byte[14],[],_=>0));
        var bad=new DungeonDraft(0x77,[],[1]);bad.Paint(0x67,0x77);bad.Paint(0x78,0x77);
        var graph=new DungeonKeys.Graph([Floor(bad,15)]);
        var left=Edge.Between(0x277,0x267);var right=Edge.Between(0x277,0x278);
        var two=new Dictionary<Edge,RoomDoorType>{{left,RoomDoorType.SmallKey},{right,RoomDoorType.SmallKey}};
        Check(graph.Verify(two,new(){{0x277,ReceiptId.SmallKey},{0x278,ReceiptId.SmallKey}}).Error!=null,
            "Reject a solvable plan where spending the first key north strands the player");
        Check(graph.Verify(new(){{left,RoomDoorType.BigKey}},new(){{0x267,ReceiptId.BigKey}}).Error!=null,
            "Reject the boss key behind its own lock");
        Check(graph.Verify(new(){{left,RoomDoorType.BigKey},{right,RoomDoorType.BigKey}},new(){{0x277,ReceiptId.BigKey}}).Error==null,
            "One permanent boss key opens multiple doors");
        graph.Falls.Add((0x277,0x267));
        Check(graph.Verify(new(){{left,RoomDoorType.SmallKey}},new(){{0x277,ReceiptId.SmallKey}}).Error!=null,
            "Reject a drop that strands a player who skipped the key chest");
        // Replay independently, flooding the actual rooms for every possible spend.
        int Replay(List<Level> levels,DungeonKeys.Result route)
        {
            var g=new DungeonKeys.Graph(levels);
            var silver=route.Locks.Where(e=>e.Value==RoomDoorType.SmallKey).Select(e=>e.Key).ToList();
            var seen=new HashSet<int>();
            void Visit(int mask)
            {
                if(!seen.Add(mask))return;
                var reached=new HashSet<int>{g.Start};var todo=new Queue<int>();todo.Enqueue(g.Start);
                int keys=0;bool gold=false;
                while(todo.TryDequeue(out int p))
                {
                    if(route.Chests.TryGetValue(p,out var item))
                    {
                        if(item==ReceiptId.SmallKey)keys++;
                        if(item==ReceiptId.BigKey && !gold){gold=true;foreach(int room in reached)if(room!=p)todo.Enqueue(~room);}
                    }
                    foreach(int q in g.Near[p<0?~p:p])
                    {
                        if(reached.Contains(q))continue;
                        var e=Edge.Between(p<0?~p:p,q);
                        if(route.Locks.TryGetValue(e,out var kind) &&
                            (kind==RoomDoorType.BigKey?!gold:(mask&(1<<silver.IndexOf(e)))==0))continue;
                        reached.Add(q);todo.Enqueue(q);
                    }
                }
                int spent=System.Numerics.BitOperations.PopCount((uint)mask);
                if(spent>keys)throw new Exception("Negative key inventory");
                bool step=false;
                for(int i=0;i<silver.Count && keys>spent;i++)
                    if((mask&(1<<i))==0 && (reached.Contains(silver[i].A) || reached.Contains(silver[i].B)))
                    {Visit(mask|1<<i);step=true;}
                if(!step && (reached.Count!=g.Rooms.Count || spent!=silver.Count))throw new Exception("Dead end in real rooms");
            }
            Visit(0);return seen.Count;
        }
        int states=0;
        for(int seed=0;seed<120;seed++)
        {
            var draft=new DungeonDraft(0x77,[],[1]);
            draft.Generate(seed,8+seed%30,seed*11%101,seed*23%101);
            var f=Floor(draft,seed);
            int last=draft.Distances().MaxBy(x=>x.Value).Key;
            f.Rooms[last]=f.Rooms[last] with {Trial=new DungeonTrial(TrialKind.Boss,seed,0)};
            var route=DungeonKeys.Plan([f],seed%2,seed);
            if(route.Error!=null || route.Boss!=draft.Sides(last).Length || route.States!=Replay([f],route))
                throw new Exception("Route "+seed+" "+route.Error);
            states+=route.States;
        }
        Check(true,$"120 layouts with branching paths and loops, {states} independently replayed door states");
        var big=new List<Level>();
        for(int i=0;i<6;i++)
        {
            var plan=new DungeonDraft(0x77,[],[1]);plan.Generate(i,48,70,45);
            var f=Floor(plan,i,i+2);
            if(i>0)
            {
                var prev=big.Last();int far=prev.Draft.Distances().MaxBy(x=>x.Value).Key;
                prev.Ways[far]=f.Id(0x77);f.Ways[0x77]=prev.Id(far);
            }
            big.Add(f);
        }
        var full=DungeonKeys.Plan(big,1,42);
        Check(full.Error==null && full.Small>2 && full.States==Replay(big,full),
            $"Six floors with 288 rooms, {full.Small} locks and {full.States} legal door states");
        w.DecorModel.Depth.Clear();Pump(w.Open(w.Find(MapKind.Field,1)));Wait();
        var prior=w.TestRoomsJson;var script=w.BookModel.ToJson();
        w.StartDungeonSketch();var d=w.DungeonTool;
        void Ready(){Pump(d.Pending);Wait();}
        Ready();d.PlaceName.Text="The Amber Labyrinth";d.Seed.Value=576;
        d.Sliders["Rooms"].Value=20;d.Adventure.SelectedIndex=1;d.LockMode.SelectedIndex=1;Ready();
        Check(d.ApplyButton.IsEnabled && d.KeyRoute.Small>=2 && d.KeyRoute.Boss>=1,"Adventure adds both kinds of locks. "+d.Notice);
        var sample=d.KeyRoute;
        var pick=sample.Chests.Single(t=>t.Value==ReceiptId.BigKey).Key&255;
        d.Inspect(pick);Ready();Click(d.FitButton);Wait();Snap(d,FileFor("keys"));
        d.LockMode.SelectedIndex=2;Ready();
        Check(d.KeyRoute.Small==0 && d.KeyRoute.Boss>0 && d.KeyRoute.Chests.Count==1,"Boss key only");
        d.LockMode.SelectedIndex=3;Ready();
        Check(d.KeyRoute.Locks.Count==0 && d.Chambers.Values.All(ch=>ch.Key==null),"Open doors leaves no key chests");
        d.LockMode.SelectedIndex=1;Ready();
        Check(sample.Locks.SequenceEqual(d.KeyRoute.Locks) && sample.Chests.SequenceEqual(d.KeyRoute.Chests),"Seed replays keys and doors");
        d.Direction.SelectedIndex=1;d.FloorCount.Value=2;Ready();
        Check(d.KeyRoute.Error==null && d.KeyRoute.States==Replay(d.Levels,d.KeyRoute) && d.KeyRoute.Boss>0 &&
            d.Levels.Any(f=>f.Rooms.Values.Any(c=>c.Trial?.Kind==TrialKind.Drop)),"Stairs, drops and key routes agree");
        void CheckRooms(bool snapshots)
        {
            foreach(var f in d.Levels)
            foreach(var (p,r) in f.Rooms)
            {
                var task=GameEngine.Room(f.Id(p),r.Header,r.Shape);Pump(task);
                var pic=task.Result;var reason=f.Draft.CheckPaths(p,r,pic.Attributes,false);
                if(reason!=null || !pic.ByTheGame)
                {
                    using var error=Controls.Bitmaps.From(pic.Picture);SavePng(error,FileFor("blocked"));
                    throw new Exception($"Room {f.Id(p):X} {r.Name} {r.Architecture} {r.Key} {reason}");
                }
                if(snapshots && r.Architecture!=null && !File.Exists(FileFor(r.Architecture)))
                {using var b=Controls.Bitmaps.From(pic.Picture);SavePng(b,FileFor(r.Architecture));}
                foreach(var door in r.Shape.Doors.SelectMany(ds=>ds))
                {
                    var edge=Edge.Between(f.Id(p),f.Id(DungeonDraft.Next(p,(int)door.Side)));
                    if(door.DoorType!=d.KeyRoute.Locks.GetValueOrDefault(edge,RoomDoorType.Normal))
                        throw new Exception("Mismatched lock "+edge);
                }
            }
        }
        CheckRooms(false);Check(true,"Native floor routes to doors and keys in all 40 adventure chambers");
        d.FloorCount.Value=1;d.Adventure.SelectedIndex=0;d.Sliders["Enemies"].Value=100;d.Sliders["Treasure"].Value=100;
        for(int s=4;s<=9;s++)
        {
            d.Style.SelectedIndex=s;Ready();CheckRooms(true);
            Check(d.Chambers.Values.Any(r=>r.Prize!=null && r.Key!=null),"Original loot, guard positions and key approaches in "+DungeonArchitecture.Styles[s-1]);
        }
        d.Style.SelectedIndex=0;d.Sliders["Enemies"].Value=0;d.Sliders["Treasure"].Value=0;d.Sliders["Details"].Value=0;
        Click(d.ClearButton);Ready();
        int start=d.Plan.Start;
        d.Plan.Paint(start+1,start);d.Plan.Paint(start+2,start+1,DungeonDraft.Purpose.Boss);
        d.Inspect(start+1);Ready();
        Check(d.KeyRoute.Small==1 && d.KeyRoute.Boss==1 && d.Chambers[start].Key==ReceiptId.SmallKey &&
            d.Chambers[start+1].Key==ReceiptId.BigKey,"Three-room silver to gold progression");
        var line=d.Levels.Single();
        CheckRooms(false);Check(w.TestRoomsJson==prior && w.BookModel.ToJson()==script,"Preview does not change the project");
        Click(d.ApplyButton);Ready();Check(d.Accepted,"Commit locked dungeon. "+d.Notice);Pump(w.DungeonFinished);Wait();
        foreach(var (cell,ch) in line.Rooms)
        {
            int id=line.Id(cell);
            Check(w.RoomModel.Get(id).SameAs(ch.Shape) && w.RoomEventsModel.ChestsOf(id).Select(c=>c.Item).SequenceEqual(ch.Loot.Select(k=>(int)k)),
                $"Saved {id:X} {ch.Key} {string.Join(" ",ch.Shape.Doors.SelectMany(list=>list).Select(t=>t.Side+" "+t.DoorType))}");
        }
        var saved=w.TestRoomsJson;var events=w.BookModel.ToJson();
        Pump(w.UndoStep(true));Wait();Check(w.TestRoomsJson==prior && w.BookModel.ToJson()==script,"Undo restores original rooms and events");
        Pump(w.UndoStep(false));Wait();Check(w.TestRoomsJson==saved && w.BookModel.ToJson()==events,"Redo restores doors and chests");
        Check(w.Save(),"Save key project");
        var reload=new MainWindow(new GameDataChoice("Test","",assets)){Width=1400,Height=860};
        reload.Show();Pump(reload.Ready);Pump(reload.Open(reload.OpenNode));Wait();
        Check(reload.BookModel.ToJson()==events && reload.TestRoomsJson==saved &&
            line.Rooms.All(k=>reload.RoomEventsModel.ChestsOf(line.Id(k.Key)).Select(c=>c.Item).SequenceEqual(k.Value.Loot.Select(t=>(int)t))),
            "Reopen preserves the boss, locks and both key receipts");
        reload.Close();
    }
}
