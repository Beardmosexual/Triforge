using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Triforge.Api;
using Triforge.Editor.Controls;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Modding;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void FrontierTest(MainWindow w,string folder,string assets,Action<string> log)
    {
        bool Has(string s)=>Environment.GetCommandLineArgs().Contains(s);
        void Check(bool ok,string message){log((ok?"PASS ":"FAIL ")+message);if(!ok)throw new Exception(message);}
        void Wait()=>Pump(Task.Delay(70));
        var before=(w.TestWorldJson(),w.TestRoomsJson,w.BookModel.ToJson(),w.DecorModel.ToJson());
        var launch=w.OpenContinent();Wait();var d=w.WorldDialog;
        Check(d.Extent.SelectedIndex==1 && d.WalkEdges.IsChecked==true && d.Locks.IsChecked==false &&
            !d.Plan.Regional && d.Plan.District.All(i=>i==0),"Varied open regions without required tool passes by default");
        d.Locks.IsChecked=true;
        Check(d.Plan.Regional,"Optional mountain passes");
        void Audit(MainWindow.Continent a)
        {
            var fields=Enumerable.Range(0,a.Hubs.Length).ToArray();
            Check(fields.Select(n=>(a.Wide(n),a.Tall(n))).Distinct().Count()==fields.Length &&
                fields.Sum(n=>a.Wide(n)*a.Tall(n))==a.Width*a.Height &&
                fields.All(n=>a.Cells(n).All(p=>a.At(p.X,p.Y)==n)),"Unique map dimensions, exact partition "+a.Width+" × "+a.Height);
            Check(a.Links.All(l=>Enumerable.Range(0,2).All(k=>{
                var p=a.Gate(l,true,0,k);var q=a.Gate(l,false,0,k);
                return a.At(p.X,p.Y)==l.A && a.At(q.X,q.Y)==l.B && a.Road.Contains(p) && a.Road.Contains(q) &&
                    Math.Abs(p.X-q.X)+Math.Abs(p.Y-q.Y)==1;
            })),"Roads meet at both border lanes");
            HashSet<int> Explore(int unlocked)
            {
                var open=new HashSet<int>{a.Home};
                bool more;
                do
                {
                    more=false;
                    foreach(var e in a.Links)
                    {
                        if(a.District[e.A]!=a.District[e.B] && Math.Max(a.District[e.A],a.District[e.B])!=unlocked)continue;
                        if(open.Contains(e.A))more|=open.Add(e.B);
                        if(open.Contains(e.B))more|=open.Add(e.A);
                    }
                }while(more);
                return open;
            }
            Check(Explore(0).Count*5>=fields.Length*3 && a.Passes.Count()==(fields.Length>=12?2:1) &&
                Enumerable.Range(0,a.District.Max()+1).All(z=>Explore(z).SetEquals(fields.Where(n=>a.District[n]==0 || a.District[n]==z))),
                $"Open heartland {Explore(0).Count} / {fields.Length}, one approach per independent frontier");
        }
        if(Has("--sweep"))
        {
            var maker=new MainWindow.ShapeWindow(w,studio:true);
            for(int c=2;c<=5;c++)for(int h=2;h<=5;h++)foreach(int sea in new[]{0,50,100})
            {
                var a=maker.PlanContinent(c,h,917*h+121*c+sea,sea,100-sea,scale:sea==100?2:1,passes:true);
                var b=maker.PlanNight(a);
                Audit(a);Audit(b);
                var s=new MainWindow.WorldSites(a,new(false,false,false,true,false),b);
                foreach(var chest in s.Chests.Where(t=>t.Tool!=null))
                    Check(a.District[chest.Region]==0 && new[]{a,b}.All(p=>p.Passes.All(e=>
                        (s.Lock(e.A,e.B)??s.Lock(e.B,e.A))!=chest.Tool || e.A!=chest.Region && e.B!=chest.Region)),
                        "No required chest on its own border map");
            }
            maker.Close();
        }
        d.Seed.Value=Has("--small-world")?1473:42173;
        d.Locks.IsChecked=false;
        Check(!d.Plan.Regional && d.Plan.Sites==null,"All roads open when disabled");
        d.Locks.IsChecked=true;
        d.Pair.IsChecked=!Has("--light-only");
        d.Extent.SelectedIndex=Has("--vast")?2:1;
        int extent=Has("--large-world")?3:Has("--small-world")?0:Has("--medium")?1:2;
        d.Down.SelectedIndex=extent;d.Across.SelectedIndex=extent==2?1:extent;
        d.Move.IsChecked=true;
        d.Campaign.IsChecked=Has("--worldcampaign");
        d.Adventure.IsChecked=Has("--adventure");
        d.Populate.IsChecked=Has("--plus-rates");
        if(Has("--living-world"))
        {
            TestCrossings(d,Check);
            d.Crossing.SelectedIndex=2;
            Check(d.Plan.Sites.Keys[0].Item==Triforge.Api.ItemId.Hookshot,"Pinned hookshot on both planes");
        }
        var plan=d.Plan;var night=d.Night;
        Check(d.Generate.IsEnabled && plan.Sites!=null,"Preview ready");
        Audit(plan);
        if(night!=null){Audit(night);Check(night.District.SequenceEqual(plan.District),"No portal bypass");}
        var sites=plan.Sites;
        Check(sites.Chests.Where(c=>c.Tool!=null).All(c=>sites.Depth[c.Region]==0),"Reachable open-world tool source");
        Check(plan.Passes.Count()==sites.Keys.Count,"One tool per pass");
        Wait();Snap(d,Path.Combine(folder,"frontiers.png"));
        d.Generate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        for(int i=0;i<2500 && d.Busy;i++)Wait();
        if(d.Failure!=null)throw d.Failure;
        Check(!d.Busy,"World complete");Pump(launch);Wait();
        int count=plan.Hubs.Length;
        void Verify(MainWindow editor,EventBook book)
        {
            var maps=editor.World.Maps.Skip(1).Take(count).ToList();
            MainWindow.WorldBatch dark=night==null?null:new(night,editor.World.Maps.Skip(1+count).ToList(),null,0);
            MainWindow.CheckAdventure(plan,maps,editor.World,book,RoomBook.FromJson(editor.TestRoomsJson),editor.DecorModel,dark);
        }
        Verify(w,w.BookModel);
        var book=w.BookModel;
        var passes=book.Events.Where(e=>e.RoadGate?.Geographic==true).ToArray();
        Check(passes.Length==sites.Keys.Count*(night==null?2:4) &&
            passes.All(e=>e.Pages.All(p=>p.Commands.Count==0)),"Physical obstacles without explanatory dialogues");
        Check(book.Events.Where(e=>e.Name.StartsWith("Road · ")).All(e=>e.Pages.Count==1 &&
            e.Pages[0].Trigger==EventTrigger.Touch && e.RoadGate==null),"Ordinary road transitions separate from the passes");
        if(d.Campaign.IsChecked==true)
            Check(w.World.Maps.Skip(1).All(m=>m.Campaign?.Quiet==true) && (sites.Keys.All(t=>t.Family>0) || sites.RoadRewards.Count>0) &&
                book.Events.Where(e=>e.Map.StartsWith("map:")).All(e=>e.RoadGate==null || e.RoadGate.Geographic),"Dungeon tools unlock passes without repeated entry prompts");
        foreach(var e in book.Events.Where(e=>e.Name.StartsWith("Chest · ") || e.RoadGate!=null))
            log($"POINT {e.Map} {e.X},{e.Y} {e.Name} {e.RoadGate?.Tool} {e.RoadGate?.Face}");
        void Reject(Action<EventBook> damage,string message)
        {
            var broken=EventBook.FromJson(book.ToJson());damage(broken);
            try{Verify(w,broken);}catch(InvalidOperationException){Check(true,message);return;}
            Check(false,message);
        }
        Reject(b=>b.Events.First(e=>e.RoadGate?.Geographic==true).RoadGate=null,"Reject missing rock or post");
        Reject(b=>{
            var gate=b.Events.First(e=>e.Name.StartsWith("Road · ") && (e.Pages[0].Item>=0 || e.Pages[0].GearFamily>0)).Pages[0];
            gate.Item=-1;gate.GearFamily=0;
        },"Reject unlocked bypass");
        Check(w.Save(),"Save");
        var after=(w.TestWorldJson(),w.TestRoomsJson,w.BookModel.ToJson(),w.DecorModel.ToJson());
        Pump(w.UndoStep(true));Wait();
        Check(before==(w.TestWorldJson(),w.TestRoomsJson,w.BookModel.ToJson(),w.DecorModel.ToJson()),"Undo");
        Pump(w.UndoStep(false));Wait();
        Check(after==(w.TestWorldJson(),w.TestRoomsJson,w.BookModel.ToJson(),w.DecorModel.ToJson()),"Redo");
        var reload=new MainWindow(new GameDataChoice("Test","",assets)){Width=1400,Height=860};
        reload.Show();Pump(reload.Ready);Pump(reload.Open(reload.OpenNode));Wait();
        Check(after==(reload.TestWorldJson(),reload.TestRoomsJson,reload.BookModel.ToJson(),reload.DecorModel.ToJson()),"Reopen");
        Verify(reload,reload.BookModel);
        var terrain=System.Text.Json.JsonSerializer.Deserialize<FieldTerrain.Book>(reload.DecorModel.ToJson());
        var borders=OpenBorders.Build(reload.World,reload.BookModel,terrain).Paths;
        var grid=OpenBorders.Addresses(reload.World,reload.BookModel);
        Check(reload.World.Maps.Skip(1).Select((m,i)=>m.Region?.District==plan.District[i%count]).All(b=>b),
            "Both planes keep the district partition");
        Check(borders.Count>0 && borders.All(pair=>grid[pair.Key.map].District==grid[pair.Value.Map].District),
            $"{borders.Count} dry edge lanes inside districts, no passage around a frontier");
        Check(borders.All(pair=>borders.TryGetValue((pair.Value.Map,(Facing)((int)pair.Key.side^1),pair.Key.along),out var back)
            && back.Map==pair.Key.map),"Every dry edge lane returns along the matching coordinate");
        foreach(var pair in borders.Where(pair=>pair.Key.along>5 && borders.ContainsKey((pair.Key.map,pair.Key.side,pair.Key.along-1)) &&
            borders.ContainsKey((pair.Key.map,pair.Key.side,pair.Key.along+1))).GroupBy(pair=>pair.Key.side).Select(g=>g.First()))
            log($"BORDER {pair.Key.map:X} {pair.Key.side} {pair.Key.along} to {pair.Value.Map:X} at {pair.Value.X} {pair.Value.Y}");
        foreach(var key in passes.Select(e=>e.Map).Distinct())
        {
            int id=reload.World.Maps.Single(m=>EventBook.FieldKey(m.Id)==key).Id;
            Pump(reload.Open(Find(reload.Maps,MapKind.Field,id)));Wait();
            SavePng(Bitmaps.From(reload.OpenPicture.Picture),Path.Combine(folder,$"field-{id}.png"));
            log("FIELD "+id+" "+reload.World.Map(id).Width+" "+reload.World.Map(id).Height);
        }
        reload.Close();
    }
}
