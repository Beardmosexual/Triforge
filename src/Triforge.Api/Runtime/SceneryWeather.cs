using System;
using System.Collections.Generic;
using System.IO;
using Triforge.Api;
using Triforge.Presentation.Hd;
using Triforge.ZeldaGame;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;

internal static partial class SceneryAudio
{
    private static readonly Dictionary<ModWorld,BookMap> Outdoors=new();
    private static readonly Dictionary<int,float> Roofs=new();
    internal static float RoofLevel(int room)=>Roofs.GetValueOrDefault(room);
    internal static bool CanPlay=>Any || Outdoors.Count!=0 || Roofs.Count!=0;
    internal static void Register(ModWorld world,BookMap map)=>Outdoors[world]=map;
    private static DayClock _clock;
    private static double? _hour;
    internal static double SceneHour=>_hour??Game.Time.Hour;
    private static Conditions _sky;

    // Share one sample even when nature sounds are muted. Recheck the map
    // every picture so a doorway never carries a field tint into a cave.
    internal static void BeginLighting()
    {
        var time=Game.Time;
        bool outside=Sunlight.IsField(main_module_index,saved_module_for_menu,submodule_index,player_is_indoors!=0)
            && ModWorldRegistry.Instance.Current is {} world && Outdoors.ContainsKey(world);
        bool supplied=time.SunDarkness>0 || time.Darkness>0 || GradeFx.Darkness>0 || HdScene.StormNight;
        Sunlight.Begin(outside,Sunlight.At(SceneHour,time.Sunrise,time.Sunset,time.MoonPhase,_sky),supplied);
    }
    private static DoorWeather _door;
    private static Calls _calls=new();
    private static int _nativeThunder;

    private static void ResetWeather()
    {
        Outdoors.Clear();
        Roofs.Clear();
        _clock=default;
        _hour=null;
        _sky=default;
        _weatherField=_weatherHome=-1;
        _fieldReady=false;
        _underRoof=default;
        Sunlight.Reset();
        _door=default;
        _calls.Stop();
        _nativeThunder=0;
    }

    // Called every third frame. A new game starts at its own hour. If no
    // mod moves time, one minute of play advances the scene by one hour.
    // No writes to the simulation clock, its calendar or the player's file.
    internal struct DayClock
    {
        private bool _started;
        private double _previous,_hour;
        internal double Step(double minutes,double rate,bool play)
        {
            if(!double.IsFinite(minutes))minutes=480;
            if(!_started || rate!=0 || minutes!=_previous)
                _hour=(minutes%1440+1440)%1440/60;
            else if(play)_hour=(_hour+1d/1200)%24;
            _started=true;_previous=minutes;
            return _hour;
        }
    }

    internal readonly record struct Conditions(float Rain,bool Storm,bool Snow,bool Fog,float Wind)
    {
        internal static Conditions Read(WeatherKind weather,Precipitation fall,float amount,bool wet,float wind)
        {
            bool snow=fall==Precipitation.Snow || fall==Precipitation.None && weather is WeatherKind.Snow or WeatherKind.Blizzard;
            bool storm=!snow && weather==WeatherKind.Storm;
            float rain=snow?0:fall==Precipitation.Rain?Math.Clamp(amount,0,1):
                storm?1:weather==WeatherKind.Rain || wet?.58f:0;
            if(storm)rain=Math.Max(.78f,rain);
            float gale=weather==WeatherKind.Blizzard?1:storm?.82f:0;
            return new(rain,storm,snow,weather==WeatherKind.Fog,Math.Max(gale,Math.Clamp(Math.Abs(wind)/3,0,1)));
        }
    }

    // Sky effects are cleared on entering a building. Preserve a field's
    // authored rain, but let the regional weather change during a long stay.
    internal struct DoorWeather
    {
        private bool _dryRegion,_localStorm;
        private Precipitation _local;
        private float _amount;

        internal Conditions Outside(WeatherKind here,WeatherKind global,Precipitation fall,float amount,
            bool wet,float wind,bool dark,int fieldWeather)
        {
            _dryRegion=dark || here==WeatherKind.Clear && !wet && global is WeatherKind.Rain or WeatherKind.Storm or WeatherKind.Snow or WeatherKind.Blizzard;
            _local=fieldWeather!=0 || here is not (WeatherKind.Rain or WeatherKind.Storm or WeatherKind.Snow or WeatherKind.Blizzard) && !wet
                ?fall:Precipitation.None;
            _localStorm=fieldWeather==3 && fall==Precipitation.Rain;
            _amount=amount;
            return Conditions.Read(_localStorm?WeatherKind.Storm:here,fall,amount,wet,wind);
        }

        internal readonly Conditions Inside(WeatherKind global,Precipitation visual,float amount)
        {
            var sky=visual==Precipitation.None?_local:visual;
            return Conditions.Read(_localStorm?WeatherKind.Storm:_dryRegion?WeatherKind.Clear:global,sky,visual==Precipitation.None?_amount:amount,false,0);
        }
    }

    private static float Fade(double t)
    {
        float a=(float)Math.Clamp(t,0,1);
        return a*a*(3-2*a);
    }
    internal readonly record struct Wildlife(float Owl,float Pan);

    internal static Wildlife OutdoorsMix(Span<Mix> mix,double hour,double sunrise,double sunset,
        Season season,Conditions weather,bool sheltered=false)
    {
        if(!(sunrise>=0 && sunset<24 && sunset>sunrise+2)){sunrise=6;sunset=18;}
        float day=Fade((hour-sunrise+.82)/1.55)*Fade((sunset-hour+.72)/1.65);
        float chorus=Fade((hour-sunrise+1)/1.18)*Fade((sunrise+4.5-hour)/3.4);
        float night=1-day;
        float hush=(1-.90f*weather.Rain)*(weather.Snow?.27f:1)*(weather.Fog?.7f:1);
        ref var birds=ref mix[(int)Kind.Birds];
        ref var grass=ref mix[(int)Kind.Meadow];
        ref var dusk=ref mix[(int)Kind.Dusk];
        ref var marsh=ref mix[(int)Kind.Marsh];
        float tree=Math.Max(birds.Level,dusk.Level);
        float side=birds.Level>=dusk.Level?birds.Pan:dusk.Pan;
        float insects=night*hush*(season==Season.Winter || weather.Snow?0:season==Season.Autumn?.58f:1);
        ref var cricket=ref mix[(int)Kind.Crickets];
        cricket.Add(insects*tree,side*190);
        cricket.Add(insects*grass.Level,grass.Pan*190);
        cricket.Add(insects*marsh.Level,marsh.Pan*190);
        // Morning activity is strongest at tree edges and in open meadows.
        grass.Add(chorus*birds.Level*.55f,birds.Pan*190);
        grass.Level*=day*(.46f+.63f*chorus)*hush;
        birds.Level*=day*(.68f+.48f*chorus)*hush;
        marsh.Level*=(.58f+.42f*night)*hush;
        dusk.Level*=.74f+.26f*night;
        ref var wind=ref mix[(int)Kind.Wind];
        wind.Level*=.78f+weather.Wind*.48f;
        wind.Add(weather.Wind*(sheltered?.23f:.72f),0);
        mix[(int)Kind.Rain].Add(weather.Rain*(sheltered?.46f:1),0);
        return new(night*tree*(weather.Snow?.64f:1)*(1-weather.Rain),side);
    }

    internal static void RoofMix(Span<Mix> mix,float roof,Conditions weather)
    {
        if(roof>0 && weather.Rain>0)mix[(int)Kind.Roof].Add(roof*(.24f+.76f*weather.Rain),0);
    }

    // One-shot timers are local to the soundscape. The game and dungeon
    // generators never consume extra random numbers because an owl called.
    internal struct Timer
    {
        private int _wait,_cool;
        private bool _flash;
        internal bool Step(bool active,bool flash,bool thunder,Random random)
        {
            if(_cool>0)_cool--;
            bool strike=flash && !_flash;
            _flash=flash;
            if(!active || _cool>0){_wait=0;return false;}
            if(thunder && strike)_wait=random.Next(23,63);
            else if(_wait==0)_wait=thunder?random.Next(78,148):random.Next(70,193);
            if(--_wait>0)return false;
            _cool=thunder?random.Next(300,605):random.Next(450,960);
            return true;
        }
    }

    internal sealed class Calls
    {
        private readonly Random _random;
        private Timer _bird,_storm;
        private Audio.ModLoop _owl,_roll;
        private int _last;
        private float _pan;
        internal Calls(int? seed=null)=>_random=seed.HasValue?new Random(seed.Value):new Random();
        internal int OwlCount,ThunderCount;
        internal int LastThunder=>_last;
        internal static string FileFor(int number)=>number==0?
            Path.Combine(AppContext.BaseDirectory,"ScenerySounds","owl.ogg"):
            Path.Combine(AppContext.BaseDirectory,"Content","Sounds","thunder"+number+".ogg");
        private static void Play(ref Audio.ModLoop voice,int number,float gain,float pan,bool trigger)
        {
            if(voice?.Playing==true)
            {
                if(gain<=.001f){voice.Stop(.28);voice=null;}
                else{voice.TargetVolume=gain;voice.TargetPan=pan;}
            }
            else if(trigger && gain>.001f)voice=Audio.PlayLoop(FileFor(number),gain,pan,once:true);
        }
        internal void Stop()
        {
            Play(ref _owl,0,0,0,false);
            Play(ref _roll,0,0,0,false);
            _bird=default;_storm=default;_last=0;
        }
        internal void Tick(Wildlife wildlife,Conditions sky,float exposure,bool flash,bool native,int volume)
        {
            float v=Math.Clamp(volume,0,150)*.01f;
            bool hoot=_bird.Step(v>0 && wildlife.Owl>.42f && !sky.Storm,false,false,_random);
            if(hoot)OwlCount++;
            Play(ref _owl,0,sky.Storm?0:.135f*wildlife.Owl*v,wildlife.Pan,hoot);
            bool storm=sky.Storm && !native && v>0 && exposure>0;
            bool clap=_storm.Step(storm,flash,true,_random);
            if(clap)
            {
                int index=_random.Next(1,5);
                _last=index==_last?index%4+1:index;
                _pan=(float)(_random.NextDouble()-.5)*.84f;
                ThunderCount++;
            }
            Play(ref _roll,_last,storm?.195f*exposure*v:0,_pan,clap);
        }
    }

    private static void UpdateWeather(Span<Mix> mix)
    {
        var time=Game.Time;
        double hour=_clock.Step(time.Minutes,time.MinutesPerFrame,Game.World.IsPlaying);
        _hour=hour;
        Conditions weather=default;
        Wildlife wildlife=default;
        float exposure=0;
        var local=Game.Weather;
        var sky=Game.Graphics.Sky;
        if(main_module_index is 9 or 0x0b && ModWorldRegistry.Instance.Current is {} world && Outdoors.TryGetValue(world,out var field))
        {
            weather=_door.Outside(local.Here,local.Kind,sky.Fall,sky.Amount,local.IsRaining,
                (float)local.Wind,field.Campaign?.Dark==true || field.Look>=64,field.Weather);
            // WorldBook applies the new field's particles after this pass.
            // Ignore the outgoing field's last sample for villager decisions.
            _fieldReady=_weatherField==field.Id;
            _weatherField=field.Id;_weatherHome=-1;
            bool sheltered=Game.World.IsSheltered;
            exposure=sheltered?.75f:1;
            wildlife=OutdoorsMix(mix,hour,time.Sunrise,time.Sunset,time.Season,weather,sheltered);
        }
        else if(main_module_index==7 && RoofLevel(dungeon_room_index) is >0 and var roof)
        {
            weather=_door.Inside(local.Kind,sky.Fall,sky.Amount);
            _weatherHome=dungeon_room_index;_weatherField=-1;_underRoof=weather;
            RoofMix(mix,roof,weather);
            exposure=.62f*roof;
        }
        if(main_module_index is 9 or 0x0b)_sky=weather;
        if(_nativeThunder>0)_nativeThunder--;
        _calls.Tick(wildlife,weather,exposure,SkyFx.FlashLevel>.02f,_nativeThunder>0 || HdScene.StormNight,Volume);
    }
}
