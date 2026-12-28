using System;
using Triforge.Api;
using static Triforge.ZeldaGame.Ram;
using G=Triforge.ZeldaGame.Sprite;

namespace Triforge.Modding;
internal static partial class Hearth
{
    internal static bool Embers=>Trek && Pack.Ember>0;
    internal static bool Sharp=>Trek && Pack.Wards[5]>0;
}

internal static partial class FieldEncounters
{
    internal static bool Ailment=>_burn>0 || _freeze>0;
    internal static void Cure(){_burn=_freeze=0;}
    private static bool LocalThreat(int k)=>Sites[k] is {Dead:false} s && s.Type==sprite_type[k] &&
        sprite_state[k]==9 && sprite_health[k]>0 && sprite_pause[k]==0;
    internal static bool TrailBoss()
    {
        for(int k=0;k<16;k++)
            if(LocalThreat(k) && (Rank(k)==4 || Minds[k]?.Cast!=null) &&
               Math.Abs(X(k)-LX)<200 && Math.Abs(Y(k)-LY)<180)return true;
        return false;
    }
    internal static byte TrailHit(int k,int cls,byte damage)
    {
        if((uint)k>=16 || !LocalThreat(k) || Rank(k)>=4 || Minds[k]?.Cast!=null)return damage;
        if(cls is 6 or 9 && Hearth.Embers)return (byte)Math.Min(239,damage+3);
        if(cls is >=1 and <=5 && Hearth.Sharp)return (byte)Math.Min(239,damage+2);
        return damage;
    }
    internal static bool NearFire(int x,int y,int distance)
    {
        for(int i=0;i<16;i++)
            if(LocalThreat(i) && Math.Abs(X(i)-x)<=distance && Math.Abs(Y(i)-y)<=distance)return true;
        return false;
    }
    internal static bool CheckFire(int x,int y,bool armed)
    {
        if((ModHooks.Frame&7)!=0)return false;
        bool night=SceneryAudio.SceneHour is <6 or >=18;
        if(!armed && !night)return false;
        for(int k=0;k<16;k++)
        {
            if(!LocalThreat(k) || Rank(k)>=4 || Sites[k].Rule.Escort || Minds[k]?.Cast!=null ||
               !SameLevel(k) || sprite_z[k]!=0 || sprite_hit_timer[k]!=0)continue;
            int u=X(k),v=Y(k),dist=Math.Max(Math.Abs(x-u),Math.Abs(y-v));
            if(dist>105 || !TracePath(u,v,x,y,true))continue;
            if(dist<21 && armed)
            {
                G.Sprite_ZeroVelocity_XY(k);
                sprite_state[k]=11;sprite_delay_main[k]=64;sprite_stunned[k]=100;
                Game.Sound.PlayEffect(SoundEffect.Secret);
                return true;
            }
            // A slight draw on unobstructed ground only. Native pursuit,
            // attacks and retreat continue and no new enemies are spawned.
            if(night && dist>18 && Math.Abs(u-LX)+Math.Abs(v-LY)>42 && (ModHooks.Frame&31)==0)
            {
                int a=u+Math.Sign(x-u),b=v+Math.Sign(y-v);
                if(Clear(a,b)){G.Sprite_SetX(k,a);G.Sprite_SetY(k,b);}
            }
        }
        return false;
    }
}
