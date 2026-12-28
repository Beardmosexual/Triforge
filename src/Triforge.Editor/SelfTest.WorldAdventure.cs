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
    private static void AdventureTest(MainWindow w,string folder,string assets,Action<string> log)
    {
        void Check(bool ok,string message){log((ok?"PASS ":"FAIL ")+message);if(!ok)throw new Exception(message);}
        void Wait()=>Pump(Task.Delay(90));
        var before=(w.TestWorldJson(),w.TestRoomsJson,w.BookModel.ToJson(),w.DecorModel.ToJson());
        var launch=w.OpenContinent();Wait();var d=w.WorldDialog;d.Extent.SelectedIndex=0;d.Locks.IsChecked=true;
        bool big=Environment.GetCommandLineArgs().Contains("--large-world");
        bool tiny=Environment.GetCommandLineArgs().Contains("--small-world");
        d.Across.SelectedIndex=d.Down.SelectedIndex=big?3:tiny?0:1;
        d.Seed.Value=big?118002:tiny?1473:42173;
        bool paired=Environment.GetCommandLineArgs().Contains("--paired-adventure");
        bool extras=Environment.GetCommandLineArgs().Contains("--plus-rates");
        bool gear=!Environment.GetCommandLineArgs().Contains("--no-gear");
        d.Gear.IsChecked=gear;
        bool puzzles=gear && !Environment.GetCommandLineArgs().Contains("--no-puzzles");
        d.Puzzles.IsChecked=puzzles;
        d.Pair.IsChecked=paired;d.Adventure.IsChecked=true;
        d.Move.IsChecked=true;d.Locals.IsChecked=true;d.Populate.IsChecked=extras;d.TitleBox.Text="Wayfarer";Wait();
        if(Environment.GetCommandLineArgs().Contains("--living-world"))TestCrossings(d,Check);
        var a=d.Plan;
        Check(d.Generate.IsEnabled && a.Sites!=null,"Adventure preview");
        var sites=a.Sites;
        log(sites.Summary);
        Check(puzzles?sites.Keys[0].Family==EnchantedRoad.Ice && sites.Chests[0].Region==a.Home:
            sites.Keys.All(k=>k.Family==0),"Enchanted road toggle and first ice chest");
        if(Environment.GetCommandLineArgs().Contains("--enchanted-roads"))PuzzleRoutes(w,log);
        Snap(d,Path.Combine(folder,"adventure.png"));
        Check(sites.Lots.Any(l=>l.Kind==0) && sites.Lots.Any(l=>l.Kind==1) && sites.Lots.Any(l=>l.Kind==4) &&
            sites.Lots.Any(l=>l.Kind==5) && sites.Keys.Count>=2,"Homes, shops, cave, dungeon and progression");
        d.Generate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        for(int i=0;i<1200 && d.Busy;i++)Wait();
        if(d.Failure!=null)throw d.Failure;
        Check(!d.Busy,"World population completed");Pump(launch);Wait();
        var maps=w.World.Maps.Skip(1).Take(a.Hubs.Length).ToList();
        MainWindow.WorldBatch Night(MainWindow editor)=>paired?new(d.Night,editor.World.Maps.Skip(1+maps.Count).ToList(),null,0):null;
        var rooms=RoomBook.FromJson(w.TestRoomsJson);
        var book=w.BookModel;
        MainWindow.CheckAdventure(a,maps,w.World,book,rooms,w.DecorModel,Night(w));
        if(Environment.GetCommandLineArgs().Contains("--living-world"))TestUnlockedEdges(w,Check,log);
        Check(rooms.Places.Any(p=>p.RockWalls) && rooms.Places.Any(p=>p.Kind==Triforge.Modding.PlaceKind.Dungeon),
            $"Attached {rooms.Rooms.Count} rooms in {rooms.Places.Count} places");
        Check(book.Events.Count(e=>e.Pages.Any(p=>p.Commands.Any(c=>c.Op=="displayware")))>=3*sites.Settlements.Count,
            "Every shop displays three wares");
        Check(book.Events.Any(e=>e.Villager!=null),"Generated residents");
        if(paired)
        {
            var charms=sites.Chests.Where(c=>c.Charm!=0).ToArray();
            Check(charms.Select(c=>c.Charm).Order().SequenceEqual(new[]{1,2}) &&
                charms.All(c=>c.Tool==null && c.Relic<0) &&
                sites.Chests.Any(c=>c.Prize==ReceiptId.MoonPearl && sites.Depth[c.Region]==0),
                "Both charms are optional and the Moon Pearl is in the unlocked Light World");
            var dark=Night(w).Fields;
            Check(dark.Sum(m=>m.FormDens?.Count??0)==2 && charms.All(c=>
                dark[c.Region].FormDens?.Count(d=>d.Kind==c.Charm)==1),
                "One den for each reachable Light World charm across the local portal");
            bool validStrikes=true;
            for(int seed=0;seed<36;seed++)
            {
                var den=new FormDen(1,4,4,seed);
                validStrikes&=Enumerable.Range(0,3).Select(den.Next).Distinct().Count()==3;
                for(int step=0;step<3;step++)
                {
                    int target=den.Next(step);
                    var (x,y)=den.Pad(target);
                    validStrikes&=den.Matches(step,target==den.Roots,x,y+18,0) &&
                        !den.Matches(step,target!=den.Roots,x,y+18,0) &&
                        !den.Matches(step,target==den.Roots,x,y+18,1);
                }
            }
            Check(validStrikes,"Rune orders, wolf strikes, facing and pairs");
            Check(DarkForms.Resolve(true,false,0)==DarkForms.Body.Bunny &&
                DarkForms.Resolve(true,true,0)==DarkForms.Body.Human &&
                DarkForms.Resolve(true,true,7)==DarkForms.Body.Wolf &&
                DarkForms.Resolve(true,false,11)==DarkForms.Body.Crow &&
                DarkForms.Resolve(true,false,8)==DarkForms.Body.Bunny &&
                DarkForms.Resolve(false,false,11)==DarkForms.Body.Human,"World, ownership and charm priority");
        }
        var drops=sites.Chests.Where(c=>c.Relic>=0).ToList();
        Check(gear?drops.Count>0 && drops.All(c=>c.Tool==null) &&
            drops.Select(c=>c.Relic).SequenceEqual(Enumerable.Range(0,drops.Count)):drops.Count==0,
            $"Enchanted chests {drops.Count} independent of required tools");
        foreach(var lot in sites.Lots)
        {
            var q=a.Local(lot.Region,lot.Door);
            var ev=book.Events.Single(e=>e.Map==EventBook.FieldKey(maps[lot.Region].Id) && e.X==q.X && e.Y==q.Y);
            log($"LOT {lot.Kind} {maps[lot.Region].Id} {q.X} {q.Y} {lot.Name} room {ev.Pages[0].Commands.Single().Arg(1):X} floors {lot.Floors} width {lot.Width} buried {lot.Buried}");
        }
        foreach(var chest in sites.Chests)
        {
            var p=a.Local(chest.Region,chest.Cell);
            if(chest.Relic>=0)log($"GEAR {maps[chest.Region].Id} {p.X} {p.Y} draw {chest.Relic}");
            else if(chest.Tool is {Family:>0} tool)log($"PUZZLE {maps[chest.Region].Id} {p.X} {p.Y} {tool.Label} depth {sites.Depth[chest.Region]}");
            else log($"CHEST {maps[chest.Region].Id} {p.X} {p.Y} {chest.Prize} depth {sites.Depth[chest.Region]}");
        }
        foreach(var gate in book.Events.Where(e=>e.Pages.Count==2 && e.Name.StartsWith("Road · ")))
            log($"LOCK {gate.Map} {gate.X} {gate.Y} {gate.Name} {gate.Pages[1].Commands.Single().Arg(4)}");
        void Reject(Action<EventBook> damage,string reason)
        {
            var broken=EventBook.FromJson(book.ToJson());damage(broken);
            try{MainWindow.CheckAdventure(a,maps,w.World,broken,rooms,w.DecorModel,Night(w));}
            catch(InvalidOperationException){Check(true,reason);return;}
            Check(false,reason);
        }
        if(paired)
        {
            var chest=sites.Chests.Single(c=>c.Charm==1);
            var at=a.Local(chest.Region,chest.Cell);
            Reject(b=>b.Events.Single(e=>e.Map==EventBook.FieldKey(maps[chest.Region].Id) &&
                e.X==at.X && e.Y==at.Y).Pages[0].Switch1=23,"Reject a charm gated by a switch");
            var denMap=Night(w).Fields.Single(m=>m.FormDens?.Any(d=>d.Kind==2)==true);
            var den=denMap.FormDens.Single(d=>d.Kind==2);
            Reject(b=>b.Events.Add(new ScriptEvent{Id=b.NewEventId(),Map=EventBook.FieldKey(denMap.Id),
                Name="Blocked return",X=den.X,Y=den.Y-1}),"Reject a blocked secret return");
        }
        Reject(b=>b.Events.First(e=>e.Name=="Chest · "+sites.Keys[0].Label).Pages[0].Commands[0]=EventCommand.Give(ReceiptId.FiveRupees),"Reject a missing required tool");
        static void Unlock(EventPage page){page.Item=-1;page.GearFamily=0;}
        Reject(b=>Unlock(b.Events.First(e=>e.Name.StartsWith("Road · ") && e.Pages.Count==2).Pages.Last()),"Reject a shortcut on a single lane");
        if(puzzles)
        {
            Reject(b=>b.Events.First(e=>e.Name=="Chest · Ice Arrows").Pages[0].Commands[0].N[2]=0,
                "Reject a randomized item as a required reward");
            Reject(b=>b.Events.First(e=>e.Name=="Chest · Ice Arrows").Pages[0].GearFamily=EnchantedRoad.Ice,
                "Reject a chest that requires itself");
            Reject(b=>b.Events.First(e=>e.RoadGate?.Family==EnchantedRoad.Ice).Pages[1].GearFamily=EnchantedRoad.Sun,
                "Reject a different family on a paired lane");
            Reject(b=>{var r=b.Events.First(e=>e.RoadGate?.Family==EnchantedRoad.Ice);
                b.Events.Add(new ScriptEvent{Id=b.NewEventId(),Map=r.Map,X=r.X-r.RoadGate.DX,Y=r.Y-r.RoadGate.DY});},
                "Reject a blocked ice span");
            Reject(b=>b.Events.First(e=>e.Name.StartsWith("Chest · Enchanted gear")).Pages[0].Commands[0].N[3]=0,
                "Reject a random draw which can bypass the route");
        }
        Reject(b=>b.Events.First(e=>e.Name.StartsWith("Road · ")).Pages.Last().Commands.Single().N[2]=31,"Reject a broken landing");
        Reject(b=>b.Events.First(e=>e.RoadGate!=null).Pages.Last().SelfSwitch="","Reject ownership-only shortcut");
        Reject(b=>b.Events.First(e=>e.RoadGate!=null).RoadGate=null,"Reject a missing physical obstacle");
        Reject(b=>{var r=b.Events.First(e=>e.RoadGate!=null);r.RoadGate=r.RoadGate with{Face=r.RoadGate.Face%4+1};},"Reject a backwards tool target");
        Reject(b=>{
            var r=b.Events.First(e=>e.RoadGate!=null);var t=r.RoadGate;
            b.Events.Add(new ScriptEvent{Id=b.NewEventId(),Map=r.Map,X=r.X-(t.Gap+1)*t.DX,Y=r.Y-(t.Gap+1)*t.DY});
        },"Reject an occupied tool stance");
        if(book.Events.Any(e=>e.RoadGate?.Tool==ItemId.Hookshot))
        {
            Reject(b=>{var r=b.Events.First(e=>e.RoadGate?.Tool==ItemId.Hookshot);
                b.Events.Add(new ScriptEvent{Id=b.NewEventId(),Map=r.Map,X=r.X-r.RoadGate.DX,Y=r.Y-r.RoadGate.DY});
            },"Reject an obstructed hook pull");
        }
        if(paired)
        {
            var shadows=Night(w).Fields.Select(m=>EventBook.FieldKey(m.Id)).ToHashSet();
            Reject(b=>Unlock(b.Events.First(e=>shadows.Contains(e.Map) && e.Name.StartsWith("Road · ") && e.Pages.Count==2).Pages.Last()),
                "Reject a Dark World bypass");
        }
        // Exchange whole chests (including the prize, condition and map
        // metadata) so each chest is valid but the first tool gates itself.
        var first=sites.Chests[0];var second=sites.Chests[1];
        var swap=EventBook.FromJson(book.ToJson());
        var one=swap.Events.Single(e=>e.Name=="Chest · "+first.Tool.Label);
        var two=swap.Events.Single(e=>e.Name=="Chest · "+second.Tool.Label);
        (one.Map,two.Map)=(two.Map,one.Map);(one.X,two.X)=(two.X,one.X);(one.Y,two.Y)=(two.Y,one.Y);
        sites.Chests[0]=first with {Cell=second.Cell,Region=second.Region};
        sites.Chests[1]=second with {Cell=first.Cell,Region=first.Region};
        bool stuck=false;
        try{MainWindow.CheckAdventure(a,maps,w.World,swap,rooms,w.DecorModel,Night(w));}
        catch(InvalidOperationException e){stuck=e.Message.Contains("locked behind");}
        finally{sites.Chests[0]=first;sites.Chests[1]=second;}
        Check(stuck,"Reject two otherwise valid chests if a tool is behind its own gate");
        Check(w.Save(),"Save populated world");
        var after=(w.TestWorldJson(),w.TestRoomsJson,w.BookModel.ToJson(),w.DecorModel.ToJson());
        Pump(w.UndoStep(true));Wait();
        Check(before==(w.TestWorldJson(),w.TestRoomsJson,w.BookModel.ToJson(),w.DecorModel.ToJson()),"Undo everything together");
        Pump(w.UndoStep(false));Wait();
        Check(after==(w.TestWorldJson(),w.TestRoomsJson,w.BookModel.ToJson(),w.DecorModel.ToJson()),"Redo preserves all rewards, gates and rooms");
        var reload=new MainWindow(new GameDataChoice("Test","",assets)){Width=1400,Height=860};
        reload.Show();Pump(reload.Ready);Pump(reload.Open(reload.OpenNode));Wait();
        Check(after==(reload.TestWorldJson(),reload.TestRoomsJson,reload.BookModel.ToJson(),reload.DecorModel.ToJson()),"Reopen including every interior");
        MainWindow.CheckAdventure(a,reload.World.Maps.Skip(1).Take(maps.Count).ToList(),reload.World,reload.BookModel,RoomBook.FromJson(reload.TestRoomsJson),reload.DecorModel,Night(reload));
        if(Environment.GetCommandLineArgs().Contains("--world-legends"))
            log(LegendArchive(Path.Combine(folder,"roms","TEST")));
        foreach(var p in rooms.Places.Where(p=>p.Kind!=Triforge.Modding.PlaceKind.House))
        {
            var ids=rooms.Rooms.Where(r=>r.Place==p.Id).Select(r=>r.Id).ToHashSet();
            var visited=new HashSet<int>();var todo=new Queue<int>();todo.Enqueue(ids.First());
            while(todo.TryDequeue(out int id))
            {
                if(!visited.Add(id))continue;
                foreach(var door in reload.RoomModel.Get(id).Doors.SelectMany(x=>x))
                {
                    int side=(int)door.Side,next=(id&~255)|DungeonDraft.Next(id&255,side);
                    if(!ids.Contains(next) || !reload.RoomModel.Get(next).Doors.SelectMany(a=>a).Any(b=>(int)b.Side==(side^1)))
                        throw new Exception("Missing return door in "+p.Name);
                    todo.Enqueue(next);
                }
            }
            if(p.Kind==Triforge.Modding.PlaceKind.Dungeon)
            {
                var chests=ids.SelectMany(id=>reload.RoomEventsModel.ChestsOf(id)).Select(c=>c.Item).ToArray();
                var doors=ids.SelectMany(id=>reload.RoomModel.Get(id).Doors.SelectMany(ds=>ds)).ToArray();
                Check(ids.Contains(p.BossRoom) && chests.Count(c=>c==(int)ReceiptId.BigKey)==1 &&
                    doors.Any(k=>k.DoorType==RoomDoorType.BigKey) &&
                    doors.Count(k=>k.DoorType==RoomDoorType.SmallKey)==2*chests.Count(c=>c==(int)ReceiptId.SmallKey),
                    p.Name+" preserves a boss key, guardian and balanced small locks");
            }
            Check(visited.SetEquals(ids) && rooms.Rooms.Any(r=>r.Place==p.Id && r.Chests.Count>0),p.Name+" has reciprocal doors and treasure");
        }
        foreach(var n in sites.Lots.Select(l=>l.Region).Distinct())
        {
            Pump(reload.Open(Find(reload.Maps,MapKind.Field,maps[n].Id)));Wait();
            Snap(reload,Path.Combine(folder,"field-"+maps[n].Id+".png"));
        }
        reload.Close();
        var trial=new MainWindow.ShapeWindow(w,studio:true);
        for(int col=2;col<=5;col++)for(int row=2;row<=5;row++)foreach(int sea in new[]{0,50,100})
        {
            var plan=trial.PlanContinent(col,row,901+col*755+row*249+sea,sea,100-sea);
            var test=new MainWindow.WorldSites(plan,new(true,true,true,true,false));
            Check(test.Keys.All(k=>test.Chests.Count(c=>c.Tool==k && test.Depth[c.Region]==test.Keys.IndexOf(k))==1) &&
                test.Lots.Any(l=>l.Kind==1) && test.Lots.Any(l=>l.Kind==4) && test.Lots.Any(l=>l.Kind==5),
                $"Layout {col}x{row} sea {sea} has tools before locks, shop, cave and dungeon");
        }
        trial.Close();log("OK adventure");
    }
}
