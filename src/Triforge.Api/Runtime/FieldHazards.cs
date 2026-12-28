using System;
using System.Collections.Generic;
using Triforge.Api;
using P = Triforge.ZeldaGame.Player;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;

internal sealed partial class FieldTerrain
{
    // Use the same quadrant as the game's shallow-water behavior. Never
    // infer a hazard from palette colors, custom art or an old terrain tag.
    private readonly Dictionary<int,(int kind,int surface)> _hazards=new();
    internal static bool WetAt(int surface,int x,int y)=>
        surface>=0 && (surface>>(((x&8)>>3)+((y&8)>>2))*4&15)==9;

    private static int Contact()
    {
        if(!Active || player_on_somaria_platform==2 || link_z_coord is not (0 or 0xffff) ||
            link_cape_mode!=0 || ModWorldRegistry.Instance.Current is not {} world)return 0;
        int x=link_x_coord+8,y=link_y_coord+16;
        var field=Fields[world];
        if(!field._hazards.TryGetValue((y>>4)<<16 | (x>>4),out var cell) || !WetAt(cell.surface,x,y))return 0;
        // The same square is safe on the deck but still dangerous below it.
        foreach(var route in field._routes)if(route.Surface(-1,x,y,9)!=9)return 0;
        return cell.kind;
    }

    // One clock per player, never per tile. Paused frames do not advance it.
    internal sealed class Exposure
    {
        internal int Remaining {get;private set;}
        private int _pulse,_burn;
        private bool _curedInPool;
        internal void Clear(){Remaining=_pulse=_burn=0;_curedInPool=false;}
        internal void Heal(bool inPool){Remaining=_pulse=0;_curedInPool=inPool;}
        internal (int drain,int damage) Step(int kind,int magic,bool vulnerable)
        {
            bool wet=kind==SpectralMotion.Pool;
            if(!wet)_curedInPool=false;
            if(wet && !_curedInPool)Remaining=240;
            if(_burn>0)_burn--;
            int damage=0,drain=0;
            if(kind==SpectralMotion.Lava && vulnerable && _burn==0){damage=4;_burn=60;}
            if(Remaining>0)
            {
                if(++_pulse>=60)
                {
                    _pulse=0;
                    if(magic>0)drain=Math.Min(8,magic);
                    else if(vulnerable && damage==0)damage=2;
                }
                if(!wet && --Remaining==0)_pulse=0;
            }
            return (drain,damage);
        }
    }

    private static readonly Exposure Status=new();
    private static int _previousHealth=-1;
    private static bool _playing;
    private static readonly bool TraceExposure=Environment.GetEnvironmentVariable("TF_TRACE_HAZARDS")=="1";
    internal static bool ShowPoison=>Status.Remaining>0 && Game.World.IsPlaying;
    internal static void ClearExposure()
    {
        Status.Clear();
        _previousHealth=-1;
        P.FieldPoisoned=P.StickyGround=_playing=false;
    }
    internal static void BeforeExposure()
    {
        _playing=Game.World.IsPlaying && flag_is_link_immobilized==0;
        P.StickyGround=_playing && Contact()==SpectralMotion.Pool;
        P.FieldPoisoned=Status.Remaining>0;
    }
    internal static void AfterExposure()
    {
        if(main_module_index<7 || main_module_index==18 || Game.Link.Health<=0)
        {
            ClearExposure();
            return;
        }
        int hp=Game.Link.Health;
        bool healed=Status.Remaining>0 && (!P.FieldPoisoned || _previousHealth>=0 && hp>_previousHealth);
        _previousHealth=hp;
        if(healed)Status.Heal(P.StickyGround || Contact()==SpectralMotion.Pool);
        if(!_playing || !Game.World.IsPlaying || flag_is_link_immobilized!=0)return;
        int kind=Contact();
        bool vulnerable=link_give_damage==0 && link_disable_sprite_damage==0 &&
            countdown_for_blink==0 && link_cape_mode==0;
        var (drain,damage)=Status.Step(kind,Game.Link.Magic,vulnerable);
        if(drain>0)Game.Link.Magic-=drain;
        // Hand the hit to normal combat so mods, invulnerability, fairies and death still work.
        if(damage!=0)link_give_damage=(byte)damage;
        if(TraceExposure && (healed || drain+damage!=0 || ModHooks.Frame%30==0))
            Game.Log.Write("Hazards",$"frame {ModHooks.Frame} xy {link_x_coord+8},{link_y_coord+16} ground {kind} sticky {P.StickyGround} poison {Status.Remaining} magic {Game.Link.Magic} hp {hp} hit {damage}");
    }

    internal static void PoisonBubbles(uint[] pixels,int w,int h,int left,long frame)
    {
        int x=(short)(link_x_coord-BG2HOFS_copy2)+8+left,y=(short)(link_y_coord-BG2VOFS_copy2)+8;
        void Dot(int i,int j,uint color){if((uint)i<w && (uint)j<h && !Covered(-1,i-left,j))pixels[j*w+i]=color;}
        for(int n=0;n<3;n++)
        {
            int t=(int)((frame+16*n)%48),u=x+(n==1?-10:9)+((t/8+n)%3-1),v=y+5-t/2;
            if(t>=38 || Status.Remaining<12 && n!=1)continue;
            Dot(u,v,0xffff80de);Dot(u+1,v,0xff86286c);Dot(u,v+1,0xff9e206a);
            if(t is >7 and <29){Dot(u,v-1,0xffffe8f8);Dot(u-1,v,0xffcb3090);}
        }
    }
}
