using System;
using System.Collections.Generic;
using Triforge.Api;
using Triforge.Snes;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;

/// <summary>One field event, one live enemy at a time. Seconds==0 means one life per visit.</summary>
public sealed record FieldEncounter(int Rank=0,int Chance=100,int Seconds=0,int[] Pool=null,string Habitat=null,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string BossName=null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public EncounterTraits Traits {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int DefeatSwitch {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Escort {get;init;}
}

internal sealed partial class MapEventRunner
{
    // Keep encounter rolls separate from both procedural map seeds and the game's RNG.
    internal sealed class EncounterVisit
    {
        internal readonly FieldEncounter Rule;
        internal readonly int Primary;
        internal readonly bool Routine;
        internal int Type,Wait;
        internal bool Dead,Spent,HasSpawned;
        internal readonly string Title;
        internal int MaxHealth,RewardTier;
        internal EncounterVisit(FieldEncounter rule,int primary,ScriptEvent site=null)
        {
            Rule=rule;Primary=primary;Routine=SettlementSpace.Routine(site);
            if(rule.Rank==4)Title=Minibosses.Title(rule,site,primary);
            Roll(Random.Shared);
        }
        internal void Roll(Random random)
        {
            Dead=false;
            Spent=random.Next(100)>=Math.Clamp(Rule.Chance,0,100);
            Wait=Spent && Rule.Seconds>0?Math.Clamp(Rule.Seconds,1,600)*60:0;
            Type=Primary;
            if(Rule.Pool is {Length:>0} choices && Array.IndexOf(choices,Primary)>=0)
            {
                int candidate=choices[random.Next(choices.Length)];
                if(candidate is >=0 and <=0xf2)Type=candidate;
            }
        }
        internal void Defeat()
        {
            if(Dead)return;
            Dead=Spent=true;
            Wait=Rule.Seconds>0?Math.Clamp(Rule.Seconds,1,600)*60:0;
        }
        internal bool Ready(Random random)
        {
            if(Spent && Wait>0 && --Wait==0)Roll(random);
            return !Spent;
        }
    }

    private void EncounterFrame(Live l)
    {
        var visit=l.Visit;
        if(!Game.World.IsPlaying || _blocking!=null || Game.Memory.submodule_index!=0)return;
        if(BorderEncounter(l))return;
        if(l.Sprite is {Exists:true} s)
        {
            if(s.State is >= SpriteState.Falling and <= SpriteState.Burning)visit.Defeat();
            // A dying, stunned, carried or transforming actor still owns the site.
            return;
        }
        l.Sprite=null;
        // Old generated fields and lots built over an earlier patrol keep
        // their authored events. Suppress only ordinary population markers.
        if(visit.Routine && FieldTerrain.Town(Game.World.ModWorld)?.Quiet(l.Event.X,l.Event.Y)==true)return;
        if(!visit.Ready(Random.Shared))return;
        var (ox,oy)=Origin(l.Event.Map);
        int x=ox+l.Event.X*16,y=oy+l.Event.Y*16;
        bool seen=HomeInView(x,y,true);
        bool first=seen && !l.HomeSeen;
        l.HomeSeen=seen;
        if(!seen || !first && ((Game.Memory.frame_counter+l.Event.Id)&15)!=0)return;
        int safe=visit.HasSpawned && visit.Rule.Seconds>0?100:72;
        if(Math.Max(Math.Abs(Game.Link.X-x),Math.Abs(Game.Link.Y+8-y))<safe ||
            FieldTerrain.BlocksFeet(x,y) || !FieldEncounters.RoomAt(x,y))return;
        try
        {
            l.Sprite=Game.Sprites[(SpriteId)visit.Type].SpawnAt(x,y,
                actor=>FieldEncounters.Prepare(actor,visit),register:false);
        }
        catch(Exception ex)
        {
            visit.Spent=true;
            Game.Log.Write("Encounters",$"Skipped {l.Event.Name}: {ex.Message}");
        }
    }
}

internal static partial class FieldEncounters
{
    private static readonly MapEventRunner.EncounterVisit[] Sites=new MapEventRunner.EncounterVisit[16];
    private static readonly Dictionary<(Ppu.AreaBank,int),Ppu.AreaBank> Tints=new();
    private static int _glowCount;
    internal static bool Glowing=>((_glowCount>0 && player_is_indoors==0 && main_module_index==9) || VariantsVisible && Running) && Game.World.IsPlaying;
    internal static int Rank(int k)=>(uint)k<16?Math.Clamp(Sites[k]?.Rule.Rank??0,0,4):0;
    internal static void Defeated(int k)
    {
        if((uint)k>=16 || Sites[k] is not {} visit || visit.Dead)return;
        if(visit.Rule.Rank==4 && player_is_indoors==0 && sprite_type[k]==visit.Type)
        {
            Reward(k,visit);
            RecordVictory(visit.Rule,MapEventRunner.Instance.SetSwitch);
        }
        if(player_is_indoors==0 && sprite_type[k]==visit.Type && !visit.Rule.Escort)
            Hearth.Monster(visit.Type,visit.Rule.Rank,sprite_x_lo[k]|sprite_x_hi[k]<<8,sprite_y_lo[k]|sprite_y_hi[k]<<8);
        visit.Defeat();
    }
    // Called only from the confirmed kill callback for the original actor.
    // Walking off screen, transforming it or beating a retainer never counts.
    internal static void RecordVictory(FieldEncounter rule,Action<int,bool> mark)
    {
        if(rule is {Rank:4,DefeatSwitch:>0,Escort:false})mark(rule.DefeatSwitch,true);
    }
    internal static void Forget(int k)
    {
        if((uint)k>=16 || Sites[k]==null)return;
        if(Rank(k)>=3)_glowCount--;
        if((Rank(k)>=2 || Minds[k]!=null) && ModHost.Enemies.SpriteSlotSpeeds is {} speeds)speeds[k]=0;
        ReleaseMind(k);
        Sites[k]=null;
    }

    internal static bool Owns(Sprite s,MapEventRunner.EncounterVisit visit) =>
        (uint)s.Slot<Sites.Length && Sites[s.Slot]==visit;

    internal static bool RoomAt(int x,int y)
    {
        int free=0,count=0;
        for(int k=0;k<16;k++)
        {
            if(sprite_state[k]==0){free++;continue;}
            if(Sites[k]!=null)count++;
            int dx=(sprite_x_lo[k]|sprite_x_hi[k]<<8)-x,dy=(sprite_y_lo[k]|sprite_y_hi[k]<<8)-y;
            if(Math.Abs(dx)<24 && Math.Abs(dy)<24)return false;
        }
        return free>=5 && count<8;
    }

    internal static (int hp,int speed) Numbers(int rank,int hp)=>rank switch{
        1=>(Math.Clamp(hp*2,4,250),0),2=>(hp,155),3=>(Math.Clamp(hp*2,6,250),145),
        4=>(Math.Clamp(hp*4,16,250),135),_=>(hp,0)};

    internal static void Prepare(Sprite actor,MapEventRunner.EncounterVisit visit,CampaignDifficulty difficulty=default)
    {
        int k=actor.Slot;
        if((uint)k>=16)return;
        Forget(k);Sites[k]=visit;
        visit.HasSpawned=true;
        int rank=Rank(k);
        var (hp,speed)=Numbers(rank,sprite_health[k]);
        if(visit.Rule.Traits is {} traits)
        {
            (hp,speed)=traits.Stats(hp,speed);
            StartMind(k,traits);
        }
        hp=difficulty.Health(sprite_health[k],hp);
        visit.MaxHealth=hp;
        sprite_health[k]=(byte)hp;
        // Damage class IDs aren't ordered. Promote contact damage only to
        // a modestly stronger row, preserving custom armour balance.
        if((rank>=3 || visit.Rule.Traits?.Build is Build.Strong or Build.Juggernaut) && actor.ContactDamage is >=0 and <10)
        {
            int group=actor.ContactDamage;
            int Damage(int row,int mail)=>Triforge.ZeldaGame.Sprite.PlayerDamage(row,mail);
            int baseline=Damage(group,0),best=group;
            for(int row=0;row<10 && baseline>0;row++)
            {
                int dmg=Damage(row,0);
                if(dmg<=baseline || dmg>Math.Min(16,2*baseline) ||
                    best!=group && dmg>=Damage(best,0) || Damage(row,1)<Damage(group,1) || Damage(row,2)<Damage(group,2))continue;
                best=row;
            }
            actor.ContactDamage=best;
        }
        if(rank==4)visit.RewardTier=Minibosses.Tier(hp,actor.ContactDamage);
        if(speed>0)
        {
            ModHost.Enemies.SpriteSlotSpeeds??=new byte[16];
            ModHost.Enemies.SpriteSlotSpeeds[k]=(byte)speed;
        }
        if(rank>=3)_glowCount++;
        if(Tinted(k))OwnGraphics.Give((SpriteId)visit.Type);
        if(Environment.GetEnvironmentVariable("TF_TRACE_ENCOUNTERS")=="1")
            Game.Log.Write("Encounters",$"slot {k} type {visit.Type} rank {rank} hp {hp} speed {speed} contact {actor.ContactDamage} at {actor.X},{actor.Y} {visit.Title} tier {visit.RewardTier}");
    }

    // Preserve the original bank's drawings and value contrast. Each rank has
    // its own palette, never a rewrite of that species' shared graphics.
    internal static Ppu.AreaBank Colours(int k,Ppu.AreaBank source)
    {
        int rank=Rank(k);
        if(Minds[k] is {} mind)rank=IsHidden(mind)?20:5+(int)mind.Traits.Tint;
        var cast=Minds[k]?.Cast;
        if(cast?.Style is {} style)rank=style.Palette(cast.Champion,cast.Phase);
        if(rank==0)return source;
        if(Tints.TryGetValue((source,rank),out var found))return found;
        var bank=new Ppu.AreaBank{LowChars=source.LowChars,ObjChars=source.ObjChars,BgChars=source.BgChars,
            Colors=(ushort[])source.Colors.Clone()};
        for(int i=128;i<256;i++)bank.Colors[i]=cast?.Style is {} theme?
            theme.Dye(source.Colors[i],cast.Champion,Math.Max(0,cast.Phase)):ShadePixel(source.Colors[i],rank,Minds[k]?.Traits);
        bank.MakeRows();Tints[(source,rank)]=bank;
        return bank;
    }

    internal static ushort ShadePixel(ushort c,int rank,EncounterTraits traits)
    {
        int r=c&31,g=c>>5&31,b=c>>10&31;
        int v=Math.Max(r,Math.Max(g,b)),low=Math.Min(r,Math.Min(g,b)),mid=(r+2*g+b)/4;
        if(v<5 || low>=27)return c;
        (int rr,int gg,int bb)=rank switch {
            1=>(v,mid*3/4,low/2),2=>(low/2,mid,v),3=>(mid+4,low/2,v+4),
            _=>(v+5,mid/2+low/3,Math.Max(low,mid-6))};
        if(rank>5 && traits!=null)
        {
            uint tint=traits.Color;
            int Shade(int channel)=>rank==20?Math.Max(2,mid/4+channel/64):
                Math.Min(31,(mid+v)*channel/470+Math.Max(0,mid-16)*2/3);
            rr=Shade((int)(tint>>16));gg=Shade((int)(tint>>8&255));bb=Shade((int)(tint&255));
        }
        int Scale(int a,int original)=>Math.Clamp((a*4+original)/5,0,31);
        return (ushort)(Scale(rr,r)|Scale(gg,g)<<5|Scale(bb,b)<<10);
    }

    // Draw the soft corona between the scene and the HUD. Leave the sprite's
    // centre clear so that its own animation and hit flashes remain readable.
    internal static void Glow(uint[] pixels,int width,int height,int left,long frame)
    {
        for(int k=0;k<16;k++)
        {
            int rank=Rank(k);
            if(rank<3 || Minds[k] is {} ninja && IsHidden(ninja) || sprite_state[k]!=9 || sprite_pause[k]!=0 || Sites[k].Dead)continue;
            int cx=(short)((sprite_x_lo[k]|sprite_x_hi[k]<<8)-BG2HOFS_copy2)+8+left;
            int cy=(short)((sprite_y_lo[k]|sprite_y_hi[k]<<8)-BG2VOFS_copy2)+7-(sbyte)sprite_z[k];
            bool boss=rank==4;
            double t=frame*.065+k;
            int reach=boss?24:18;
            for(int dy=-reach;dy<=reach;dy++)for(int dx=-reach;dx<=reach;dx++)
            {
                int x=cx+dx,y=cy+dy;
                if((uint)x>=width || (uint)y>=height)continue;
                double d=Math.Sqrt(dx*dx+dy*dy);
                if(d<6 || d>reach)continue;
                double edge=(boss?15:11)+Math.Sin(t)*1.5;
                double a=Math.Max(0,1-Math.Abs(d-edge)/(boss?9:6));
                int strength=(int)(a*a*(boss?96:65));
                if(d>edge-1 && d<edge+.35 && Math.Cos(3*Math.Atan2(dy,dx)+t)>.05)strength+=75;
                if(strength<2)continue;
                pixels[y*width+x]=(uint)(strength<<24)|(boss?0xffae35u:0xc37bffu);
            }
            for(int j=0;j<(boss?7:4);j++)
            {
                double angle=t*.47+j*2.4;
                int x=cx+(int)(Math.Cos(angle)*(reach-5)),y=cy+(int)(Math.Sin(angle)*(reach-6))-3;
                if((uint)x>=width || (uint)y>=height)continue;
                pixels[y*width+x]=boss?0xecfff09eu:0xe8f8d6ffu;
            }
        }
    }
}
