using Triforge.Api;
using Triforge.Modding;
using S=Triforge.Modding.SceneryAudio;
using K=Triforge.Modding.SceneryAudio.Kind;
using P=Triforge.Modding.PlaceKind;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    internal static void NatureRules(Action<string> log)
    {
        void Test(bool result,string text)
        {
            if(!result)throw new InvalidOperationException(text);
            log("PASS "+text);
        }
        static S.Mix At(S.Scene scene,K kind,int x,int y)
        {
            Span<S.Mix> m=stackalloc S.Mix[S.Count];
            m.Clear();scene.Hear(m,x,y);
            return m[(int)kind];
        }
        bool Close(float a,float b)=>Math.Abs(a-b)<.0001f;
        foreach(K sound in Enumerable.Range(0,S.Count).Select(i=>(K)i))
        {
            var scene=new S.Scene(512,512);
            scene.Add(sound,252,202,192);
            float prev=1;
            for(int n=0;n<=222;n++)
            {
                var here=At(scene,sound,252-n,202);
                if(here.Level>prev || here.Level<0 || here.Pan<0 || here.Pan>.601f)throw new Exception(sound+" falloff");
                prev=here.Level;
            }
            Test(Close(At(scene,sound,252,202).Level,1) && Close(At(scene,sound,348,202).Level,.5f) && prev==0,sound+" smooth distance curve");
            Test(At(scene,sound,284,202).Pan<0 && At(scene,sound,220,202).Pan>0,sound+" stereo direction");
            Test(At(scene,sound,252,394).Level==0 && At(scene,sound,252,10).Level==0,sound+" vertical cutoff");
            for(int i=0;i<99;i++)scene.Add(sound,252,202,192);
            Test(Close(At(scene,sound,252,202).Level,1),sound+" dense sources bounded");
        }
        var left=new S.Scene(512,512);var right=new S.Scene(512,512);
        left.Add(K.Birds,454,187,175);right.Add(K.Birds,54,187,175);
        S.Mix Border(int px,bool east)
        {
            var mix=new S.Mix[S.Count];
            if(east){right.Hear(mix,px-512,187);left.Hear(mix,px,187);}
            else{left.Hear(mix,px,187);right.Hear(mix,px-512,187);}
            return mix[0];
        }
        var a=Border(512,false);var b=Border(512,true);
        Test(a.Level>.7f && Close(a.Level,b.Level) && Close(a.Pan,b.Pan),"same gain and pan on both sides of region handoff");
        Test(At(right,K.Birds,-16,187).Level>.5f && At(right,K.Birds,-222,187).Level==0,"audible before crossing without distant bleed");
        var all=new S.Mix[S.Count];
        for(int i=0;i<all.Length;i++)all[i].Add(1,0);
        S.Balance(all,100);
        Test(all.Sum(m=>m.Level*m.Level)<.491f,"mixed environments stay under the gain budget");
        S.Balance(all,0);
        Test(all.All(m=>m.Level==0),"project mute");
        float gain=0;
        for(int i=0;i<20;i++)gain=S.Approach(gain,1);
        Test(gain>.96f && gain<1,"gradual attack");
        for(int i=0;i<60;i++)gain=S.Approach(gain,0);
        Test(gain==0,"fade reaches exact silence");
        var world=new WorldBook{NatureVolume=35};
        Test(!world.IsEmpty && WorldBook.FromJson(world.ToJson()).NatureVolume==35,"project level round trip, including room-only projects");
        Test(WorldBook.FromJson("{}").NatureVolume==null && !new WorldBook().ToJson().Contains("NatureVolume"),"old projects and default serialization");
        var f=new BookMap{Id=1,Width=32,Height=32};
        var lower=new int[1024];var upper=Enumerable.Repeat(-1,1024).ToArray();
        int key=16<<16|16,cell=16*32+16;
        var marks=new Dictionary<int,FieldTerrain.Mark>();
        float Hear(FieldTerrain.Mark t,K kind)
        {
            marks[key]=t;
            return At(S.Field(f,marks,lower,upper),kind,264,264).Level;
        }
        var tree=new FieldTerrain.Mark(0,16,"wild:tree","tree",Under:1,Biome:8);
        Test(Hear(tree,K.Birds)==1 && Hear(tree with{Biome=10},K.Dusk)==1,"tree and twisted canopy");
        Test(Hear(tree with{Tile=77},K.Birds)==0 && Hear(tree with{Under=0,Crown=2},K.Birds)==0,"replaced tree and erased crown are silent");
        Test(Hear(new(0,0,"auto:cliff",null),K.Wind)>0 && Hear(new(0,0,"auto:hill",null,Rise:3),K.Wind)==1,"cliff and high ridge");
        Test(Hear(new(0,0,"wild:soil",null,Biome:3),K.Wind)>0 && Hear(new(0,0,"wild:soil",null,Biome:4),K.Marsh)>0,"mountain and marsh beds");
        var falls=new BookWaterfall(15,2,3,4,false,3,1);
        upper[cell]=3;
        Test(Hear(new(0,0,"auto:hill",null,Cascade:falls),K.Falls)==1,"matching waterfall art");
        Test(Hear(new(0,0,"auto:hill",null,Cascade:falls with{Lava=true}),K.Falls)==0,"lava avoids the water loop");
        upper[cell]=-1;
        Test(Hear(new(0,0,"auto:hill",null,Cascade:falls),K.Falls)==0,"removed waterfall is silent");
        var lake=new FieldTerrain.Mark(0,0,"auto:lake",null,Surface:0x8888);
        Test(Hear(lake,K.Waves)==1,"shore adjacent to land");
        for(int y=0;y<32;y++)for(int x=0;x<32;x++)marks[y<<16|x]=lake;
        Test(S.Field(f,marks,lower,upper).Empty,"open water has no artificial map-edge surf");
        var room=new BookRoom{Id=551,Place=2,Relief=new RoomRelief("tide",[]){Growth=[new(8,12,CaveForm.Pool,0)]}};
        var cave=S.Cave(room);
        Test(At(cave,K.Drops,96,112).Level==1 && At(cave,K.Drops,410,112).Level==0,"drips centered on visible pool in 8px room grid");
        room.Relief=room.Relief with{Motif="lava"};
        Test(At(S.Cave(room),K.Drops,96,112).Level==0 && At(S.Cave(room),K.Wind,96,112).Level>0,"dry air in lava caves");
        room.Relief=null;
        Test(!S.Cave(room).Empty,"legacy cave fallback");
        var book=new RoomBook{Rooms=[room],Places=[new BookPlace{Id=2,Kind=P.House}]};
        S.LoadRooms(book);Test(!S.Any,"no drips in a house");
        book.Places[0].Kind=P.Cave;
        S.LoadRooms(book);Test(S.Any,"cave-only project activates sounds");
        S.LoadRooms(new RoomBook());Test(!S.Any,"project switch drops old sources");
        foreach(var folder in (Environment.GetEnvironmentVariable("TRIFORGE_SCORE_FIXTURES")??"").Split(';',StringSplitOptions.RemoveEmptyEntries))
        {
            var w=WorldBook.FromJson(File.ReadAllText(Path.Combine(folder,WorldBook.FileName)));
            var terrain=FieldTerrain.Read(folder);
            var counts=new int[S.Count];var audibles=0;
            foreach(var field in w.Maps)
            {
                if(!terrain.Depth.TryGetValue($"{0x100000+field.Id}/0/{field.Width}/{field.Height}",out var saved) || saved.Count==0)continue;
                var cells=field.GetTiles();
                var scene=S.Field(field,saved,cells,BookUpper.Decode(field.Upper,cells.Length));
                if(!scene.Empty)audibles++;
                var m=new S.Mix[S.Count];
                for(int j=0;j<field.Height;j+=2)for(int i=0;i<field.Width;i+=2)
                {
                    Array.Clear(m);scene.Hear(m,i*16+8,j*16+8);S.Balance(m,100);
                    for(int k=0;k<m.Length;k++)
                    {
                        if(!float.IsFinite(m[k].Level) || m[k].Level>1 || !float.IsFinite(m[k].Pan) || Math.Abs(m[k].Pan)>.601f)
                            throw new Exception("Invalid mix in "+field.Name);
                        if(m[k].Level>.01f)counts[k]++;
                    }
                }
            }
            Test(audibles>0 && counts[(int)K.Birds]>0 && counts[(int)K.Wind]>0 && counts[(int)K.Waves]>0,
                $"{Path.GetFileName(Path.GetFullPath(Path.Combine(folder,"../..")))} scanned {audibles} audible fields, samples "+string.Join(", ",counts));
        }
    }
}
