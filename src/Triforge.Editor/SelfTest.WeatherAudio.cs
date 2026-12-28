using Triforge.Api;
using Triforge.Modding;
using S=Triforge.Modding.SceneryAudio;
using K=Triforge.Modding.SceneryAudio.Kind;
using W=Triforge.Api.WeatherKind;
using P=Triforge.Api.Precipitation;
using Place=Triforge.Modding.PlaceKind;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    internal static void WeatherAudioRules(Action<string> log)
    {
        void Check(bool ok,string name)
        {
            if(!ok)throw new InvalidOperationException(name);
            log("PASS "+name);
        }
        bool Same(double a,double b)=>Math.Abs(a-b)<.00001;
        var clock=new S.DayClock();
        Check(Same(clock.Step(480,0,true),8),"fallback begins at the current hour");
        for(int i=1;i<=24;i++)
        {
            double t=0;
            for(int j=0;j<1200;j++)t=clock.Step(480,0,true);
            int expected=(8+i)%24;
            Check(Same(t,expected) || Same(t,expected+24),"minute "+i+" reaches hour "+expected);
        }
        for(int j=0;j<1200;j++)clock.Step(480,0,false);
        Check(Same(clock.Step(480,0,false),8),"menus do not advance ambience");
        Check(Same(clock.Step(1350,.01,true),22.5),"live clock takes over at 22:30");
        Check(Same(clock.Step(1350,.01,true),22.5),"running clock is not advanced twice");
        Check(Same(clock.Step(1740,0,true),5),"time jumps and day rollover");
        var none=default(S.Conditions);
        var wet=S.Conditions.Read(W.Rain,P.Rain,.51f,true,.6f);
        var storm=S.Conditions.Read(W.Storm,P.None,0,false,-2.7f);
        var frost=S.Conditions.Read(W.Blizzard,P.None,0,false,0);
        Check(storm.Storm && storm.Rain==1 && storm.Wind>.8,"wind and downpour in storm");
        Check(frost.Snow && frost.Wind==1 && frost.Rain==0 && !frost.Storm,"blizzard has wind without rain");
        Check(!wet.Storm && Same(wet.Rain,.51),"ordinary rain has no thunder");
        Check(!S.Conditions.Read(W.Storm,P.Snow,.8f,true,0).Storm,"local snow overrides global storm");
        Check(S.Conditions.Read(W.Clear,P.None,0,true,0).Rain>0,"local rain flag");
        var mix=new S.Mix[S.Count];
        float V(K k)=>mix[(int)k].Level;
        S.Wildlife Listen(double hour,S.Conditions sky,Season season=Season.Summer,double rise=6,double set=18)
        {
            Array.Clear(mix);
            mix[(int)K.Birds].Add(1,68);
            mix[(int)K.Meadow].Add(.48f,24);
            mix[(int)K.Waves].Add(.7f,-30);
            return S.OutdoorsMix(mix,hour,rise,set,season,sky);
        }
        Listen(7,none);
        float dawn=V(K.Birds),morning=V(K.Meadow);
        Listen(13,none);
        Check(dawn>V(K.Birds) && morning>V(K.Meadow),"dawn chorus in trees and meadow");
        Check(V(K.Crickets)==0 && V(K.Birds)>0,"daytime wildlife");
        var owl=Listen(23,none);
        Check(V(K.Crickets)>.9f && V(K.Birds)==0 && V(K.Meadow)==0 && owl.Owl>.9f && owl.Pan>0,"night insects and owl replace birds on the same side");
        Check(Same(V(K.Waves),.7f),"ambient tide carries through night");
        Listen(23,none,Season.Winter);
        Check(V(K.Crickets)==0,"winter quiets insects");
        Listen(20,none,Season.Summer,4.5,21.5);
        Check(V(K.Crickets)==0 && V(K.Birds)>0,"late summer sunset");
        Listen(20,none,Season.Spring,7.5,16.5);
        Check(V(K.Crickets)>.98f,"short day sunset");
        Listen(7,wet);
        Check(V(K.Birds)<dawn*.6f && V(K.Rain)>.5f,"rain softens birds");
        var owlStorm=Listen(23,storm);
        Check(owlStorm.Owl==0 && V(K.Crickets)<.11f && V(K.Wind)>.4f && V(K.Rain)==1,"storm hush");
        Array.Clear(mix);
        var away=S.OutdoorsMix(mix,23,6,18,Season.Summer,none);
        Check(away.Owl==0 && V(K.Crickets)==0,"no woodland calls on bare rock");
        for(int i=0;i<1440;i++)
        {
            Listen(i/60d,none);
            float old=V(K.Birds);
            Listen((i+1)%1440/60d,none);
            if(Math.Abs(V(K.Birds)-old)>.03 || !float.IsFinite(V(K.Birds)))throw new Exception("abrupt dawn");
        }
        Check(true,"smooth transitions across all 1440 minutes");
        var entry=new S.DoorWeather();
        entry.Outside(W.Clear,W.Clear,P.Rain,.5f,false,0,false,1);
        var inside=entry.Inside(W.Clear,P.None,0);
        Check(Same(inside.Rain,.5),"rain stays audible when a doorway clears the sky");
        Array.Clear(mix);
        S.RoofMix(mix,.91f,inside);
        Check(V(K.Roof)>0 && V(K.Rain)==0 && V(K.Crickets)==0,"only roof texture indoors");
        var fixedStorm=entry.Outside(W.Clear,W.Clear,P.Rain,.94f,false,0,false,3);
        Check(fixedStorm.Storm && entry.Inside(W.Clear,P.None,0).Storm,"authored storm carries indoors without a clock or weather mod");
        entry.Outside(W.Storm,W.Storm,P.Rain,.9f,true,-1,false,0);
        Check(entry.Inside(W.Storm,P.None,0).Storm && entry.Inside(W.Clear,P.None,0).Rain==0,"changing regional weather follows a long indoor stay");
        Check(entry.Inside(W.Rain,P.None,0).Rain>0 && entry.Inside(W.Snow,P.None,0).Rain==0,"rain begins indoors and turns to snow");
        entry.Outside(W.Clear,W.Storm,P.None,0,false,0,true,0);
        Check(entry.Inside(W.Storm,P.None,0).Rain==0,"regional rain shadow persists indoors");
        entry.Outside(W.Clear,W.Clear,P.None,0,false,0,false,0);
        Check(!entry.Inside(W.Clear,P.None,0).Storm,"dry doorway clears old storm");
        var rooms=new RoomBook{Places=[new(){Id=1,Kind=Place.House},new(){Id=2,Kind=Place.Dungeon},new(){Id=3,Kind=Place.Cave}],
            Rooms=[new(){Id=513,Place=1},new(){Id=769,Place=1,Floor=1},new(){Id=1025,Place=2},new(){Id=1281,Place=2,Floor=-1},new(){Id=1537,Place=3}]};
        S.LoadRooms(rooms);
        Check(S.RoofLevel(769)>S.RoofLevel(513) && S.RoofLevel(513)>S.RoofLevel(1025),"lighter roof above, quieter in stone rooms");
        Check(S.RoofLevel(1281)==0 && S.RoofLevel(1537)==0 && S.RoofLevel(1)==0,"cellars, caves and original rooms have no roof loop");
        S.LoadRooms(new RoomBook());
        Check(!S.CanPlay && S.RoofLevel(513)==0,"project reset");
        var random=new Random(592);
        var calls=new S.Timer();
        int count=0,last=-10000;
        for(int i=0;i<20*180;i++)
            if(calls.Step(true,false,false,random))
            {
                if(i-last<450)throw new Exception("owl repeated too quickly");
                count++;last=i;
            }
        Check(count is >=3 and <=8,"infrequent owl over three minutes");
        var pulse=new S.Timer();
        int thunder=-1;
        for(int i=0;i<240;i++)
            if(pulse.Step(true,i<5,true,random))
            {
                if(thunder>=0)throw new Exception("one flash produced multiple thunder rolls");
                thunder=i;
            }
        Check(thunder>=22 && thunder<=62,"thunder follows flash with a delay");
        for(int i=0;i<900;i++)if(pulse.Step(false,true,true,random))throw new Exception("thunder in clear weather");
        Check(true,"no calls outside their active conditions");
        var legacy=WorldBook.FromJson("{}");
        legacy.Maps.Add(new(){Id=1,Weather=3});
        Check(WorldBook.FromJson(legacy.ToJson()).Map(1).Weather==3,"storm setting survives save and reopen");
    }
}
