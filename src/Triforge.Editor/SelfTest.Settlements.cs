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
    private static void SettlementTest(MainWindow w,string folder,string assets,Action<string> log)
    {
        void Check(bool ok,string label){log((ok?"PASS ":"FAIL ")+label);if(!ok)throw new Exception(label);}
        void Wait()=>Pump(Task.Delay(95));
        void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        string All(MainWindow window)=>window.TestWorldJson()+window.BookModel.ToJson()+window.TestRoomsJson+window.DecorModel.ToJson();
        var before=All(w);int at=w.JournalAt;
        var launch=w.OpenContinent();Wait();var d=w.WorldDialog;d.Extent.SelectedIndex=0;
        d.Pair.IsChecked=false;d.Seed.Value=42173;
        Check(d.Requests==null,"Terrain-only default");
        d.Populate.IsChecked=true;Wait();
        var initial=d.Requests.ToArray();
        Check(initial.Select(r=>r.Biome).Distinct().Count()>1,"Several dominant biomes");
        d.Biomes.SelectedIndex=Array.IndexOf(MainWindow.ContinentWindow.Kinds,initial[0].Biome);
        Wait();Snap(d,Path.Combine(folder,"rates.png"));
        foreach(var slider in d.Rates)slider.Value=0;
        Check(d.Requests.Select((r,i)=>r.Biome==initial[0].Biome?!r.Any:r==initial[i]).All(x=>x),"Zero only the selected biome");
        void Control(string name)=>Click(d.GetVisualDescendants().OfType<Button>().Single(b=>b.Name==name));
        Control("AllWorldRates");Check(!d.Requests.Any(r=>r.Any),"Silence all maps");
        d.Rates[4].Value=100;Control("AllWorldRates");
        Check(d.Requests.All(r=>r.Boss && r.Enemies==0 && !r.Interiors),"Boss without regular enemies");
        Control("DefaultWorldRates");
        Check(initial.SequenceEqual(d.Requests),"Restore default rates and seeded plans");
        bool mixed=Environment.GetCommandLineArgs().Contains("--mixed");
        if(Environment.GetCommandLineArgs().Contains("--wide"))
        {
            d.Across.SelectedIndex=3;d.Down.SelectedIndex=3;d.Seed.Value=118002;
        }
        if(!mixed)
        {
            if(!Environment.GetCommandLineArgs().Contains("--wide")){d.Across.SelectedIndex=0;d.Down.SelectedIndex=0;}
            foreach(var s in d.Rates)s.Value=100;
            Control("AllWorldRates");
            Check(d.Requests.All(r=>r.Enemies==10 && r.Boss && r.Village && r.Dungeon && r.Cave),"Request every category on every field");
        }
        d.Move.IsChecked=true;
        Wait();Snap(d,Path.Combine(folder,"preview.png"));
        var requests=d.Requests.ToArray();var plan=d.Plan;
        d.TitleBox.Text="Wild Marches";Click(d.Generate);
        for(int i=0;d.Busy && i<1800;i++)Wait();
        if(d.Failure!=null)throw d.Failure;
        Check(!d.Busy,"Finished creating the populated world");Pump(launch);Wait();
        var totals=w.WorldResult;log(totals.Describe());
        Check(w.JournalAt==at+1,"Exactly one world edit");
        var events=w.BookModel.Events;
        var book=RoomBook.FromJson(w.TestRoomsJson);
        log($"Rooms {book.Rooms.Count}, villagers {events.Count(e=>e.Villager!=null)}, physical gates {events.Count(e=>e.Name.StartsWith("Enter · ") && e.Pages[0].Sprite<0 && (e.Name.EndsWith(" cave") || e.Name.EndsWith(" dungeon")))/2}");
        Check(events.Count(e=>e.Name.StartsWith("Road · "))==4*plan.Links.Count,"Two lanes in both directions");
        var maps=w.World.Maps.Skip(1).ToArray();
        Check(maps.Length==requests.Length,"One map per population plan");
        for(int i=0;i<maps.Length;i++)
        {
            var r=requests[i];var map=maps[i];var key=EventBook.FieldKey(map.Id);
            var local=events.Where(e=>e.Map==key).ToList();
            var sites=local.Where(e=>e.Encounter!=null).ToList();
            int bosses=sites.Count(e=>e.Encounter.Rank==4);
            log($"{map.Id} {map.Name} enemies {sites.Count-bosses}/{MainWindow.PatrolBudget(r.Enemies,map.Width,map.Height)}, bosses {bosses}/{r.Boss}, entrances {local.Count(e=>e.Name.StartsWith("Enter"))}");
            Check(bosses<=(r.Boss?1:0) && sites.Count-bosses<=MainWindow.PatrolBudget(r.Enemies,map.Width,map.Height) &&
                sites.All(e=>!plan.Road.Contains(new(e.X+plan.Origin(i).X,e.Y+plan.Origin(i).Y)) &&
                !string.IsNullOrEmpty(e.Encounter.Habitat) && (e.Encounter.Rank!=4 || !string.IsNullOrWhiteSpace(e.Encounter.BossName))),
                "Population matches preview and keeps roads clear on "+map.Name);
            foreach(var e in local.Where(e=>e.Name.StartsWith("Enter · ")))
            {
                var cmd=e.Pages.First().Commands.First();var id=cmd.Arg(1);
                var place=book.Place(book.Room(id).Place);
                bool allowed=place.Kind switch {Triforge.Modding.PlaceKind.Cave=>r.Cave,Triforge.Modding.PlaceKind.Dungeon=>r.Dungeon,_=>r.Village};
                Check(allowed && events.Any(x=>x.Map==EventBook.MapKey(true,id) && x.Pages.Any(p=>p.Commands.Any(c=>c.Op=="transfer" && c.Arg(0)==3 && c.Arg(1)==map.Id))),
                    $"Entrance and return {e.Name} {e.X},{e.Y} room {id:X}");
            }
        }
        if(!mixed)Check(totals.Villages>0 && totals.Houses>0 && totals.Enemies>0 && totals.Bosses>0 &&
            totals.Caves>0 && totals.Dungeons>0,"All five categories created together");
        Snap(w,Path.Combine(folder,"generated.png"));
        Check(w.Save(),"Save populated fields");
        var after=All(w);
        Pump(w.UndoStep(true));Wait();Check(All(w)==before,"Undo includes structures, atmosphere, events, map and rooms");
        Pump(w.UndoStep(false));Wait();Check(All(w)==after,"Redo restores exact populated world");
        var reload=new MainWindow(new GameDataChoice("Test","",assets)){Width=1400,Height=860};
        reload.Show();Pump(reload.Ready);Pump(reload.Open(reload.OpenNode));Wait();
        Check(All(reload)==after,"Save and reopen all layers and room data");
        foreach(var m in maps)
        {
            Pump(reload.Open(Find(reload.Maps,MapKind.Field,m.Id)));Wait();
            var marks=reload.DecorModel.Depth[$"{MainWindow.FieldBase+m.Id}/0/32/32"];
            Check(marks.All(k=>reload.OpenTiles[k.Key>>16,k.Key&65535]==k.Value.Tile),"Saved tiles agree with terrain markers for "+m.Name);
            int n=Array.IndexOf(maps,m);
            var sheet=reload.World.Tilesets.Single(t=>t.Id==m.Tileset);
            Check(plan.Cells(n).Where(plan.Road.Contains).Select(p=>plan.Local(n,p)).All(p=>{
                var t=marks[p.Y<<16|p.X];
                return t.Design==null && t.Surface<=0 && t.Tile>=BookMap.OwnBase && sheet.Types[t.Tile-BookMap.OwnBase]==0;
            }),"All main road tiles stay walkable on "+m.Name);
        }
        reload.Close();
    }
}
