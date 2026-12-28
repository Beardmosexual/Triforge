using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Modding;

namespace Triforge.Editor;
internal static partial class SelfTest
{
    private static void WorldCampaignTest(MainWindow w,string folder,string assets,Action<string> log)
    {
        void Check(bool ok,string message){log((ok?"PASS ":"FAIL ")+message);if(!ok)throw new Exception(message);}
        void Wait()=>Pump(Task.Delay(90));
        bool Has(string arg)=>Environment.GetCommandLineArgs().Contains(arg);
        bool big=Has("--large-world"),single=Has("--light-only"),extras=Has("--plus-rates"),small=Has("--small-world");
        var before=(w.TestWorldJson(),w.TestRoomsJson,w.BookModel.ToJson(),w.DecorModel.ToJson());
        var launch=w.OpenContinent();Wait();var d=w.WorldDialog;if(!Has("--varied"))d.Extent.SelectedIndex=0;
        if(extras && !Has("--varied"))d.Locks.IsChecked=true;
        Check(d.Campaign.IsChecked!=true && d.Plan.Sites==null,"Campaign is opt-in");
        d.Seed.Value=42173;d.Campaign.IsChecked=true;
        Check(d.Plan.Sites?.Chapters.Count==4 && d.Plan.Sites.Lots.Count==0,"Campaign independent of side sites");
        d.ChapterCount.Value=12;d.Down.SelectedIndex=d.Across.SelectedIndex=0;
        Check(d.ChapterCount.Value==8 && d.Plan.Sites?.Chapters.Count==8,"One dungeon per map on two 2 × 2 worlds");
        d.Pair.IsChecked=false;
        Check(d.ChapterCount.Value==4 && d.Plan.Sites?.Chapters.All(c=>!c.Dark)==true,"Light only cap");
        d.Down.SelectedIndex=d.Across.SelectedIndex=big?3:small?0:1;
        d.Pair.IsChecked=!single;d.Move.IsChecked=true;d.TitleBox.Text="The divided crown";
        d.ChapterCount.Value=big?12:small?2:6;d.ChapterRoomsCount.Value=big?14:small?5:8;
        d.Seed.Value=big?118002:small?1473:42173;
        d.Adventure.IsChecked=extras;d.Populate.IsChecked=extras;d.Locals.IsChecked=extras;d.RogueWorld.IsChecked=extras;
        if(Has("--wardpasses"))d.Locks.IsChecked=true;
        d.ChapterTools.IsChecked=!Has("--sealonly");
        d.ChapterRewards.IsChecked=!single;
        var a=d.Plan;var route=a.Sites?.Chapters;
        Check(d.Generate.IsEnabled && route?.Count==d.ChapterCount.Value,"World route preview");
        Check(route.Select((c,i)=>c.Dark==(!single && i%2==1)).All(ok=>ok) &&
            route.Select(c=>(c.Dark,c.Lot.Region)).Distinct().Count()==route.Count,"Alternating worlds and unique fields");
        d.ChapterRewards.IsChecked=single;d.ChapterRewards.IsChecked=!single;
        Check(route.SequenceEqual(d.Plan.Sites.Chapters),"Seeded route matches after changing reward setting");
        a=d.Plan;Wait();
        Snap(d,Path.Combine(folder,"journey.png"));
        if(!single){d.ShowNight.IsChecked=true;Wait();Snap(d,Path.Combine(folder,"night.png"));d.ShowNight.IsChecked=false;}
        d.Generate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        for(int i=0;i<2000 && d.Busy;i++)Wait();
        if(d.Failure!=null)throw d.Failure;
        Check(!d.Busy,"Finished generating the campaign");Pump(launch);Wait();
        var maps=w.World.Maps.Skip(1).Take(a.Hubs.Length).ToList();
        MainWindow.WorldBatch Night(MainWindow e)=>single?null:new(d.Night,e.World.Maps.Skip(1+maps.Count).ToList(),null,0);
        var rooms=RoomBook.FromJson(w.TestRoomsJson);var book=w.BookModel;
        void Verify(EventBook events)=>MainWindow.CheckAdventure(a,maps,w.World,events,rooms,w.DecorModel,Night(w));
        Verify(book);
        if(Has("--town-stories"))TownStories(w,rooms,true,log);
        if(Has("--depths"))CheckDungeonPowers(rooms,extras,route.Count,log);
        Check(w.World.Start.Map==maps[a.Home].Id && w.WorldResult.Dungeons>=route.Count,"Start and dungeon totals");
        Check(w.World.Maps.Skip(1).All(m=>m.Campaign?.Home==maps[a.Home].Id) && w.World.Maps[0].Campaign==null,
            "Travel guide includes transit maps and leaves prior maps alone");
        Check(book.Events.Where(e=>e.Name.StartsWith("Enter · ") && e.Pages.Count>1)
            .All(e=>e.Pages[0].Commands.All(c=>c.T.Split("[2]").Length<=2)),"Gate clues use distinct lines");
        Check(book.Events.Count(e=>e.Pages.Any(p=>p.Commands.Any(c=>c.Op=="endgame")))==1,"One ending");
        var stages=a.Sites.ChapterTools;
        Check(stages.Length==route.Count+1 && stages[0]==null && stages.Skip(1).All(t=>(t!=null)==(d.ChapterTools.IsChecked==true)),
            "First dungeon is open. Later gates match the tool option");
        if(stages[1]!=null)
        {
            log("TOOL ORDER "+string.Join("  ",stages.Skip(1).Select(t=>t.Label)));
            Check(book.Events.Count(e=>e.Name.StartsWith("Tool chest · "))==route.Count &&
                book.Events.Count(e=>e.Name.StartsWith("Boss shield · "))==route.Count*2,
                "Every chapter has a chest and a paired shield, including the final boss");
            Check(book.Events.Count(e=>e.RoadGate!=null && e.Pages.Last().Switch1!=0)==(a.Regional?0:(route.Count-1)*2),
                "Both lanes of every campaign entrance need the tool and guardian");
            Check(!a.Sites.Chests.Any(c=>c.Tool!=null && stages.Skip(1).Any(t=>t.Item==c.Tool.Item)),
                "No outdoor duplicates of the dungeon tool chests");
            foreach(var item in a.Sites.RoadRewards)
                Check(!a.Sites.Chests.Any(c=>c.Tool?.Item==item.Key),$"{item.Key} is earned in dungeon {item.Value} instead of an outdoor chest");
        }
        Check(rooms.Places.Count(p=>p.GuardianSwitch>0)==route.Count,"Side sites never count as chapters");
        var ids=new List<int>();
        for(int i=0;i<route.Count;i++)
        {
            var c=route[i];var pos=a.Local(c.Lot.Region,c.Lot.Door);
            var map=(c.Dark?Night(w).Fields:maps)[c.Lot.Region];ids.Add(map.Id);
            var place=rooms.Places.Single(p=>p.CampaignMap==map.Id && p.GuardianSwitch>0);
            var list=rooms.Rooms.Where(r=>r.Place==place.Id).ToList();
            var first=book.Events.Single(e=>e.Map==EventBook.FieldKey(map.Id) && e.X==pos.X && e.Y==pos.Y);
            log($"CHAPTER {i+1} {c.Side} {c.Code(a)} m:{map.Id:X}:{pos.X}:{pos.Y} room {first.Pages.Last().Commands[0].Arg(1):X} boss {place.BossRoom:X} flag {place.GuardianSwitch}");
            Check(list.Count==d.ChapterRoomsCount.Value && list.SelectMany(r=>r.Chests).Count(x=>x[0]==(int)ReceiptId.BigKey)==1,
                "Room count and one gold key for "+place.Name);
            var victory=book.Events.Single(e=>e.Map==EventBook.MapKey(true,place.BossRoom) && e.Pages[0].Switch1==place.GuardianSwitch);
            Check(victory.Pages[0].Commands.Any(cmd=>cmd.Op=="maxhearts")==(!single && i<route.Count-1),"Rewards for "+place.Name);
        }
        void Reject(Action<EventBook> damage,string reason)
        {
            var copy=EventBook.FromJson(book.ToJson());damage(copy);
            try{Verify(copy);}catch(InvalidOperationException){Check(true,reason);return;}
            Check(false,reason);
        }
        if(stages[1]!=null)
        {
            if(!a.Regional)Reject(b=>b.Events.First(e=>e.RoadGate!=null && e.Pages.Last().Switch1>0).Pages.Last().Item=0,
                "Reject the wrong entrance tool");
            Reject(b=>b.Events.First(e=>e.Name.StartsWith("Boss shield · 01")).Y++,"Reject a misplaced boss shield");
            Reject(b=>b.Events.First(e=>e.RoadGate is {Station:>0}).X++,"Reject a displaced combination target");
            Reject(b=>b.Events.First(e=>e.Name.StartsWith("Gold key · 01")).X++,"Reject a shifted gold key gate");
            Reject(b=>b.Events.First(e=>e.Name.StartsWith("Tool chest · 01")).Pages[0].Commands.RemoveAll(c=>c.Op=="item"),
                "Reject a missing dungeon tool");
        }
        Reject(b=>b.Events.First(e=>e.Name.StartsWith("Enter · 02")).Pages.Last().Switch1=0,"Reject a bypass");
        Reject(b=>b.Events.First(e=>e.Name.StartsWith("Leave · 02")).Pages[0].Commands[0].N[1]=ids[0],"Reject returning to the wrong world");
        Reject(b=>b.Events.First(e=>e.Name.StartsWith("Victory · 01")).Pages[0].Commands.Last().N[1]=ids[1],"Reject wrong victory return");
        Check(w.Save(),"Save campaign");
        var after=(w.TestWorldJson(),w.TestRoomsJson,w.BookModel.ToJson(),w.DecorModel.ToJson());
        Pump(w.UndoStep(true));Wait();
        Check(before==(w.TestWorldJson(),w.TestRoomsJson,w.BookModel.ToJson(),w.DecorModel.ToJson()),"Single undo restores prior project");
        Pump(w.UndoStep(false));Wait();
        Check(after==(w.TestWorldJson(),w.TestRoomsJson,w.BookModel.ToJson(),w.DecorModel.ToJson()),"Redo restores entire campaign");
        var reload=new MainWindow(new GameDataChoice("Test","",assets)){Width=1400,Height=860};
        reload.Show();Pump(reload.Ready);Pump(reload.Open(reload.OpenNode));Wait();
        Check(after==(reload.TestWorldJson(),reload.TestRoomsJson,reload.BookModel.ToJson(),reload.DecorModel.ToJson()),"Reopen and verify all maps, rooms and scripts");
        MainWindow.CheckAdventure(a,reload.World.Maps.Skip(1).Take(maps.Count).ToList(),reload.World,reload.BookModel,
            RoomBook.FromJson(reload.TestRoomsJson),reload.DecorModel,Night(reload));
        if(Has("--borders"))CheckBorders(reload,log);
        foreach(int id in ids.Take(2).Append(ids.Last()).Distinct())
        {
            Pump(reload.Open(Find(reload.Maps,MapKind.Field,id)));Wait();
            Snap(reload,Path.Combine(folder,"gate-"+id+".png"));
        }
        reload.Close();
        if(!big && !single && !extras && !small)
        {
            var studio=new MainWindow.ShapeWindow(w,studio:true);
            for(int x=2;x<=5;x++)for(int y=2;y<=5;y++)foreach(int sea in new[]{0,50,100})
            {
                var l=studio.PlanContinent(x,y,901+x*755+y*249+sea,sea,100-sea);
                var dark=studio.PlanNight(l);
                int count=Math.Min(12,x*y*2);
                var sites=new MainWindow.WorldSites(l,new(true,true,true,true,false),dark,new(count,8,true));
                Check(sites.Chapters.Select(c=>(c.Dark,c.Lot.Region)).Distinct().Count()==count,
                    $"Distinct sites with roads on {x} × {y}, sea {sea}");
            }
            studio.Close();
        }
        log("OK distributed campaign");
    }
}
