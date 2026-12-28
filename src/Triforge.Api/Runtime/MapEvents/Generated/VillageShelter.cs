using System;
using System.Collections.Generic;
using Triforge.Api;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;

internal enum VillageSky { Fair,Cloud,Wind,Fog,Snow,Rain,Thunder,Blizzard }

internal static partial class SceneryAudio
{
    private static int _weatherField=-1,_weatherHome=-1;
    private static Conditions _underRoof;
    private static bool _fieldReady;

    // A sample belongs to a particular field or room. On the first frame
    // in a new place, or looking across a border, don't borrow another
    // map's particles. Keep the original map's authored weather instead.
    internal static VillageSky VillageForecast(int fieldId,int home)
    {
        var world=WorldBook.WorldOf(fieldId);
        var map=world!=null?Outdoors.GetValueOrDefault(world):null;
        var weather=Game.Weather;
        bool local=world!=null && main_module_index is 9 or 11 && ModWorldRegistry.Instance.Current==world;
        bool inside=main_module_index==7 && dungeon_room_index==home;
        Conditions? observed=local && _fieldReady && _weatherField==fieldId?_sky:
            inside && _weatherHome==home?_underRoof:
            inside && _weatherField==fieldId && _fieldReady?_door.Inside(weather.Kind,Precipitation.None,0):null;
        bool dark=map?.Campaign?.Dark==true || map?.Look>=64;
        var kind=local?weather.Here:dark?WeatherKind.Clear:weather.Kind;
        return Forecast(observed,map?.Weather??0,kind,local && weather.IsRaining,
            local?(float)weather.WindSpeed:0);
    }

    internal static VillageSky Forecast(Conditions? observed,int authored,WeatherKind region,bool wet,float wind)
    {
        var sky=observed??Conditions.Read(region,Precipitation.None,0,wet,wind);
        // Authored fields keep their own precipitation across borders.
        if(authored==3)return VillageSky.Thunder;
        if(authored==2)return sky.Wind>=.9f?VillageSky.Blizzard:VillageSky.Snow;
        if(authored==1)return sky.Storm?VillageSky.Thunder:VillageSky.Rain;
        if(sky.Snow && sky.Wind>=.9f)return VillageSky.Blizzard;
        if(sky.Storm)return VillageSky.Thunder;
        if(sky.Snow)return VillageSky.Snow;
        if(sky.Rain>.01f)return VillageSky.Rain;
        if(sky.Fog)return VillageSky.Fog;
        if(sky.Wind>=.58f)return VillageSky.Wind;
        return region==WeatherKind.Cloudy?VillageSky.Cloud:VillageSky.Fair;
    }
}

// One response per resident shared by both addresses, including the
// partially visible field next door. No calendar, quest or save writes.
internal sealed class VillageShelter
{
    private enum State { Work,Running,Inside,Leaving }
    private State _state;
    private long _last=-1;
    private bool _wasOut;
    private int _dry;
    internal bool Hurry=>_state==State.Running;
    internal bool Leaving=>_state==State.Leaving;
    internal static bool Hazard(VillageSky sky)=>sky is VillageSky.Rain or VillageSky.Thunder or VillageSky.Blizzard;

    internal void Reset(){_last=-1;_wasOut=false;_dry=0;_state=State.Work;}
    internal void Arrive(){if(Hurry)_state=State.Inside;}
    internal void Depart(){if(Leaving)_state=State.Work;}

    internal bool Present(VillageDay.Assignment job,ScriptEvent site,int minute,VillageSky sky,long tick,bool play)
    {
        bool street=site==job.Street;
        if(job.Street==null || !job.Hours.Away(minute))
        {
            Reset();
            return site==job.Inside;
        }
        if(tick<_last)Reset();
        if(_last<0 || play && tick!=_last)
        {
            if(Hazard(sky))
            {
                _dry=0;
                // A field loaded already wet starts with its walkers safely
                // indoors. In sight, keep each actor until it reaches cover.
                if(!street || !_wasOut)_state=State.Inside;
                else if(_state!=State.Inside && job.Commute.Length>2)_state=State.Running;
            }
            else if(_state is State.Running or State.Inside)
            {
                // Pause for a sustained break in the rain. Stagger departures
                // and stay put if the usual walk home is about to begin.
                if(++_dry>=180+(job.Source.Id&7)*24 && minute<job.Hours.Return-10)
                {
                    _state=_state==State.Inside?State.Leaving:State.Work;
                    _dry=0;
                }
            }
            _last=tick;
            _wasOut=street && _state!=State.Inside;
        }
        return _state==State.Inside?site==job.Inside:street;
    }
}

internal sealed partial class MapEventRunner
{
    internal VillageShelter CoverFor(int id)=>_day.ByPerson.GetValueOrDefault(id);
    private bool ResidentPresent(ScriptEvent e,VillageDay.Assignment job)
    {
        if(job.Street==null)return job.Present(e,VillageDay.Now);
        return job.Shelter.Present(job,e,VillageDay.Now,SceneryAudio.VillageForecast(job.Field,job.Source.Villager.Home),
            ModHooks.Frame,Game.World.IsPlaying && !Holding);
    }
}
