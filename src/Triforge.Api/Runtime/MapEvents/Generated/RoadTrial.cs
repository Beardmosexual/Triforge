using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;
using Ancilla=Triforge.ZeldaGame.Ancilla;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Api
{
    // A narrow vault around the generated gold chest at (11,10).
    // Shared with the editor's 16-pixel footprint check.
    internal static partial class VaultLayout
    {
        internal const int X=11,Y=12,WardX=15,WardY=18;
        internal static bool WardBlocks(ItemId tool,int x,int y)=>x>=WardX && x<=WardX+1 &&
            y>=WardY && y<=WardY+(tool==ItemId.Hookshot?2:0);
        internal static bool Rim(int x,int y)=>x>=X-1 && x<=X+2 && y>=Y-3 && y<=Y &&
            (x==X-1 || x==X+2 || y==Y-3);
        internal static bool Blocks(ItemId tool,int x,int y,bool open)=>Rim(x,y) ||
            !open && x>=X && x<=X+1 && y>=Y && y<=Y+(tool==ItemId.Hookshot?2:0);
    }

    /// <summary>A paired road exit. Face uses transfer directions 1..4. Lane zero is left or top.</summary>
    public sealed record RoadTrial(ItemId Tool,int Face,int Lane,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] int Family=0)
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public bool Geographic { get; init; }
        // Zero defaults leave existing campaigns and ordinary roads unchanged.
        [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public int Station { get; init; }
        [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public int Requires { get; init; }
        internal int DX=>Face==3?-1:Face==4?1:0;
        internal int DY=>Face==1?-1:Face==2?1:0;
        internal int Gap=>Tool==ItemId.Hookshot || Modding.EnchantedRoad.Span(Family)?2:0;
        internal bool Valid=>Face is >=1 and <=4 && Lane is 0 or 1 &&
            (Family==0 ? Tool is ItemId.Lamp or ItemId.Hammer or ItemId.Hookshot or ItemId.Bow or ItemId.Bombs or
                ItemId.FireRod or ItemId.IceRod or ItemId.CaneOfSomaria or ItemId.Boomerang :
                Tool==ItemId.None && Modding.EnchantedRoad.Valid(Family));
        internal bool Paired(ScriptEvent e,ScriptEvent other)=>(e.DungeonGate!=null?other.DungeonGate:other.RoadGate) is {} t &&
            t.Station==Station && t.Requires==Requires && t.Geographic==Geographic && t.Tool==Tool && t.Family==Family && t.Face==Face && t.Lane==1-Lane && other.Map==e.Map &&
            other.X==e.X+(DX==0?1-2*Lane:0) && other.Y==e.Y+(DY==0?1-2*Lane:0);
    }
}

namespace Triforge.Modding
{
    internal sealed partial class MapEventRunner
    {
        private sealed class Lane(Live live,int ox,int oy)
        {
            internal readonly Live Live=live;
            internal ScriptEvent E=>Live.Event;
            internal RoadTrial T=>E.Map.StartsWith("room:") ? E.DungeonGate??E.RoadGate : E.RoadGate;
            internal int Ox=>ox;
            internal int Oy=>oy;
            internal int X=>ox+E.X*16+8;
            internal int Y=>oy+E.Y*16+8;
            internal int Along(int x,int y)=>(X-x)*T.DX+(Y-y)*T.DY;
            internal int Across(int x,int y)=>T.DX==0?x-X:y-Y;
            internal Lane Other;
            internal bool Open,Lit;
        }

        private readonly List<Lane> _trials=new();
        private ModWorld _trialWorld;
        private int _trialRoom=-1;
        private readonly Dictionary<int,byte> _passageFloor=new();
        private Lane _pull,_stake;
        private int _bankX,_bankY;
        private void ClearRoadGates()
        {
            if((_trials.Count!=0 && _vaultRoom<0 && _trialRoom<0) || _seal!=null)TileRegistry.Instance.RoadCollisions(false);
            if(_trialRoom>=0 && main_module_index==7 && dungeon_room_index==_trialRoom)
                foreach(var kv in _passageFloor)Set_dung_bg2_attr_table(kv.Key,kv.Value);
            _passageFloor.Clear();_trialRoom=-1;
            ClearDiscovery();
            _vaultRoom=-1;_vaultTiles=null;_ward=false;_shieldFlash=0;_bombPermits=null;
            _focus=null;_trials.Clear();_trialWorld=null;_pull=_stake=null;
        }

        private void AttachRoadGates()
        {
            bool indoor=_map.StartsWith("room:");
            if(!indoor && !_map.StartsWith("map:"))return;
            var (ox,oy)=Origin(_map);
            foreach(var l in _live)
                if((indoor?l.Event.DungeonGate??l.Event.RoadGate:l.Event.RoadGate) is {Valid:true} && l.Event.Pages.Count==2)
                    _trials.Add(new(l,ox,oy){Open=SelfSwitch(_map,l.Event.Id,0),Lit=SelfSwitch(_map,l.Event.Id,1)});
            if(_trials.Count==0)return;
            foreach(var lane in _trials)
                lane.Other=_trials.FirstOrDefault(o=>lane.T.Paired(lane.E,o.E));
            if(_trials.Any(l=>l.T.Tool==ItemId.Bombs))
                _bombPermits=_book.Events.Where(e=>e.RoadGate?.Tool==ItemId.Bombs && e.Pages.Count==2)
                    .Select(e=>e.Pages[1].Switch2).Where(n=>n>0).Distinct().ToArray();
            if(indoor)
            {
                if(_trials.Any(a=>a.E.DungeonGate!=null))
                {
                    if(_trials.Count!=2 || !RoomBook.IsMade(dungeon_room_index) ||
                        _trials.Any(a=>a.E.DungeonGate==null || a.Other==null || a.T.Family!=0 ||
                            a.T.Tool is not (ItemId.Hookshot or ItemId.Hammer)))
                    { _trials.Clear();return; }
                    _trialRoom=dungeon_room_index;
                    return;
                }
                _ward=RoomBook.GuardianRoom(dungeon_room_index) ||
                    _trial?.Plan.Seal is ItemId.Hookshot or ItemId.Hammer &&
                    _trial.Marker.Map==_map && _trials.All(l=>l.T.Tool==_trial.Plan.Seal);
                if(!ValidVault()){ _trials.Clear();_ward=false;return; }
                _vaultRoom=dungeon_room_index;
                return;
            }
            _trialWorld=ModWorldRegistry.Instance.Current;
            TileRegistry.Instance.RoadCollisions(true);
        }

        private int _vaultRoom=-1;
        private List<(int At,byte Original,Lane Owner)> _vaultTiles;
        private bool OnRoad=>_trials.Count!=0 && (_trialRoom>=0
            ?main_module_index==7 && dungeon_room_index==_trialRoom
            :_vaultRoom>=0
            ?main_module_index==7 && dungeon_room_index==_vaultRoom && submodule_index==0
            :main_module_index==9 && _trialWorld!=null && _trialWorld==ModWorldRegistry.Instance.Current);

        // Indoor rooms use a live 8 px attribute table. Modify only the actual
        // two-lane crossing, restoring its original floor for the pull and return.
        private void PassageFloor()
        {
            if(_trialRoom<0 || submodule_index!=0)return;
            foreach(var lane in _trials)
            for(int step=0;step<=lane.T.Gap;step++)
            {
                int x=(lane.E.X-step*lane.T.DX)*2,y=(lane.E.Y-step*lane.T.DY)*2;
                if((uint)x>62 || (uint)y>62)continue;
                bool clear=lane.Open || _pull!=null && (_pull==lane || _pull.Other==lane);
                for(int dy=0;dy<2;dy++)for(int dx=0;dx<2;dx++)
                {
                    int at=(y+dy)*64+x+dx;
                    if(!_passageFloor.TryGetValue(at,out byte saved))
                        _passageFloor[at]=saved=Get_dung_bg2_attr_table(at);
                    Set_dung_bg2_attr_table(at,clear?saved:(byte)1);
                }
            }
        }

        private void VaultFrame()
        {
            if(_vaultTiles==null)
            {
                _vaultTiles=new();
                void Cache(int x,int y,Lane owner)
                {
                    for(int j=0;j<2;j++)
                    for(int i=0;i<2;i++)
                    {
                        int at=(2*y+j)*64+2*x+i;
                        _vaultTiles.Add((at,Get_dung_bg2_attr_table(at),owner));
                    }
                }
                if(!_ward)
                    for(int y=VaultLayout.Y-3;y<=VaultLayout.Y;y++)
                    for(int x=VaultLayout.X-1;x<=VaultLayout.X+2;x++)
                        if(VaultLayout.Rim(x,y))Cache(x,y,null);
                foreach(var lane in _trials)
                    for(int i=0;i<=lane.T.Gap;i++)
                        Cache(lane.E.X-i*lane.T.DX,lane.E.Y-i*lane.T.DY,lane);
            }
            // A hook crossing at a side target may never release the vault
            // or a second target. The rim has no owner and remains solid.
            foreach(var t in _vaultTiles)
            {
                var l=t.Owner;
                bool open=l!=null && (l.Open && l.Other.Open || _pull==l || _pull==l.Other);
                Set_dung_bg2_attr_table(t.At,open?t.Original:(byte)1);
            }
            if(!_ward)
            {
                var (ox,oy)=Origin(_map);
                RoadArt.DrawVault(ox,oy);
            }
        }

        // The same material blocks actors, dashes, walking and stray shots.
        // Neither lane depends on a free sprite slot. A hook in flight only
        // gets an exception for the two gap cells on its own ray.
        internal bool BlocksRoad(int x,int y)
        {
            if(_seal!=null && !_revealed && x>>4==_seal.X && y>>4==_seal.Y && main_module_index==9)return true;
            if(!OnRoad || _vaultRoom>=0 || _trialRoom>=0)return false;
            foreach(var lane in _trials)
            {
                if(lane.Open || _pull!=null && (lane==_pull || lane==_pull.Other))continue;
                int u=lane.Along((x&~15)+8,(y&~15)+8);
                if(u>=0 && u<=16*lane.T.Gap && (uint)(lane.Across(x,y)+8)<16)return true;
            }
            return false;
        }

        private Lane FacingRoad(int reach=26)
        {
            if(!OnRoad || _blocking!=null || submodule_index!=0 || _pull!=null)return null;
            foreach(var lane in _trials)
            {
                if(lane.Open || lane.T.Face!=1+(link_direction_facing>>1))continue;
                int d=lane.Along(link_x_coord+8,link_y_coord+16)-16*lane.T.Gap;
                if(d>=7 && d<=reach && (uint)(lane.Across(link_x_coord+8,link_y_coord+16)+8)<16)
                    return lane;
            }
            return null;
        }
        private Live FacedTrial()=>FacingRoad() is {T.Geographic:false} lane?lane.Live:null;

        // A campaign tool may already be owned in a different quest.
        // Do not consume the interaction before this guardian has fallen.
        // Ordinary region crossings have no prerequisite switch.
        private bool Unsealed(Lane lane)
        {
            var p=lane.E.Pages[1];
            return !WaitingForLeader && ReadyStation(lane) && (p.Switch1<=0 || Switch(p.Switch1)) && (p.Switch2<=0 || Switch(p.Switch2));
        }

        private void OpenRoad(Lane lane)
        {
            SetSelfSwitch(_map,lane.E.Id,0,true);
            lane.Open=true;
            if(_ward && lane.Other?.Open==true)
            {
                _shieldFlash=90;
                FieldEncounters.GuardBreak(_vaultRoom);
                Game.Sound.PlayEffect(SoundEffect.Secret);
                if(Trace)Game.Log.Write("Events",$"Guard broken {_map} using {lane.T.Tool}");
            }
            if(Trace)Game.Log.Write("Events",$"Road opened {_map} {lane.E.X},{lane.E.Y} {(lane.T.Family>0?EnchantedRoad.Name(lane.T.Family):lane.T.Tool.ToString())}");
        }

        // Called by the actual impact frame, after the native hammer windup.
        internal void StrikeStake()
        {
            if(FacingRoad() is not {T.Tool:ItemId.Hammer} lane || !Unsealed(lane) || !Game.Items[ItemId.Hammer].Has)return;
            // A touch portal can fire at arm's length. Wait until the
            // native swing releases its direction lock before enabling it.
            _stake=lane;
            Game.Sound.PlayEffect(SoundEffect.HammerPeg);
        }

        // This is called only after the Lamp accepts a fresh Y press. The
        // gate supplies oil locally, even on a zero-magic file. The original
        // flame, animation and sound still run. No other cast gets free fuel.
        internal bool LightBrazier()
        {
            if(FacingRoad() is not {T.Tool:ItemId.Lamp} lane || !Unsealed(lane) || !Game.Items[ItemId.Lamp].Has)return false;
            if(lane.Lit)return true;
            lane.Lit=true;
            SetSelfSwitch(_map,lane.E.Id,1,true);
            if(Trace)Game.Log.Write("Events",$"Road flame {_map} {lane.E.X},{lane.E.Y}");
            if(lane.Other is {Lit:true} other)
            {
                OpenRoad(lane);OpenRoad(other);
                Game.Sound.PlayEffect(SoundEffect.DoorOpen);
            }
            return true;
        }

        // Native outbound chain. A miss, a retraction or a shot in the next
        // lane cannot release this latch. Collision is suppressed only after
        // the tip is about to probe the gap, never through intervening walls.
        internal bool RoadHook(int k)
        {
            if(!OnRoad || _blocking!=null || _pull!=null || link_player_handler_state!=19 ||
                related_to_hookshot!=0 || ancilla_step[k]!=0 || !Game.Items[ItemId.Hookshot].Has)return false;
            foreach(var lane in _trials)
            {
                if(lane.Open || lane.T.Tool!=ItemId.Hookshot || lane.T.Face!=1+ancilla_dir[k] || !Unsealed(lane))continue;
                int x=link_x_coord+8,y=link_y_coord+16;
                int d=lane.Along(x,y);
                if(d is <37 or >72 || (uint)(lane.Across(x,y)+8)>=16)continue;
                int tx=Ancilla.Ancilla_GetX(k)+8,ty=Ancilla.Ancilla_GetY(k)+8;
                int remaining=lane.Along(tx,ty);
                if(remaining>52 || remaining< -5 || Math.Abs(lane.Across(tx,ty))>9)continue;
                if(remaining>4)return true;
                // The original pull advances four pixels per frame. Quantize
                // its target to that step so it ends centred on the far bank.
                _bankX=link_x_coord;_bankY=link_y_coord;
                // A valid off-centre shot can overlap the side wall by a few
                // pixels. Align the player inside the opening on latch only.
                if(_vaultRoom>=0)
                {
                    int left=lane.X-8-lane.T.Lane*16;
                    link_x_coord=(ushort)Math.Clamp((int)link_x_coord,left,left+16);
                }
                int steps=(d+2)/4;
                int endX=link_x_coord+steps*4*lane.T.DX,endY=link_y_coord+steps*4*lane.T.DY;
                int dir=ancilla_dir[k];
                Ancilla.Ancilla_SetXY(k,endX+(dir==2?-4:dir==3?12:0),endY+(dir==0?8:dir==1?16:0));
                ancilla_item_to_link[k]=(byte)steps;
                related_to_hookshot=1;hookshot_effect_index=(byte)k;
                _pull=lane;
                if(Trace)Game.Log.Write("Events",$"Road anchor {_map} {lane.E.X},{lane.E.Y} pull {steps}");
                return true;
            }
            return false;
        }

        private void RoadGateFrame()
        {
            if(!OnRoad)return;
            if(_stake is {} stake && (link_item_in_hand&2)==0)
            {
                _stake=null;OpenRoad(stake);
                if((_vaultRoom>=0 || _trialRoom>=0) && stake.Other!=null)OpenRoad(stake.Other);
                if(stake.T.Geographic && stake.Other is {} other)
                {
                    OpenRoad(other);
                    Game.Sound.PlayEffect(SoundEffect.Secret);
                }
            }
            if(_pull is {} target && link_player_handler_state!=19)
            {
                _pull=null;
                // Deploy the plank crossing only once the game finishes the
                // pull. On interruption the near bank is still a safe retry.
                var (x,y)=LinkCell(_map);
                if(x==target.E.X && y==target.E.Y)
                {
                    OpenRoad(target);
                    if(target.Other is {} other)OpenRoad(other);
                    _lastCellX=_lastCellY=-1;
                    Game.Sound.PlayEffect(SoundEffect.Secret);
                }
                else
                {
                    if(Trace)Game.Log.Write("Events",$"Road pull interrupted {_map} at {x},{y}");
                    link_x_coord=(ushort)_bankX;link_y_coord=(ushort)_bankY;
                }
            }
            CheckArsenal();
            if(_ward)ShowGuard();
            else if(_vaultRoom>=0)ShowCombination();
            if(_vaultRoom>=0)VaultFrame();
            else if(_trialRoom<0)AdvanceFocus();
            PassageFloor();
            // The two tool lanes meet a single native doorway. When walking
            // straight out, ease the last half-tile into its centre line.
            if(_trialRoom>=0 && submodule_index==0 && _blocking==null && link_player_handler_state==0 &&
                link_auxiliary_state==0 && link_is_running==0 && _trials.Count==2 && _trials[0].Open)
            {
                var lane=_trials[0];
                var axis=lane.T.Face switch {1=>Buttons.Up,2=>Buttons.Down,3=>Buttons.Left,_=>Buttons.Right};
                int x=link_x_coord+8-lane.Ox,y=link_y_coord+16-lane.Oy;
                int offset=256-(lane.T.DX==0?x:y);
                if((Held&MoveKeys)==axis && Math.Abs(offset)<=12 && (x-256)*lane.T.DX+(y-256)*lane.T.DY is >=132 and <=204)
                {
                    if(lane.T.DX==0)link_x_coord=(ushort)(link_x_coord+Math.Sign(offset));
                    else link_y_coord=(ushort)(link_y_coord+Math.Sign(offset));
                }
            }
            foreach(var lane in _trials)
                if((_ward || lane.T.Station!=0 && lane.T.Tool!=ItemId.Hookshot) && lane.Open)continue;
                else if(lane.T.Family==0)RoadArt.Draw(lane.T,lane.X-8,lane.Y-8,lane.Open,lane.Lit);
                else EnchantedRoadArt.Draw(lane.T,lane.X-8,lane.Y-8,lane.Open,lane.Lit,
                    _focus is {} shot && (shot.Lane==lane || shot.Lane.Other==lane) ? shot.Age-shot.Flight : -1);
            DrawFocus();
        }
    }
}
