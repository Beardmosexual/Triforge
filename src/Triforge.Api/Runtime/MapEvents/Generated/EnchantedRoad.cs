using System;
using Triforge.Api;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;

// Serialized as the same one-based family number as Give enchanted gear.
internal static class EnchantedRoad
{
    internal const int Ice=1+(int)RelicKind.IceArrow, Sun=1+(int)RelicKind.LightArrow,
        Earth=1+(int)RelicKind.EarthRod, Wind=1+(int)RelicKind.WindRod,
        Fire=1+(int)RelicKind.EmberRod;
    internal static bool Span(int family)=>family is Ice or Earth;
    internal static bool Valid(int family)=>family is Ice or Sun or Earth or Wind or Fire;
    internal static string Name(int family)=>RelicShape.All[family-1].Name;
    internal static string Hint(int family)=>family switch
    {
        Ice=>"Freeze the blue ford", Earth=>"Raise a stone bridge",
        Sun=>"Light both sun seals", Wind=>"Spin both wind wheels",
        _=>"Burn the thorns"
    };
}

internal sealed partial class MapEventRunner
{
    private sealed class Focus(Lane lane,int x,int y,int distance)
    {
        internal readonly Lane Lane=lane;
        internal readonly int X=x,Y=y,Distance=distance,Flight=Math.Max(2,(distance+3)/4);
        internal int Age;
    }
    private Focus _focus;

    // Called by the item registry before charging MP, and again by the
    // accepted item's Use. Holding the item or tapping A cannot solve a gate.
    internal bool RoadFocus(int family,bool fire)
    {
        if(_focus!=null || !EnchantedRoad.Valid(family) || FacingRoad(72) is not {} lane ||
            lane.T.Family!=family || lane.Lit || lane.Other is not {} other || !Unsealed(lane) ||
            !Unsealed(other) || !Relics.OwnsFamily(family))return false;
        int x=link_x_coord+8,y=link_y_coord+16;
        int distance=Math.Max(1,lane.Along(x,y)-16*lane.T.Gap-8);
        // Do not allow a distant shot to bypass any solid intervening tile.
        for(int d=1;d<distance;d+=4)
            if(Game.World.Tiles.BehaviorAt(x+lane.T.DX*d,y+lane.T.DY*d) is null or TileBehavior.Solid)
                return false;
        if(!fire)return true;
        _focus=new(lane,x,y,distance);
        Game.Sound.PlayEffect(family switch {
            EnchantedRoad.Ice or EnchantedRoad.Sun=>SoundEffect.ArrowShoot,
            EnchantedRoad.Fire=>SoundEffect.FireRod,
            EnchantedRoad.Earth=>SoundEffect.HammerPound,_=>SoundEffect.CaneMagic});
        if(Trace)Game.Log.Write("Events",$"Road cast {_map} {lane.E.X},{lane.E.Y} {EnchantedRoad.Name(family)}");
        return true;
    }

    private void DrawFocus()
    {
        if(_focus is not {} f || f.Age>=f.Flight)return;
        int d=f.Distance*f.Age/f.Flight;
        var t=f.Lane.T;
        EnchantedRoadArt.Shot(t,f.X+t.DX*d,f.Y+t.DY*d);
    }

    private void AdvanceFocus()
    {
        if(_focus is not {} f || _blocking!=null || submodule_index!=0)return;
        var lane=f.Lane;
        int family=lane.T.Family;
        if(++f.Age<f.Flight)return;
        if(lane.Other is not {} other || !Unsealed(lane) || !Unsealed(other) || !Relics.OwnsFamily(family))
        {_focus=null;return;}
        if(f.Age==f.Flight)Game.Sound.PlayEffect(family==EnchantedRoad.Ice?SoundEffect.IceRod:SoundEffect.Chime);
        if(f.Age-f.Flight<18)return;
        _focus=null;
        if(family is EnchantedRoad.Sun or EnchantedRoad.Wind)
        {
            lane.Lit=true;
            SetSelfSwitch(_map,lane.E.Id,1,true);
            if(Trace)Game.Log.Write("Events",$"Road charged {_map} {lane.E.X},{lane.E.Y} {EnchantedRoad.Name(family)}");
            if(!other.Lit)return;
        }
        OpenRoad(lane);OpenRoad(other);
        _lastCellX=_lastCellY=-1;
        Game.Sound.PlayEffect(SoundEffect.Secret);
        if(Trace)Game.Log.Write("Events",$"Road solved {_map} {lane.E.X},{lane.E.Y} {EnchantedRoad.Name(family)}");
    }
}
