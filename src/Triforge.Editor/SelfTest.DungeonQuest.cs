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
    private static void DungeonQuestTest(MainWindow w,string folder,string assets,Action<string> log)
    {
        void Check(bool good,string what){log((good?"PASS ":"FAIL ")+what);if(!good)throw new Exception(what);}
        void Wait()=>Pump(Task.Delay(110));
        void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        string P(string s)=>Path.Combine(folder,s+".png");
        if(Environment.GetCommandLineArgs().Contains("--worldroutes"))
        {
            // Exercise an existing project staged under the test directory.
            // Never save over the maker's actual project.
            var home=w.World.Start;
            if(home is not {Room:null})throw new Exception("No field start in the staged world.");
            var map=Find(w.Maps,MapKind.Field,home.Map);w.Select(map);Pump(w.Open(map));Wait();
            var tiles=w.FieldTilesNow(home.Map).Cast<int>().ToArray();var oldBook=w.BookModel.ToJson();var oldRooms=w.TestRoomsJson;
            var count=w.BookModel.Events.Count;
            w.StartDungeonSketch();var campaign=w.DungeonTool;Pump(campaign.Pending);Wait();
            campaign.PlaceName.Text="Wayfarer";campaign.Seed.Value=1300;campaign.Journey.SelectedIndex=2;
            campaign.Sliders["Rooms"].Value=5;campaign.Chapters.Value=3;Pump(campaign.Pending);Wait();
            log($"Dungeon start {home.Map} at {home.X},{home.Y}, {campaign.Site.Spots.Count} possible locations. "+campaign.Notice);
            Check(campaign.ApplyButton.IsEnabled && campaign.Portals.Count==3,"Existing project allows three verified sites");
            foreach(var e in w.BookModel.Events.Where(e=>e.Map==EventBook.FieldKey(home.Map) &&
                e.Pages.Any(p=>p.Sprite==(int)SpriteId.PurpleChest && p.Trigger==EventTrigger.Action)))
                Check(!campaign.Site.Walk[e.Y,e.X] && !campaign.Site.Spots.Contains(new(e.X,e.Y)),
                    $"Treasure at {e.X},{e.Y} stays clear of routes and portals");
            var paths=new List<List<PixelPoint>>();
            Check(MainWindow.DungeonWindow.Walkable(campaign.Site.Walk,new(home.X,home.Y),campaign.Portals,paths,campaign.Tools),"Round trips from saved start with every tool gate shut");
            for(int i=0;i<paths.Count;i++)
            {
                var path=paths[i];
                Check(path.First()==new PixelPoint(home.X,home.Y) && path.Last()==campaign.Portals[i] &&
                    path.Zip(path.Skip(1)).All(p=>Math.Abs(p.Second.X-p.First.X)+Math.Abs(p.Second.Y-p.First.Y)==1),
                    $"Route {i+1} · {path.Count-1} steps");
                File.WriteAllLines(Path.Combine(folder,$"route{i+1}.txt"),path.Select(p=>$"{p.X} {p.Y}"));
            }
            log("Dungeon portals "+string.Join(" · ",campaign.Portals));
            Click(campaign.MoveEntrance);Wait();Pump(campaign.Picker.Pending);Wait();Snap(campaign.Picker,P("field-portals"));campaign.Picker.Close();Wait();
            Click(campaign.ApplyButton);Pump(campaign.Pending);Wait();Check(campaign.Accepted,"Campaign checks. "+campaign.Notice);
            Pump(w.DungeonFinished);Wait();
            Check(w.World.Start==home && count<w.BookModel.Events.Count && FacadeChanges(campaign,tiles,w.FieldTilesNow(home.Map)),"Original map outside the facades and start preserved");
            var authored=w.BookModel.ToJson();var newRooms=w.TestRoomsJson;
            Pump(w.UndoStep(true));Wait();Check(oldBook==w.BookModel.ToJson() && oldRooms==w.TestRoomsJson,"Everything authored restored on undo");
            Pump(w.UndoStep(false));Wait();Check(authored==w.BookModel.ToJson() && newRooms==w.TestRoomsJson,"Campaign restored");
            Check(w.Save(),"Save in test folder only");
            return;
        }
        var patterns=new HashSet<string>();
        var starts=new HashSet<ItemId>();
        var orders=new HashSet<string>();
        var sides=new HashSet<(int position,ItemId tool)>();
        int vaults=0,branches=0;
        for(int i=0;i<512;i++)
        {
            var sequence=MainWindow.DungeonWindow.PlanTools(i,2+i%11,0);
            if(sequence[0]!=null || !sequence.SequenceEqual(MainWindow.DungeonWindow.PlanTools(i,sequence.Length-1,0)) ||
                sequence.Skip(1).Take(MainWindow.DungeonWindow.Arsenal.Length).Distinct().Count()!=Math.Min(MainWindow.DungeonWindow.Arsenal.Length,sequence.Length-1) ||
                sequence.Zip(sequence.Skip(1)).Any(pair=>pair.Second==null || pair.First==pair.Second))
                throw new Exception($"Unusable tool order on seed {i}");
            var offered=MainWindow.CampaignCrossings(false,false,sequence).Select(t=>t.Item).ToHashSet();
            var rest=sequence.Skip(1).SkipLast(1).Select(t=>t.Item).ToHashSet();
            if(!rest.IsSubsetOf(offered) || offered.Contains(sequence[^1].Item)!=rest.Contains(sequence[^1].Item))
                throw new Exception($"An optional crossing can move the final tool on seed {i}");
            starts.Add(sequence[1].Item);
            var earned=new HashSet<ItemId>();
            for(int chapter=0;chapter<sequence.Length-1;chapter++)
            {
                var reward=sequence[chapter+1].Item;
                earned.Add(reward);
                var chain=MainWindow.DungeonWindow.VaultPlan(sequence,chapter,i&255);
                if(!chain.SequenceEqual(MainWindow.DungeonWindow.VaultPlan(sequence[..(chapter+2)],chapter,i&255)) ||
                    chain.Length!=(chapter==0?1:chapter<3?2:3) || chain.Any(t=>!earned.Contains(t.Tool)) ||
                    chain.Count(t=>t.Tool==reward)!=1 || !VaultLayout.Solvable(chain))
                    throw new Exception($"Unsolvable vault at seed {i}, chapter {chapter+1}");
                foreach(var t in chain.Where(t=>t.Station!=0))sides.Add((t.Station,t.Tool));
                if(chain.Length==3 && chain[1].Requires==0)branches++;
                orders.Add(string.Join(",",chain.Select(t=>$"{t.Station}.{t.Tool}")));
                vaults++;
            }
            var draft=new DungeonDraft(0x77,[],[1]);
            draft.Generate(i,2+i%24,i%101,(i*7)%101);
            var q=DungeonQuest.Plan(draft,i,1+i%3,i%3,true);
            if(q.Problem!=null)throw new Exception($"Seed {i} · {q.Problem}");
            var again=DungeonQuest.Plan(draft,i,1+i%3,i%3,true);
            if(q.BossKey!=again.BossKey || q.BossKey==q.Goal || !q.Locks.SequenceEqual(again.Locks) || !q.Keys.SequenceEqual(again.Keys))throw new Exception("Seed replay "+i);
            if(q.Runes.Any(r=>!r.Value.Order().SequenceEqual(new[]{0,1,2})))throw new Exception("Rune order "+i);
            patterns.Add(string.Join(" ",q.Locks));
        }
        Check(starts.SetEquals(MainWindow.DungeonWindow.Arsenal.Select(t=>t.Item)),"512 repeatable tool orders for 2 to 12 dungeons");
        Check(vaults>3500 && branches>0 && orders.Count>100 &&
            sides.Count==MainWindow.DungeonWindow.Arsenal.Length*2,
            $"{vaults} vaults use only available tools, with both orders checked in {branches} split puzzles");
        var demo=MainWindow.DungeonWindow.PlanTools(101,4,1);
        var blocked=MainWindow.DungeonWindow.VaultPlan(demo,3,0x77);
        blocked[0]=blocked[0] with {Requires=1};
        Check(!VaultLayout.Solvable(blocked),"Reject a circular vault requirement");
        blocked[0]=blocked[0] with {Requires=0};
        blocked[^1]=blocked[^1] with {Requires=0};
        Check(!VaultLayout.Solvable(blocked),"Reject a shortcut to the gold chest");
        Check(patterns.Count>100,"512 seeds pass all key spends and reproduce the same layout");
        var line=new DungeonDraft(0x77,[],[1]);line.Paint(0x78,0x77);line.Paint(0x79,0x78);
        Check(DungeonQuest.Verify(line,0x79,[0x7778],[0x79])!=null,"Reject a key behind its own door");
        line.Paint(0x68,0x78);
        Check(DungeonQuest.Verify(line,0x79,[0x6878,0x7879],[0x77,0x68])!=null,"Reject a spending order which bypasses a lock");
        var split=new bool[20,20];for(int y=0;y<20;y++)for(int x=0;x<20;x++)split[y,x]=x!=9;
        Check(!MainWindow.DungeonWindow.Walkable(split,new(3,8),[new(13,9)]),"Reject a portal across a wall");
        Check(!MainWindow.DungeonWindow.Walkable(split,new(9,8),[new(13,9)]),"Reject a blocked spawn even with a larger component");
        var trialFloor=new bool[14,14];
        for(int y=0;y<14;y++)for(int x=0;x<14;x++)trialFloor[y,x]=true;
        var testPortals=new List<PixelPoint>{new(2,2),new(9,4)};
        var tools=MainWindow.DungeonWindow.PlanTools(8,2,1);
        Check(MainWindow.DungeonWindow.Walkable(trialFloor,new(7,10),testPortals,tools:tools),"Safe hookshot banks");
        trialFloor[6,10]=false;
        Check(!MainWindow.DungeonWindow.Walkable(trialFloor,new(7,10),testPortals,tools:tools),"Reject a blocked second hookshot lane");
        trialFloor[6,10]=true;trialFloor[5,10]=false;
        Check(!MainWindow.DungeonWindow.Walkable(trialFloor,new(7,10),testPortals,tools:MainWindow.DungeonWindow.PlanTools(8,2,3)),
            "Reject a lamp puzzle with a blocked second brazier");
        var initial=w.World.Start;int[] ground=w.FieldTilesNow(1).Cast<int>().ToArray();
        var source=w.TestRoomsJson;var events=w.BookModel.ToJson();
        w.StartDungeonSketch();var d=w.DungeonTool;
        void Ready(){Pump(d.Pending);Wait();}
        Ready();d.PlaceName.Text="Starfall";
        d.Journey.SelectedIndex=1;d.Seed.Value=8011;d.Sliders["Rooms"].Value=8;Ready();
        Check(d.Levels.Count==1 && d.Levels[0].Boss>=0 && d.ApplyButton.IsEnabled,"Single dungeon quest with a guardian");
        d.Puzzles.SelectedIndex=0;Ready();Check(d.Levels[0].Rooms.Values.Count(r=>r.Prize==ReceiptId.SmallKey)==d.Levels[0].Quest.Locks.Count,"Chest-only option");
        d.Puzzles.SelectedIndex=2;Ready();Check(d.Levels[0].Quest.Runes.Count==d.Levels[0].Quest.Locks.Count,"Rune-only option");
        d.Puzzles.SelectedIndex=1;d.Journey.SelectedIndex=2;d.FloorCount.Value=2;Ready();
        log("Dungeon sword roster "+string.Join(" ",new[]{SpriteId.Moldorm,SpriteId.Mothula,SpriteId.Kholdstare}.Where(t=>d.CanFight(t,w.SpritesModel))));
        Check(d.Levels.Where(f=>f.Boss>=0).Select(f=>f.Guardian).Distinct().Count()>=2,"Vary the guardian roster in a campaign");
        Check(d.Levels.Count==6 && d.Levels.Count(l=>l.Boss>=0)==3 && d.Levels.Sum(l=>l.Ways.Count)==6,"Three separate two-floor dungeons");
        Check(d.ApplyButton.IsEnabled && d.Portals.Count==3,"Campaign ready. "+d.Notice);
        d.Adventure.SelectedIndex=1;Ready();
        Check(d.ApplyButton.IsEnabled && d.Levels.Any(f=>f.Rooms.Values.Any(r=>r.Trial!=null)) &&
            d.Levels.All(f=>f.Rooms.All(kv=>kv.Value.Trial==null ||
                (kv.Value.Trial.Kind is not (TrialKind.Drop or TrialKind.Boss) && !f.Quest.Keys.ContainsKey(kv.Key) && f.Boss!=kv.Key))),
            "Mixed encounters preserve keys, locks and the final boss. "+d.Notice);
        d.Adventure.SelectedIndex=0;Ready();
        d.ToolOrder.SelectedIndex=4;Ready();
        Check(d.ApplyButton.IsEnabled && d.Tools.All(t=>t==null),"Boss seals alone remain available");
        d.ToolOrder.SelectedIndex=3;Ready();
        Check(d.ApplyButton.IsEnabled && d.Tools[1].Item==ItemId.Lamp,"Select a lamp start");
        d.ToolOrder.SelectedIndex=0;Ready();
        var gates=d.Portals.ToArray();Click(d.ShuffleButton);Ready();
        Check(!d.Portals.SequenceEqual(gates),"New seed changes the campaign entrances");
        Click(d.UndoButton);Ready();Check(d.Portals.SequenceEqual(gates),"Undo reroll restores portals");
        d.ChapterBox.SelectedIndex=2;Ready();Check(d.Board.Quest==d.Levels[4].Quest,"Preview another dungeon");
        Click(d.MoveEntrance);Wait();var g=d.Picker;Pump(g.Pending);Wait();
        g.CanvasMap.TestPress(new(15,9),false);g.CanvasMap.TestRelease(new(15,9));Wait();
        Check(g.Use.IsEnabled && !g.Kind.IsEnabled && g.CanvasMap.Markers.Count==4,"Preview all numbered portals and move the first");
        Snap(g,P("portals"));Click(g.Use);Wait();Ready();
        Check(d.Portals[0]==new PixelPoint(15,9) && d.Portals.Distinct().Count()==3,"Keep the relocated first entrance clear");
        d.SwitchFloor(1);Ready();d.Inspect(d.Levels[1].Quest.Runes.Keys.First());Ready();Click(d.FitButton);Wait();
        Snap(d,P("adventure"));
        var donor=d.Levels.Where(f=>f.Chapter==0).SelectMany(f=>f.Rooms.Where(p=>p.Value.ToolChest!=null)
            .Select(p=>(floor:d.Levels.IndexOf(f),cell:p.Key))).Single();
        Check((donor.floor!=0 || donor.cell!=d.Levels[0].Draft.Start) && donor.cell!=d.Levels[donor.floor].Boss,
            "Tool chest is partway through the first dungeon");
        d.SwitchFloor(donor.floor);Ready();d.Inspect(donor.cell);Ready();Snap(d,P("tool-chest"));
        d.SwitchFloor(1);Ready();d.Inspect(d.Levels[1].Quest.BossKey);Ready();Snap(d,P("gold-key"));
        d.Inspect(d.Levels[1].Boss);Ready();
        Check(d.Levels[1].Rooms[d.Levels[1].Boss].Ward==d.Tools[1].Item,"Boss target matches the dungeon tool");
        Snap(d,P("boss-shield"));
        d.SwitchFloor(3);Ready();d.Inspect(d.Levels[3].Quest.BossKey);Ready();
        Check(d.Levels[3].Rooms[d.Levels[3].Quest.BossKey].Combination.Length==2,
            "Second dungeon combines the first and second tools");
        Snap(d,P("combination"));
        d.SwitchFloor(1);Ready();
        bool compact=Environment.GetCommandLineArgs().Contains("--shortquest");
        if(compact)
        {
            d.Chapters.Value=2;d.FloorCount.Value=1;d.Seed.Value=8010;d.Sliders["Enemies"].Value=0;
            for(int i=0;i<2;i++)
            {
                d.SwitchFloor(i);d.Plan.Clear();d.Plan.Paint(0x78,0x77);
                if(Environment.GetCommandLineArgs().Contains("--vault-route") && i==0)
                {
                    d.Plan.Paint(0x79,0x78);d.Plan.Paint(0x7a,0x79);
                }
                d.Inspect(0x77);Ready();
            }
            if(Environment.GetCommandLineArgs().Contains("--chestquest"))d.Puzzles.SelectedIndex=0;
            if(Environment.GetCommandLineArgs().Contains("--hookfirst"))d.ToolOrder.SelectedIndex=1;
            if(Environment.GetCommandLineArgs().Contains("--lampfirst"))d.ToolOrder.SelectedIndex=3;
            foreach(var t in MainWindow.DungeonWindow.Arsenal.Select((v,i)=>(v.Item,i)))
                if(Environment.GetCommandLineArgs().Contains("--first="+t.Item))d.ToolOrder.SelectedIndex=t.i<3?t.i+1:t.i+2;
            if(Environment.GetCommandLineArgs().Contains("--sealonly"))d.ToolOrder.SelectedIndex=4;
            if(Environment.GetCommandLineArgs().Contains("--nohearts"))d.Rewards.IsChecked=false;
            Ready();
        }
        foreach(var f in d.Levels)
        {
            log($"Dungeon {f.Chapter+1} floor {f.Number} bank {f.Bank:X} portal {d.Portals[f.Chapter]} boss {f.Boss:X} {f.Guardian} runes "+
                string.Join(" ",f.Quest.Runes.Select(k=>$"{k.Key:X}={string.Join("",k.Value)}"))+" keys "+string.Join(" ",f.Quest.Keys.Select(k=>$"{k.Key:X}->{k.Value:X}")));
        }
        log("Dungeon tools "+d.ToolLegend());
        Check(d.ApplyButton.IsEnabled,"Complete plan is actionable. "+d.Notice);
        Click(d.ApplyButton);Ready();Check(d.Accepted,"Engine verified actual door approaches, seals, stairs and treasure. "+d.Notice);
        Pump(w.DungeonFinished);Wait();
        var saved=w.TestRoomsJson;var after=w.BookModel.ToJson();
        var book=RoomBook.FromJson(saved);var places=book.Places.ToArray();var all=w.BookModel.Events;
        Check(places.Length==d.ChapterCount && book.Rooms.Count==d.Levels.Sum(l=>l.Rooms.Count),"New places and every room created");
        Check(places.All(p=>p.BossRoom>=0 && p.GuardianSwitch>0 && p.GuardianType>0 && p.CampaignMap==initial.Map) &&
            places.Select(p=>p.GuardianSwitch).Distinct().Count()==d.ChapterCount,"Separate saved guardian flags");
        d.VerifyToolChain(EventBook.FromJson(after),book.Places);
        if(d.Tools[1]!=null)
        {
            void Reject(Action<EventBook> change,string what)
            {
                var copy=EventBook.FromJson(after);change(copy);
                try{d.VerifyToolChain(copy,book.Places);}
                catch(InvalidOperationException){Check(true,what);return;}
                throw new Exception(what);
            }
            Reject(b=>b.Events.First(e=>e.RoadGate!=null && e.Map.StartsWith("map:")).Pages.Last().SelfSwitch="","No entry just for owning the tool");
            Reject(b=>b.Events.First(e=>e.RoadGate!=null && e.Map.StartsWith("map:")).Pages.Last().Switch1=0,"No early access with outside equipment");
            Reject(b=>b.Events.First(e=>e.RoadGate!=null && e.Map.StartsWith("map:")).RoadGate=null,"Reject a missing obstacle");
            Reject(b=>b.Events.First(e=>e.Name.StartsWith("Tool chest · ")).Pages[0].Commands.RemoveAll(c=>c.Op=="item"),
                "Reject a progression tool missing from its chest");
            Reject(b=>b.Events.First(e=>e.Name.StartsWith("Tool chest · ")).Pages[0].Commands.RemoveAll(c=>c.Op=="itemlevel"),
                "Confirm pickup before spending the reward");
            Reject(b=>b.Events.First(e=>e.Name.StartsWith("Tool chest · ")).X=11,"Reject an inaccessible tool chest");
            Reject(b=>b.Events.First(e=>e.Name.StartsWith("Boss shield · ")).RoadGate=null,"Reject a missing boss shield");
            Reject(b=>b.Events.Remove(b.Events.Last(e=>e.Name.StartsWith("Tool chest · "))),"Reject a missing finale chest");
            Reject(b=>b.Events.First(e=>e.Name.StartsWith("Boss shield · ")).Pages.Last().Switch2++,"Reject a shield with the wrong chest");
            Reject(b=>b.Events.First(e=>e.Name.StartsWith("Gold key · ")).RoadGate=null,"Reject a disabled gold key gate");
            Reject(b=>b.Events.Remove(b.Events.First(e=>e.RoadGate is {Station:>0})),"Reject an incomplete side target");
            Reject(b=>{
                var side=b.Events.First(e=>e.RoadGate is {Station:>0});
                side.RoadGate=side.RoadGate with {Tool=d.Tools[2].Item};
            },"Reject a substituted tool in a combination");
            Reject(b=>{
                var gate=b.Events.First(e=>e.RoadGate is {Requires:>0,Station:0});
                gate.RoadGate=gate.RoadGate with {Requires=0};
            },"Reject bypassing a combination");
            Reject(b=>b.Events.First(e=>e.Name.StartsWith("Tool chest · ")).Map=EventBook.MapKey(true,places[0].BossRoom),
                "Reject the tool behind its own boss");
            Check(all.Count(e=>e.Name.StartsWith("Gold key · "))==2*places.Length &&
                all.Count(e=>e.Name.StartsWith("Tool chest · "))==places.Length,"A separate chest and gold key puzzle in every dungeon, including the finale");
            Reject(b=>b.Events.First(e=>e.Name.StartsWith("Victory · ")).Pages[0].Commands.RemoveAll(c=>c.Op=="transfer"),
                "Reject a missing return after the boss");
            Reject(b=>b.Events.First(e=>e.Name.StartsWith("Leave · ")).Pages[0].Commands.Clear(),"Reject a missing route back");
        }
        bool finale=false;
        for(int i=0;i<places.Length;i++)
        {
            var entry=all.Single(e=>e.Map==d.Site.Script && e.X==d.Portals[i].X && e.Y==d.Portals[i].Y);
            var gate=entry.Pages.Last();
            Check(gate.Trigger==EventTrigger.Touch && gate.Switch1==(i==0?0:places[i-1].GuardianSwitch) &&
                gate.Commands.Single().Arg(1)==d.Levels.First(f=>f.Chapter==i).Id(0x77),"Portal "+(i+1)+" opens at the right stage");
            var victory=all.Single(e=>e.Name=="Victory · "+places[i].Name);
            finale=HasEnding(victory);
            Check(victory.Pages[0].Commands.Any(c=>c.Op=="maxhearts")== (i<places.Length-1 && d.Rewards.IsChecked==true) &&
                victory.Pages.Last().SelfSwitch=="A","One-time boss rewards before the ending");
            Check(victory.Map==EventBook.MapKey(true,places[i].BossRoom) && victory.Pages[0].Switch1==places[i].GuardianSwitch &&
                finale==(i==places.Length-1),"Boss "+(i+1)+" controls only the intended outcome");
        }
        bool HasEnding(ScriptEvent e)=>e.Pages[0].Commands.Any(c=>c.Op=="endgame");
        Check(finale && all.Count(HasEnding)==1,"Only the last guardian triggers victory");
        foreach(var f in d.Levels)
        {
            foreach(var (cell,order) in f.Quest.Runes)
            {
                var seals=all.Where(e=>e.Map==EventBook.MapKey(true,f.Id(cell)) && e.Name.StartsWith("Seal ")).OrderBy(e=>e.X).ToList();
                if(seals.Count!=3 || seals.Select(e=>e.Pages[1].Switch1).Distinct().Count()!=1)throw new Exception("Incomplete puzzle");
                for(int n=0;n<3;n++)
                {
                    var commands=seals[order[n]].Pages[0].Commands;
                    if(commands[0].Arg(3)!=n || !commands.Any(c=>c.Op=="variable" && c.Arg(4)==0) ||
                        commands.Count(c=>c.Op=="keys")!=(n==2?1:0))throw new Exception("Puzzle reset or reward");
                }
            }
            if(f.Boss>=0)
            {
                Check(f.Quest.BossKey>=0 && f.Quest.BossKey!=f.Boss &&
                    w.RoomEventsModel.ChestsOf(f.Id(f.Quest.BossKey)).Count(c=>c.Item==(int)ReceiptId.BigKey)==1 &&
                    w.RoomModel.Get(f.Id(f.Boss)).Doors[2].All(k=>k.DoorType==RoomDoorType.BigKey) &&
                    f.Rooms.Keys.Sum(p=>w.RoomModel.Get(f.Id(p)).Doors[2].Count(k=>k.DoorType==RoomDoorType.BigKey))==2*f.Draft.Sides(f.Boss).Length,
                    $"Chapter {f.Chapter+1} has a separate gold key with matching arena doors");
            }
            if(f.Quest.Locks.Count*2!=f.Rooms.Keys.Sum(p=>w.RoomModel.Get(f.Id(p)).Doors[2].Count(k=>k.Type==(byte)RoomDoorType.SmallKey)))
                throw new Exception("A lock lost its second face.");
            foreach(int c in f.Quest.Keys.Keys.Except(f.Quest.Runes.Keys))
                if(w.RoomEventsModel.ChestsOf(f.Id(c)).Single().Item!=(int)ReceiptId.SmallKey)throw new Exception("Key lost");
        }
        Check(true,"Saved lock faces, one-shot rewards, retry order and chest contents");
        var withFronts=w.FieldTilesNow(1).Cast<int>().ToArray();
        Check(w.World.Start==initial && d.Facades.Count>0 && FacadeChanges(d,ground,w.FieldTilesNow(1)),"Preserve start and ground outside the facades");
        Pump(w.UndoStep(true));Wait();Check(w.TestRoomsJson==source && w.BookModel.ToJson()==events && w.FieldTilesNow(1).Cast<int>().SequenceEqual(ground),"Undo the entire campaign");
        Pump(w.UndoStep(false));Wait();Check(w.TestRoomsJson==saved && w.BookModel.ToJson()==after && w.FieldTilesNow(1).Cast<int>().SequenceEqual(withFronts),"Redo all quest data and facades");
        Check(w.Save(),"Save campaign");
        var reload=new MainWindow(new GameDataChoice("Test","",assets)){Width=1400,Height=860};
        reload.Show();Pump(reload.Ready);Wait();
        Check(reload.TestRoomsJson==saved && reload.BookModel.ToJson()==after,"Reopen identical campaign and scripts");
        Check(reload.FieldTilesNow(1).Cast<int>().SequenceEqual(withFronts) && reload.World.Start is {Map:1,X:15,Y:15},"Original world preserved");
        reload.Close();
    }
}
