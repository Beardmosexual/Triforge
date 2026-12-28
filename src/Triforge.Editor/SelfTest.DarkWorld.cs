using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Triforge.Api;
using Triforge.Editor.Controls;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Modding;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void DarkWorldTest(MainWindow w,string folder,string assets,Action<string> log)
    {
        void Check(bool ok,string message){log((ok?"PASS ":"FAIL ")+message);if(!ok)throw new Exception(message);}
        void Pause()=>Pump(Task.Delay(80));
        var old=w.TestWorldJson();var events=w.BookModel.ToJson();var depth=w.DecorModel.ToJson();
        if(Environment.GetCommandLineArgs().Contains("--big-single"))
        {
            int huge=w.MakeField("Plateau",0,256,256,44);Pause();
            if(Environment.GetCommandLineArgs().Contains("--inlets"))
                for(int y=0;y<256;y++)for(int x=0;x<256;x++)
                    if((x/6+y/7)%3==0 && Math.Abs(x-128)>6)w.OpenTiles[y,x]=717;
            var darkProject=w.MakeDarkFields([huge],t=>log(t));
            Pump(darkProject);Pause();
            var other=w.World.Map(w.OppositeField(huge));
            Check(darkProject.Result==1 && other!=null && other.Width==256 && other.Height==256,"Largest manual sheet can be paired");
            int count=w.World.Tilesets.Single(t=>t.Id==other.Tileset).Types.Length;
            Check(count<16384,$"Custom sheet has headroom after {count} tiles");
            Check(w.Save(),"Saved max-sized field");
            log("OK darkworld");
            return;
        }
        var trial=new MainWindow.ShapeWindow(w,studio:true);
        for(int c=2;c<=5;c++)for(int r=2;r<=5;r++)foreach(int level in new[]{0,50,100})
        {
            var a=trial.PlanContinent(c,r,77133+c*719+r*573+level,level,100-level);
            var b=trial.PlanNight(a);
            var seen=new HashSet<PixelPoint>{b.Hubs[b.Home]};
            var queue=new Queue<PixelPoint>(seen);
            while(queue.TryDequeue(out var p))
            foreach(var q in new PixelPoint[]{new(p.X-1,p.Y),new(p.X+1,p.Y),new(p.X,p.Y-1),new(p.X,p.Y+1)})
                if(b.Road.Contains(q) && seen.Add(q))queue.Enqueue(q);
            Check(a.Hubs.SequenceEqual(b.Hubs) && seen.SetEquals(b.Road) && !seen.Overlaps(b.Water) &&
                b.Hubs.All(seen.Contains) && !a.Water.SetEquals(b.Water) && b.Road.All(p=>b.Rise[p.Y,p.X]==0) &&
                b.Links.All(l=>a.Links.All(k=>k.A!=l.A || k.B!=l.B || Math.Abs(l.Lane-k.Lane)>=5)) &&
                Enumerable.Range(0,a.Hubs.Length).All(n=>{
                    var t=MainWindow.PortalPoint(a,b,n);
                    return Enumerable.Range(0,4).All(i=>{
                        var q=new PixelPoint(t.X,t.Y+i);
                        return a.Reserve.Contains(q) && b.Reserve.Contains(q) && !a.Water.Contains(q) && !b.Water.Contains(q);});}),
                $"Connected dark roads, new passes and safe arrivals {c} × {r} at sea {level}");
        }
        trial.Close();
        var launch=w.OpenContinent();Pause();
        var d=w.WorldDialog;d.Extent.SelectedIndex=0;
        d.Seed.Value=42173;d.Move.IsChecked=true;d.TitleBox.Text="Foxglove Coast";
        if(Environment.GetCommandLineArgs().Contains("--large-world")){d.Across.SelectedIndex=3;d.Down.SelectedIndex=3;}
        Check(d.Pair.IsChecked==true && d.Night!=null,"Dark World defaults on");
        bool twist=!Environment.GetCommandLineArgs().Contains("--no-twins");
        Check(d.Twist.IsChecked==true && d.Twist.IsVisible,"Paired interiors default on for two worlds");
        d.Twist.IsChecked=twist;
        bool populated=Environment.GetCommandLineArgs().Contains("--populated-pairs");
        if(populated && !Environment.GetCommandLineArgs().Contains("--large-world")){d.Across.SelectedIndex=0;d.Down.SelectedIndex=0;}
        var light=d.Plan;var dark=d.Night;
        d.ShowNight.IsChecked=true;Pause();
        Snap(d,Path.Combine(folder,"preview.png"));
        d.Pair.IsChecked=false;
        Check(d.Night==null && !d.ShowNight.IsVisible && !d.Twist.IsVisible && light==d.Plan,"Opting out keeps the same daylight layout");
        d.Pair.IsChecked=true;Pause();
        Check(dark.Overview().Bgra.SequenceEqual(d.Night.Overview().Bgra),"Stable night seed");
        if(populated)
        {
            d.Populate.IsChecked=true;
            d.ShowNight.IsChecked=true;
            var daylight=d.RequestsFor(d.Plan);
            int darkFirst=d.Requests[0].Biome;
            d.Biomes.SelectedIndex=Array.IndexOf(MainWindow.ContinentWindow.Kinds,darkFirst)-8;
            Pause();Snap(d,Path.Combine(folder,"dark-defaults.png"));
            foreach(var slider in d.Rates)slider.Value=0;
            Check(d.Requests.Any(r=>r.Biome==darkFirst) && d.Requests.Where(r=>r.Biome==darkFirst).All(r=>!r.Any) &&
                daylight.SequenceEqual(d.RequestsFor(d.Plan)),"Zero a dark biome independently of daylight");
            d.ShowNight.IsChecked=false;
            Check(daylight.SequenceEqual(d.Requests),"Light preview retains all five rates");
            d.ShowNight.IsChecked=true;
            Check(d.Rates.All(s=>s.Value==0),"Return to the selected dark biome and its saved rates");
            foreach(var slider in d.Rates)slider.Value=100;
            d.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="AllWorldRates").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(d.Requests.All(r=>r.Biome>=10 && r.Village && r.Cave && r.Dungeon && r.Enemies>0 && r.Boss),
                "Preview requests adventures on dark biomes");
            d.ShowNight.IsChecked=false;
            Check(d.Requests.All(r=>r.Biome<10 && r.Any),"Preview requests on the light side");
            d.ShowNight.IsChecked=true;
            Snap(d,Path.Combine(folder,"dark-rates.png"));
        }
        d.Generate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        for(int i=0;i<1800 && d.Busy;i++)Pause();
        if(d.Failure!=null)throw d.Failure;
        Check(!d.Busy,"Build both worlds");Pump(launch);Pause();
        var pairs=w.DecorModel.WorldPairs;
        Check(pairs.Count==light.Hubs.Length && w.World.Maps.Count==1+pairs.Count*2 &&
            w.World.Start.Map==pairs[light.Home].Light && w.OpenNode.Id==w.World.Start.Map,"Start on the light side with two folders");
        Check(w.World.Maps.Skip(1).Select(m=>m.Tileset).Distinct().Count()==pairs.Count*2,"Independent sheets for all maps");
        if(populated)
        {
            log(w.WorldResult.Describe());
            Check(w.WorldResult is {Caves:>0,Dungeons:>0,Enemies:>0,Bosses:>0,Villages:>0},"Populated worlds include every category");
        }
        Check(w.Save(),"Save editable worlds");
        var json=w.TestWorldJson();var book=w.BookModel.ToJson();var marks=w.DecorModel.ToJson();
        Pump(w.UndoStep(true));Pause();
        Check(old==w.TestWorldJson() && events==w.BookModel.ToJson() && depth==w.DecorModel.ToJson(),"Undo both worlds with all links");
        Pump(w.UndoStep(false));Pause();
        Check(json==w.TestWorldJson() && book==w.BookModel.ToJson() && marks==w.DecorModel.ToJson(),"Redo world pairs");
        var reload=new MainWindow(new GameDataChoice("Test","",assets)){Width=1400,Height=860};
        reload.Show();Pump(reload.Ready);Pump(reload.Open(reload.OpenNode));Pause();
        Check(reload.TestWorldJson()==json && reload.BookModel.ToJson()==book && reload.DecorModel.ToJson()==marks,"Persistence of both worlds");
        if(populated)
        {
            var rooms=RoomBook.FromJson(reload.TestRoomsJson);
            if(Environment.GetCommandLineArgs().Contains("--town-stories"))TownStories(reload,rooms,false,log);
            var doors=reload.BookModel.Events.Where(v=>v.Name.StartsWith("Enter · ")).ToArray();
            Check(doors.Length>0 && doors.All(v=>{
                int id=v.Pages[0].Commands[0].Arg(1);
                return rooms.Room(id)!=null && reload.BookModel.Events.Any(back=>back.Map==EventBook.MapKey(true,id) &&
                    back.Pages.Any(page=>page.Commands.Any(c=>c.Op=="transfer" && c.Arg(0)==3 && EventBook.FieldKey(c.Arg(1))==v.Map)));
            }),"Every generated entrance has a room and return to its own field");
            var links=reload.DecorModel.WorldPairs.SelectMany(p=>p.Interiors??[]).ToList();
            if(!twist)Check(links.Count==0 && w.WorldResult.Paired==0,"Independent buildings with pairing disabled");
            else
            {
                Check(links.Count>0 && links.Select(l=>l.Light).Distinct().Count()==links.Count &&
                    links.Select(l=>l.Dark).Distinct().Count()==links.Count && links.All(l=>
                        reload.PairedRoom(l.Light)==l.Dark && reload.PairedRoom(l.Dark)==l.Light &&
                        rooms.Place(l.LightPlace).GuardianSwitch==0 && rooms.Place(l.LightPlace).Kind==rooms.Place(l.DarkPlace).Kind &&
                        rooms.Overlay(l.Dark)!=null),"Unique surviving links, both directions, no campaign gates");
                var homes=links.Where(l=>rooms.Place(l.LightPlace).Kind==Triforge.Modding.PlaceKind.House).ToList();
                var depths=links.Except(homes).ToList();
                Check(homes.Count>0 && homes.All(l=>rooms.Room(l.Light).Data!=rooms.Room(l.Dark).Data &&
                    rooms.Room(l.Light).Floor==rooms.Room(l.Dark).Floor),"Changed furnishings on matching floors");
                var locals=reload.BookModel.Events.Where(e=>e.Villager!=null && e.Map==EventBook.MapKey(true,e.Villager.Home))
                    .GroupBy(e=>e.Villager.Home).ToDictionary(g=>g.Key,g=>g.First());
                var hosts=homes.Where(l=>rooms.Room(l.Light).Floor==0).ToList();
                Check(hosts.Count>0 && hosts.All(l=>locals[l.Light].Villager.Name!=locals[l.Dark].Villager.Name &&
                    locals[l.Light].Pages[0].Sprite!=locals[l.Dark].Pages[0].Sprite &&
                    locals[l.Dark].Pages[0].Commands.Any(c=>c.T?.Replace("[2]"," ").Replace("[3]"," ").Contains(locals[l.Light].Villager.Name)==true)),
                    "Different residents remember the household across the mirror");
                HashSet<int> Stock(int id)=>reload.BookModel.Events.Where(e=>e.Map==EventBook.MapKey(true,id))
                    .SelectMany(e=>e.Pages).SelectMany(p=>p.Commands).Where(c=>c.Op=="displayware").Select(c=>c.Arg(0)).ToHashSet();
                var shops=hosts.Where(l=>Stock(l.Light).Count>0).ToList();
                Check(shops.Count>0 && shops.All(l=>Stock(l.Dark).Count==3 && !Stock(l.Light).SetEquals(Stock(l.Dark))),
                    "Mirrored merchants display three wares and different stock");
                Check(depths.Any(l=>rooms.Place(l.LightPlace).Kind==Triforge.Modding.PlaceKind.Dungeon) &&
                    depths.Any(l=>rooms.Place(l.LightPlace).Kind==Triforge.Modding.PlaceKind.Cave) &&
                    depths.All(l=>(l.Light&255)==((l.Dark&255)^15) && reload.RoomModel.Get(l.Light).Doors.SelectMany(a=>a).All(d=>
                        reload.RoomModel.Get(l.Dark).Doors.SelectMany(a=>a).Any(e=>(int)e.Side==((int)d.Side<2?(int)d.Side:(int)d.Side^1)))),
                    "Actual door graph reflected across each dungeon and cave");
                Check(depths.Select(l=>l.DarkPlace).Distinct().All(place=>rooms.Rooms.Any(r=>r.Place==place &&
                    r.Chests.Count>0 && reload.PairedRoom(r.Id)==0)),"New treasure wing in each reflected depth");
                Check(depths.Any(l=>rooms.Room(l.Dark).Sprites.Length>4),"New dungeon inhabitants");
                Check(hosts.Count+depths.Select(l=>l.DarkPlace).Distinct().Count()==w.WorldResult.Paired,
                    "Reported sites count only committed counterpart entrances");
            }
            if(pairs.Count==25)
            {
                Check(rooms.FreeBank()>=0 && rooms.Places.Any(p=>p.Name.Contains("Village interiors")) &&
                    w.WorldResult.Villages>40,"Sharing floors leaves room for villages across both 25-map regions");
                var prisoners=reload.BookModel.Events.Where(v=>v.Trial?.Kind==TrialKind.Prisoner).ToArray();
                Check(prisoners.Length>0 && prisoners.All(captive=>reload.BookModel.Events.Count(v=>
                    v.RescuedFrom==captive.Id && v.Villager!=null && doors.Any(door=>
                    door.Pages[0].Commands[0].Arg(1)==v.Villager.Home && pairs.Any(pair=>
                    door.Map==EventBook.FieldKey(pair.Light) || door.Map==EventBook.FieldKey(pair.Dark))))==1),
                    "Each rescued prisoner has exactly one home in the generated worlds after reopen");
            }
        }
        int crystals=0,flowers=0,trees=0;
        for(int n=0;n<pairs.Count;n++)
        foreach(bool night in new[]{false,true})
        {
            var land=night?dark:light;
            var pair=pairs[n];
            int id=night?pair.Dark:pair.Light;
            var m=reload.World.Map(id);
            Check(m.Overlay==MainWindow.BiomeSkies.Region(land.ClimateOf(n),land.Seed,n,night),$"Seeded atmosphere on {m.Name}");
            var sheet=reload.World.Tilesets.Single(t=>t.Id==m.Tileset);
            var e=reload.BookModel.Events.Single(e=>e.Id==(night?pair.Return:pair.Outbound));
            var page=e.Pages.Single();
            var cmd=page.Commands.Single();
            int to=night?pair.Light:pair.Dark;
            Check(reload.OppositeField(id)==to && e.Map==EventBook.FieldKey(id) && page.Sprite==(int)SpriteId.Whirlpool &&
                page.Trigger==EventTrigger.Touch && page.Priority==EventPriority.Below && cmd.Op=="transfer" &&
                cmd.Arg(0)==3 && cmd.Arg(1)==to && cmd.Arg(2)==e.X && cmd.Arg(3)==e.Y+3 &&
                !reload.BookModel.Events.Any(v=>v.Map==EventBook.FieldKey(to) && v.X==e.X && v.Y==e.Y+3),
                $"Portal {id} at {e.X},{e.Y} to {to} at {e.X},{e.Y+3}");
            var saved=reload.DecorModel.Depth[$"{MainWindow.FieldBase+id}/0/32/32"];
            var bottom=m.GetTiles();var top=BookUpper.Decode(m.Upper,bottom.Length);
            bool clear=true,aligned=true;
            foreach(var p in land.Cells(n))
            {
                var q=land.Local(n,p);var t=saved.GetValueOrDefault(q.Y<<16|q.X);int i=q.Y*32+q.X;
                if(populated && !land.Road.Contains(p) && !(q.X==e.X && q.Y>=e.Y && q.Y<=e.Y+3))continue;
                if(t==null){clear=false;break;}
                aligned&=t.Tile==bottom[i] && top[i]==(t.Detail>=0?t.Detail:t.Crown) &&
                    t.Biome==land.Soil[p.Y,p.X] && land.Water.Contains(p)==(t.Terrain=="auto:lake");
                if(land.Road.Contains(p) || q.X==e.X && q.Y>=e.Y && q.Y<=e.Y+3)
                    clear&=t.Rise==0 && t.Surface<=0 && top[i]<0 && t.Tile>=BookMap.OwnBase && sheet.Types[t.Tile-BookMap.OwnBase]==0;
                if(t.Plant==19)crystals++;
                if(t.Plant==23)trees++;
                if(t.Plant is 21 or 22)flowers++;
            }
            Check(clear && (populated || aligned),"Walkable roads, clear portal and aligned art in "+m.Name);
            if(populated)
            {
                var enemies=reload.BookModel.Events.Where(v=>v.Map==e.Map && v.Encounter!=null).ToArray();
                Check(!reload.BookModel.Events.Any(v=>v.Map==e.Map && v.Villager!=null &&
                    Math.Abs(v.X-e.X)<=1 && v.Y>=e.Y-1 && v.Y<=e.Y+4),"Villagers leave the portal approach open on "+m.Name);
                Check(enemies.Length>0 && enemies.All(v=>Math.Max(Math.Abs(v.X-e.X),Math.Abs(v.Y-e.Y))>3 &&
                    Math.Max(Math.Abs(v.X-e.X),Math.Abs(v.Y-e.Y-3))>2),"Portal and landing clear of encounters on "+m.Name);
            }
            var roads=reload.BookModel.Events.Where(v=>v.Map==e.Map && v.Name.StartsWith("Road · ")).ToArray();
            if(populated)
            {
                var occupied=reload.BookModel.Events.Where(v=>v.Map==e.Map && v.Villager!=null)
                    .Select(v=>new PixelPoint(v.X,v.Y)).ToHashSet();
                foreach(var swirl in reload.BookModel.Events.Where(v=>v.Map==e.Map && v.Pages[0].Sprite==(int)SpriteId.Whirlpool))
                    for(int dx=-1;dx<=1;dx++)for(int dy=-1;dy<=1;dy++)occupied.Add(new(swirl.X+dx,swirl.Y+dy));
                var reached=new HashSet<PixelPoint>();
                var todo=new Queue<PixelPoint>();todo.Enqueue(new(e.X,e.Y+3));
                while(todo.TryDequeue(out var p))
                {
                    if((uint)p.X>=32 || (uint)p.Y>=32 || occupied.Contains(p))continue;
                    int tile=bottom[p.Y*32+p.X];
                    if(tile<BookMap.OwnBase || sheet.Types[tile-BookMap.OwnBase]!=0 || !reached.Add(p))continue;
                    todo.Enqueue(new(p.X+1,p.Y));todo.Enqueue(new(p.X-1,p.Y));
                    todo.Enqueue(new(p.X,p.Y+1));todo.Enqueue(new(p.X,p.Y-1));
                }
                Check(roads.All(v=>reached.Contains(new(v.X,v.Y))),"Every road reached from the return landing on "+m.Id);
            }
            Check(roads.Length==land.Links.Count(l=>l.A==n || l.B==n)*2 && roads.All(v=>{
                var c=v.Pages.Single().Commands.Single();
                return pairs.Any(p=>(night?p.Dark:p.Light)==c.Arg(1)) &&
                    !reload.BookModel.Events.Any(u=>u.Map==EventBook.FieldKey(c.Arg(1)) && u.X==c.Arg(2) && u.Y==c.Arg(3));}),
                "Roads stay in their own world "+m.Id);
            if(n==land.Home || night && n<3)
            {
                Pump(reload.Open(Find(reload.Maps,MapKind.Field,m.Id)));Pause();
                Snap(reload,Path.Combine(folder,(night?"dark":"light")+n+".png"));
            }
        }
        if(!populated)Check(crystals>0 && trees>0 && flowers>0,$"Crystal tiles {crystals}, dark trees {trees}, glowing flowers {flowers}");
        if(populated && !twist)
        {
            (string,string,string,string) State()=>(reload.TestWorldJson(),reload.TestRoomsJson,reload.BookModel.ToJson(),reload.DecorModel.ToJson());
            bool added=false;
            foreach(var pair in pairs)
            {
                var originalPair=State();
                var add=reload.AddNightInteriors(pair.Light);Pump(add);Pause();
                if(add.Result==0)continue;
                added=true;
                var linked=State();
                var twins=reload.DecorModel.WorldPairs.Single(f=>f.Light==pair.Light).Interiors.ToArray();
                Check(twins.Length>0 && twins.All(t=>reload.PairedRoom(t.Light)==t.Dark),"Add missing interiors to an old pair");
                Check(reload.Save(),"Save retrofitted building sheets");
                Pump(reload.UndoStep(true));Pause();
                Check(State()==originalPair,"Undo retrofit with art, rooms and events");
                Pump(reload.UndoStep(false));Pause();
                Check(State()==linked,"Redo retrofit with art, rooms and events");
                var repeat=reload.AddNightInteriors(pair.Dark);Pump(repeat);Pause();
                Check(twins.All(t=>reload.PairedRoom(t.Light)==t.Dark),"Run from either field without duplicating a paired door");
                break;
            }
            Check(added,"Find at least one vacant site after reopening a populated pair");
        }
        // A legacy folder can be paired in one command, excluding maps already
        // linked on either side. Exercise real project sizes, including minimum.
        int tiny=reload.MakeField("Little orchard",0,16,15,44);
        Pause();
        int wide=reload.MakeField("Old river",0,52,26,44);
        Pause();
        var before=reload.TestWorldJson();var beforeEvents=reload.BookModel.ToJson();
        var beforeMarks=reload.DecorModel.ToJson();
        var source=reload.World.Maps.First();
        var original=source.GetTiles();
        var backfill=reload.MakeDarkFields([source.Id,tiny,wide,wide,pairs[0].Dark,pairs[0].Light]);
        Pump(backfill);Pause();
        Check(backfill.Result==3 && reload.DecorModel.WorldPairs.Count==pairs.Count+3,"Pair just the missing fields, including a 16 × 15 map");
        Check(reload.World.Map(source.Id).GetTiles().SequenceEqual(original),"Manual field tiles are unchanged");
        foreach(int id in new[]{source.Id,tiny,wide})
        {
            var src=reload.World.Map(id);var twin=reload.World.Map(reload.OppositeField(id));
            Check(twin!=null && twin.Width==src.Width && twin.Height==src.Height && reload.OppositeField(twin.Id)==id,
                "Preserve dimensions and pair direction on "+src.Name);
            var ground=reload.DecorModel.Depth[$"{MainWindow.FieldBase+twin.Id}/0/{twin.Width}/{twin.Height}"];
            var portal=reload.BookModel.Events.Single(v=>v.Map==EventBook.FieldKey(twin.Id));
            Check(ground.Values.Any(t=>t.Terrain=="auto:path") && ground.Values.Any(t=>t.Terrain=="auto:lake") &&
                Enumerable.Range(0,4).All(d=>ground[(portal.Y+d)<<16|portal.X] is {Rise:0,Surface:<=0,Crown:<0,Detail:<0}),
                "Walkable return and new paths on "+twin.Name);
        }
        var again=reload.MakeDarkFields([tiny,wide,reload.OppositeField(tiny)]);Pump(again);
        Check(again.Result==0,"Paired fields cannot create duplicates");
        int partner=reload.OppositeField(tiny);
        var cleaned=reload.DecorModel.WorldPairs.Single(p=>p.Dark==partner);
        Pump(reload.DeleteNode(Find(reload.Maps,MapKind.Field,partner)));Pause();
        Check(reload.OppositeField(tiny)==0 && reload.BookModel.Events.All(e=>e.Id!=cleaned.Outbound && e.Id!=cleaned.Return),
            "Deleting one side removes its generated portal on the other side");
        Pump(reload.UndoStep(true));Pause();
        Check(reload.OppositeField(tiny)==partner && reload.BookModel.Events.Any(e=>e.Id==cleaned.Outbound),"Undo restores both portal ends");
        Pump(reload.UndoStep(true));Pause();
        Check(reload.TestWorldJson()==before && reload.BookModel.ToJson()==beforeEvents && reload.DecorModel.ToJson()==beforeMarks,
            "Batch generation undoes in one step");
        reload.Close();
        log("OK darkworld");
    }
}
