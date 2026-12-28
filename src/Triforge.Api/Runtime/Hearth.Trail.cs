using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;
internal static partial class Hearth
{
    // The pantry belongs to the current file. Never place travel state in
    // game settings or change the event keys used for meals and friendships.
    internal sealed class TrailPack
    {
        public int Mode {get;set;}
        public int Food {get;set;}=100;
        public int Energy {get;set;}=100;
        public int Effort {get;set;}
        public int Seconds {get;set;}
        public int[] Materials {get;set;}=[4,3,0,0,0,2];
        public int[] Supplies {get;set;}=[1,2,0,0,0,0,0,0,0];
        public int[] Wards {get;set;}=new int[6];
        public int Gear {get;set;}
        public int Ember {get;set;}
        public int FishWait {get;set;}
        public int Field {get;set;}=-1;
        public int X {get;set;}
        public int Y {get;set;}
        public int Fire {get;set;}
        public int Trap {get;set;}
        public Dictionary<string,int> Rooms {get;set;}=new();
        public Dictionary<string,int[]> Stores {get;set;}=new();
        public Dictionary<string,int> NextCrop {get;set;}=new();
        public Dictionary<string,int> Gathered {get;set;}=new();
        internal bool Has(int bit)=>(Gear&(1<<bit))!=0;
        internal int Limit=>Has(2)?24:12;
        internal void Normalize()
        {
            static int[] Fit(int[] a,int length,int max)
            {
                var result=new int[length];
                for(int i=0;i<Math.Min(a?.Length??0,length);i++)result[i]=Math.Clamp(a[i],0,max);
                return result;
            }
            if(Mode is <0 or >3)Mode=0;
            Food=Math.Clamp(Food,0,100);Energy=Math.Clamp(Energy,0,100);
            Effort=Math.Clamp(Effort,0,35);Seconds=Math.Clamp(Seconds,0,1000000000);
            Materials=Fit(Materials,6,24);Supplies=Fit(Supplies,9,99);Wards=Fit(Wards,6,900);
            Rooms??=new();Stores??=new();NextCrop??=new();Gathered??=new();
            foreach(var key in Stores.Keys.ToArray())Stores[key]=Fit(Stores[key],6,99);
            Ember=Math.Clamp(Ember,0,90);Fire=Math.Clamp(Fire,0,300);Trap=Math.Clamp(Trap,0,1);FishWait=Math.Clamp(FishWait,0,60);
        }
        internal int Tick(bool travel,bool exert,int climate)
        {
            if(Mode==0)return 0;
            Seconds++;
            if(FishWait>0)FishWait--;
            if(Ember>0)Ember--;
            if(Fire>0 && --Fire==0){Field=-1;Trap=0;}
            for(int i=0;i<Wards.Length;i++)if(Wards[i]>0)Wards[i]--;
            if(travel || exert)
            {
                int cost=(exert?4:2)+(Exposed(climate)?2:0);
                int period=Mode switch{1=>36,2=>20,_=>12};
                Effort+=cost;
                if(Effort>=period){Effort-=period;Food=Math.Max(0,Food-1);}
            }
            if(!exert)Energy=Math.Min(100,Energy+(Food<20?1:Food>=80?5:3));
            // Passive regeneration needs real travel. Waiting in the menu
            // or spinning through mode choices never grants hearts.
            if(Food>=80 && travel && Seconds%5==0)return 1;
            if(Mode==3 && Food==0 && (travel || exert) && Seconds%8==0)return -1;
            return 0;
        }
        internal bool Exposed(int n)=>n switch{
            1=>!Has(0) && Wards[0]==0,2=>Wards[1]==0,3=>!Has(1) && Wards[2]==0,
            4=>Wards[3]==0 && Wards[4]==0,_=>false};
    }
    internal static readonly string[] Modes=["Classic","Adventure","Survival","Hardcore"];
    private static readonly int[] Nourish=[32,16,48,23,70,36];
    private static int _defaultMode,_subsecond,_climate;
    private static bool _moving,_effort,_trailField;
    private static int _fieldId=-1,_lastX,_lastY;
    private static readonly TrailPage Trails=new();
    private static TrailPack _cached;
    internal static TrailPack Pack
    {
        get
        {
            if(_cached==null || !ReferenceEquals(_cached,Bag.Trail))
            {
                _cached=Bag.Trail??=new TrailPack{Mode=_defaultMode};
                _cached.Normalize();
            }
            return _cached;
        }
    }
    private static bool Trek=>Enabled && Pack.Mode!=0;
    private static void ResetTrail()
    {
        _cached=null;_subsecond=_climate=0;_fieldId=-1;_trailField=_moving=_effort=false;
        _lastX=_lastY=-1;Trails.Reset();
    }
    private static void Feed(int i)
    {
        if(!Trek)return;
        Pack.Food=Math.Min(100,Pack.Food+Nourish[i]);Pack.Energy=Math.Min(100,Pack.Energy+30);
        if(i==2)Pack.Wards[0]=180;
        if(i==1)Pack.Wards[1]=180;
        if(i==4)Pack.Wards[4]=180;
    }
    private static string ChangeMode(int mode)
    {
        if((uint)mode>=4)return "Unknown difficulty.";
        if(mode==Pack.Mode)return "Already selected.";
        Pack.Mode=mode;Pack.Effort=0;
        _subsecond=0;_moving=_effort=false;
        Save();return Modes[mode]+" saved for this file.";
    }
    internal static int Climate(int kind,bool dark,bool snow)=>dark?4:snow || kind is 2 or 3?1:
        kind==6?2:kind is 4 or 5?3:0;
    private static string Local=>_climate switch{1=>"Cold",2=>"Heat",3=>"Marsh",4=>"Shadow",5=>"Dungeon",_=>"Mild"};
    private static bool AtCamp=>Trek && _trailField && Pack.Fire>0 && _fieldId==Pack.Field &&
        Math.Abs(link_x_coord+8-Pack.X*16-8)<=36 && Math.Abs(link_y_coord+14-Pack.Y*16-8)<=36;
    private static bool IsSheltered=>Owned(Inside) || AtCamp;
    private static bool BossRoom=>player_is_indoors!=0 &&
        (dungeon_room_index>=0x7e00 || RoomBook.GuardianRoom(dungeon_room_index) ||
        _rooms?.Places.Any(x=>x.BossRoom==dungeon_room_index)==true);
    private static void TrailFrame(bool free)
    {
        if(!Trek)return;
        if(main_module_index is not (7 or 9) || submodule_index!=0 || !free || !Game.Link.IsAlive ||
            flag_is_link_immobilized!=0 || MapEventRunner.Instance.Holding || BossRoom ||
            Game.Camera.IsLed || FieldEncounters.TrailBoss())return;
        var w=Game.World.ModWorlds.Current;
        _trailField=main_module_index==9 && w!=null && player_is_indoors==0;
        _fieldId=_trailField?WorldBook.MapOf(w):-1;
        var p=Pack;
        if(_trailField)DrawCamp(p);
        bool dungeon=!_trailField && RoomBook.DungeonOf(dungeon_room_index)!=null;
        if(!_trailField && !dungeon){_climate=0;return;}
        int x=link_x_coord,y=link_y_coord;
        _climate=dungeon?5:ClimateHere(_fieldId,(x+8)>>4,(y+14)>>4);
        if(_lastX>=0 && (x!=_lastX || y!=_lastY) && Math.Abs(x-_lastX)+Math.Abs(y-_lastY)<16)_moving=true;
        _lastX=x;_lastY=y;
        _effort|=Game.Link.IsSwingingSword || Game.Link.IsDashing;
        if(++_subsecond>=60)
        {
            _subsecond=0;
            int delta=p.Tick(_moving,_effort,AtCamp?0:_climate);
            _moving=_effort=false;
            if(delta>0 && Game.Link.Health<Game.Link.MaxHealth || delta<0 && Game.Link.Health>8)
                Game.Link.Health+=delta;
            if(p.Seconds%60==0)foreach(var k in p.Gathered.Where(a=>a.Value<=p.Seconds).Select(a=>a.Key).ToArray())p.Gathered.Remove(k);
            Save();
        }
        ShowTrail(p);
    }
}
