using System;
using Triforge.Api;
using G=Triforge.ZeldaGame.Sprite;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;

internal sealed partial class MapEventRunner
{
    internal bool Vacant(int x,int y)
    {
        foreach(var l in _live)
            if(l.Visit==null && Math.Abs(l.Event.X*16-x)<20 && Math.Abs(l.Event.Y*16-y)<20)return false;
        return true;
    }
}

internal sealed partial class FieldTerrain
{
    internal static bool InPassage(int slot,int x,int y)
    {
        if(player_is_indoors!=0)return false;
        if(_here!=null)foreach(var r in _here._routes)
            if(r.Below(slot) || r.Surface(slot,x+8,y+12,255)!=255)return true;
        return false;
    }
}

internal static partial class FieldEncounters
{
    private sealed class Mind
    {
        internal readonly EncounterTraits Traits;
        internal readonly int Room=player_is_indoors!=0?dungeon_room_index:-1;
        internal CastCycle Cast;
        internal int Wait,Wind,Rush,Hidden,Flee,Flash,Blocked,Beam,Age,Blink,Strafe=1;
        internal int CoverX,CoverY,StepX,StepY,BeamX,BeamY,OldX,OldY;
        internal double AimX,AimY;
        internal bool Steer,HookHit;
        internal Shot Shot;
        internal Mind(EncounterTraits traits,int k)
        {
            Traits=traits;Wait=42+(k*29)%57;Blink=85+k*5;Strafe=(k&1)==0?-1:1;
            if(traits.Hunt==Hunt.Ambush)Hidden=42;
        }
    }
    private sealed class Shot
    {
        internal Arm Kind;
        internal double X,Y,Vx,Vy;
        internal int Age;
        internal bool Returning,Hit;
    }

    private static readonly Mind[] Minds=new Mind[16];
    private static int _alive,_freeze,_burn,_curseGuard,_pull,_pullSlot=-1,_warp,_warpSlot=-1,_lastX,_lastY;
    private static string _field;
    private static bool _active;
    private static int _ticks;
    private static readonly bool TraceTraits=Environment.GetEnvironmentVariable("TF_TRACE_VARIANTS")=="1";
    private static void Trace(string msg){if(TraceTraits)Game.Log.Write("Variants",msg);}
    private static bool Awake=>Running && submodule_index==0 &&
        Game.World.IsPlaying && !MapEventRunner.Instance.Holding && flag_is_link_immobilized==0 && link_health_current>0;
    private static bool VariantsVisible=>_active && (_alive>0 || _burn+_freeze+_warp>0);
    internal static bool Tinted(int k)=>Rank(k)>0 || (uint)k<16 && Minds[k]!=null;
    private static bool IsHidden(Mind m)=>m.Hidden>0;
    private static bool LiveMind(int k)=>(uint)k<16 && Minds[k]!=null && Sites[k] is {Dead:false} site &&
        sprite_type[k]==site.Type && sprite_state[k]==9 && sprite_pause[k]==0 && sprite_health[k]>0;
    private static bool SameLevel(int k)=>sprite_floor[k]==link_is_on_lower_level && (player_is_indoors!=0?Inside && Minds[k]?.Room==_inside:FieldTerrain.SameRoute(k,-1));
    private static int X(int k)=>G.Sprite_GetX(k);
    private static int Y(int k)=>G.Sprite_GetY(k);
    private static int LX=>link_x_coord;
    private static int LY=>link_y_coord+8;
    private static int Max(int x,int y)=>Math.Max(Math.Abs(x),Math.Abs(y));
    private static void StartMind(int k,EncounterTraits traits)
    {
        Minds[k]=new(traits,k);_alive++;
        G.FieldWeaponHit=WeaponHit;G.FieldSteers=Steering;G.FieldCloaked=Cloaked;
        if(TraceTraits)Trace($"spawn {k} {traits.Describe()}");
    }
    private static void ReleaseMind(int k)
    {
        if(Minds[k]==null)return;
        Minds[k]=null;
        if(k==_pullSlot)_pull=0;
        if(k==_warpSlot)_warp=0;
        if(--_alive==0){G.FieldSteers=null;G.FieldWeaponHit=null;G.FieldCloaked=null;}
    }
    private static bool Cloaked(int k)=>_active && LiveMind(k) && Minds[k].Hidden>7 && SameLevel(k) &&
        Max(X(k)-LX,Y(k)-LY)<=205 && Running && submodule_index==0;
    private static bool Steering(int k)=>_active && (uint)k<16 && Minds[k]?.Steer==true && LiveMind(k) &&
        sprite_F[k]==0 && sprite_hit_timer[k]==0 && Running && submodule_index==0;
    private static int WeaponHit(int k,int cls,byte original)
    {
        if((uint)k>=16 || Minds[k] is not {} m || Sites[k]?.Type!=sprite_type[k] || !Running || m.Cast!=null)return original;
        int element=cls is 6 or 9 && m.Traits.Ward==Ward.Fire && Hearth.Embers?11:cls;
        int damage=EncounterTraits.Filter(m.Traits.Ward,element,original);
        if(damage<0)m.Blocked=32;
        else if(damage>0)
        {
            m.Hidden=0;
            if(m.Traits.Hunt==Hunt.Ambush && m.Rush==0){m.Flee=35;m.Wind=0;m.CoverX=-1;}
        }
        if(TraceTraits)Trace($"weapon {k} class {cls} amount {original} resolved {damage}");
        return damage;
    }

    internal static int ThawInput(int input)=>_freeze>0 && _active && Awake && link_player_handler_state==0?
        input & ~0x1f3:input;
    internal static int Drain(int balance,int limit)=>Math.Max(0,balance-Math.Min(balance,limit));
    internal static byte AcceptDamage(int k,byte amount)
    {
        if(amount==0 || !_active || !LiveMind(k) || !Awake || !SameLevel(k))return amount;
        var m=Minds[k];var t=m.Traits;
        if(m.Hidden>0){m.Hidden=0;m.Wait=24;return 0;}
        var curse=t.Curse!=Curse.None?t.Curse:t.Arm==Arm.FireRod?Curse.Burning:t.Arm==Arm.IceRod?Curse.Frozen:Curse.None;
        if(m.Cast is {} boss && boss.Pace.Active)
        {
            amount=boss.Pace.Route.Hit(amount);
            if(boss.Pace.Step<3)curse=Curse.None;
        }
        if(t.Build is Build.Strong or Build.Juggernaut)amount=(byte)Math.Min(32,amount+Math.Max(1,amount/2));
        if(_curseGuard==0)
        {
            switch(curse)
            {
                case Curse.Burning:_burn=150;_freeze=0;break;
                case Curse.Frozen:_freeze=42;_burn=0;break;
                case Curse.StealCoins:link_rupees_goal=(ushort)Drain(link_rupees_goal,12);break;
                case Curse.StealMagic:link_magic_power=(byte)Drain(link_magic_power,16);break;
                case Curse.Displace:_warpSlot=k;_warp=26;break;
            }
            if(t.Arm==Arm.Hookshot && m.HookHit && curse!=Curse.Displace){_pullSlot=k;_pull=35;}
            if(curse!=Curse.None || t.Arm==Arm.Hookshot)_curseGuard=100;
            m.Flash=14;
        }
        m.HookHit=false;
        if(TraceTraits)Trace($"hit {k} {curse} damage {amount} coins {link_rupees_goal} magic {link_magic_power}");
        return amount;
    }

    private static void Strike(int k,int strength)
    {
        if(!LiveMind(k) || !SameLevel(k) || !Vulnerable() || link_give_damage!=0)return;
        // Send attacks through the same invulnerability, damage and cancellation path as contact.
        Minds[k].HookHit=Minds[k].Shot is {Kind:Arm.Hookshot,Hit:true};
        ModHooks.EncounterSource(k);
        Game.Link.Damage(Math.Max(1,strength>>Math.Clamp((int)link_armor,0,2)));
    }
    private static bool Vulnerable()=>link_disable_sprite_damage==0 && link_auxiliary_state==0 &&
        countdown_for_blink==0 && link_cape_mode==0 && link_health_current>0;
    private static bool FreePlayer()=>link_player_handler_state==0 && link_auxiliary_state==0 && link_position_mode==0 &&
        link_picking_throw_state==0 && link_is_in_deep_water==0 && link_is_running==0 && link_disable_sprite_damage==0 &&
        link_cape_mode==0 && !FieldTerrain.InPassage(-1,LX,LY);

    private static bool Clear(int x,int y)
    {
        if(player_is_indoors!=0)return Inside && DungeonFeet(x,y);
        if(ModWorldRegistry.Instance.Current==null || FieldTerrain.BlocksFeet(x,y))return false;
        // Native walkable grass and dirt include four non-zero attribute codes.
        bool Open(int px,int py)=>Game.World.Tiles.BehaviorAt(px,py) is TileBehavior.Floor or TileBehavior.ThickGrass or TileBehavior.ShallowWater or (TileBehavior)0x40 or (TileBehavior)0x48 or (TileBehavior)0x4a or (TileBehavior)0x4b;
        return Open(x+3,y+9) && Open(x+12,y+9) && Open(x+3,y+15) && Open(x+12,y+15);
    }
    private static bool TracePath(int x,int y,int endX,int endY,bool feet)
    {
        int dx=endX-x,dy=endY-y,steps=Math.Max(1,(Max(dx,dy)+3)/4);
        for(int i=1;i<=steps;i++)
        {
            int nx=x+dx*i/steps,ny=y+dy*i/steps;
            if(feet?!Clear(nx,ny):Inside?!RoomShot(nx,ny):Game.World.Tiles.BehaviorAt(nx,ny)==TileBehavior.Solid)return false;
        }
        return true;
    }
    private static bool Landing(int k,int x,int y)
    {
        if(!Clear(x,y) || !(Inside?MapEventRunner.Instance.Vacant(x-_ox,y-_oy):MapEventRunner.Instance.Vacant(x,y)) || FieldTerrain.InPassage(k,x,y))return false;
        for(int j=0;j<16;j++)if(j!=k && sprite_state[j]>=8 && Max(X(j)-x,Y(j)-y)<23)return false;
        return k<0 || Max(x-LX,y-LY)>40;
    }
    private static bool Shift(int k,bool player)
    {
        if(player && !FreePlayer())return false;
        int fromX=player?LX:X(k),fromY=player?LY:Y(k);
        if(FieldTerrain.InPassage(k,fromX,fromY))return false;
        for(int j=0;j<12;j++)
        {
            double a=(j*5+k+_ticks/10)*Math.PI/6;
            int x=(player?fromX:LX)+(int)Math.Round(Math.Cos(a)*(player?48:64));
            int y=(player?fromY:LY)+(int)Math.Round(Math.Sin(a)*(player?48:64));
            if(Max(x-fromX,y-fromY)<28 || y<8 || !Landing(player?-1:k,x,y) || !TracePath(fromX,fromY,x,y,true))continue;
            if(player){Game.Link.X=x;Game.Link.Y=y-8;countdown_for_blink=Math.Max(countdown_for_blink,(byte)24);}
            else{G.Sprite_SetX(k,x);G.Sprite_SetY(k,y);Minds[k].Wait=32;}
            Minds[k].Flash=17;Minds[k].OldX=fromX;Minds[k].OldY=fromY;
            if(TraceTraits)Trace($"shift {(player?"player":"foe")} {fromX},{fromY} to {x},{y}");
            return true;
        }
        return false;
    }
    private static void Status()
    {
        if(_curseGuard>0)_curseGuard--;
        if(_freeze>0)_freeze--;
        if(_burn>0)
        {
            if(link_is_in_deep_water!=0 || Game.World.Tiles.BehaviorAt(LX+8,LY+8)==TileBehavior.ShallowWater)_burn=0;
            else if(--_burn%60==0 && Vulnerable() && link_give_damage==0)
            {ModHooks.EncounterSource(-1);Game.Link.Damage(2);}
        }
        if(_warp>0 && --_warp==0 && LiveMind(_warpSlot) && SameLevel(_warpSlot))Shift(_warpSlot,true);
        if(_pull>0 && --_pull<16 && LiveMind(_pullSlot) && SameLevel(_pullSlot) && FreePlayer())
        {
            for(int i=0;i<2;i++)
            {
                int dx=X(_pullSlot)-LX,dy=Y(_pullSlot)-LY,x=LX+Math.Sign(dx),y=LY+Math.Sign(dy);
                if(Max(dx,dy)<18 || !Landing(-1,x,y)){_pull=0;break;}
                Game.Link.X=x;Game.Link.Y=y-8;
            }
        }
    }
    internal static void ClearCombat()
    {
        _freeze=_burn=_curseGuard=_pull=_warp=0;_active=false;_field=null;
        for(int k=0;k<16;k++)if(Minds[k] is {} m){m.Shot=null;m.Steer=false;m.Beam=m.Wind=m.Rush=0;CancelCast(m);}
    }

    internal static void StepVariants(string map)
    {
        if(HasDungeons || _inside>=0)CheckDungeon();
        if(_alive==0 && _burn+_freeze+_curseGuard+_pull+_warp==0){_active=false;_field=null;return;}
        if((player_is_indoors!=0 && !Inside) || main_module_index is 0 or 1 || link_health_current==0 ||
            map!=null && (_field!=null && _field!=map || !(Inside?map.StartsWith("room:"):map.StartsWith("map:")))){ClearCombat();return;}
        _active=map!=null && Awake;
        if(!_active)return;
        int mx=_field==null?0:LX-_lastX,my=_field==null?0:LY-_lastY;
        _field=map;_ticks++;Status();
        if(Max(mx,my)>5)mx=my=0;
        for(int k=0;k<16;k++)
        {
            if(Minds[k] is not {} m)continue;
            m.Steer=false;
            if(!LiveMind(k) || !SameLevel(k) || FieldTerrain.InPassage(k,X(k),Y(k)) ||
                Max(X(k)-LX,Y(k)-LY)>213 || link_cape_mode!=0)
            {m.Shot=null;m.Wind=m.Rush=m.Beam=0;CancelCast(m);continue;}
            if(m.Cast!=null)CastTick(k,m);else Tick(k,m,mx,my);
        }
        _lastX=LX;_lastY=LY;
    }
}
