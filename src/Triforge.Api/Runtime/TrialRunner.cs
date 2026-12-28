using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;

internal sealed partial class MapEventRunner
{
    private sealed class TrialVisit
    {
        internal ScriptEvent Marker;
        internal DungeonTrial Plan=>Marker.Trial;
        internal int Ox,Oy,Tick,Grace,Progress,Last=-1,Wave,Delay=35,Failures,Attack,Ice,ArmedFrames,Shot;
        internal bool Locked,Done,Sent;
        internal CampaignDifficulty Difficulty;
        internal Buttons Slide;
        internal readonly List<(EncounterVisit Visit,Sprite Actor)> Foes=new();
        internal string Hint;
        internal ModImage Banner;
        internal int Hp=-1,VolleyX,VolleyY;
        internal ModImage Bar;
        internal int X=>Game.Link.X+8-Ox;
        internal int Y=>Game.Link.Y+16-Oy;
        internal void Show(string text)
        {
            if(Hint!=text){Hint=text;Banner=ModImage.Text(text,0xff9de5ff,true);}
            Game.Graphics.DrawHud(Banner,0,Math.Max(1,(256-Banner.FrameWidth)/2),49);
        }
    }
    private TrialVisit _trial;
    private const Buttons MoveKeys=Buttons.Left|Buttons.Right|Buttons.Up|Buttons.Down;
    private bool PlayingTrial => _trial!=null && main_module_index==7 && submodule_index==0 && Game.World.IsPlaying &&
        _blocking==null && _map==_trial.Marker.Map && Game.Link.IsAlive;
    private void LeaveTrial()
    {
        if(_trial==null)return;
        foreach(var f in _trial.Foes)if(f.Actor.Exists && f.Actor.GameType==(SpriteId)f.Visit.Type)f.Actor.Remove();
        _trial=null;
    }
    private void BeginTrial(ScriptEvent e)
    {
        if(_trial!=null)return;
        var (x,y)=Origin(e.Map);
        _trial=new TrialVisit{Marker=e,Ox=x,Oy=y,Done=SelfSwitch(e.Map,e.Id,1)};
        // Freeze the group size for this visit. Bosses, champions and puzzle
        // rewards always follow the existing trial plan.
        if (e.Trial.Kind == TrialKind.Waves && RoomBook.IsMade(dungeon_room_index))
            _trial.Difficulty = RoomBook.Difficulty();
        if(_trial.Done)_trial.Progress=4;
    }
    private Buttons TrialInput(Buttons held)
    {
        if(!PlayingTrial)return held;
        var t=_trial;int x=t.X>>4,y=t.Y>>4;
        if(t.Locked)
        {
            if(x<=5)held&=~Buttons.Left;
            if(x>=26)held&=~Buttons.Right;
            if(y<=5)held&=~Buttons.Up;
            if(y>=26)held&=~Buttons.Down;
        }
        if(t.Plan.Kind is not (TrialKind.Ice or TrialKind.Water) || !DungeonTrial.Pool(x,y))
        {t.Ice=0;t.Slide=0;return held;}
        if(t.Plan.Kind==TrialKind.Water)return (t.Tick&1)==0?held&~MoveKeys:held;
        if(t.Ice<=0){t.Slide=held&MoveKeys;t.Ice=t.Slide==0?0:16;}
        else t.Ice--;
        return (held&~MoveKeys)|t.Slide;
    }
    private static bool TraceTrials=>Environment.GetEnvironmentVariable("TF_TRACE_TRIALS")=="1";
    private static void TraceTrial(TrialVisit t,string note)
    {
        if(TraceTrials)Game.Log.Write("Trial",$"{t.Marker.Map} {t.Plan.Kind} frame {t.Tick} at {t.X},{t.Y} {note}");
    }
    private void TrialFrame()
    {
        if(_trial is not {} t || main_module_index!=7 || submodule_index!=0)return;
        var plan=t.Plan;int px=t.X,py=t.Y,x=px>>4,y=py>>4;
        if(PlayingTrial)
        {
            t.Tick++;
            // Native directional torch mask, local to this room, without granting inventory.
            if(plan.Kind==TrialKind.Dark && dung_want_lights_out!=0 && hdr_dungeon_dark_with_lantern==0 &&
                dung_num_lit_torches==0 && dung_hdr_bg2_properties!=2)
            {
                hdr_dungeon_dark_with_lantern=1;
                TS_copy=1;
            }
            if(t.Tick==1 || t.Tick%120==0)TraceTrial(t,$"hp {Game.Link.Health} locked {t.Locked} wave {t.Wave}");
            if(t.Grace>0)t.Grace--;
            if(t.Attack>0)t.Attack--;
            bool grounded=Game.Link.Z is 0 or 255;
            if(!t.Done && plan.Seals)
            {
                // A custom transfer or an edited save can bypass the mandatory
                // crossing. Never lock the player in before they have the tool.
                if(ClosedArenaSeal && plan.Seal is {} tool && !Game.Items[tool].Has)
                {
                    t.Locked=false;
                    t.Show("Return with the "+tool);
                    return;
                }
                // Allow the native door animation and arrival walk to finish before sealing.
                if(!t.Locked && x is >=5 and <=26 && y is >=5 and <=26)
                {t.Locked=true;TraceTrial(t,"sealed");}
                if(t.Locked)
                {
                    // Stop recoil and dash movement too, not just normal walking.
                    Game.Link.X=t.Ox+Math.Clamp(px,82,429)-8;
                    Game.Link.Y=t.Oy+Math.Clamp(py,82,429)-16;
                    if(plan.Combat)Arena(t);
                    else
                    {
                        int rune=plan.RuneAt(x,y);
                        if(rune>=0 && t.Last!=rune && grounded)
                        {
                            t.Progress=DungeonTrial.NextRune(t.Progress,rune);
                            Game.Sound.PlayEffect(SoundEffect.Blip);
                            if(t.Progress==4)CompleteTrial(t);
                        }
                        t.Last=grounded?rune:-1;
                        if(!t.Done)
                        {
                            var next=plan.Rune(t.Progress);
                            t.Show($"Rune {t.Progress+1}/4  {(next.Y<16?"north":"south")}{(next.X<16?"west":"east")}");
                        }
                    }
                }
            }
            if(grounded && plan.DamageAt(t.Tick,px,py))TrialHit(t);
            if(grounded && !t.Sent && plan.Kind==TrialKind.Drop && DungeonTrial.Chute(x,y) &&
                plan.Below>=0 && RoomBook.IsMade(plan.Below) && RoomBook.FloorOf(plan.Below)==RoomBook.FloorOf(dungeon_room_index)-1)
            {
                t.Sent=true;TraceTrial(t,$"drop to {plan.Below:X}");
                RunCommands([new EventCommand("transfer",null,2,plan.Below,15,16,2,1)]);
            }
            if(plan.Kind==TrialKind.Drop && Math.Abs(px-256)<128 && Math.Abs(py-256)<128)t.Show("Chasm  -  floor below");
        }
        void Draw(ModImage picture,int u,int v,bool front)
        {
            if(front)Game.Graphics.DrawWorldInFront(picture,0,t.Ox+u,t.Oy+v);
            else Game.Graphics.DrawGameShadow(picture,t.Ox+u,t.Oy+v,2);
        }
        TrialArt.Draw(plan,t.Tick,t.Progress,t.Locked,plan.Kind==TrialKind.Prisoner && SelfSwitch(_map,t.Marker.Id,0),Draw);
    }
    private static void TrialHit(TrialVisit t)
    {
        if(t.Grace>0 || countdown_for_blink!=0 || link_disable_sprite_damage!=0 || link_cape_mode!=0 || link_give_damage!=0)return;
        Game.Link.Damage(4);t.Grace=72;TraceTrial(t,"hit");
    }
    private void CompleteTrial(TrialVisit t)
    {
        t.Done=true;t.Locked=false;
        if(t.Plan.Kind==TrialKind.Boss)
        {
            // Preserve any in-room openings that have not been flushed on a door transition yet.
            dung_savegame_state_bits|=0x8000;
            Set_save_dung_info(dungeon_room_index,(ushort)(Get_save_dung_info(dungeon_room_index)|0x800));
        }
        SetSelfSwitch(t.Marker.Map,t.Marker.Id,1,true);
        TraceTrial(t,"clear");
        Game.Sound.PlayEffect(SoundEffect.Blip);
        if(t.Marker.Pages[0].Commands.Count>0)RunCommands(t.Marker.Pages[0].Commands);
    }
    private void Arena(TrialVisit t)
    {
        var p=t.Plan;
        bool leader=p.Leader(t.Wave);
        if(t.Delay>0){t.Delay--;t.Show(leader?p.Title??"Guardian":$"Round {t.Wave+1} / {p.Waves}");return;}
        for(int i=t.Foes.Count-1;i>=0;i--)
        {
            var (visit,a)=t.Foes[i];
            if(a.Exists && a.State is >=SpriteState.Falling and <=SpriteState.Burning)visit.Defeat();
            // A sword hit can knock a guard through the sealed doorway, past
            // both the player's movement limit and sword reach. Keep the
            // guard's feet within tiles 6 to 25, leaving boss movement alone.
            if (p.Kind == TrialKind.Waves && a.IsActive && !visit.Dead && FieldEncounters.Owns(a,visit))
            {
                int x = Math.Clamp(a.X - t.Ox, 88, 407);
                int y = Math.Clamp(a.Y - t.Oy, 80, 399);
                if (a.X != t.Ox + x) a.X = t.Ox + x;
                if (a.Y != t.Oy + y) a.Y = t.Oy + y;
            }
            if(!a.Exists && !visit.Dead){t.Foes.RemoveAt(i);t.Failures+=2;} // the engine culled this actor, retry
        }
        // Keep a wandering guard within reach in a scrolling room. Never pull a visible enemy.
        if(t.Tick%90==0)
        foreach(var f in t.Foes)
        {
            var a=f.Actor;
            if(!a.IsActive || f.Visit.Dead || Math.Abs(a.X-Game.Link.X)<184 && Math.Abs(a.Y-Game.Link.Y)<168)continue;
            int u=t.Ox+Math.Clamp(t.X+(t.X<256?80:-80),152,344);
            int v=t.Oy+Math.Clamp(t.Y+(t.Y<256?64:-64),152,344);
            if(!FieldEncounters.RoomAt(u,v))continue;
            a.X=u;a.Y=v;
        }
        if(t.Foes.Count<t.Difficulty.Group(p.Count(t.Wave)))
        {
            if(t.Tick%12==0 && (t.Failures>=36 || !SpawnTrialFoe(t,leader) && ++t.Failures>=36))
            {
                // An unavailable sprite pack/slot cannot permanently trap a player.
                t.Locked=false;t.Done=true;TraceTrial(t,"spawn failed, opening doors");
                Game.Log.Write("Trial","Unable to populate "+_map+". Exits reopened. Re-enter to retry.");
            }
            return;
        }
        if(t.Foes.TrueForAll(f=>f.Visit.Dead))
        {
            t.Foes.Clear();t.Delay=66;t.Shot=0;t.Failures=0;
            // A transformation or scripted kill cannot release a shielded
            // leader. Retry just the leader until a real impact opens the seal.
            if(leader && ClosedArenaSeal)return;
            if(++t.Wave>=p.Waves)CompleteTrial(t);
            return;
        }
        var foe=t.Foes.First(f=>!f.Visit.Dead);
        if(!foe.Actor.Exists)return;
        // Give a swordless start a close-range attack without editing equipment or inventory.
        bool unarmed=!Game.Items[Equipment.Sword].Has;
        if(unarmed && !(leader && ClosedArenaSeal) && t.Attack==0 && (Pressed&Buttons.B)!=0)
        {
            t.Attack=16;
            foreach(var f in t.Foes)
                if(!f.Visit.Dead && f.Actor.Exists && Math.Abs(f.Actor.X-Game.Link.X)<=36 && Math.Abs(f.Actor.Y-Game.Link.Y)<=36)
                    f.Actor.Damage(3);
        }
        if(unarmed && !(leader && ClosedArenaSeal) && (t.Tick/150)%2==0)t.Show("B  -  close strike");
        else if(leader)
        {
            t.Show(FieldEncounters.CastCue(foe.Actor.Slot)??p.Title??"Guardian");
            int hp=Math.Clamp(90*foe.Actor.Health/Math.Max(1,foe.Visit.MaxHealth),0,90);
            if(t.Hp!=hp)
            {
                t.Hp=hp;uint[] bar=new uint[94*6];
                for(int k=0;k<bar.Length;k++)bar[k]=k/94 is 0 or 5 || k%94 is 0 or 93?0xff251622u:k%94>=hp+2?0xff483144u:k/94<3?0xff76b9ffu:0xff404ce4u;
                t.Bar=new ModImage(94,6,bar);
            }
            Game.Graphics.DrawHud(t.Bar,0,81,62);
        }
        else t.Show($"Round {t.Wave+1}/{p.Waves}  -  {t.Foes.Count(f=>!f.Visit.Dead)} left");
        if(leader && p.Kind==TrialKind.Boss && !FieldEncounters.HasCast(foe.Actor.Slot))
        {
            // A radial volley whose cadence changes at half health.
            if(t.Shot==0){t.Shot=1;t.ArmedFrames=foe.Actor.Health*2<foe.Visit.MaxHealth?112:164;}
            int radius=t.Shot-36;
            if(radius==0){t.VolleyX=foe.Actor.X+8;t.VolleyY=foe.Actor.Y+8;}
            if(radius is >=0 and <=140)
            {
                for(int i=0;i<6;i++)
                {
                    double angle=i*Math.PI/3+(p.Seed&7)*.25;
                    int u=t.VolleyX+(int)(Math.Cos(angle)*radius*2),v=t.VolleyY+(int)(Math.Sin(angle)*radius*2);
                    if(u-t.Ox is <72 or >440 || v-t.Oy is <72 or >440)continue;
                    Game.Graphics.DrawWorldInFront(TrialArt.Spark(t.Tick),0,u-8,v-8);
                    if(Math.Abs(Game.Link.X+8-u)<10 && Math.Abs(Game.Link.Y+16-v)<10)TrialHit(t);
                }
            }
            if(++t.Shot>=t.ArmedFrames)t.Shot=0;
        }
    }
    private static bool SpawnTrialFoe(TrialVisit t,bool leader)
    {
        if(t.Plan.Foe<0 || t.Plan.Foe>0xf2)return false;
        int rank=leader?4:t.Wave>0 && t.Difficulty.Stage>0?1:0;
        var powers=FieldEncounters.TrialPowers(t.Wave,t.Foes.Count,leader);
        powers=t.Difficulty.Patrol(powers,t.Foes.Count,t.Plan.Final(t.Wave));
        var visit=new EncounterVisit(new FieldEncounter(rank,BossName:t.Plan.Title){Traits=powers},t.Plan.Foe,t.Marker);
        foreach(var off in new (int dx,int dy)[]{(-8,-64),(60,6),(-68,6),(-8,60),(56,-44),(-64,44)})
        {
            int x=t.Ox+Math.Clamp(t.X+off.dx,100,396),y=t.Oy+Math.Clamp(t.Y+off.dy,100,396);
            if((x-t.Ox is <145 or >356 && y-t.Oy is <145 or >346) || Math.Max(Math.Abs(x-Game.Link.X),Math.Abs(y-Game.Link.Y))<50 || !FieldEncounters.RoomAt(x,y))continue;
            try
            {
                var actor=Game.Sprites[(SpriteId)t.Plan.Foe].SpawnAt(x,y,a=>{
                    FieldEncounters.Prepare(a,visit,t.Difficulty);
                    if(leader && t.Plan.Kind==TrialKind.Boss)
                        a.Health=visit.MaxHealth=Math.Clamp(visit.MaxHealth*2,32,96);
                    if(leader && powers!=null)FieldEncounters.EmpowerTrial(a.Slot,t.Plan.Kind==TrialKind.Champion);
                },register:false);
                if(actor==null || !actor.Exists)continue;
                t.Foes.Add((visit,actor));
                TraceTrial(t,$"spawn {actor.GameType} hp {actor.Health} wave {t.Wave+1}");
                return true;
            }
            catch(Exception ex){if(t.Failures==0)Game.Log.Write("Trial",ex.Message);return false;}
        }
        return false;
    }
}
