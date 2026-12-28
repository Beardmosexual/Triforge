using Triforge.Api;
using Triforge.Modding;
using Sun=Triforge.Modding.Sunlight;
using S=Triforge.Modding.SceneryAudio;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    internal static void DaylightRules(Action<string> log)
    {
        void Check(bool ok,string name)
        {
            if(!ok)throw new InvalidOperationException(name);
            log("PASS "+name);
        }
        Sun.Sky Sky(double hour)=>Sun.At(hour,6,18,4,default);
        var day=Sky(12);var sunset=Sky(17.6);var sunrise=Sky(6.3);var night=Sky(0);
        Check(day.Night==0 && day.Lamps==0 && day.Dawn==0 && day.Dusk==0,"no tint or lamps at noon");
        Check(night.Night==1 && night.Lamps==1 && night.Dawn==0 && night.Dusk==0,"full moon at midnight");
        Check(sunset.Dusk>.95 && sunset.Dawn==0 && sunrise.Dawn>.95 && sunrise.Dusk==0,"different twilight at each horizon");
        Check(Sun.At(20,4,21,4,default).Dusk>.8 && Sky(20).Dusk<.1,"seasonal hours shift sunset");
        Check(Sun.At(17.6,24,-2,4,default)==sunset,"invalid daylight hours use sensible defaults");
        Check(Sun.At(0,6,18,0,default).Moon<night.Moon,"new moon and full moon differ");
        var rain=new S.Conditions(1,true,false,false,1);
        Check(Sun.At(17.6,6,18,4,rain).Dusk<.25 && Sun.At(0,6,18,4,rain).Moon<.25,"clouds soften sunset and moonlight");
        Check(Sun.At(23.9999,6,23.5,4,default).Dusk-Sun.At(0,6,23.5,4,default).Dusk is >-.001f and <.001f,"late sunset wraps midnight");
        var clock=new S.DayClock();var previous=Sky(clock.Step(480,0,true));
        for(int minute=1;minute<=24;minute++)
        {
            for(int i=0;i<1200;i++)
            {
                var current=Sky(clock.Step(480,0,true));
                if(Math.Abs(current.Night-previous.Night)>.001 || Math.Abs(current.Lamps-previous.Lamps)>.001 ||
                   Math.Abs(current.Dawn-previous.Dawn)>.001 || Math.Abs(current.Dusk-previous.Dusk)>.001)
                    throw new Exception("abrupt light change");
                previous=current;
            }
            var target=Sky((minute+8)%24);
            Check(Math.Abs(previous.Night-target.Night)<.0001 && Math.Abs(previous.Lamps-target.Lamps)<.0001,
                $"minute {minute} follows the shared sound clock with smooth transitions");
        }
        for(int i=0;i<2400;i++)clock.Step(480,0,false);
        Check(Sky(clock.Step(480,0,false))==Sky(8),"pause holds the light");
        Check(Sky(clock.Step(1320,.01,true))==Sky(22),"an active game clock takes over");
        var pic=new Sun.Picture();
        byte[] Read(Sun.Sky sky)
        {
            pic.Prepare(1,1,sky);
            byte[] px=[100,155,70,17];pic.Row(px,0,0);
            return px;
        }
        Check(Read(day).SequenceEqual(new byte[]{100,155,70,17}),"noon preserves all four bytes");
        Check(Read(sunset)[2]>Read(sunrise)[2] && Read(sunset)[0]<Read(sunrise)[0],"amber evening and rose dawn");
        Check(Read(night)[0]>Read(night)[2] && Read(night)[1]<Read(day)[1],"cool readable moonlight");
        pic.Prepare(3,1,night);
        byte[] strip=[0,0,0,47, 100,155,70,19, 100,155,70,5];
        pic.Row(strip,0,0,[0,0,0x2ff,0x480],1);
        Check(strip.AsSpan(4,4).SequenceEqual(new byte[]{100,155,70,19}) && strip[9]<155,"text and HUD stay untouched next to shaded scenery");
        Check(strip[0]+strip[1]+strip[2]==0 && strip[3]==47 && strip[11]==5,"black and alpha survive the grade");
        byte[] TestPool(int pos,int top,bool light,int size=80)
        {
            pic.Prepare(size,1,night,pos,top);
            if(light)pic.Add(new(32,31,24,1,LightColor.Fire));
            var row=Enumerable.Repeat((byte)135,size*4).ToArray();
            pic.Row(row,0,0);return row;
        }
        var fire=TestPool(0,31,true);
        Check(fire[130]>fire[129] && fire[129]>fire[128],"warm torch over moonlight");
        Check(fire[130]>fire[178] && fire[178]>fire[226] && fire[226]==fire[2],"local falloff reaches unlit surroundings");
        Check(TestPool(16,31,true)[66]==fire[130] && TestPool(-128,31,true,512)[642]==fire[130],"light stays anchored across normal and wide frames");
        Check(TestPool(0,55,true).SequenceEqual(TestPool(0,55,false)),"neighbouring field lights stop at the radius");
        TestPool(0,31,true);TestPool(0,31,false,10);
        Check(TestPool(0,31,false)[130]==fire[2],"no stale pools after resize or map change");
        var west=new FieldTerrain.Building(0,2,0,4);var original=Enumerable.Repeat(0xff625137u,256).ToArray();
        Sun.Lamp Panel(int column,int above=1,int width=6,FieldTerrain.Building design=null)=>
            Sun.Fixture(design??west,column,width,above,3,14,17,original);
        var pane=Panel(1);var lamp=Panel(2);
        Check(pane is {X:4,Fire:false} && Panel(4) is {X:12,Fire:false},"left and right lattice alignments");
        Check(Panel(1,2)==null && Panel(1,3)!=null && Panel(1,5)==null,"upstairs windows skip beams and roof");
        Check(Panel(1,1,4) is {Fire:true} && Panel(2,1,4)==null,"narrow house has no invented windows");
        Check(Panel(2,1,8,new(1,1,1,4)) is {Fire:true} && Panel(4,1,8,new(1,1,2,4)) is {Fire:true},"off-centre shop doors keep the lantern");
        foreach(int kind in new[]{2,3})
            Check(Enumerable.Range(0,12).Count(x=>Panel(x,1,12,new(kind,1,0,6)) is {Fire:true})==2,"gate torches on structure "+kind);
        Check(Sun.Fixture(null,1,6,1,1,3,1,original)==null && Sun.Fixture(west,1,6,1,1,3,1,new uint[256])==null,"unmarked and empty panels stay empty");
        Check(original.All(c=>c==0xff625137u),"no atlas pixels were edited");
        Check(Enumerable.Range(0,180).Select(t=>lamp.Frame(1,t,out _)).Distinct().Count()==4,"four torch poses");
        Check(Enumerable.Range(0,180).All(t=>lamp.Frame(0,t,out _)==0),"no flame at midday");
        Check(pane.Frame(1,74,out float glow)==8 && glow>.72 && pane.Frame(1,74,out var again)==8 && glow==again,"steady panes, repeated pictures deterministic");
        Check(Enumerable.Range(0,64).Select(i=>Sun.Fixture(west,1,6,1,i,16,0,original).Frame(.38f,0,out _)).Distinct().Count()>4,"households light at different times");
        pic.Prepare(1,1,night);pic.Add(new(0,0,22,.9f,LightColor.Fire));
        byte[] grass=[60,155,73,255];pic.Row(grass,0,0);
        Check(grass[2]>grass[1] && grass[1]>grass[0],"fire warms green grass without a green halo");
        Check(Sun.IsField(14,9,2,false) && Sun.IsField(14,11,1,false),"dialogue and inventory keep the field behind them");
        Check(!Sun.IsField(14,9,7,false) && !Sun.IsField(14,9,10,false) && !Sun.IsField(14,9,11,false),"world maps, flute and save menu are excluded");
        Check(!Sun.IsField(7,9,0,true) && !Sun.IsField(14,7,2,true) && !Sun.IsField(9,9,0,true),"no light leak indoors or during room dialogue");
        Check(Sun.IsField(15,9,0,false) && Sun.IsField(16,9,0,false),"outdoor doorway transitions retain the sky");
        Sun.Reset();Sun.Begin(true,night,false);
        Check(Sun.Active && Sun.Light(lamp,8,9,0)>0,"unmodded outdoor night");
        Sun.Begin(false,night,false);
        Check(!Sun.Active && Sun.Light(lamp,8,9,0)==0,"interiors, caves and original areas keep their lighting");
        Sun.Begin(true,night,true);
        Check(!Sun.Active,"external night shader keeps authority");
        Sun.Enabled=false;Sun.Begin(true,night,false);
        Check(!Sun.Active && Sun.Light(lamp,8,9,0)==0,"project opt-out disables tint and lamps");
        Sun.Reset();Sun.Begin(true,day,false);
        Check(!Sun.Active && Sun.Light(lamp,8,9,0)==0,"skip field effect on a bright day");
        var world=WorldBook.FromJson("{}");
        Check(!world.FixedDaylight && !world.ToJson().Contains("FixedDaylight"),"legacy maps opt in without a required migration");
        world.FixedDaylight=true;world.NatureVolume=0;
        var reload=WorldBook.FromJson(world.ToJson());
        Check(reload.FixedDaylight && reload.NatureVolume==0,"separate sound and lighting settings round-trip");
        foreach(var folder in (Environment.GetEnvironmentVariable("TRIFORGE_SCORE_FIXTURES")??"").Split(';',StringSplitOptions.RemoveEmptyEntries))
        {
            var book=WorldBook.FromJson(File.ReadAllText(Path.Combine(folder,WorldBook.FileName)));
            var terrain=FieldTerrain.Read(folder);
            int houses=0,torches=0,glass=0;
            foreach(var map in book.Maps)
            {
                if(!terrain.Depth.TryGetValue($"{0x100000+map.Id}/0/{map.Width}/{map.Height}",out var parts))continue;
                var lower=map.GetTiles();var upper=BookUpper.Decode(map.Upper,lower.Length);
                foreach(var group in parts.Where(k=>k.Value.Design!=null && k.Value.Terrain=="structure").GroupBy(k=>k.Value.Stamp))
                {
                    int left=group.Min(k=>k.Key&65535),width=group.Max(k=>k.Key&65535)+1-left;
                    houses++;
                    foreach(var (pos,m) in group)
                    {
                        int x=pos&65535,y=pos>>16,i=y*map.Width+x;
                        if(lower[i]!=m.Tile || upper[i]!=m.Crown)continue;
                        var fx=Sun.Fixture(m.Design,x-left,width,m.Foot-y,left,m.Foot,map.Id,original);
                        if(fx!=null){if(fx.Fire)torches++;else glass++;}
                    }
                }
            }
            Check(torches>=houses && (houses==0 || glass>0),$"saved fields with {houses} structures, {torches} lamps and {glass} windows");
        }
    }
}
