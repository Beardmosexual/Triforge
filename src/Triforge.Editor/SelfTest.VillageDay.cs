using Triforge.Api;
using Triforge.Modding;
using D=Triforge.Modding.VillageDay;
using Ram=Triforge.ZeldaGame.Ram;
using Cell=(int X,int Y);

namespace Triforge.Editor;

internal static partial class SelfTest
{
    // Standalone rule checks. No game loop, window, project write or live save.
    internal static void VillageDayRules(Action<string> log)
    {
        void Check(bool ok,string name)
        {
            if(!ok)throw new InvalidOperationException(name);
            log("PASS "+name);
        }
        var book=new EventBook();
        const int home=1792;
        string field=EventBook.FieldKey(17),room=EventBook.MapKey(true,home);
        ScriptEvent Add(string map,string name,int x,int y,EventTrigger trigger,EventCommand command)
        {
            var e=new ScriptEvent{Id=book.NewEventId(),Name=name,Map=map,X=x,Y=y};
            e.Pages[0].Trigger=trigger;e.Pages[0].Commands.Add(command);book.Events.Add(e);return e;
        }
        var door=Add(field,"Enter · Orchard",10,8,EventTrigger.Touch,new("transfer",null,2,home,7,10,2,1));
        var other=Add(field,door.Name,11,8,EventTrigger.Touch,new("transfer",null,2,home,8,10,2,1));
        Add(room,"Leave · Orchard",7,12,EventTrigger.Touch,new("transfer",null,3,17,10,9,2,1));
        Add(room,"Leave · Orchard",8,12,EventTrigger.Touch,new("transfer",null,3,17,11,9,2,1));
        var shelf=Add(room,"For sale · Bombs",5,9,EventTrigger.Enter,new("displayware",null,12,0));
        var custom=Add(room,"Secret crate",6,9,EventTrigger.Enter,new("displayware",null,11,1));
        var keeper=Add(room,"Jan",6,6,EventTrigger.Action,EventCommand.Say("Hello."));
        keeper.Villager=new(home,"Jan","Shopkeeper",[],"Books","");
        var page=keeper.Pages[0];page.Stepping=false;page.Sprite=187;
        var neighbor=Add(field,"Aster",6,11,EventTrigger.Action,EventCommand.Say("Hello."));
        neighbor.Villager=new(home,"Aster","Neighbor",[],"Stones","");
        var np=neighbor.Pages[0];np.Stepping=false;np.Sprite=187;np.Move=EventMove.Route;
        np.Route=["Wait "+(60+home%60),"Face left","Wait 75","Face Link","Wait 100","Face down","Wait 120"];
        var homes=new Dictionary<int,Cell[]>{{home,[(4,5)]}};
        bool Floor(int map,int x,int y)=>map==17 && x is >0 and <24 && y is >8 and <21 && (x!=8 || y==12);
        D Plan()=>D.Build(book,homes,Floor);
        string before=book.ToJson();
        var d=Plan();
        Check(d.People.Count==3 && d.Visits[room].Count==1,"one keeper and one neighbour with a second address");
        Check(d.Doors.SetEquals([door,other]) && d.Shelves.SetEquals([shelf]) && !d.Shelves.Contains(custom),"matched doorstep pair and exact generated display only");
        Check(before==book.ToJson(),"planning leaves scripts, identities and self switches untouched");
        var n=d.People[neighbor];var k=d.People[keeper];
        Check(n.Inside!=neighbor && n.Source==neighbor && n.Inside.Pages==neighbor.Pages && n.Inside.Id==neighbor.Id,"one original dialogue and quest identity at home and away");
        d.SeatVisitors(room,(x,y)=>x!=5 || y!=10);
        Check(n.Inside.X>0 && n.Inside.X is not (7 or 8) && !d.Space(room).Contains((n.Inside.X,n.Inside.Y)),
            "indoor guest avoids the host, shelves, stairs and store approaches");
        var guestSpot=(n.Inside.X,n.Inside.Y);
        d.SeatVisitors(room,(_,_)=>false);
        Check(n.Inside.X<0,"no guest projected into a sealed room");
        d.SeatVisitors(room,(x,y)=>x!=5 || y!=10);
        Check((n.Inside.X,n.Inside.Y)==guestSpot,"indoor return keeps a deterministic spare place");
        Check(n.Commute.Length>4 && n.Porch!=(10,9) && n.Porch!=(11,9),"walk reaches a shoulder of the door");
        for(int i=0;i<n.Commute.Length;i+=2)
        {
            int x=neighbor.X+n.Commute[i]/16,y=neighbor.Y+n.Commute[i+1]/16;
            Check(Floor(17,x,y) && (i==0 || Math.Abs(n.Commute[i]-n.Commute[i-2])+Math.Abs(n.Commute[i+1]-n.Commute[i-1])==16),
                "one connected step around the wall at "+x+","+y);
        }
        for(int hour=0;hour<24;hour++)
        {
            for(int m=60*hour;m<60*(hour+1);m++)
            {
                if(n.Present(n.Street,m)==n.Present(n.Inside,m) || !k.Present(keeper,m) ||
                    D.Trading(m)!=(hour>=8 && hour<18) ||
                    D.Minute(m/60d)!=m || n.Hours.Asleep(m) && n.Hours.Away(m))
                    throw new Exception("inconsistent address or counter at "+m);
            }
            Check(true,"hour "+hour+" has one address per person and correct shop status throughout");
        }
        Check(D.Minute(24)==0 && D.Minute(-.5)==1410,"midnight wraps");
        Check(!D.Trading(479) && D.Trading(480) && D.Trading(1079) && !D.Trading(1080),"exact opening and closing minutes");
        var shown=new HashSet<ScriptEvent>();
        Check(!D.ShelfChange(shown,shelf,false,true,false) && !D.ShelfChange(shown,shelf,true,false,false),"after-hours entry and unrestored shop have empty shelves");
        Check(D.ShelfChange(shown,shelf,true,true,false) && !D.ShelfChange(shown,shelf,true,true,false),"open once, no continuous restock");
        Check(!D.ShelfChange(shown,shelf,false,true,true) && shown.Count==1,"purchase finishes across closing");
        Check(D.ShelfChange(shown,shelf,false,true,false) && shown.Count==0 && D.ShelfChange(shown,shelf,true,true,false),"remaining indoors through closing and reopening");
        Check(D.ShelfChange(shown,shelf,true,false,false) && !shown.Contains(shelf),"inactive recovery page withdraws its display");
        var normal=page.Commands;
        Check(ReferenceEquals(D.Greeting(k,600,normal),normal),"daytime dialogue unchanged");
        Check(D.Greeting(k,1120,normal).Last()==normal.Last(),"after-hours shop still offers quest conversation");
        var sleep=D.Greeting(k,0,normal);
        Check(sleep[0].Op=="choices" && sleep[0].T.Contains("Wake up") && sleep[^2]==normal[0] && sleep[^1].Op=="end","wake prompt wraps the original conversation");
        var trip=VillageTrip.For(neighbor,n,(_,_)=>true,[]);
        var state=EventActorType.Create(187,np,96,176);state.Walk=new(){Day=trip,Stops=[0,0]};
        int px=96,py=176;
        trip.Place(state,ref px,ref py,n.Hours.Leave,(_,_)=>true);
        Check(px==n.Porch.X*16 && py==n.Porch.Y*16,"first morning step is beside the home door");
        void Walk(int minute,int target)
        {
            for(int j=0;j<50 && trip.At!=target;j++)
            {
                trip.Choose(state,px,py,minute);
                if(!state.Walking || Math.Abs(px-state.ToX)+Math.Abs(py-state.ToY)!=16)throw new Exception("unconnected movement");
                px=state.ToX;py=state.ToY;VillageWalks.Rest(state,false);
            }
        }
        Walk(n.Hours.Leave,0);
        Check(px==96 && py==176 && trip.At==0,"morning walk ends at work");
        trip.Choose(state,px,py,n.Hours.Return-7);
        VillageWalks.Rest(state,true);
        Check(trip.At==0 && state.Timer==14,"a blocked step stays at the last safe stop");
        for(int i=0;i<14;i++)trip.Choose(state,px,py,n.Hours.Return-7);
        Walk(n.Hours.Return-7,trip.Path.Length-2);
        Check(px==n.Porch.X*16 && py==n.Porch.Y*16,"the same safe path is followed back at dusk");
        var indoor=VillageTrip.For(keeper,k,(x,y)=>x!=5 || y!=6,new(){(7,10),(8,10),(4,5)});
        var host=EventActorType.Create(187,page,96,96);host.Walk=new(){Day=indoor,Stops=[0,0]};
        int ax=96,ay=96;
        indoor.Place(host,ref ax,ref ay,0,(_,_)=>true);
        Check(indoor.Sleeping && (ax/16,ay/16)!=(4,5) && D.Distance((ax/16,ay/16),(4,5))<=2,"late arrival finds sleeper by the bed, never inside its collision");
        indoor.Choose(host,ax,ay,indoor.Wake);
        Check(!indoor.Sleeping && host.Walking,"wake time starts the walk back to the counter");
        Check(VillageTrip.RestSite([(7,9),(8,9),(4,5)],(_,_)=>false,[],(6,6))==(6,6),"no safe spare room falls back to the known host spot");
        keeper.Villager=keeper.Villager with{Role="Woodworker"};
        var work=Plan().People[keeper];
        Check(work.Street!=null && work.Hours.Away(720) && work.Hours.Return<n.Hours.Return,"woodworker gets a separate day job and finishes before the neighbour");
        Check(!D.Build(book,homes,(_,_,_)=>false).People[keeper].Hours.Away(720),"no walkable yard keeps indoor worker at home");
        page.FixedFacing=true;Check(!Plan().People.ContainsKey(keeper),"fixed-facing custom actor stays author-controlled");page.FixedFacing=false;
        page.Move=EventMove.Route;page.Route=["Left"];Check(!Plan().People.ContainsKey(keeper),"authored route is never replaced");page.Move=EventMove.Fixed;page.Route=[];
        keeper.Villager=keeper.Villager with{Role="Caretaker"};Check(!Plan().People.ContainsKey(keeper),"temple caretaker stays available");
        keeper.Villager=keeper.Villager with{Role="Shopkeeper"};
        door.ShopRecovery=41;shelf.Pages[0].Switch1=41;
        Check(Plan().Doors.Contains(door) && shelf.Pages[0].Switch1==41 && door.ShopRecovery==41,"story locks are preserved");
        other.X++;Check(Plan().People.Count==0,"missing second door does not strand a resident");
        var settings=new WorldBook{FixedVillageHours=true};
        Check(!settings.IsEmpty && WorldBook.FromJson(settings.ToJson()).FixedVillageHours && !WorldBook.FromJson("{}").FixedVillageHours,"independent project setting and legacy default");
        var memory=(byte[])Ram.g_ram.Clone();
        try
        {
            Array.Clear(Ram.g_ram);
            for(int j=0;j<4;j++)
            {
                Ram.sprite_state[j]=9;Ram.sprite_type[j]=(byte)(j==3?0x70:0xbb);Ram.sprite_subtype[j]=(byte)(j==2?0:0xfe);
                Triforge.ZeldaGame.Sprite.Sprite_SetX(j,j==1?320:304);Triforge.ZeldaGame.Sprite.Sprite_SetY(j,304);
            }
            Triforge.ZeldaGame.SpriteMain.CloseEventShelf(304,304);
            Check(Ram.sprite_state[0]==0 && Ram.sprite_state[1]==9 && Ram.sprite_state[2]==9 && Ram.sprite_state[3]==9,
                "physical removal matches both coordinates, original type and generated shelf tag");
        }
        finally{Array.Copy(memory,Ram.g_ram,memory.Length);}
        foreach(var folder in (Environment.GetEnvironmentVariable("TRIFORGE_SCORE_FIXTURES")??"").Split(';',StringSplitOptions.RemoveEmptyEntries))
        {
            var events=EventBook.FromJson(File.ReadAllText(Path.Combine(folder,EventBook.FileName)));
            if(!events.Events.Any(e=>e.Villager?.Home>0))continue;
            var rooms=RoomBook.FromJson(File.ReadAllText(Path.Combine(folder,RoomBook.FileName)));
            var bedrooms=rooms.Rooms.Where(r=>r.Floor==0 && rooms.Place(r.Place)?.Kind==Triforge.Modding.PlaceKind.House)
                .ToDictionary(r=>r.Id,r=>D.Beds(r.Definition()));
            var world=WorldBook.FromJson(File.ReadAllText(Path.Combine(folder,WorldBook.FileName)));
            var terrain=FieldTerrain.Read(folder);
            var floors=OpenBorders.Build(world,events,terrain,tile=>tile is 52 or 0 or 54,actors:true);
            string saved=events.ToJson();
            var real=D.Build(events,bedrooms,floors.Walkable);
            var people=real.People.Values.Distinct().ToList();
            Check(people.Count>0 && saved==events.ToJson(),$"saved world with {people.Count} residents, {real.Keepers.Count} keepers, {real.Shelves.Count} displays, {people.Count(a=>a.Street!=null)} day walkers");
            Check(people.All(a=>a.Present(a.Inside,30) && a.Hours.Asleep(30) && a.Source.Villager.Home>0),"every scheduled villager has a home at night");
            int commutes=people.Count(a=>a.Commute.Length>2);
            Check(commutes>0,$"{commutes} walks use the captured terrain, collision and crossing masks");
            foreach(var a in people.Where(a=>a.Commute.Length>0))
            {
                int map=Convert.ToInt32(a.Street.Map[4..],16);
                for(int i=0;i<a.Commute.Length;i+=2)
                    if(!floors.Walkable(map,a.Street.X+a.Commute[i]/16,a.Street.Y+a.Commute[i+1]/16))
                        throw new Exception("walk crossed an obstacle");
            }
            Check(real.Doors.Count==real.Keepers.Count*2 && real.Shelves.Count==real.Keepers.Count*3,"all generated shop thresholds and display positions identified");
            Check(people.All(s=>s.Street==null || s.Present(s.Street,720)),"no duplicate noon placements");
        }
    }
}
