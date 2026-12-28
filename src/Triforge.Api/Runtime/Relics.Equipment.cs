using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;
using static Triforge.Modding.RelicKind;

namespace Triforge.Modding;

internal static partial class Relics
{
    private static readonly RelicKind[] Slots=[Blade,Shield,Mail,Gloves,Boots,Fins,Pearl,Pendant];
    private static readonly string[] Labels=["Sword","Shield","Armor","Gloves","Boots","Fins","Pearl","Pendant"];
    private static readonly string[] Triggers=[
        "Sword swings send a fiery arc.",
        "Repel incoming shots from the front.",
        "Taking damage releases thorns.",
        "Pull foes closer on a lift or spin.",
        "Dashing leaves a trail of sparks.",
        "Moving in water sends a wave.",
        "Moonbeams seek nearby enemies.",
        "Reflect shots from any direction."];
    private static readonly Treasure[] Worn=new Treasure[Slots.Length];
    private static readonly List<Treasure>[] Closet=Slots.Select(_=>new List<Treasure>()).ToArray();
    private static readonly int[] ReadyAt=new int[Slots.Length];
    private static readonly ItemUse Direction=new();
    private static int _lastHealth=-1,_oldX,_oldY;
    private static bool _swing,_lifting,_hasGear,_registered;
    private static readonly GearPage Wardrobe=new();
    private static int Slot(RelicKind k)=>(int)k-(int)Blade;
    private static string GearKey(int slot)=>"Gear.1."+Slots[slot];
    internal static bool Wearable(ModItemType item)=>item is Treasure t && (uint)Slot(t.Roll.Shape.Kind)<Slots.Length;
    internal static void GearChanged(){_ownedChanged=true;Wardrobe.Reset();}
    private static void RegisterGear()
    {
        if(_registered)return;
        Inventory.Instance.AddPage(Wardrobe);_registered=true;
    }
    internal static void ReopenGear()
    {
        GearChanged();
    }
    private static void ResetGear()
    {
        _lastHealth=-1;_swing=_lifting=_hasGear=false;Array.Clear(ReadyAt);
        Array.Clear(Worn);Wardrobe.Reset();
    }
    private static void RefreshGear()
    {
        if(!_ownedChanged)return;
        _ownedChanged=false;
        foreach(var row in Closet)row.Clear();
        foreach(var item in Game.Items.Mods.Owned.OfType<Treasure>())
            if(Wearable(item))Closet[Slot(item.Roll.Shape.Kind)].Add(item);
        _hasGear=Closet.Any(row=>row.Count!=0);
        // Before the Gear page, a wearable could be on Y. Prefer that exact
        // roll when converting, without rewriting the player's item list.
        string was=ModLoader.CoreFileData.Get<string>("ModItems.Equipped");
        for(int i=0;i<Slots.Length;i++)
        {
            string chosen=ModLoader.EventsFileData.Get<string>(GearKey(i));
            Worn[i]=chosen==""?null:Closet[i].FirstOrDefault(t=>t.FullId==(chosen??was))??Closet[i].FirstOrDefault();
        }
    }
    internal static ModItemType Wearing(RelicKind k)
    {
        RefreshGear();return Worn[Slot(k)];
    }
    internal static void ChangeGear(RelicKind kind,ModItemType choice)
    {
        RefreshGear();
        int slot=Slot(kind);
        var item=choice as Treasure;
        if(choice!=null && (item==null || !Closet[slot].Contains(item)))return;
        Worn[slot]=item;
        ModLoader.EventsFileData.Set(GearKey(slot),item?.FullId??"");
    }
    internal static InventoryPage EquipmentPage=>Wardrobe;
    internal static FieldInk GearPicture()=>Wardrobe.Picture();
    internal static int TriggersAt(RelicKind kind)=>ReadyAt[Slot(kind)];

    // Worn powers never pay MP, claim a Y input, or invoke a road tool.
    // They also leave native equipment levels and progression checks alone.
    private static void GearFrame()
    {
        if(!_hasGear || DarkForms.MuteGear)return;
        var link=Game.Link;
        Direction.Facing=(Facing)((Game.Memory.link_direction_facing>>1)&3);
        bool swing=!DarkForms.Animal && (link.IsSwingingSword || (Game.Memory.link_sword_type is 0 or 255 &&
            link.State==LinkState.Ground && (ModHooks.HeldButtons&Buttons.B)!=0 && !link.IsCarrying));
        bool lift=link.IsCarrying || link.State is LinkState.SpinAttacking or LinkState.SpinAttackMotion;
        bool moved=_lastHealth>=0 && (_oldX!=X || _oldY!=Y);
        bool hurt=_lastHealth>link.Health;
        for(int slot=0;slot<Worn.Length;slot++)
        {
            if(Worn[slot]?.Roll is not {} r || _clock<ReadyAt[slot])continue;
            int wait=r.Delay;
            switch(r.Shape.Kind)
            {
                case Blade:
                    if(!swing || _swing)continue;
                    for(int i=-1;i<=1;i++)
                        Launch(r,Flight.Pierce,X,Y,3*Direction.StepX-i*Direction.StepY,3*Direction.StepY+i*Direction.StepX,r.Range/4);
                    break;
                case Shield:
                    if(_protection>0 || !Reflect(r,true))continue;
                    Launch(r,Flight.Shock,X,Y,0,0,15,33);break;
                case Mail:
                    if(!hurt)continue;
                    for(int j=0;j<3;j++)Launch(r,Flight.Orbit,X,Y,j*2.094,0,42,21);
                    break;
                case Gloves:
                    if(!lift || _lifting)continue;
                    Launch(r,Flight.Shock,X,Y,0,0,16,60);break;
                case Boots:
                    if(!link.IsDashing)continue;
                    Launch(r,Flight.Trail,X,Y,0,0,48);break;
                case Fins:
                    if(!moved || !(link.State==LinkState.Swimming ||
                       Game.World.Tiles.BehaviorAt(X,Y) is TileBehavior.ShallowWater or TileBehavior.DeepWater))continue;
                    Launch(r,Flight.Pierce,X,Y,2.5*Direction.StepX,2.5*Direction.StepY,r.Range/3,20);break;
                case Pearl:
                    if(_clock<30 || _clock%6!=0)continue;
                    FindTargets();
                    var foe=Targets.Where(e=>Distance(e,X,Y)<r.Range*r.Range && ClearLine(X,Y,e.X+8,e.Y+8)).MinBy(e=>Distance(e,X,Y));
                    if(foe==null)continue;
                    double d=Math.Max(1,Math.Sqrt(Distance(foe,X,Y)));
                    Launch(r,Flight.Pierce,X,Y,(foe.X+8-X)*4/d,(foe.Y+8-Y)*4/d,r.Range/4+1);
                    wait*=3;break;
                case Pendant:
                    if(_protection>0 || !Reflect(r))continue;
                    // The pendant has always reflected continuously.
                    wait=1;break;
                default:continue;
            }
            if(r.Rune==Rune.Guard){_shield=r;_protection=Math.Max(25,_protection);}
            ReadyAt[slot]=_clock+wait;
        }
        _swing=swing;_lifting=lift;_lastHealth=link.Health;_oldX=X;_oldY=Y;
    }
}
