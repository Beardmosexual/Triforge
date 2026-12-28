using System;
using System.Collections.Generic;
using System.IO;
using Triforge.Api;
using Triforge.ZeldaGame;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Modding;

// Sound positions are in local map pixels. Bins and marks are built once
// from the same validated tiles the editor gave the terrain renderer.
internal static partial class SceneryAudio
{
    internal enum Kind { Birds, Wind, Waves, Falls, Marsh, Dusk, Drops, Meadow, Crickets, Rain, Roof, Count }
    internal const int Count=(int)Kind.Count;
    internal static readonly string[] Files=["forest_birds","wind_mountain","lake_waves","waterfall","marsh","dark_forest","cave_drips",
        "meadow_birds","crickets","rain_leaves","rain_roof"];
    private static readonly float[] Levels=[.39f,.26f,.61f,.158f,.14f,.215f,.48f,.29f,.195f,.42f,.36f];
    private static readonly Dictionary<ModWorld,Scene> Fields=new();
    private static readonly Dictionary<int,Scene> Rooms=new();
    private static readonly Channel[] Channels=new Channel[Count];
    internal static int Volume=100;
    internal static bool Any=>Fields.Count!=0 || Rooms.Count!=0;

    // More trees spread the flock across the stereo field, without making
    // hundreds of nearby canopies louder than a single full-volume source.
    internal struct Mix
    {
        internal float Level;
        private float _sum,_weight;
        internal readonly float Pan=>_weight>0?_sum/_weight:0;
        internal void Add(float gain,float x)
        {
            Level=Math.Max(Level,gain);
            float weight=gain*gain;
            _sum+=weight*Math.Clamp(x/116f,-1,1)*.6f;
            _weight+=weight;
        }
    }

    internal readonly record struct Source(Kind Sound,int X,int Y,int Radius,float Strength);
    internal sealed class Scene(int width,int height)
    {
        private const int Bin=128,Reach=224;
        private readonly Dictionary<(int,int),List<Source>> _cells=new();
        internal bool Empty=>_cells.Count==0;
        internal void Add(Kind kind,int x,int y,int radius,float strength=1)
        {
            if((uint)x>=width || (uint)y>=height || radius<=0 || radius>Reach)return;
            var key=(x/Bin,y/Bin);
            if(!_cells.TryGetValue(key,out var cell))_cells.Add(key,cell=new());
            cell.Add(new(kind,x,y,radius,strength));
        }
        internal void Hear(Span<Mix> mix,int x,int y)
        {
            if(x< -Reach || y< -Reach || x>=width+Reach || y>=height+Reach)return;
            int right=Math.Min(width-1,x+Reach)/Bin,bottom=Math.Min(height-1,y+Reach)/Bin;
            for(int j=Math.Max(0,y-Reach)/Bin;j<=bottom;j++)
            for(int i=Math.Max(0,x-Reach)/Bin;i<=right;i++)
            {
                if(!_cells.TryGetValue((i,j),out var cell))continue;
                foreach(var s in cell)
                {
                    int dx=s.X-x,dy=s.Y-y,rr=dx*dx+dy*dy;
                    if(rr>=s.Radius*s.Radius)continue;
                    float t=1-MathF.Sqrt(rr)/s.Radius;
                    mix[(int)s.Sound].Add(t*t*(3-2*t)*s.Strength,dx);
                }
            }
        }
    }

    internal static Scene Field(BookMap m,Dictionary<int,FieldTerrain.Mark> marks,int[] lower,int[] upper)
    {
        var scene=new Scene(m.Width*16,m.Height*16);
        bool Land(int x,int y)
        {
            if((uint)x>=m.Width || (uint)y>=m.Height)return false; // another region may continue the lake
            return !marks.TryGetValue(y<<16|x,out var near) || near==null || near.Tile!=lower[y*m.Width+x] ||
                near.Terrain!="auto:lake" && near.Crossing==null;
        }
        foreach(var (key,tile) in marks)
        {
            int i=key&65535,j=key>>16;
            if(tile==null || (uint)i>=m.Width || (uint)j>=m.Height)continue;
            int k=j*m.Width+i;
            if(tile.Tile!=lower[k])continue;
            int x=i*16+8,y=j*16+8;
            if(tile.Cascade is {Lava:false} && tile.Cascade.Art==upper[k])
                scene.Add(Kind.Falls,x,y,210);
            if(tile.Terrain=="auto:lake")
            {
                if(tile.Bank>=0 && (tile.Surface is >=0 and not 0x8888 ||
                    Land(i-1,j) || Land(i+1,j) || Land(i,j-1) || Land(i,j+1)))
                    scene.Add(Kind.Waves,x,y,154);
                continue;
            }
            if(tile.Terrain=="wild:tree" && tile.Stamp!=null &&
                (tile.Tile!=tile.Under || tile.Crown>=0 && upper[k]==tile.Crown))
                scene.Add(tile.Biome>=10 || m.Campaign?.Dark==true?Kind.Dusk:Kind.Birds,x,y,158);
            if(tile.Terrain=="auto:cliff" || tile.Rise is >=1 and <=3)
                scene.Add(Kind.Wind,x,y,192,tile.Rise>=2?1:.79f);
            // A light bed in clearings. The stronger positions remain tied
            // to real objects. Sample every other tile to keep big fields cheap.
            if(((i|j)&1)!=0 || tile.Terrain!="wild:soil")continue;
            switch(tile.Biome)
            {
                case 1 or 9:scene.Add(Kind.Meadow,x,y,142,.76f);break;
                case 2 or 3 or 11 or 15:scene.Add(Kind.Wind,x,y,164,.39f);break;
                case 4 or 5 or 12:scene.Add(Kind.Marsh,x,y,128,.76f);break;
                case 8:scene.Add(Kind.Birds,x,y,116,.27f);break;
                case 10:scene.Add(Kind.Dusk,x,y,116,.35f);break;
            }
        }
        return scene;
    }

    internal static void Attach(ModWorld world,BookMap map,Dictionary<int,FieldTerrain.Mark> marks,int[] lower,int[] upper)
    {
        var scene=Field(map,marks,lower,upper);
        if(!scene.Empty)Fields[world]=scene;
    }

    internal static Scene Cave(BookRoom room)
    {
        var scene=new Scene(512,512);
        var art=room.Relief;
        bool hot=art?.Motif is "lava" or "furnace";
        Kind sound=hot?Kind.Wind:Kind.Drops;
        if(art?.Growth is {Length:>0 and <=40} growth)
        {
            foreach(var m in growth)
            {
                if((uint)m.X>=64 || (uint)m.Y>=64)continue;
                bool water=m.Form is CaveForm.Pool or CaveForm.Spring;
                if(!water && !m.Wall)continue;
                int x=m.X*8+(m.Form==CaveForm.Pool?32:water?16:4),y=m.Y*8+(water?16:4);
                scene.Add(sound,x,y,water?222:158,hot?.43f:water?1:.63f);
            }
        }
        if(scene.Empty && art?.Points is { Length:>0 and <=16 } points)
            foreach(int p in points)
                if((uint)p<4096)scene.Add(sound,(p&63)*8+4,(p>>6)*8+4,204,hot?.4f:.81f);
        // Old caves predate the spring and wall marks. Two quiet, stable
        // drip points keep their centres from sounding like one fixed loop.
        if(scene.Empty)
        {
            int u=(room.Id&1)==0?144:368;
            scene.Add(sound,u,136,220,hot?.35f:.72f);
            scene.Add(sound,512-u,320,198,hot?.28f:.48f);
        }
        return scene;
    }

    internal static void LoadRooms(RoomBook book)
    {
        foreach(ref var voice in Channels.AsSpan())voice.Release();
        ResetWeather();
        Rooms.Clear();
        Fields.Clear();
        Volume=100;
        foreach(var r in book.Rooms)
        {
            if(book.Place(r.Place) is not {} place)continue;
            if(place.RockWalls || place.Kind==PlaceKind.Cave)Rooms[r.Id]=Cave(r);
            else if(r.Floor>=0)Roofs[r.Id]=place.Kind==PlaceKind.House?(r.Floor==0?.91f:1):.32f;
        }
    }

    internal static float Approach(float current,float target)
    {
        float v=current+(target-current)*(target>current?.205f:.117f);
        return v<.0006f?0:v;
    }

    internal struct Channel
    {
        private Audio.ModLoop _loop;
        private int _silent,_retry;
        internal float Gain,Pan;
        internal readonly bool Playing=>_loop?.Playing==true;
        internal void Release()
        {
            if(Playing)_loop.Stop(.15);
            this=default;
        }
        internal void Tick(int index,float target,float pan)
        {
            Gain=Approach(Gain,target);
            if(target>.0006f)Pan+=(pan-Pan)*.22f;
            if(_retry>0)_retry--;
            if(_loop!=null && !_loop.Playing)
            {
                _loop=null;
                _retry=80;
            }
            if(Gain==0)
            {
                if(_loop!=null)
                {
                    _loop.TargetVolume=0;
                    if(++_silent>24)Release();
                }
                return;
            }
            _silent=0;
            if(_loop==null && _retry==0)
            {
                string path=Path.Combine(AppContext.BaseDirectory,"ScenerySounds",Files[index]+".ogg");
                _loop=Audio.PlayLoop(path,Gain,Pan);
                if(_loop==null)_retry=300;
            }
            if(_loop!=null){_loop.TargetVolume=Gain;_loop.TargetPan=Pan;}
        }
    }

    internal static void Balance(Span<Mix> mix,int volume)
    {
        float sum=0;
        for(int i=0;i<Count;i++)
        {
            float gain=mix[i].Level*Levels[i];
            sum+=gain*gain;
        }
        float scale=Math.Clamp(volume,0,150)*.01f/Math.Max(1,MathF.Sqrt(sum)/.7f);
        for(int i=0;i<Count;i++)mix[i].Level=Math.Min(1,mix[i].Level*Levels[i]*scale);
    }

    // The engine interpolates each loop on its effects bus. Sample at
    // 20 Hz so movement is smooth without doing work on every audio sample.
    internal static void Frame()
    {
        if(!CanPlay)return;
        if((sound_effect_1&63)==54)_nativeThunder=360;
        if(ModHooks.Frame%3!=0)return;
        Span<Mix> mix=stackalloc Mix[Count];
        mix.Clear();
        int x=link_x_coord+8,y=link_y_coord+16;
        if(Volume>0 && main_module_index==7 && Rooms.TryGetValue(dungeon_room_index,out var room))
            room.Hear(mix,x-(dungeon_room_index&15)*512,y-Game.World.Rooms.WorldY((RoomId)dungeon_room_index,0));
        else if(Volume>0 && main_module_index is 9 or 0x0b && ModWorldRegistry.Instance.Current is {} world)
        {
            if(RegionScroll.Walking){x+=ZeldaRtl.WalkOffsetX;y+=ZeldaRtl.WalkOffsetY;}
            if(Fields.TryGetValue(world,out var scene))scene.Hear(mix,x,y);
            if(RegionScroll.Visible is {} neighbors)
                foreach(var n in neighbors)
                    if(Fields.TryGetValue(n.World,out var next))next.Hear(mix,x-n.X,y-n.Y);
        }
        UpdateWeather(mix);
        Balance(mix,Volume);
        for(int i=0;i<Count;i++)Channels[i].Tick(i,mix[i].Level,mix[i].Pan);
    }
}
