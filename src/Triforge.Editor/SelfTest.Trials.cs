using Avalonia.Controls;
using Avalonia.Interactivity;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Modding;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void TrialTest(MainWindow w,string folder,string assets,Action<string> log)
    {
        void Check(bool ok,string text){log((ok?"PASS ":"FAIL ")+text);if(!ok)throw new Exception(text);}
        if(Environment.GetCommandLineArgs().Contains("--sanctums"))SanctumRules(log);
        if(Environment.GetCommandLineArgs().Contains("--wardens"))WardenRules(log);
        void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Wait()=>Pump(Task.Delay(125));
        string FileFor(string name)=>Path.Combine(folder,name+".png");
        for(int seed=0;seed<8;seed++)
        {
            var trial=new DungeonTrial(TrialKind.Runes,seed,15);
            int step=0;
            for(int i=0;i<4;i++)
            {
                var p=trial.Rune(i);
                step=DungeonTrial.NextRune(step,trial.RuneAt(p.X,p.Y));
            }
            Check(step==4 && DungeonTrial.NextRune(1,3)==0,"Rune order and wrong plate reset "+seed);
            var fire=trial with {Kind=TrialKind.Fire};var beam=trial with {Kind=TrialKind.Beam};
            var spikes=trial with {Kind=TrialKind.Spikes};
            for(int frame=0;frame<624;frame++)
            {
                var head=fire.Flame(frame,0,80);
                if(!fire.DamageAt(frame,head.x,head.y) || fire.DamageAt(frame,100,120) ||
                    beam.DamageAt(frame,260,256)!=(beam.Phase(frame)>=106) || beam.DamageAt(frame,220,264) ||
                    spikes.DamageAt(frame,200,214)!=spikes.Raised(frame,13) ||
                    spikes.Raised(frame,13) && spikes.Raised(frame,18))throw new Exception("Hitbox "+frame);
            }
            Check(true,"Fire, beam and alternating spike hitboxes "+seed);
        }
        w.DecorModel.Depth.Clear();
        Pump(w.Open(w.Find(MapKind.Field,1)));Wait();
        var action=w.ShapePaint("Generate village");Wait();var district=w.Shapes;Pump(district.Pending);
        district.VillageHeight.SelectedIndex=0;district.VillageCount.Value=4;district.People.IsChecked=true;
        district.CanvasMap.TestPress(new(0,0),false);district.CanvasMap.TestDrag(new(29,29));district.CanvasMap.TestRelease(new(29,29));Pump(district.Pending);
        Check(district.HomeLots.Count>0 && district.ApplyButton.IsEnabled,"Create a village with residents");
        Click(district.ApplyButton);Pump(action);Wait();
        Check(w.BookModel.Events.Any(e=>e.Villager!=null),"Home connected to the field");
        var prior=w.TestRoomsJson;var script=w.BookModel.ToJson();
        w.StartDungeonSketch();var d=w.DungeonTool;
        void Ready(){Pump(d.Pending);Wait();}
        Ready();d.PlaceName.Text="The Cinder Vaults";
        bool powered=Environment.GetCommandLineArgs().Contains("--depths");
        Check(d.RogueRooms.IsChecked!=true,"Classic patrols by default");
        if(powered){d.RogueRooms.IsChecked=true;d.PowerBiome.SelectedIndex=Array.IndexOf(MainWindow.ContinentWindow.Kinds,14);Ready();}
        d.Seed.Value=576;d.Sliders["Rooms"].Value=20;d.Direction.SelectedIndex=1;
        d.Adventure.SelectedIndex=1;Ready();
        Check(d.Chambers.Values.Any(c=>c.Trial?.Kind==TrialKind.Boss) &&
            d.Chambers.Values.Any(c=>c.Trial?.Kind==TrialKind.Prisoner),"Adventure mix populates automatic rooms");
        int Spot(TrialKind k)=>d.Chambers.First(p=>p.Value.Trial?.Kind==k).Key;
        var sample=d.Chambers.Values.Select(c=>c.Trial).ToArray();
        d.Adventure.SelectedIndex=2;Ready();
        Check(d.Chambers.Values.All(c=>c.Trial?.Combat!=true),"Trap-only preset avoids sealed combat");
        d.Adventure.SelectedIndex=3;Ready();Check(d.Chambers.Values.Count(c=>c.Trial?.Combat==true)>3,"Combat trials populate arenas");
        d.Adventure.SelectedIndex=1;Ready();
        Check(sample.SequenceEqual(d.Chambers.Values.Select(c=>c.Trial)),"Same seed reproduces the trial plan");
        d.Inspect(Spot(TrialKind.Runes));Ready();Click(d.FitButton);Wait();Snap(d,FileFor("trials"));
        int target=Spot(TrialKind.Hoard);
        d.Inspect(target);d.Role.SelectedIndex=(int)TrialKind.Drop;Ready();
        Check(!d.ApplyButton.IsEnabled && d.Notice.Contains("below"),"Reject a bottomless drop");
        d.Role.SelectedIndex=0;d.Adventure.SelectedIndex=0;d.FloorCount.Value=2;Ready();
        Check(d.Levels.Count==2 && d.Levels[1].Number==-1,"Second floor below");
        var used=d.Chambers.Keys.Order().Where(cell=>cell!=d.Plan.Start && !d.Levels[0].Ways.ContainsKey(cell)).ToArray();
        foreach(var kind in Enum.GetValues<TrialKind>())
        {
            int cell=used[(int)kind-4];d.Inspect(cell);d.Role.SelectedIndex=(int)kind;Ready();
            var room=d.Chambers[cell];
            Check(room.Trial?.Kind==kind && d.ApplyButton.IsEnabled,"Inspect "+kind+" "+d.Notice);
            var task=GameEngine.Room(d.Bank*256+cell,room.Header,room.Shape);Pump(task);
            var pic=task.Result;
            Check(pic.ByTheGame && d.Plan.CheckPaths(cell,room,pic.Attributes,false)==null,"Native room walking routes "+kind);
            MainWindow.DungeonWindow.TrialPreview(pic.Picture,room.Trial);
            using(var b=Controls.Bitmaps.From(pic.Picture))SavePng(b,FileFor("room-"+kind));
            log($"MARKER {kind} {d.Bank*256+cell:X} {room.Trial}");
        }
        d.Inspect(Spot(TrialKind.Fire));Ready();Snap(d,FileFor("fire"));
        Check(d.Chambers[d.Plan.Start].Trial==null && d.Levels.All(f=>f.Ways.Keys.All(x=>f.Rooms[x].Trial==null)),"Safe entrances and stairs");
        Check(d.Chambers[Spot(TrialKind.Drop)].Trial.Below==d.Levels[1].Id(d.Levels[1].Draft.Start),"Drop lands at the next floor’s safe start");
        int vault=d.Bank*256+Spot(TrialKind.Hoard);
        Check(d.Chambers[Spot(TrialKind.Hoard)].Loot.Distinct().Count()==3,"Three different treasures");
        Check(w.TestRoomsJson==prior && w.BookModel.ToJson()==script,"Preview does not change the project");
        Click(d.ApplyButton);Ready();Check(d.Accepted,"Commit checked layouts. "+d.Notice);Pump(w.DungeonFinished);Wait();
        log(w.StateText);
        var book=w.BookModel;var placed=book.Events.Where(e=>e.Trial!=null).ToList();
        Check(placed.Count==16,"Save all challenge markers");
        var prison=placed.Single(e=>e.Trial.Kind==TrialKind.Prisoner);
        var tenant=book.Events.Single(e=>e.RescuedFrom==prison.Id);
        log($"RESCUE {prison.Map} to {tenant.Map} at {tenant.X},{tenant.Y} {tenant.Name}");
        Check(tenant.Villager!=null && tenant.Pages[0].Sprite==prison.Pages[0].Sprite &&
            tenant.Map==EventBook.MapKey(true,tenant.Villager.Home),"Same character has a real village address");
        Check(prison.Pages[0].Commands.Any(c=>c.Op=="release") && prison.Pages[1].SelfSwitch=="A","Freeing the captive retires the cell event");
        Check(book.Events.Count(e=>e.Map==tenant.Map && e.X==tenant.X && e.Y==tenant.Y)==1,"Tenant avoids existing occupants");
        Check(placed.Single(e=>e.Trial.Kind==TrialKind.Merchant).Pages[0].Commands.Single().Op=="shop","Merchant has purchasable stock");
        Check(w.RoomEventsModel.ChestsOf(vault).Select(c=>c.Item).Distinct().Count()==3,"Three native chest receipts");
        var rooms=RoomBook.FromJson(w.TestRoomsJson);
        Check(rooms.Places.All(p=>p.Powers==null || p.Kind==Triforge.Modding.PlaceKind.Dungeon) &&
            rooms.Places.Any(p=>p.Powers?.Biome==14)==powered,"Only the opted-in dungeon gets Crystal Fen variants");
        Check(rooms.Places.Any(p=>EventBook.MapKey(true,p.BossRoom)==placed.Single(e=>e.Trial.Kind==TrialKind.Boss).Map),"Boss room appears on the dungeon map");
        var saved=w.TestRoomsJson;var events=book.ToJson();
        Pump(w.UndoStep(true));Wait();Check(w.TestRoomsJson==prior && w.BookModel.ToJson()==script,"Undo keeps original village and removes tenants, gates and entire dungeon");
        Pump(w.UndoStep(false));Wait();Check(w.TestRoomsJson==saved && w.BookModel.ToJson()==events,"Redo restores the whole plan");
        Check(w.Save(),"Save trial project");
        var reload=new MainWindow(new GameDataChoice("Test","",assets)){Width=1400,Height=860};
        reload.Show();Pump(reload.Ready);Pump(reload.Open(reload.OpenNode));Wait();
        Check(reload.BookModel.ToJson()==events && reload.TestRoomsJson==saved,"Reopen all events, rooms and occupants");
        reload.Close();
    }
}
