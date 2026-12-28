using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;

internal static partial class Hearth
{
    internal const string Storage="Hearth.1";
    internal sealed class Pantry
    {
        public TrailPack Trail {get;set;}
        public int[] Basket {get;set;}=[2,2,2,0,0];
        public int[] Dishes {get;set;}=new int[Recipes.Length];
        public Dictionary<string,int> Homes {get;set;}=new();
        public Dictionary<string,long> Picked {get;set;}=new();
        public bool Flute {get;set;}
        public int Effect {get;set;}
        public int Seconds {get;set;}
        public int Yield {get;set;}
    }
    internal sealed record Address(int Room,int Field,int X,int Y,string Name,int Role,int Group,bool Dark,bool Legacy=false)
    {
        internal string Id=>Field+"."+Room;
        internal int Price=>100+25*(Room%5);
        internal bool Shop=>Role==3;
    }
    internal sealed record Recipe(string Name,int[] Need,int Hearts,int Magic,int Buff,string Benefit);
    internal static readonly string[] Foods=["Mint","Carrot","Apple","Fish","Honey"];
    internal static readonly int[] Prices=[4,5,6,12,10,160];
    internal static readonly Recipe[] Recipes=[
        new("Garden soup",[0,1],2,0,0,"Restore 2 hearts"),
        new("Orchard tea",[0,2],1,24,2,"1 heart + magic flow for 1 min"),
        new("Root stew",[0,1,3],3,0,3,"3 hearts + armor for 1 min"),
        new("Honey apple",[2,4],1,0,1,"1 heart + slow healing for 1 min"),
        new("River feast",[0,1,2,3],5,64,0,"5 hearts + half a magic meter"),
        new("Glazed roots",[1,4],2,0,4,"2 hearts + double harvests for 1 min")];
    internal static readonly string[] Effects=["","Regeneration","Magic flow","Iron skin","Rich harvest"];
    internal static readonly string[] Additions=["Herb planter","Spice shelf","Breakfast table"];
    internal static readonly int[] Costs=[35,65,90];
    internal static readonly string[] Uses=["Pick fresh mint here every 5 min","One extra portion every 3 pots","Rest here to refill hearts and magic"];
    internal static readonly List<Address> Houses=new();
    private static readonly Dictionary<int,Address> ByRoom=new();
    private static readonly Dictionary<string,Address[]> ByField=new();
    private static Address _starter,_flight;
    private static bool _registered;
    private static Pantry _bag;
    private static int _ticks,_priorHealth=-1;
    private static bool Enabled=>Houses.Count!=0 || _defaultMode>0;
    private static readonly HearthPage Page=new();
    internal static Pantry Bag=>_bag??=ModLoader.EventsFileData.Get<Pantry>(Storage)??new Pantry();
    private static void Save()=>ModLoader.EventsFileData.Set(Storage,Bag);
    internal static void Reset()
    {
        _bag=null;ResetTrail();_flight=null;_ticks=0;_priorHealth=-1;Page.Reset();
        _loose.Clear();_message=0;_lastMap=null;
    }
    internal static bool Owned(Address a)=>a!=null && !a.Shop && (a==_starter || Bag.Homes.ContainsKey(a.Id));
    internal static bool Fitted(Address a,int slot)=>Owned(a) && (Bag.Homes.GetValueOrDefault(a.Id)&(1<<slot))!=0;
    private static bool Song=>Bag.Flute || link_item_flute>=2 || Relics.OwnsFamily(1+(int)RelicKind.Song);
    private static Address Inside=>_lastMap?.StartsWith("room:",StringComparison.Ordinal)==true?
        ByRoom.GetValueOrDefault(dungeon_room_index):null;
    private static bool Stove(Address home)=>Owned(home) && Inside==home && Close(Pot(home),home.Legacy?16:10,32);
    private static string Amount(int i)=>Foods[i]+" "+Bag.Basket[i];
    private static bool Add(int i,int amount=1)
    {
        if(Bag.Basket[i]>=99)return false;
        Bag.Basket[i]=Math.Min(99,Bag.Basket[i]+amount);
        return true;
    }
    internal static string Buy(Address home)
    {
        if(home==null || Inside!=home || home.Shop || Owned(home))return "Visit a vacant cottage.";
        if(Game.Link.Rupees<home.Price)return "Not enough rupees.";
        Game.Link.Rupees-=home.Price;
        Bag.Homes[home.Id]=0;Save();Game.Sound.PlayEffect(SoundEffect.Secret);
        return "You own "+home.Name+"! The stove is ready.";
    }
    internal static string Install(Address home,int i)
    {
        if(!Owned(home) || Inside!=home || (uint)i>=3)return "Visit your cottage.";
        if(Fitted(home,i))return "Already installed here.";
        var slot=Fixtures[i+1];
        if(!home.Legacy && Close(slot.X,slot.Y,14))return "Step away from that spot first.";
        if(Game.Link.Rupees<Costs[i])return "Not enough rupees.";
        Game.Link.Rupees-=Costs[i];Bag.Homes[home.Id]=Bag.Homes.GetValueOrDefault(home.Id)|(1<<i);
        Save();Game.Sound.PlayEffect(SoundEffect.Blip);
        return Additions[i]+" installed.";
    }
    internal static string Shop(int i)
    {
        if(Inside?.Shop!=true || (uint)i>=Prices.Length)return "Visit a provision shop.";
        if(i==5 && Song)return "You already know the home song.";
        if(Game.Link.Rupees<Prices[i])return "Not enough rupees.";
        if(i==5)Bag.Flute=true;
        else if(!Add(i))return "Basket full.";
        Game.Link.Rupees-=Prices[i];Save();Game.Sound.PlayEffect(SoundEffect.Blip);
        return i==5?"Use Homes outdoors to fly.":Amount(i)+" in your basket.";
    }
    internal static string Cook(int i)
    {
        if(!Stove(Inside) && !AtCamp)return "Stand by the pot in your cottage.";
        if((uint)i>=Recipes.Length)return "Choose a dish.";
        var recipe=Recipes[i];
        if(recipe.Need.Any(n=>Bag.Basket[n]<1))return "Missing "+Foods[recipe.Need.First(n=>Bag.Basket[n]<1)]+".";
        bool spice=Fitted(Inside,1);
        int count=spice && Bag.Yield==2?2:1;
        if(Bag.Dishes[i]+count>99)return "No room for another serving.";
        foreach(int n in recipe.Need)Bag.Basket[n]--;
        if(spice)Bag.Yield=(Bag.Yield+1)%3;
        Bag.Dishes[i]+=count;Save();Game.Sound.PlayEffect(SoundEffect.Secret);
        return recipe.Name+(count==2?" x2":"")+" packed for the road.";
    }
    internal static string Eat(int i)
    {
        if((uint)i>=Recipes.Length || Bag.Dishes[i]<=0)return "Cook this at your pot first.";
        var meal=Recipes[i];
        if(Game.Link.Health<=0)return "Cannot eat now.";
        if((!Trek || Pack.Food==100) && meal.Buff==0 && Game.Link.Health>=Game.Link.MaxHealth && (meal.Magic==0 || Game.Link.Magic>=Game.Link.Limits.MaxMagic))
            return "Already full.";
        Bag.Dishes[i]--;Feed(i);Game.Link.Health+=8*meal.Hearts;Game.Link.Magic+=meal.Magic;
        if(meal.Buff!=0){Bag.Effect=meal.Buff;Bag.Seconds=60;_ticks=0;}
        _priorHealth=Game.Link.Health;
        Save();Game.Sound.PlayEffect(SoundEffect.Blip);
        return meal.Benefit;
    }
    private static void Digest()
    {
        if(Bag.Seconds<=0 || Game.Link.Health<=0)return;
        if(Bag.Effect==3 && _priorHealth>Game.Link.Health)
            Game.Link.Health+=(_priorHealth-Game.Link.Health)/2;
        _priorHealth=Game.Link.Health;
        if(++_ticks<60)return;
        _ticks=0;
        if(Bag.Effect==1 && Bag.Seconds%4==0)Game.Link.Health+=2;
        if(Bag.Effect==2)Game.Link.Magic+=2;
        if(--Bag.Seconds==0)Bag.Effect=0;
        Save();
    }

    internal static bool CanFly(int field,Address home)
    {
        if(!Owned(home) || !Song || WorldBook.VisitedField(field) is not {} from ||
            WorldBook.VisitedField(home.Field) is not {} to || WorldBook.WorldOf(home.Field)==null)return false;
        if(home==_starter && field!=home.Field && WorldBook.WorldOf(home.Field).Visited.Count==0)return false;
        return (from.Region?.Group??from.Folder)==(to.Region?.Group??to.Folder) &&
            (from.Campaign?.Dark??WorldAtlas.Find(field)?.Dark==true)==home.Dark;
    }
    private static bool SafeToFly()=>main_module_index==9 && submodule_index==0 && player_is_indoors==0 &&
        link_player_handler_state==0 && link_auxiliary_state==0 && flag_is_link_immobilized==0 &&
        link_health_current>0 && !DarkForms.Restricted && !MapEventRunner.Instance.Holding;
    internal static bool PlayFlute(ModWorld world)
    {
        if(!Enabled || !SafeToFly())return false;
        int field=WorldBook.MapOf(world);
        var list=Houses.Where(a=>CanFly(field,a)).ToArray();
        if(list.Length==0)return false;
        Pick("Fly home?",list.Select(a=>a.Name).ToArray(),i=>_flight=list[i]);
        return true;
    }
    // Three native answers at most. Always provide a way to leave.
    private static void Pick(string question,string[] choices,Action<int> pick,int start=0)
    {
        int count=choices.Length-start>2?1:choices.Length-start;
        var answers=choices.Skip(start).Take(count).ToList();
        bool more=start+count<choices.Length;
        if(more)answers.Add("More");
        answers.Add("Cancel");
        Game.Texts.Ask(question,answers,i=>{
            if(i>=0 && i<count)pick(start+i);
            else if(more && i==count)Pick(question,choices,pick,start+count);
        });
    }
}
