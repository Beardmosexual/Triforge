using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Triforge.Modding;

public enum Hunt { Native, Follow, Chase, Mirror, Blink, Ambush }
public enum Arm { Native, Bow, Hookshot, FireRod, IceRod, Boomerang, Beam, Dash, ChargedStrike }
public enum Curse { None, Burning, Frozen, StealCoins, StealMagic, Displace }
public enum Ward { None, Fire, Ice, Arrows }
public enum Build { Native, Speedy, Slow, Strong, Tough, Juggernaut }
public enum Hue { Auto, Ember, Glacier, Jade, Amber, Dusk, Rose, Silver }

/// <summary>Saved per encounter, not on the species. No traits means the original encounter rules.</summary>
public sealed record EncounterTraits(Hunt Hunt=Hunt.Native,Arm Arm=Arm.Native,Curse Curse=Curse.None,
    Ward Ward=Ward.None,Build Build=Build.Native,Hue Hue=Hue.Auto)
{
    [JsonIgnore] public Hue Tint=>Hue!=Hue.Auto?Hue:
        Arm==Arm.FireRod || Curse==Curse.Burning?Hue.Ember:
        Arm==Arm.IceRod || Curse==Curse.Frozen?Hue.Glacier:
        Hunt is Hunt.Ambush or Hunt.Blink || Curse==Curse.Displace?Hue.Dusk:
        Curse==Curse.StealCoins || Arm==Arm.Bow?Hue.Amber:
        Curse==Curse.StealMagic || Arm==Arm.Hookshot?Hue.Jade:
        Arm is Arm.Beam or Arm.ChargedStrike?Hue.Rose:Hue.Silver;

    [JsonIgnore] public uint Color=>Tint switch {
        Hue.Ember=>0xff5836,Hue.Glacier=>0x6eddff,Hue.Jade=>0x58eca2,Hue.Amber=>0xffc342,
        Hue.Dusk=>0xb088ff,Hue.Rose=>0xff77be,_=>0xd8e3f3};
    public string Describe()
    {
        var names=new List<string>{Tint.ToString()};
        if(Build!=Build.Native)names.Add(Build.ToString());
        if(Hunt!=Hunt.Native)names.Add(Hunt.ToString());
        if(Arm!=Arm.Native)names.Add(Arm switch{Arm.IceRod=>"Ice rod",Arm.FireRod=>"Fire rod",Arm.ChargedStrike=>"Charged strike",_=>Arm.ToString()});
        if(Curse!=Curse.None)names.Add(Curse switch {Curse.StealCoins=>"Coin thief",Curse.StealMagic=>"Magic thief",_=>Curse.ToString()});
        if(Ward!=Ward.None)names.Add("Only "+Ward.ToString().ToLowerInvariant());
        return string.Join(" · ",names);
    }

    // Coordinates, layout seed and habitat determine the roll. No dependency on the game's own RNG.
    internal static EncounterTraits Roll(int seed,int x,int y,int habitat,int rank,bool allowWards)
    {
        var rng=new Random(unchecked(seed*16807+x*73856093+y*19349663+habitat*101+rank*229));
        int Pick(int n)=>rng.Next(n);
        bool high=rank>=3;
        var build=(Build)Pick(high?6:5);
        var hunt=(Hunt)Pick(6);
        var arm=(Arm)(1+Pick(8));
        if(Pick(3)==0)arm=habitat switch {1=>Arm.Bow,2=>Arm.IceRod,3=>Arm.Hookshot,4=>Arm.FireRod,
           5=>Arm.Boomerang,6=>Arm.Beam,_=>arm};
        // Ambushers always break cover with a tell. The pursuit itself is their dash.
        if(hunt==Hunt.Ambush)arm=Pick(2)==0?Arm.Dash:Arm.ChargedStrike;
        var curse=arm switch {Arm.FireRod=>Curse.Burning,Arm.IceRod=>Curse.Frozen,
            _=>Pick(100)<(high?64:28)?(Curse)(1+Pick(5)):Curse.None};
        if(arm==Arm.Hookshot && curse==Curse.Displace)curse=Curse.StealCoins;
        if(!high && hunt!=Hunt.Native && Pick(3)==0 && hunt!=Hunt.Ambush)arm=Arm.Native;
        if(!high && hunt!=Hunt.Native && arm!=Arm.Native && curse!=Curse.None)build=Build.Native;
        var ward=allowWards && Pick(100)<(high?22:9)?(Ward)(1+Pick(3)):Ward.None;
        return new(hunt,arm,curse,ward,build);
    }

    internal (int hp,int speed) Stats(int hp,int speed)
    {
        if(Build is Build.Tough or Build.Juggernaut)hp=Math.Clamp(hp*2,6,250);
        speed=Build switch {Build.Speedy=>Math.Max(165,speed),Build.Slow=>60,Build.Juggernaut=>72,_=>speed};
        return (hp,speed);
    }
    internal static int Filter(Ward ward,int cls,int dmg)
    {
        if(ward==Ward.None || !Enum.IsDefined(ward))return dmg;
        bool matched=ward switch {Ward.Fire=>cls is 11 or 13,Ward.Ice=>cls is 12 or 14,Ward.Arrows=>cls is 6 or 9,_=>false};
        // Convert native stun, transformation and instant-kill codes to ordinary HP damage.
        return !matched?-1:dmg is >0 and <249?Math.Max(4,dmg):8;
    }
}
