using Triforge.Api;
using Triforge.Modding;
using Sky=Triforge.Modding.VillageSky;
using W=Triforge.Api.WeatherKind;
using S=Triforge.Modding.SceneryAudio;
using P=Triforge.Api.Precipitation;
using D=Triforge.Modding.VillageDay;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    internal static void ShelterRules(Action<string> log)
    {
        void Check(bool ok,string text)
        {
            if(!ok)throw new InvalidOperationException(text);
            log("PASS "+text);
        }
        var home=new ScriptEvent{Id=17,Map="room:700",X=6,Y=8,Villager=new(1792,"Bram","Woodworker",[],"Timber","")};
        var street=new ScriptEvent{Id=17,Map="map:2",X=3,Y=5,Villager=home.Villager};
        var job=new D.Assignment(home,street,home,new(330,390,1010,1290),(5,4),(7,10),[(4,6)],
            [0,0,16,0,32,0,32,-16]){Field=2};
        var cover=job.Shelter;
        var skies=Enum.GetValues<Sky>();
        foreach(var sky in skies)
        {
            bool bad=sky is Sky.Rain or Sky.Thunder or Sky.Blizzard;
            cover.Reset();
            Check(cover.Present(job,street,720,sky,1,true)!=bad &&
                cover.Present(job,home,720,sky,1,true)==bad && !cover.Hurry,
                "one address when arriving during "+sky);
        }
        Check(S.Forecast(null,3,W.Clear,false,0)==Sky.Thunder && S.Forecast(null,1,W.Clear,false,0)==Sky.Rain &&
            S.Forecast(null,2,W.Clear,false,0)==Sky.Snow,"authored storm, rain and snow are available before the next audio sample");
        Check(S.Forecast(null,0,W.Cloudy,false,0)==Sky.Cloud && S.Forecast(null,0,W.Clear,false,-2)==Sky.Wind,
            "clouds and strong wind are distinct");
        Check(S.Forecast(null,0,W.Fog,false,0)==Sky.Fog && S.Forecast(null,0,W.Clear,true,0)==Sky.Rain,
            "mist and local wet flag");
        Check(S.Forecast(null,2,W.Storm,true,0)==Sky.Snow && S.Forecast(null,1,W.Snow,false,0)==Sky.Rain,
            "a neighboring field keeps its own precipitation");
        var door=new S.DoorWeather();
        door.Outside(W.Clear,W.Storm,P.None,0,false,0,true,0);
        Check(S.Forecast(door.Inside(W.Storm,P.None,0),0,W.Storm,false,0)==Sky.Fair,"dry district stays dry under its own roof");
        door.Outside(W.Clear,W.Clear,P.Rain,.94f,false,0,false,3);
        Check(S.Forecast(door.Inside(W.Clear,P.None,0),3,W.Clear,false,0)==Sky.Thunder,"the local thunderstorm follows the resident indoors");
        door.Outside(W.Rain,W.Rain,P.Rain,.6f,true,0,false,0);
        Check(S.Forecast(door.Inside(W.Clear,P.None,0),0,W.Clear,false,0)==Sky.Fair,"regional rain can clear during a visit");
        Check(S.Forecast(null,0,W.Blizzard,false,0)==Sky.Blizzard && S.Forecast(null,0,W.Snow,false,0)==Sky.Snow,
            "snowfall and whiteout use different responses");
        cover.Reset();
        bool Address(int frame,Sky sky=Sky.Fair,int minute=720,bool play=true)
        {
            bool away=cover.Present(job,street,minute,sky,frame,play);
            if(away==cover.Present(job,home,minute,sky,frame,play))throw new Exception("resident absent or duplicated");
            return away;
        }
        Check(Address(1) && Address(2,Sky.Rain,720,false) && !cover.Hurry,"dialogue holds a worker in place");
        Check(Address(3,Sky.Rain) && cover.Hurry,"rain starts a run, not a disappearance");
        var trip=VillageTrip.For(street,job,(_,_)=>true,[]);
        var st=new EventActorType.State{HomeX=48,HomeY=80,Speed=2,Timer=79,Walking=true,ToX=0,ToY=80};
        st.Walk=new(){Day=trip,Stops=[16,0],Next=0};
        int x=42,y=80;
        void Step(bool clear=true)=>EventActorType.MoveDistant(st,ref x,ref y,2000,2000,
            (u,v)=>clear && (u>=42 && u<=80 && v==80 || u==80 && v>=64 && v<=80));
        Step();
        Check(x==44 && y==80 && st.ToX==48 && trip.Hurrying,"mid-step turn and two-pixel running pace");
        for(int n=0;n<8;n++)Step();
        int blocked=x;
        Step(false);
        Check(x==blocked && st.Timer==14 && trip.Failures==1 && cover.Hurry,"player blocking the route stops the run safely");
        for(int j=0;j<14;j++)Step();
        Check(x==blocked,"wait before retrying a blocked path");
        for(int i=0;i<90 && cover.Hurry;i++)
        {
            int xx=x,yy=y;Step();
            if(Math.Abs(x-xx)+Math.Abs(y-yy)>2 || (x!=80 && y!=80))throw new Exception("cut the corner or skipped a step");
        }
        Check(!cover.Hurry && x==80 && y==64 && trip.At==6,"takes the corner and reaches the actual porch");
        Check(!Address(4,Sky.Thunder) && !Address(5,Sky.Rain),"only the indoor address remains after arrival");
        for(int t=6;t<=135;t++)if(Address(t))throw new Exception("left on a brief lull");
        Check(!Address(136,Sky.Rain) && !Address(137,Sky.Blizzard),"rain or snow squalls restart the dry interval");
        for(int t=138;t<650;t++)if(Address(t,Sky.Fair,720,false))throw new Exception("advanced while paused");
        Check(!Address(650,Sky.Fair),"pause does not exhaust the wait");
        for(int t=651;t<853;t++)
            for(int repeat=0;repeat<3;repeat++)if(Address(t))throw new Exception("duplicate weather sampling advanced the hold");
        Check(Address(853) && cover.Leaving,"returns to work after a sustained clear spell");
        var back=VillageTrip.For(street,job,(_,_)=>true,[]);
        st.Walking=false;st.Walk.Day=back;x=48;y=80;
        back.Place(st,ref x,ref y,720,(_,_)=>true);
        Check(x==80 && y==64 && back.At==6 && !cover.Leaving,"emerges from the door, not the worksite");
        int slow=x+y;
        Step();Step();Check(x+y-slow is 1 or 2,"normal pace restored after shelter");
        for(int t=0;t<100 && (back.Travelling || x!=48 || y!=80);t++)Step();
        Check(x==48 && y==80 && back.At==0,"resumes the daytime route in reverse");
        Check(Address(854,Sky.Thunder) && cover.Hurry,"a second storm can interrupt the shift");
        cover.Arrive();
        for(int t=855;t<1450;t++)if(Address(t,Sky.Fair,1002))throw new Exception("left just before bedtime");
        Check(!Address(1450,Sky.Fair,1300) && !cover.Hurry && !cover.Leaving,"sleep wins over an evening break in rain");
        Check(Address(1451,Sky.Fair,750),"new day returns to the normal schedule");
        Check(!Address(1,Sky.Rain),"rewinding does not leak an old outside state");
        var noPath=job with {Commute=[]};
        cover.Reset();cover.Present(noPath,street,720,Sky.Fair,1,true);
        Check(cover.Present(noPath,street,720,Sky.Rain,2,true) && !cover.Hurry,"a missing route cannot cause a visible teleport");
        Check(cover.Present(noPath,home,720,Sky.Rain,3,true),"a disconnected visitor can be met safely inside on entry");
        var store=job with {Street=null,Hours=new(380,0,0,1300)};
        Check(cover.Present(store,home,720,Sky.Thunder,4,true) && D.Trading(720),"shopkeeper stays at work during storms");
        Check(VillageWords.Period(360,6,18)==0 && VillageWords.Period(540,6,18)==1 &&
              VillageWords.Period(720,6,18)==2 && VillageWords.Period(936,6,18)==3 &&
              VillageWords.Period(1080,6,18)==4 && VillageWords.Period(1380,6,18)==5,"six daily conversation periods");
        Check(VillageWords.Period(1200,4,20)==4 && VillageWords.Period(1200,6,18)==5,"seasonal sunset moves the conversation");
        var unique=new HashSet<string>();int count=0;
        foreach(var sky in skies)
        {
            var lines=new HashSet<string>();
            for(int time=0;time<6;time++)
            foreach(string role in new[]{"Shopkeeper","Woodworker","Neighbor","Resident"})
            foreach(bool outside in new[]{false,true})
            for(int pick=0;pick<2;pick++)
            {
                string line=VillageWords.Line(sky,time,outside,role,pick);
                var rows=line.Split(["[2]","[3]"],StringSplitOptions.None);
                if(rows.Length>3 || rows.Any(r=>r.Length<1 || r.Length>18 || r.Contains('[')))throw new Exception(line);
                count++;lines.Add(rows[0]);unique.Add(line);
            }
            Check(lines.Count==6,"each time of day has its own line for "+sky);
        }
        Check(count==768 && unique.Count>100,$"{count} combinations fit the native text box with {unique.Count} distinct readings");
        var talk=new VillageWords();
        var first=talk.Speak(job,street,720,Sky.Fair,6,18,120);
        Check(first!=null && talk.Speak(job,street,721,Sky.Fair,6,18,150)==null,"quick repeat and hand-in skip the extra box");
        Check(talk.Speak(job,street,721,Sky.Rain,6,18,151)?.Contains("saw")==true,"woodworker worries about tools in the rain");
        Check(talk.Speak(job,home,721,Sky.Rain,6,18,152)?.Contains("boards")==true,"inside uses sheltered dialogue");
        Check(talk.Speak(job,home,1080,Sky.Rain,6,18,153)?.Contains("evening")==true,"time change bypasses cooldown");
        var original=EventCommand.Say("Original quest.");
        var linesAtNight=D.Greeting(job,1350,[new("villageweather"),original]);
        Check(linesAtNight[0].Op=="choices" && linesAtNight[2].Arg(0)==1 && linesAtNight[3].Op=="villageweather" &&
            ReferenceEquals(linesAtNight[4],original),"only choosing to wake a sleeper runs the aside and original dialogue");

        foreach(var folder in (Environment.GetEnvironmentVariable("TRIFORGE_SCORE_FIXTURES")??"").Split(';',StringSplitOptions.RemoveEmptyEntries))
        {
            var events=EventBook.FromJson(File.ReadAllText(Path.Combine(folder,EventBook.FileName)));
            if(!events.Events.Any(e=>e.Villager?.Home>0))continue;
            string saved=events.ToJson();
            var world=WorldBook.FromJson(File.ReadAllText(Path.Combine(folder,WorldBook.FileName)));
            var floors=OpenBorders.Build(world,events,FieldTerrain.Read(folder),tile=>tile is 52 or 0 or 54,actors:true);
            var rooms=RoomBook.FromJson(File.ReadAllText(Path.Combine(folder,RoomBook.FileName)));
            var bedrooms=rooms.Rooms.Where(r=>r.Floor==0 && rooms.Place(r.Place)?.Kind==Triforge.Modding.PlaceKind.House)
                .ToDictionary(r=>r.Id,r=>D.Beds(r.Definition()));
            var real=D.Build(events,bedrooms,floors.Walkable);
            int routes=0;
            foreach(var a in real.People.Values.Distinct().Where(a=>a.Commute.Length>2))
            {
                int map=Convert.ToInt32(a.Street.Map[4..],16);
                if(a.Field!=map)throw new Exception("wrong local forecast");
                var c=a.Shelter;
                if(!c.Present(a,a.Street,720,Sky.Fair,1,true) || !c.Present(a,a.Street,720,Sky.Rain,2,true) || !c.Hurry)
                    throw new Exception("no dash for cover");
                int xx=a.Street.X*16,yy=a.Street.Y*16;
                var runner=new EventActorType.State{HomeX=xx,HomeY=yy,Speed=2};
                var path=VillageTrip.For(a.Street,a,(_,_)=>true,[]);
                runner.Walk=new(){Day=path,Stops=[0,0]};
                bool Clear(int u,int v)=>floors.Walkable(map,u/16,v/16) && floors.Walkable(map,(u+15)/16,(v+15)/16);
                for(int n=0;n<a.Commute.Length*16 && c.Hurry;n++)
                    EventActorType.MoveDistant(runner,ref xx,ref yy,2000,2000,Clear);
                if(c.Hurry || xx!=runner.HomeX+a.Commute[^2] || yy!=runner.HomeY+a.Commute[^1] ||
                    !c.Present(a,a.Inside,720,Sky.Thunder,3,true))throw new Exception("did not reach cover on captured terrain");
                for(int t=4;t<400;t++)c.Present(a,a.Street,720,Sky.Fair,t,true);
                if(!c.Leaving)throw new Exception("did not leave home");
                var resume=VillageTrip.For(a.Street,a,(_,_)=>true,[]);
                runner.Walk.Day=resume;
                resume.Place(runner,ref xx,ref yy,720,Clear);
                for(int n=0;n<a.Commute.Length*20 && (resume.At!=0 || resume.Travelling);n++)
                    EventActorType.MoveDistant(runner,ref xx,ref yy,2000,2000,Clear);
                if(resume.At!=0 || resume.Travelling || xx!=runner.HomeX || yy!=runner.HomeY)
                    throw new Exception("did not reach work on captured terrain");
                routes++;
            }
            Check(routes>0 && events.ToJson()==saved,$"{routes} saved routes reach shelter and resume work without editing original events");
        }
    }
}
