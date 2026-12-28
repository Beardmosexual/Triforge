using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;

namespace Triforge.Modding;

// The order of these entries is part of the saved treasure roll.
internal enum RelicKind
{
    IceArrow,LightArrow,IceBoomerang,Chain,Bomb,Dust,StoneRod,WindRod,EarthRod,TameRod,
    FrostRod,EmberRod,Tempest,Meteors,Wildroot,Beacon,Mallet,Song,Net,Book,Flask,Orbit,
    Ward,Cape,Mirror,Blade,Shield,Mail,Gloves,Boots,Fins,Pearl,Pendant
}

internal enum Rune { Heavy, Frost, Surge, Echo, Siphon, Guard, Gust, Swift }

internal sealed record RelicShape(RelicKind Kind,string Name,string Menu,string Effect,int Icon,int Cost,int Delay,uint Tint)
{
    internal static readonly RelicShape[] All=[
        new(RelicKind.IceArrow,"Ice Arrows","ICE     ARROWS","Freeze the first foe.",1,4,17,0x72dcff),
        new(RelicKind.LightArrow,"Light Arrows","LIGHT   ARROWS","Pierce a line of foes.",1,6,21,0xffeb75),
        new(RelicKind.IceBoomerang,"Ice Boomerang","ICE     BOOMERNG","Freezes as it flies.",2,0,34,0x83dfff),
        new(RelicKind.Chain,"Storm Chain","STORM   CHAIN","Pull a foe closer.",3,3,30,0x86acf9),
        new(RelicKind.Bomb,"Briar Bomb","BRIAR   BOMB","Bursts into thorns.",4,6,49,0x9cd74d),
        new(RelicKind.Dust,"Dream Dust","DREAM   DUST","Daze nearby enemies.",5,5,52,0xf7a7ea),
        new(RelicKind.StoneRod,"Rod of Stone","STONE   ROD","Petrify a single foe.",6,6,29,0xb6aa90),
        new(RelicKind.WindRod,"Rod of Wind","WIND    ROD","Blow a path clear.",6,4,22,0xb0f7d6),
        new(RelicKind.EarthRod,"Rod of Earth","EARTH   ROD","Raise a row of spikes.",7,7,38,0xe8a454),
        new(RelicKind.TameRod,"Rod of Taming","TAMING  ROD","A foe fights for you.",6,9,42,0xf595c8),
        new(RelicKind.FrostRod,"Winter Lance","WINTER  LANCE","Spray three ice bolts.",7,8,30,0x7dceff),
        new(RelicKind.EmberRod,"Cinder Rod","CINDER  ROD","Scorch foes in a fan.",6,6,27,0xff8153),
        new(RelicKind.Tempest,"Tempest","TEMPEST","Lightning seeks foes.",9,17,72,0x93acff),
        new(RelicKind.Meteors,"Starfall","STARFALL","Call down burning rock.",8,18,84,0xff8f5d),
        new(RelicKind.Wildroot,"Wildroot","WILDROOT","Roots bind nearby foes.",10,13,76,0x90d654),
        new(RelicKind.Beacon,"Sun Lantern","SUN     LANTERN","A flash blinds foes.",11,4,39,0xffda72),
        new(RelicKind.Mallet,"Rift Hammer","RIFT    HAMMER","Slam a wide shockwave.",12,4,36,0xf0a270),
        new(RelicKind.Song,"Siren Flute","SIREN   FLUTE","Charm the nearest foe.",13,12,84,0x95e4ca),
        new(RelicKind.Net,"Silk Net","SILK    NET","Trap foes in a cone.",14,0,43,0xbcdcef),
        new(RelicKind.Book,"Book of Stars","BOOK OF STARS","Fire eight star bolts.",15,9,53,0xe2a1fb),
        new(RelicKind.Flask,"Dew Flask","DEW     FLASK","Heal and scatter dew.",16,18,130,0x7deec4),
        new(RelicKind.Orbit,"Comet Cane","COMET   CANE","Orbiting sparks strike.",17,9,115,0xff9577),
        new(RelicKind.Ward,"Ward Cane","WARD    CANE","Deflect shots briefly.",18,8,115,0x94c0fa),
        new(RelicKind.Cape,"Wisp Cape","WISP    CAPE","Vanish from foes.",19,7,105,0xdd8ce9),
        new(RelicKind.Mirror,"Sun Mirror","SUN     MIRROR","Flash and repel shots.",20,6,58,0xffef98),
        new(RelicKind.Blade,"Ember Sword","EMBER   SWORD","Send a fiery arc.",-1,0,28,0xff926a),
        new(RelicKind.Shield,"Gale Shield","GALE    SHIELD","Block and push back.",-2,3,44,0x8ce6da),
        new(RelicKind.Mail,"Bramble Mail","BRAMBLE MAIL","Thorns strike nearby.",-3,4,66,0xadda73),
        new(RelicKind.Gloves,"Iron Grip","IRON    GRIP","Drag a group inward.",-4,4,52,0xe2ab79),
        new(RelicKind.Boots,"Thunder Boots","THUNDER BOOTS","Leave a trail of arcs.",-5,6,94,0xffcf69),
        new(RelicKind.Fins,"Tide Fins","TIDE    FINS","Raise a rolling wave.",-6,5,48,0x64c7fa),
        new(RelicKind.Pearl,"Lunar Pearl","LUNAR   PEARL","Send out moonbeams.",-7,5,36,0xdca2f4),
        new(RelicKind.Pendant,"Mirror Pendant","MIRROR  PENDANT","Reflect shots passively.",0,0,62,0xa7f0ff)
    ];
}

internal sealed record RelicRoll(RelicShape Shape,Rune Rune,int Power,int Range,int Cost,int Delay,int Hue)
{
    // Stable permutation per deck and game file. Looking in another chest
    // first or reloading cannot consume a roll or change an acquired item.
    internal static RelicRoll Make(int world,int index,long file,int family=0,int reserved=0)
    {
        var shapes=RelicShape.All;
        index=Math.Clamp(index,0,99999);
        uint state=unchecked((uint)(world*1103515245)^((uint)file*747796405u)^(uint)(file>>32)^
            ((uint)(index/shapes.Length)*2891336453u)^0xa5836d1fu);
        int Next(int n)
        {
            unchecked
            {
                state+=0x9e3779b9u;
                uint z=state;
                z=(z^(z>>16))*0x7feb352du;
                z=(z^(z>>15))*0x846ca68bu;
                return (int)((z^(z>>16))%(uint)n);
            }
        }
        var deck=Enumerable.Range(0,shapes.Length).ToArray();
        for(int i=deck.Length-1;i>0;i--){int j=Next(i+1);(deck[i],deck[j])=(deck[j],deck[i]);}
        // Required tools have guaranteed chests. Remove those families from
        // optional loot before selecting a draw, preserving the shuffled order.
        if(reserved!=0 && family==0)
            deck=deck.Where(i=>i>=31 || (reserved&(1<<i))==0).ToArray();
        var s=shapes[family>=1 && family<=shapes.Length?family-1:deck[index%deck.Length]];
        state^=unchecked((uint)index*0x55ce37d5u+(uint)s.Kind*311u);
        // Avoid a trait the attack already supplies, cancels, or cannot trigger.
        var rune=(Rune)Next(8);
        rune=(rune,s.Kind) switch
        {
            (Rune.Frost,RelicKind.IceArrow or RelicKind.IceBoomerang or RelicKind.FrostRod)=>Rune.Surge,
            (Rune.Siphon,RelicKind.IceBoomerang or RelicKind.StoneRod or RelicKind.Dust or
                RelicKind.Beacon or RelicKind.Net)=>Rune.Echo,
            (Rune.Gust,RelicKind.WindRod or RelicKind.Shield or RelicKind.Fins or RelicKind.Chain or
                RelicKind.Gloves)=>Rune.Heavy,
            (Rune.Guard,RelicKind.Ward or RelicKind.Mirror or RelicKind.Shield or RelicKind.Pendant)=>Rune.Swift,
            _=>rune
        };
        int power=2+Next(3)+(rune==Rune.Heavy?2:0);
        int range=72+Next(8)*8;
        int cost=s.Cost==0?0:Math.Max(1,s.Cost+Next(5)-2);
        // Keep the old random draw so existing saves retain their roll and icon.
        if(s.Kind is >=RelicKind.Blade and <=RelicKind.Pendant)cost=0;
        int delay=Math.Max(12,s.Delay+Next(9)-4);
        return new(s,rune,power,range,cost,rune==Rune.Swift?delay*2/3:delay,Next(6));
    }

    internal string Trait=>Rune switch
    {
        Rune.Heavy=>"Heavy blows",Rune.Frost=>"Frost hit",Rune.Surge=>"Chain hit",Rune.Echo=>"Echo hit",
        Rune.Siphon=>"Drain life",Rune.Guard=>"Shot ward",Rune.Gust=>"Push back",
        _ when Shape.Kind is >=RelicKind.Blade and <=RelicKind.Pendant=>"Quick recovery",_=>"Fast cast"
    };
    internal string Message=>$"{Shape.Name}[2]{Shape.Effect}[3]{Trait}  MP {Cost}";
}
