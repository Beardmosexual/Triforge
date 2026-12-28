using Avalonia.Controls;
using Avalonia.Interactivity;
using Triforge.Api;
using Triforge.Modding;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Level=Triforge.Editor.Views.MainWindow.DungeonWindow.Level;
using Edge=Triforge.Editor.Engine.DungeonKeys.Edge;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void DungeonItemTest(MainWindow w,string folder,string assets,Action<string> log)
    {
        void Check(bool ok,string test){log((ok?"PASS ":"FAIL ")+test);if(!ok)throw new Exception(test);}
        void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Wait()=>Pump(Task.Delay(100));
        string P(string name)=>Path.Combine(folder,name+".png");
        Pump(w.Open(w.Find(MapKind.Field,1)));Wait();var before=w.TestRoomsJson;var events=w.BookModel.ToJson();
        w.StartDungeonSketch();var d=w.DungeonTool;
        void Ready(){Pump(d.Pending);Wait();}
        Ready();d.PlaceName.Text="The Sunken Forge";d.Seed.Value=572;d.Sliders["Rooms"].Value=20;
        d.Sliders["Loops"].Value=12;d.Adventure.SelectedIndex=1;Ready();
        var floor=d.Levels[0];
        var sample=floor.Rooms.Values.First();
        var slots=floor.Rooms.Values.SelectMany(r=>r.Shape.Doors[2]).GroupBy(k=>(int)k.Side).ToDictionary(k=>k.Key,k=>k.First().Position);
        int processed=0;
        void Walk(Level f,int p,string shot=null)
        {
            var r=f.Rooms[p];
            var task=GameEngine.Room(f.Id(p),r.Header,r.Shape);Pump(task);var pic=task.Result;
            string issue=f.Draft.CheckPaths(p,r,pic.Attributes,false);
            if(issue!=null || !pic.ByTheGame || shot!=null)
            {
                if(r.Trial!=null)MainWindow.DungeonWindow.TrialPreview(pic.Picture,r.Trial);
                if(r.Passage!=null)MainWindow.DungeonWindow.PassagePreview(pic.Picture,r.Passage);
                using var bitmap=Controls.Bitmaps.From(pic.Picture);SavePng(bitmap,P(issue!=null?"blocked":shot??"error"));
            }
            if(issue!=null || !pic.ByTheGame)throw new Exception($"{f.Id(p):X} {r.Name} {r.Architecture} {r.Passage} {issue}");
            processed++;
        }
        var guards=floor.Rooms.Values.Sum(r=>r.Guards.Count);
        Check(guards>=10 && floor.Rooms.Values.Where(r=>r.Trial?.Combat==true || r.Trial?.Kind is TrialKind.Merchant or TrialKind.Prisoner or TrialKind.Reward or TrialKind.Hoard).All(r=>r.Guards.Count==0),
            $"Adventure mix places {guards} roaming enemies outside arenas, shops and safe rooms");
        foreach(var (p,r) in floor.Rooms)Walk(floor,p);
        Check(d.ApplyButton.IsEnabled,"Adventure walking routes");
        d.Sliders["Enemies"].Value=0;Ready();
        Check(d.Chambers.Values.All(r=>r.Guards.Count==0),"Zero enemies is respected");
        d.Sliders["Enemies"].Value=66;d.Adventure.SelectedIndex=0;d.RoomSize.SelectedIndex=1;Ready();
        Check(d.Chambers.Values.Count(c=>c.Passage!=null)==2 && d.Chambers.Values.Count(c=>c.Gear!=null)==2,"Two different item crossings and two chests");
        string Markers()=>string.Join("|",d.Chambers.Select(k=>$"{k.Key}/{k.Value.Gear}/{k.Value.Passage}"));
        var marks=Markers();
        d.Inspect(d.Chambers.First(k=>k.Value.Passage?.Tool==ItemId.Hookshot).Key);Click(d.FitButton);Ready();Snap(d,P("items"));
        foreach(var (p,r) in d.Chambers)Walk(d.Levels[0],p,r.Architecture);
        Check(d.Chambers.Values.Any(r=>r.Architecture=="Side chamber"),"Smaller side chambers with near-door treasure");
        d.InteriorItems.SelectedIndex=3;Ready();Check(d.Chambers.Values.All(r=>r.Gear==null && r.Passage==null),"Item gates disabled");
        d.InteriorItems.SelectedIndex=0;Ready();Check(Markers()==marks,"Identical seed restores crossings and chests");
        int layouts=0,states=0;
        for(int n=0;n<96;n++)
        {
            var plan=new DungeonDraft(0x77,[],[1]);plan.Generate(n,6+n%24,n*13%101,n*3%91);
            var opt=new DungeonDraft.Settings(n,70,45,40,0,0);
            var f=new Level(0,2,plan,plan.Furnish(opt,sample.Shape.FloorByte,sample.Header,[],s=>slots[s]));
            var locks=DungeonKeys.Apply([f],n%2,n);
            DungeonItems.Populate([f],0,1,opt,[]);
            var g=new DungeonKeys.Graph([f]);
            var gates=new Dictionary<Edge,ItemId>();var items=new Dictionary<ItemId,int>();
            foreach(var (p,r) in f.Rooms)
            {
                if(r.Passage is {} v)gates.Add(Edge.Between(f.Id(p),f.Id(DungeonDraft.Next(p,v.Side))),v.Tool);
                if(r.Gear is {} gear)items.Add(gear,f.Id(p));
                if(n<6 || r.Passage!=null && n<26)Walk(f,p);
            }
            var proof=DungeonItems.Proof(g,[f],gates,items);
            if(locks.Error!=null || proof.Error!=null || gates.Count!=items.Count)throw new Exception($"Failed item route {n} {proof.Error}");
            states+=proof.States;if(gates.Count>0)layouts++;
        }
        Check(layouts>70,$"96 seeded maps, {layouts} with safe crossings, {states} reachable lock states");
        for(int mask=1;mask<16;mask++)
        {
            int side=Enumerable.Range(0,4).First(i=>(mask&(1<<i))!=0);
            foreach(int through in Enumerable.Range(0,4).Where(i=>(mask&(1<<i))!=0))
            foreach(var item in new[]{ItemId.Hammer,ItemId.Hookshot})
            {
                int origin=DungeonDraft.Next(0x77,side);
                var draft=new DungeonDraft(origin,[],[]);draft.Paint(0x77,origin);
                for(int i=0;i<4;i++)if((mask&(1<<i))!=0)draft.Paint(DungeonDraft.Next(0x77,i),0x77);
                var opt=new DungeonDraft.Settings(mask,80,0,100,0,0);
                var f=new Level(0,2,draft,draft.Furnish(opt,sample.Shape.FloorByte,sample.Header,[],s=>slots[s]));
                f.Rooms[0x77]=f.Rooms[0x77] with {Passage=new(item,through)};
                DungeonRooms.Arrange(f,1,opt,[]);Walk(f,0x77,mask==15?item+"-"+through:null);
            }
        }
        Check(true,$"All 64 tool and doorway combinations with closed and open routes, {processed} native renders");
        var line=new DungeonDraft(0x77,[],[1]);line.Paint(0x78,0x77);line.Paint(0x79,0x78);line.Paint(0x7a,0x79);
        var test=new Level(0,2,line,line.Furnish(new(5,40,0,0,0,0),sample.Shape.FloorByte,sample.Header,[],s=>slots[s]));
        var graph=new DungeonKeys.Graph([test]);var gate=Edge.Between(0x278,0x279);
        Dictionary<Edge,ItemId> block=new(){{gate,ItemId.Hookshot}};
        Check(graph.Verify([],[],block,new Dictionary<ItemId,int>{{ItemId.Hookshot,0x27a}}).Error!=null,"Reject a Hookshot behind its own gap");
        block.Add(Edge.Between(0x277,0x278),ItemId.Hammer);
        Check(graph.Verify([],[],block,new Dictionary<ItemId,int>{{ItemId.Hookshot,0x277},{ItemId.Hammer,0x279}}).Error!=null,"Reject a circular item dependency");
        Level CampaignFloor(int index)
        {
            var p=new DungeonDraft(0x77,[],[1]);for(int i=1;i<=6;i++)p.Paint(0x77+i,0x76+i);
            return new(0,2+index,p,p.Furnish(new(8,60,0,0,0,0),sample.Shape.FloorByte,sample.Header,[],s=>slots[s])){Chapter=index};
        }
        Level[] series=[CampaignFloor(0),CampaignFloor(1),CampaignFloor(2)];
        DungeonItems.Populate(series,0,0,new(8,60,0,0,0,0),[],campaign:[ItemId.None,ItemId.Hammer,ItemId.Hookshot]);
        Check(series.SelectMany(q=>q.Rooms.Values).All(r=>r.Gear==null) &&
            !series[0].Rooms.Values.Any(r=>r.Passage!=null) &&
            series[1].Rooms.Values.Single(r=>r.Passage!=null).Passage.Tool==ItemId.Hammer &&
            series[2].Rooms.Values.Count(r=>r.Passage!=null)==2,
            "Reserve future campaign rewards and only reuse gear from defeated guardians");
        var blockFuture=CampaignFloor(0);
        DungeonItems.Populate([blockFuture],0,0,new(8,60,0,0,0,0),[],reserved:[ItemId.Hammer,ItemId.Hookshot],required:[ItemId.Hookshot]);
        Check(blockFuture.Rooms.Values.All(r=>r.Gear==null) &&
            blockFuture.Rooms.Values.Single(r=>r.Passage!=null).Passage.Tool==ItemId.Hookshot,
            "A required overworld road tool can be reused without granting the next one");
        d.LockMode.SelectedIndex=3;d.Sliders["Enemies"].Value=0;d.Sliders["Treasure"].Value=0;
        Click(d.ClearButton);Ready();for(int i=1;i<7;i++)d.Plan.Paint(d.Plan.Start+i,d.Plan.Start+i-1);
        d.Inspect(d.Plan.Start);Ready();var placed=d.Levels.Single();
        Check(placed.Rooms.Values.Count(r=>r.Passage!=null)==2,"Both crossings on a simple progression");
        foreach(var (p,r) in placed.Rooms)
        {
            Walk(placed,p,"saved-"+placed.Id(p).ToString("X"));
            var chest=r.Shape.Objects[0].FirstOrDefault(RoomObjectBytes.IsChest);
            log($"PLACED {placed.Id(p):X} gear {r.Gear} at {chest.X/2},{chest.Y/2} crossing {r.Passage}");
        }
        Check(w.TestRoomsJson==before && w.BookModel.ToJson()==events,"No edits during preview");
        Click(d.ApplyButton);Ready();Check(d.Accepted,"Commit item route. "+d.Notice);Pump(w.DungeonFinished);Wait();
        var saved=w.TestRoomsJson;var savedEvents=w.BookModel.ToJson();
        Check(w.BookModel.Events.Count(e=>e.DungeonGate!=null && e.Map.StartsWith("room:"))==4,"Two persistent event lanes per gate");
        Pump(w.UndoStep(true));Wait();Check(w.TestRoomsJson==before && w.BookModel.ToJson()==events,"Undo items and all gate events");
        Pump(w.UndoStep(false));Wait();Check(w.TestRoomsJson==saved && w.BookModel.ToJson()==savedEvents,"Redo items and events");
        Check(w.Save(),"Save test copy");
        var reload=new MainWindow(new GameDataChoice("Test","",assets)){Width=1400,Height=860};
        reload.Show();Pump(reload.Ready);Pump(reload.Open(reload.OpenNode));Wait();
        Check(reload.BookModel.ToJson()==savedEvents && reload.TestRoomsJson==saved &&
            placed.Rooms.All(k=>reload.RoomEventsModel.ChestsOf(placed.Id(k.Key)).Select(c=>c.Item).SequenceEqual(k.Value.Loot.Select(t=>(int)t))),
            "Reopen restores both native tool receipts and every crossing");
        reload.Close();
    }
}
