using System;
using Triforge.Api;

namespace Triforge.Modding;

// Each piece fits one of the three native 18-character rows. The greeting
// is transient. Never rewrite a saved command, journal entry or self switch.
internal sealed class VillageWords
{
    private int _last=-1,_turn;
    private long _when;
    internal void Reset(){_last=-1;_turn=0;_when=0;}

    internal static int Period(int minute,double sunrise,double sunset)
    {
        if(!(sunrise>=0 && sunset<24 && sunset>sunrise+2)){sunrise=6;sunset=18;}
        double h=minute/60d;
        if(Math.Abs(h-sunrise)<1)return 0;
        if(Math.Abs(h-sunset)<1)return 4;
        if(h<sunrise || h>sunset)return 5;
        if(h<11)return 1;
        return h<14?2:3;
    }

    internal string Speak(VillageDay.Assignment job,ScriptEvent site,int minute,VillageSky sky,
        double sunrise,double sunset,long frame)
    {
        bool outdoors=site==job.Street;
        int period=Period(minute,sunrise,sunset);
        int key=((int)sky*6+period)*2+(outdoors?1:0);
        // No extra box for an immediate second conversation or a quest
        // hand-in. A change of weather, place or time bypasses the cooldown.
        if(_last==key && frame>=_when && frame-_when<45*60)return null;
        _last=key;_when=frame;
        int pick=(job.Source.Id+_turn++)&1;
        return Line(sky,period,outdoors,job.Source.Villager.Role,pick);
    }

    private static readonly string[][] Lead=
    [
        ["Dawn already?","Good morning!","High noon!","Fine afternoon.","Look at that sky!","Still awake?"],
        ["Grey dawn today.","Cloudy morning.","No sun at noon.","Clouds all day.","A grey sunset.","No stars tonight."],
        ["A breezy dawn.","Windy morning!","Wind at noon!","Still blowing!","A gusty dusk.","A restless night."],
        ["Mist at dawn.","A foggy morning.","Fog at noon!","Still misty out.","Mist at sundown.","A foggy night."],
        ["Snow at dawn!","Fresh snow today!","Noon flurries!","Snow all day!","Snow at sundown.","Snow by moonlight."],
        ["Rain at dawn.","A wet morning!","A rainy noon.","Rain all day.","An evening shower.","Rain this late?"],
        ["Thunder at dawn!","A storm so early!","A noon storm!","An afternoon roar!","A storm at dusk!","That thunder!"],
        ["A white dawn!","What a morning!","A noon whiteout!","Still snowbound!","A freezing dusk!","A bitter night!"]
    ];

    internal static string Line(VillageSky sky,int period,bool outside,string role,int pick)
    {
        bool first=pick==0;
        bool shop=role=="Shopkeeper",wood=role=="Woodworker";
        string tail=sky switch
        {
            VillageSky.Thunder when outside=>first?"Quick! Get inside!":"Stay clear of[3]the tall trees!",
            VillageSky.Thunder when shop=>"The jars jumped[3]off the shelf!",
            VillageSky.Thunder=>first?"Did you hear that?[3]The cups rattled.":"Count the beats[3]after the flash.",
            VillageSky.Blizzard when outside=>"Follow my tracks![3]Hurry!",
            VillageSky.Blizzard=>first?"Keep the door shut[3]and come warm up.":"I can barely see[3]the next roof.",
            VillageSky.Rain when outside && wood=>"My saw is out![3]It'll rust!",
            VillageSky.Rain when outside=>first?"Race you to the[3]front door!":"Mind the puddles![3]I'm heading in.",
            VillageSky.Rain when shop=>first?"Leave the wet[3]boots by the door.":"Good thing I put[3]the flour away.",
            VillageSky.Rain when wood=>"Dry boards here.[3]Wet boots, though.",
            VillageSky.Rain=>first?"Hear it tapping[3]on the roof?":"Come in. You can[3]dry off here.",
            VillageSky.Snow when shop=>"Walk carefully.[3]The step is icy.",
            VillageSky.Snow=>first?"Look! Rabbit feet[3]in the snow.":"I love how quiet[3]the road gets.",
            VillageSky.Fog=>first?"Follow the fence[3]to find your way.":"I hear footsteps[3]before I see folk.",
            VillageSky.Wind when wood=>"Loose shingles![3]Where's my hammer?",
            VillageSky.Wind=>first?"My hat made it[3]home before I did.":"Hear the shutters[3]rattle?",
            VillageSky.Cloud=>first?"Think it'll rain?[3]I hung the wash.":"I bet the sun is[3]still up there.",
            _ when period==5=>first?"Shh. The others[3]are asleep.":"I was dreaming[3]of the sea.",
            _ when period==4=>first?"The windows are[3]lighting up.":"Time to light[3]the lamps.",
            _ when shop && period<2=>"Just counted out[3]the till.",
            _ when shop=>first?"I polished every[3]bottle myself.":"I can hear coins[3]from a mile off.",
            _ when wood && outside=>"Just the day to[3]air out the oak.",
            _ when wood=>"A sharp plane is[3]a joy to use.",
            _ when period==0=>"Even the rooster[3]is still asleep.",
            _ when period==1=>first?"Smell that bread?[3]First batch.":"The birds beat me[3]out of bed.",
            _ when period==2=>first?"Have you eaten?":"Time for a little[3]shade.",
            _=>first?"Half my errands[3]are done.":"Any news from[3]down the road?"
        };
        return Lead[(int)sky][period]+"[2]"+tail;
    }
}
