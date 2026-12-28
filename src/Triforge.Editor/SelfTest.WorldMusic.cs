using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;
using W=Triforge.Editor.Views.MainWindow;
using T=Triforge.Api.MusicTrack;
using PlaceType=Triforge.Modding.PlaceKind;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    // Client-free. Optional test fixtures are read into memory only.
    internal static void MusicRules(Action<string> log)
    {
        void Test(bool value,string label)
        {
            if(!value)throw new InvalidOperationException(label);
            log("PASS "+label);
        }
        Test(W.TravelSong(1,false,false)==T.LightWorld,"meadows");
        Test(W.TravelSong(8,false,false)==T.LostWoods,"woods");
        Test(W.TravelSong(2,false,false)==T.DeathMountain,"mountain");
        Test(W.TravelSong(8,false,true)==T.Kakariko,"town beats terrain");
        Test(W.TravelSong(10,true,true)==T.DarkWorld,"dark twin avoids a sunny village cue");
        Test(W.TravelSong(11,true,false)==T.DeathMountain,"ash peaks");
        for(int i=0;i<16;i++)
            Test(new[]{false,true}.All(dark=>new[]{false,true}.All(town=>W.TravelSong(i,dark,town)
                is T.LightWorld or T.DarkWorld or T.LostWoods or T.DeathMountain or T.Kakariko)),"overworld bank for biome "+i);
        Test(W.HomeSong(0,false)==T.Kakariko && W.HomeSong(0,true)==T.FortuneTeller,"house and mirror");
        Test(W.HomeSong(1,false)==T.Shop && W.HomeSong(1,true)==T.Shop,"shops");
        Test(W.HomeSong(2,false)==T.HyruleCastle && W.HomeSong(3,false)==T.Sanctuary,"castle and temple");
        foreach(bool cave in new[]{true,false})
        foreach(var theme in cave?Sanctum.Caves:Sanctum.Halls)
        {
            T track=W.DepthSong(cave,theme.Motif,theme.Warped);
            Test(LocationMusic.Indoor.Contains(track) && !LocationMusic.OutdoorBank(track) &&
                (!theme.Warped || track==T.DarkWorldDungeon),theme.Name+" / "+track);
        }
        Test(W.DepthSong(true,"crystal",false)==T.FairyFountain && W.DepthSong(true,"stone",false)==T.Cave,"grotto and stone cave");
        Test(W.DepthSong(false,"banner",false)==T.HyruleCastle && W.DepthSong(false,"chain",false)==T.SecretWay,"fortress and prison");
        foreach(var t in LocationMusic.Indoor)
            Test(LocationMusic.OutdoorBank(t)==((int)t is 7 or 14),"door song bank for "+t);
        foreach(var (cue,night,expected) in new (T,bool,int)[]{
            (T.LightWorld,false,42),(T.LostWoods,false,37),(T.Kakariko,false,43),(T.DarkWorld,true,51),
            (T.DeathMountain,false,38),(T.DeathMountain,true,50),(T.HyruleCastle,false,61),
            (T.LightWorldDungeon,false,64),(T.Cave,false,75),(T.DarkWorldDungeon,true,71),
            (T.FairyFountain,false,81),(T.FortuneTeller,false,91),(T.Shop,false,14),(T.Boss,false,21)})
        {
            int index=LocationMusic.OriginalPlace(cue,night);
            int Pick(bool available)=>Triforge.ZeldaGame.Audio.DeluxeLocationTrack((byte)cue,index,_=>available);
            Test(Pick(true)==expected && Pick(false)==(int)cue,$"Deluxe {cue} ({night}) slot {Pick(true)}, fallback {Pick(false)}");
        }
        Test(!LocationMusic.MayStart(5,0,false,true),"no repeat when crossing into same music");
        Test(!LocationMusic.MayStart(5,15,false,false),"leave fanfare alone");
        Test(!LocationMusic.MayStart(5,0,true,false),"leave music file alone");
        Test(!LocationMusic.MayStart(5,0xf1,false,false),"leave fade alone");
        Test(LocationMusic.MayStart(5,0,false,false),"new track on changed region");
        var world=new WorldBook();
        var events=new EventBook();
        var decor=new DecorBook{WorldPairs=[new(1,5,12,13)]};
        var places=new RoomBook();
        BookMap Field(int id,string name,int group,int song=0)
        {
            var map=new BookMap{Id=id,Width=32,Height=32,Name=name,Region=new RegionAddress(group,id,0,true),Music=song};
            world.Maps.Add(map);
            return map;
        }
        Field(1,"A1 · Woods",1);
        Field(2,"B1 · Fen",1,(int)T.Soldiers);
        Field(3,"C1 · Woods",1);
        Field(4,"Another project",4);
        Field(5,"A1 · Ash Peaks",5);
        Field(6,"B1 · Thornwood",5);
        Field(7,"Renamed",1);
        Field(8,"C1 · Meadows",5);
        var marks=decor.Depth[$"{W.FieldBase+1}/0/32/32"]=new();
        marks[11]=new(0,0,Design:new(0,2,0,0,3,"ground",Home:512));
        marks[19]=new(0,0,Design:new(1,1,0,0,3,"ground",Home:513));
        decor.Depth[$"{W.FieldBase+7}/0/32/32"]=new(){{22,new(0,0,Biome:8)}};
        places.Places.Add(new(){Id=1,Kind=PlaceType.House});
        places.Places.Add(new(){Id=2,Kind=PlaceType.Cave});
        void Room(int id,int place=1,int floor=0,int song=0)=>
            places.Rooms.Add(new(){Id=id,Place=place,Floor=floor,Music=song,Name="Existing"});
        Room(512);Room(513);Room(514);Room(768,1,1);Room(769,1,1);Room(1024,2);Room(1025,2,0,(int)T.Sanctuary);
        places.Room(1024).Relief=new("crystal",[2,4]);
        void Event(string map,string name,EventCommand command)
        {
            var ev=new ScriptEvent{Map=map,Name=name,Id=events.NewEventId()};
            ev.Pages[0].Trigger=EventTrigger.Enter;
            ev.Pages[0].Commands.Add(command);
            events.Events.Add(ev);
        }
        foreach(int n in new[]{512,513,513,1024})
            Event(EventBook.FieldKey(1),"Enter · Example",new("transfer",null,2,n,15,26));
        Event(EventBook.FieldKey(3),"Story",new("musicfile","test",0));
        var before=world.ToJson();
        var beforeRooms=places.ToJson();
        var plan=W.PlanMusic(5,world,places,events,decor);
        Test(before==world.ToJson() && beforeRooms==places.ToJson(),"planning leaves both books unchanged");
        Test(plan.Fields.Count==5 && plan.Rooms.Count==4,"paired groups, duplicate doors, only the reachable home stack");
        plan.Apply(world,places);
        Test(world.Map(1).Music==7 && world.Map(5).Music==13 && world.Map(6).Music==9 && world.Map(8).Music==9,"paired regions scored from either side");
        Test(world.Map(2).Music==12 && world.Map(3).Music==0 && world.Map(4).Music==0,"manual selection, script and other world preserved");
        Test(world.Map(7).Music==5,"renamed region reads terrain marks");
        Test(places.Room(512).Music==7 && places.Room(768).Music==7 && places.Room(513).Music==14,"house, upstairs and shop");
        Test(places.Room(514).Music==0 && places.Room(769).Music==0,"unrelated rooms sharing a place");
        Test(places.Room(1024).Music==27 && places.Room(1025).Music==20,"cave theme and protected override");
        var again=W.PlanMusic(1,world,places,events,decor);
        Test(again.Fields.Count+again.Rooms.Count==0,"second pass changes nothing");
        var restored=RoomBook.FromJson(places.ToJson());
        Test(WorldBook.FromJson(world.ToJson()).Map(1).Music==7 && restored.Room(768).Music==7,"world and indoor JSON round trip");
        Test(RoomBook.FromJson(beforeRooms).Room(513).Music==0 && WorldBook.FromJson(before).Map(1).Music==0,"undo snapshots restore inherited cues");
        restored.Room(514).Music=(int)T.Fanfare;
        LocationMusic.Load(restored);
        Test(LocationMusic.Choose(1024,true)==T.Boss && LocationMusic.Choose(1024,false)==T.FairyFountain,"live and defeated guardian use different cues");
        Test(LocationMusic.Choose(514,false)==null && LocationMusic.Choose(769,true)==null,"invalid or unscored rooms inherit as before");
        LocationMusic.Load(new RoomBook());
        Test(!LocationMusic.Any,"new project drops previous assignments");

        foreach(var dir in (Environment.GetEnvironmentVariable("TRIFORGE_SCORE_FIXTURES")??"").Split(';',StringSplitOptions.RemoveEmptyEntries))
        {
            string Read(string file)=>File.ReadAllText(Path.Combine(dir,file));
            var w=WorldBook.FromJson(Read(WorldBook.FileName));
            var r=RoomBook.FromJson(Read(RoomBook.FileName));
            var e=EventBook.FromJson(Read(EventBook.FileName));
            var d=DecorBook.FromJson(Read(DecorBook.FileName));
            int start=w.Maps.First(f=>f.Name.StartsWith("A1 · ")).Id;
            var p=W.PlanMusic(start,w,r,e,d);
            string source=Path.GetFileName(Path.GetFullPath(Path.Combine(dir,"../..")));
            log(source+"   fields "+p.Fields.Count+" / "+(w.Maps.Count-1)+"   rooms "+p.Rooms.Count+" / "+r.Rooms.Count);
            log(string.Join(", ",p.Fields.Values.Concat(p.Rooms.Values).GroupBy(x=>x).Select(g=>g.Key+" "+g.Count())));
            Test(p.Fields.Count==w.Maps.Count-1 && !p.Fields.ContainsKey(w.Maps[0].Id),source+" all generated fields only");
            Test(p.Rooms.Count==r.Rooms.Count,source+" complete interiors");
            string originalWorld=w.ToJson(),originalRooms=r.ToJson();
            p.Apply(w,r);
            var w2=WorldBook.FromJson(w.ToJson());
            var r2=RoomBook.FromJson(r.ToJson());
            var verify=W.PlanMusic(start,w2,r2,e,d);
            Test(verify.Fields.Count+verify.Rooms.Count==0,source+" stays scored after reopen");
            foreach(var f in w2.Maps)f.Music=0;
            foreach(var room in r2.Rooms)room.Music=0;
            Test(w2.ToJson()==originalWorld && r2.ToJson()==originalRooms,source+" no non-music edits");
        }
    }
}
