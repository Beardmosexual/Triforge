using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Modding;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void EncounterTest(MainWindow w,string folder,string assets,Action<string> log)
    {
        void Check(bool ok,string label){log((ok?"PASS ":"FAIL ")+label);if(!ok)throw new Exception(label);}
        void Wait()=>Pump(Task.Delay(125));
        void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Task work=null;MainWindow.ShapeWindow d=null;
        void Open(){work=w.ShapePaint("Populate enemies");Wait();d=w.Shapes;Check(d?.Title.Contains("Populate enemies")==true,"Dedicated enemy tool");}
        void Close(bool apply){if(apply)Click(d.ApplyButton);else d.Close();Pump(work);Wait();}
        void Drag(int x,int y,int a,int b){d.CanvasMap.TestPress(new(x,y),false);d.CanvasMap.TestDrag(new(a,b));d.CanvasMap.TestRelease(new(a,b));Wait();}
        string Layout()=>string.Join(",",d.Population.Select(e=>$"{e.X}/{e.Y}/{e.Name}"));
        var random=new Random(430);
        var visit=new MapEventRunner.EncounterVisit(new(4,100,3,[8,13,14]),8);
        var rolls=new HashSet<int>();
        for(int i=0;i<100;i++){visit.Roll(random);rolls.Add(visit.Type);}
        Check(rolls.SetEquals(new[]{8,13,14}),"Random sites stay within their local pool");
        visit.Defeat();for(int i=0;i<179;i++)if(visit.Ready(random))throw new Exception("Early respawn");
        Check(visit.Ready(random),"Three second spawner fires after 180 playing frames");
        var once=new MapEventRunner.EncounterVisit(new(),8);once.Defeat();
        Check(!Enumerable.Range(0,1000).Any(_=>once.Ready(random)),"Single encounter stays defeated");
        Check(FieldEncounters.Numbers(0,8)==(8,0) && FieldEncounters.Numbers(1,8)==(16,0) &&
            FieldEncounters.Numbers(2,8)==(8,155) && FieldEncounters.Numbers(3,8)==(16,145) &&
            FieldEncounters.Numbers(4,8)==(32,135),"Five distinct stat profiles");
        var habitats=new[]{"Open grass","Woodland","Wetlands","Rocky heights","Dry ground","Shadow woods","Crystal fen","Roadside"};
        var bonuses=new HashSet<string>();
        foreach(string habitat in habitats)
        {
            var used=new HashSet<string>();
            for(int n=0;n<64;n++)
            {
                var title=Minibosses.Generate("map:1",4,5,8,habitat,155,used);
                if(!used.Add(title) || title.Length>19 || title.Split(' ').Length!=2)
                    throw new Exception("Unusable miniboss name "+title);
            }
            var low=Minibosses.Rewards(habitat,1);
            var mid=Minibosses.Rewards(habitat,2);
            var high=Minibosses.Rewards(habitat,3);
            Check(low.Length==2 && mid.Length==2 && high.Length==3 &&
                low[0]==PickupId.BlueRupee && mid[0]==PickupId.RedRupee && high.Take(2).SequenceEqual(mid) &&
                low.Concat(mid).Concat(high).All(id=>(int)id>=0xd8 && (int)id<=0xe2) &&
                bonuses.Add(string.Join(",",low.Concat(mid).Concat(high))),
                habitat+" has 64 distinct short names, three reward tiers and a distinct supply mix");
        }
        Check(Minibosses.Tier(16,1)==1 && Minibosses.Tier(24,1)==2 && Minibosses.Tier(48,1)==3 &&
            Minibosses.Tier(16,5)==2 && Minibosses.Tier(16,6)==3,"Starting HP and actual contact damage both raise rewards");
        var legacy=new ScriptEvent{Id=17,X=5,Y=3,Map="map:1",Encounter=new(4,Habitat:"Woodland")};
        string oldTitle=Minibosses.Title(legacy.Encounter,legacy,8);
        Check(new MapEventRunner.EncounterVisit(legacy.Encounter,8,legacy).Title==oldTitle &&
            legacy.Encounter.BossName==null && Minibosses.Title(legacy.Encounter with {BossName="Elder"},legacy,8)=="Elder",
            "Pre-name markers keep a stable identity without a file migration");
        Check(FieldEncounters.InRange(104,0,false) && !FieldEncounters.InRange(80,80,false) &&
            FieldEncounters.InRange(80,80,true) && !FieldEncounters.InRange(133,0,true) &&
            FieldEncounters.InRange(150,0,true,true) && !FieldEncounters.InRange(150,0,false,true) &&
            !FieldEncounters.InRange(180,0,true,true),"Proximity, focus hysteresis and bounded knockback grace");
        var meter=new uint[256*224];
        FieldEncounters.DrawMeter(meter,256,224,128,191,oldTitle.ToUpperInvariant(),"8/16",8,16,12,10,0);
        // Sample beneath the three-pixel tick marks.
        uint At(int i)=>meter[209*256+41+i];
        Check(At(0)==0xffe73753 && At(86)==At(0) && At(87)==0xffffc879 && At(150)==0xff523246 &&
            meter.Take(191*256).All(p=>p==0),"Half health, delayed damage and empty track draw separately below the field HUD");
        w.DecorModel.Depth.Clear();
        var original=w.BookModel.ToJson();
        var types=MainWindow.ShapeWindow.FieldRoster;
        var allRanks=new EventBook();
        foreach(var t in types)for(int rank=0;rank<5;rank++)
            allRanks.Events.Add(new ScriptEvent{Id=allRanks.NewEventId(),Map="map:1",Encounter=new(rank,85,10,[(int)t],"Open grass"),
                Pages=[new EventPage{Sprite=(int)t,GameBehavior=true,Trigger=EventTrigger.Call}]});
        var roundTrip=EventBook.FromJson(allRanks.ToJson());
        Check(roundTrip.Events.Count==types.Length*5 && roundTrip.Events.Select((e,i)=>e.Encounter.Rank==i%5 &&
            e.Pages[0].Sprite==(int)types[i/5] && e.Encounter.Pool[0]==e.Pages[0].Sprite).All(b=>b),
            $"All {types.Length} enemy types retain all five rank choices in the event book");
        Open();Check(d.Population.Count==9,"Initial count on blank field");
        var boss=d.Population.Single(e=>e.Encounter.Rank==4);
        Check(!string.IsNullOrWhiteSpace(boss.Encounter.BossName) && boss.Name.StartsWith(boss.Encounter.BossName) &&
            d.Population.All(e=>e.Encounter.Rank==4 || e.Encounter.BossName==null),"Only the gold marker gets a generated name");
        d.PowerMode.SelectedIndex=5;
        Check(d.Population.Select(e=>e.Encounter.BossName).Distinct().Count()==9,"Nine minibosses have different names");
        d.PowerMode.SelectedIndex=0;
        Check(d.Population.All(e=>Math.Max(Math.Abs(e.X-15),Math.Abs(e.Y-15))>5),"Player's start stays clear");
        string first=Layout();d.WildSeed.Value=222;Check(Layout()!=first,"Seed changes positions");
        d.WildSeed.Value=1842;Check(Layout()==first,"Reproducible layout");
        d.HabitatChoice.SelectedIndex=7;Check(d.Population.Count==0 && !d.ApplyButton.IsEnabled,"No fen sites on plain grass");
        d.HabitatChoice.SelectedIndex=0;
        Drag(2,1,13,12);Check(d.Population.Count>0 && d.Population.All(e=>e.X is >=2 and <=13 && e.Y is >=1 and <=12),"Drawn area respected");
        Close(false);Check(w.BookModel.ToJson()==original,"Cancel leaves events untouched");
        w.OpenGenerator();d=w.Shapes;d.Climate.SelectedIndex=1;d.WildSeed.Value=8711;
        d.Sliders["Connections"].Value=2;d.Sliders["Tree density"].Value=85;
        Pump(d.Pending);Wait();Click(d.ApplyButton);Pump(w.GeneratorCommit);Wait();
        var field=d.Output.ToDictionary(k=>k.Key,k=>k.Value);
        Open();d.EnemySpacing.Value=3;d.EnemyCount.Value=22;Wait();
        log("Population "+Layout());
        Check(d.Population.Count>3 && d.Population.Select(e=>e.Encounter.Habitat).Distinct().Count()>1,"Multiple local habitats detected");
        Check(d.Population.All(e=>!field.TryGetValue(new(e.X,e.Y),out var m) || m.Surface<=0 && !m.Ramp &&
            !m.Trail && m.Terrain is not ("auto:lake" or "auto:path" or "wild:tree" or "wild:plant") &&
            m.Crossing==null && m.Cascade==null && m.Design==null),"Dry open ground with crossings, paths and plants protected");
        Snap(d,Path.Combine(folder,"population.png"));
        Close(true);
        string after=w.BookModel.ToJson();Check(after!=original,"Commit population to event book");
        if(Environment.GetCommandLineArgs().Contains("--encounter-field"))
        {
            Check(w.Save(),"Save the generated combat field");
            return;
        }
        Open();d.HabitatChoice.SelectedIndex=2;
        var woods=w.BookModel.Events.Where(e=>e.Encounter?.Habitat=="Woodland").Select(e=>e.Id).ToHashSet();
        Check(woods.Count>0 && woods.SetEquals(d.ReplaceIds) && d.Population.All(e=>e.Encounter.Habitat=="Woodland"),
            "Region edits preserve all other habitats");
        Close(false);
        Pump(w.UndoStep(true));Wait();Check(w.BookModel.ToJson()==original,"One undo");
        Pump(w.UndoStep(false));Wait();Check(w.BookModel.ToJson()==after,"Redo population");
        var keep=w.BookModel.Events.First(e=>e.Encounter!=null);
        keep.Name="Custom quest";
        Open();Check(!d.ReplaceIds.Contains(keep.Id) && d.ReplaceIds.Count==w.BookModel.Events.Count(e=>e.Encounter!=null)-1,"Hand-edited event protected");
        Click(d.GetVisualDescendants().OfType<Button>().First(b=>b.Content as string=="Clear generated sites"));
        Check(d.Population.Count==0 && d.ApplyButton.IsEnabled,"Clear preview");Close(true);
        Check(w.BookModel.Events.Any(e=>e.Name=="Custom quest") && w.BookModel.Events.Count(e=>e.Encounter!=null)==1,"Only untouched generated events removed");
        Pump(w.UndoStep(true));Pump(w.UndoStep(true));Pump(w.UndoStep(true));Wait();
        Check(w.BookModel.ToJson()==original,"Reset disposable field");
        Open();d.EnemyCount.Value=1;d.SpawnMode.SelectedIndex=3;d.VisitChance.Value=100;d.RespawnTime.Value=3;
        d.SpeciesChoice.SelectedIndex=Array.IndexOf(MainWindow.ShapeWindow.FieldRoster,SpriteId.GreenSwordSoldier)+1;
        d.PowerMode.SelectedIndex=5;Drag(22,13,22,13);
        var pinnedName=d.Population.Single().Encounter.BossName;
        Snap(d,Path.Combine(folder,"miniboss.png"));
        d.PowerMode.SelectedIndex=4;Drag(8,13,8,13);
        d.PowerMode.SelectedIndex=1;Drag(15,8,15,8);
        Check(d.EnemyPins.Count==3 && d.Population.Count==3,"Pin three ranks of the same enemy");
        Snap(d,Path.Combine(folder,"ranks.png"));
        Close(true);Check(w.Save(),"Save combat field");
        string saved=w.BookModel.ToJson();
        var reload=new MainWindow(new GameDataChoice("Test","",assets)){Width=1400,Height=860};
        reload.Show();Pump(reload.Ready);Pump(reload.Open(reload.OpenNode));Wait();
        Check(reload.BookModel.ToJson()==saved && reload.BookModel.Events.Count(e=>e.Encounter?.Seconds==3)==3,"Reopen with exact ranks and spawners");
        var reopened=reload.BookModel.Events.Single(e=>e.Encounter?.Rank==4);
        Check(!string.IsNullOrWhiteSpace(pinnedName) && reopened.Encounter.BossName==pinnedName &&
            new MapEventRunner.EncounterVisit(reopened.Encounter,reopened.Pages[0].Sprite,reopened).Title==pinnedName,
            "Pinned name survives changing strength, save, reopen and live encounter creation");
        reload.Close();
    }
}
