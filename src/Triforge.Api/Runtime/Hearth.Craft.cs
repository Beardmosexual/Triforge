using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;

namespace Triforge.Modding;

internal static partial class Hearth
{
    private const int MaterialIcon=32;
    internal static readonly string[] Materials=["Wood","Stone","Hide","Fang","Shard","Reed"];
    internal static readonly string[] Goods=["Camp kit","Trail ration","Mint salve","Water flask","Antidote","Lantern oil","Snare","Whetstone","Ember resin"];
    internal static readonly string[] Wear=["Fur cloak","Marsh boots","Satchel","Fishing rod","Quartz pick"];
    internal static readonly string[] Stations=["Workbench","Alchemy table","Food smoker","Storage chest","Garden","Forge"];
    internal static readonly string[] UsesGear=[
        "Cold hills cost no extra food.","No marsh fatigue while travelling.","Carry 24 of each material, up from 12.",
        "Fish on the bank of a blue lake.","Find extra stone and crystal shards."];
    internal static readonly string[] UsesStation=[
        "Make clothing, bags and tools here.","Mix cures and magic oils here.","Smoke fish into 3 trail rations.",
        "Stash materials. Craft from storage.","Pick mint, carrots and apples here.","Make weapon oils and a quartz pick."];
    private static string Component(int index) => index < Materials.Length ? Materials[index] : Foods[index - Materials.Length];
    internal sealed record Plan(string Name,int Kind,int Count,int Bench,string Note,params int[] Need);
    // Each pair is a resource ID and its exact cost. 6..10 come from the
    // existing food basket. 9..13 as output IDs are permanent equipment.
    internal static readonly Plan[] Plans=[
        new("Camp kit",0,1,-1,"Place a fire on clear ground.",0,3,1,2),
        new("Trail ration",1,1,-1,"Pack an apple and a carrot. +30 food.",8,1,7,1),
        new("Mint salve",2,1,-1,"Restore two hearts.",6,2,5,1),
        new("Water flask",3,1,-1,"Heat ward for 4 min. +40 energy.",5,2,6,1),
        new("Arrows",14,6,-1,"Fill your quiver with six arrows.",0,1,1,1),
        new("Snare",6,1,-1,"Hold one intruder near your fire.",5,2,0,1),
        new("Fishing rod",12,1,-1,UsesGear[3],0,2,5,2),
        new("Whetstone",7,1,-1,"Sharpen your sword for 90 seconds.",1,2,3,1),
        new("Fur cloak",9,1,0,UsesGear[0],2,3,5,2),
        new("Marsh boots",10,1,0,UsesGear[1],2,2,5,3),
        new("Satchel",11,1,0,UsesGear[2],2,2,5,2,0,1),
        new("Antidote",4,1,1,"Cure a curse. Marsh ward for 4 min.",6,1,3,1),
        new("Lantern oil",5,1,1,"Light and shadow ward for 4 min.",10,1,4,1),
        new("Smoked fish",1,3,2,"A river catch makes three rations.",9,1,0,1),
        new("Quartz pick",13,1,5,UsesGear[4],0,2,1,2,4,2),
        new("Ember resin",8,1,5,"Ignite arrows for 90 seconds.",3,1,4,1,0,1)];
    internal static readonly int[][] PricesHome=[[0,3,1,2],[0,2,1,2,4,1],[1,3,0,2],[0,4,5,2],[0,2,5,3],[1,5,0,3,3,1]];
    private static readonly string[] GoodsHint=[
        "Set up outside on a clear spot.","+30 food. +25 energy.","Heal two hearts.","Cool down for 4 min. +40 energy.",
        "Clear burn and ice. 4 min mire ward.","4 min of light and shadow ward.","Set a trap by your campfire.",
        "90s extra sword damage.","90s fire arrows against variants."];
    private static bool Facility(int i)=>Owned(Inside) && (Pack.Rooms.GetValueOrDefault(Inside.Id)&1<<i)!=0;
    private static int[] Store=>Facility(3)?Pack.Stores.GetValueOrDefault(Inside.Id):null;
    private static int Held(int k)=>k<6?Pack.Materials[k]+(Store?[k]??0):Bag.Basket[k-6];
    private static string NeedText(int[] cost)=>string.Join("  ",Enumerable.Range(0,cost.Length/2).Select(j=>
        Component(cost[j*2])+" "+Held(cost[j*2])+"/"+cost[j*2+1]));
    private static string Missing(int[] cost)
    {
        for(int i=0;i<cost.Length;i+=2)if(Held(cost[i])<cost[i+1])return "Need more "+Component(cost[i]).ToLowerInvariant()+".";
        return null;
    }
    private static void Pay(int[] cost)
    {
        for(int i=0;i<cost.Length;i+=2)
        {
            int k=cost[i],n=cost[i+1];
            if(k>=6)Bag.Basket[k-6]-=n;
            else
            {
                var stock=Store;
                int stored=Math.Min(stock?[k]??0,n);
                if(stored>0)stock[k]-=stored;
                Pack.Materials[k]-=n-stored;
            }
        }
    }
    private static string Done(string note){Save();Game.Sound.PlayEffect(SoundEffect.Blip);return note;}
    internal static string Make(int i)
    {
        if(!Trek || (uint)i>=Plans.Length)return "Choose a trail mode.";
        var r=Plans[i];var p=Pack;
        if(r.Bench>=0 && !Facility(r.Bench))return "Visit your "+Stations[r.Bench].ToLowerInvariant()+".";
        if(r.Kind is >=9 and <14 && p.Has(r.Kind-9))return "Already equipped.";
        if(r.Kind<9 && p.Supplies[r.Kind]+r.Count>99)return "Pouch is full.";
        int arrowSpace=r.Kind==14?(Game.Link.Limits.MaxArrows??Triforge.ZeldaGame.Hud.ArrowCapacity())-Game.Link.Arrows:0;
        if(r.Kind==14 && arrowSpace<r.Count)return "Need six free quiver slots.";
        if(Missing(r.Need) is {} why)return why;
        if(!IsSheltered && p.Energy<12)return "Catch your breath or eat a ration.";
        Pay(r.Need);
        if(!IsSheltered)p.Energy-=12;
        if(r.Kind<9)p.Supplies[r.Kind]+=r.Count;
        else if(r.Kind==14)Game.Link.Arrows+=r.Count;
        else p.Gear|=1<<(r.Kind-9);
        return Done(r.Name+(r.Kind is >=9 and <14?" equipped.":" +"+r.Count));
    }
    internal static string Furnish(int i)
    {
        if(!Trek || !Owned(Inside))return "Visit your own cottage.";
        if(i==6)return Garden();
        if(i is 7 or 8)
        {
            if(!Facility(3))return "Build a storage chest here.";
            if(!Pack.Stores.TryGetValue(Inside.Id,out var stock))Pack.Stores[Inside.Id]=stock=new int[6];
            var src=i==7?Pack.Materials:stock;var dst=i==7?stock:Pack.Materials;
            int moved=0;
            for(int k=0;k<6;k++)
            {
                int n=Math.Min(src[k],(i==7?99:Pack.Limit)-dst[k]);
                dst[k]+=n;src[k]-=n;moved+=n;
            }
            return moved==0?"Nothing to move.":Done(moved+(i==7?" stored at home.":" packed for the trip."));
        }
        if((uint)i>=6 || Facility(i))return "Already built here.";
        if(Missing(PricesHome[i]) is {} why)return why;
        Pay(PricesHome[i]);
        Pack.Rooms[Inside.Id]=Pack.Rooms.GetValueOrDefault(Inside.Id)|1<<i;
        return Done(Stations[i]+" ready.");
    }
    private static string Garden()
    {
        if(!Facility(4))return "Build a garden here.";
        int gap=Pack.NextCrop.GetValueOrDefault(Inside.Id)-Pack.Seconds;
        if(gap>0)return "Ready after "+gap+"s of exploring.";
        if(Bag.Basket.Take(3).Any(x=>x>=99))return "Make space for three crops.";
        for(int i=0;i<3;i++)Add(i);
        Pack.NextCrop[Inside.Id]=Pack.Seconds+240;
        return Done("Mint, carrot and apple harvested.");
    }
    internal static string UseSupply(int i)
    {
        if(!Trek || (uint)i>=9 || Pack.Supplies[i]<=0)return "Make one in Craft first.";
        var p=Pack;
        if(!Game.Link.IsAlive)return "Cannot use this now.";
        if(i==0)return Pitch();
        if(i==6)return SetTrap();
        if(i==1)
        {
            if(p.Food>=100 && p.Energy>=100)return "Already full and rested.";
            p.Food=Math.Min(100,p.Food+30);p.Energy=Math.Min(100,p.Energy+25);
        }
        if(i==2)
        {
            if(Game.Link.Health>=Game.Link.MaxHealth)return "Already at full health.";
            Game.Link.Health+=16;
        }
        if(i is 3 or 4 or 5 or 7 or 8)
        {
            int b=i switch{3=>1,4=>2,5=>3,7=>5,_=>6};
            if(b==6)
            {
                if(p.Ember>0)return "Ember arrows already active.";
                p.Ember=90;
            }
            else
            {
                if(p.Wards[b]>0 && i!=4)return "Already active.";
                if(i==4 && p.Wards[b]>0 && !FieldEncounters.Ailment)return "Already protected.";
                p.Wards[b]=i==7?90:240;
                if(i==3)p.Energy=Math.Min(100,p.Energy+40);
                if(i==4)FieldEncounters.Cure();
            }
        }
        p.Supplies[i]--;
        return Done(Goods[i]+" used.");
    }
}
