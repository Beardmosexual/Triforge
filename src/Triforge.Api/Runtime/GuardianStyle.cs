using System;
using System.Collections.Generic;
using System.Linq;
using static Triforge.Modding.Rite;

namespace Triforge.Modding;

// Store only the stable identity on generated arena rooms. The same monster
// species elsewhere keeps its original palette, abilities and progression.
internal enum Rite { Fault, Bloom, Torrent, Halo, Pincer, Fork, Vortex, Cinders, Lattice, Echo, Scythe, Cascade }
internal sealed record GuardianStyle(string Name,string Second,string Signature,Rite Opening,Rite Shift,
    uint Shade,uint Shine,int Region)
{
    internal static readonly GuardianStyle[] All=[
        new("Burrow King","Slateback","Cave-in",Fault,Cascade,0x885448,0xffd68a,2),
        new("Cinder Maw","Ashclaw","Ash burst",Cinders,Fault,0xb02e26,0xffb341,15),
        new("The Glass Moth","Geode Knight","Refraction",Lattice,Halo,0x7946b1,0x65fff0,14),
        new("Briar Mother","Fern Fang","Seed pods",Bloom,Pincer,0x196548,0xe3ef63,8),
        new("Heart of the Caldera","Basalt Hound","Magma rift",Fault,Cinders,0x842249,0xff812f,15),
        new("Undertow","Foam Dancer","Riptide",Torrent,Vortex,0x2247a5,0x5cf2ef,7),
        new("Mire Eater","Bog Lantern","Spore cloud",Bloom,Echo,0x39572c,0xa9db72,4),
        new("The Sand Warden","Dune Scarab","Sand gale",Scythe,Fault,0x9c522c,0xffdb6c,6),
        new("The Split Reflection","Echo Shard","Mirror trap",Echo,Lattice,0x8d2b9f,0x76dfff,14),
        new("The Hollow Inside","Blind Thorn","Devour",Pincer,Bloom,0x493163,0xd6fe6a,12),
        new("The Unsetting Sun","Black Ember","Sunfall",Cascade,Cinders,0x6c1d7b,0xff6947,15),
        new("Keeper of the Glade","Thorn Scout","Root snare",Bloom,Fault,0x28523c,0x92ec66,8),
        new("Saint of Reeds","Marsh Piper","Reed cage",Pincer,Torrent,0x204f56,0xb4e877,4),
        new("The Sun Oracle","Gilt Jackal","Sun disc",Halo,Scythe,0xb95125,0xffed88,6),
        new("Warden of the Pass","Ridge Guard","Avalanche",Cascade,Fault,0x635051,0xbbd6ed,2),
        new("The Last Gardener","Bud Knight","Petal dance",Vortex,Bloom,0x9e426a,0xffbfd6,1),
        new("Lord of the Forge","Kiln Guard","Forge sparks",Cinders,Pincer,0xb62015,0xffde5b,15),
        new("Voice of the Deep","Pearl Diver","Tidal wall",Torrent,Halo,0x1e55a4,0x69ffe3,7),
        new("Glacier Queen","Rime Knight","Ice needles",Lattice,Cascade,0x486fbd,0xbcffff,3),
        new("Thunderhead","Storm Crow","Forked sky",Fork,Echo,0x4d45ac,0xffeb6a,3),
        new("The Stone Choir","Flint Singer","Aftershock",Fault,Echo,0x81402c,0xd5c072,2),
        new("Avara’s Herald","Dawn Sentinel","Daybreak",Halo,Fork,0xcc673b,0xfff7a1,1),
        new("Nym’s Dreamer","Sleepwalker","False waking",Echo,Vortex,0x6438a3,0xe7b2ff,14),
        new("Hand of Oris","Grave Bell","Death knell",Scythe,Echo,0x473552,0x88ffd0,13),
        new("Vela’s Ferryman","River Wisp","Twin streams",Torrent,Fork,0x176ba3,0xfbc8fc,7),
        new("The Last Marshal","Gate Captain","Shield press",Pincer,Cascade,0x773343,0xffc379,2),
        new("The Gaoler","Chain Keeper","Iron bars",Lattice,Pincer,0x454473,0xff9059,13),
        new("The Empty Heir","Dust Butler","Haunting",Echo,Scythe,0x634369,0xc9eab4,13),
        new("Archivist of Echoes","Ink Scribe","Turning pages",Cascade,Lattice,0x4b318b,0xfccf80,14),
        new("The Rootbound Knight","Ivy Sentry","Thorn sweep",Scythe,Bloom,0x196644,0xffb689,8),
        new("The Many-Eyed Star","Blind Comet","Star collapse",Vortex,Lattice,0x5233ae,0xff8fae,14),
        new("The Thorn Saint","Briar Votary","Blood briars",Bloom,Scythe,0x6f2064,0xef516b,10),
        new("The Cinder Tyrant","Coal Reaver","Hellfire",Cinders,Vortex,0x911234,0xff9c29,15),
        new("The Unwritten One","Lost Margin","Ink flood",Torrent,Echo,0x412766,0x4ff3d7,12)
    ];
    private static readonly Dictionary<string,GuardianStyle> Catalog=All.ToDictionary(t=>t.Name);
    internal static GuardianStyle Find(string id)=>id==null?null:Catalog.GetValueOrDefault(id);
    internal int Palette(bool minor,int phase)=>64+Array.IndexOf(All,this)*6+(minor?3:0)+Math.Clamp(phase,0,2);
    internal string Title(bool minor)=>minor?Second:Name;
    internal Rite Form(bool minor,int phase,int turn)=>minor?(phase==0?Shift:Opening):
        phase==0 || (turn&1)==0?Opening:Shift;
    internal static string Cue(Rite shape)=>shape switch{
        Fault=>"Fault line",Bloom=>"Thorns",Torrent=>"Wave",Halo=>"Sun ring",Pincer=>"Closing jaws",
        Fork=>"Lightning",Vortex=>"Whirlpool",Cinders=>"Fire rain",Lattice=>"Crosscut",
        Echo=>"Afterimage",Scythe=>"Sweep",_=>"Falling rows"};
    internal uint Light(bool minor,int phase)
    {
        // Alternate the accent for retainers and heat it as the fight progresses.
        int Channel(int shift) {
            int a=(int)(Shine>>shift&255),b=(int)(Shade>>shift&255);
            int alt=(int)(Shine>>((shift+8)%24)&255);
            return Math.Clamp((a*(minor?5:8)+b*(minor?1:0)+alt*(minor?2:0))/8+phase*(shift==16?28:shift==8?4:-15),0,255);
        }
        return 0xff000000u|(uint)(Channel(16)<<16|Channel(8)<<8|Channel(0));
    }
    internal ushort Dye(ushort c,bool minor,int phase)
    {
        int r=c&31,g=c>>5&31,b=c>>10&31;
        int v=Math.Max(r,Math.Max(g,b)),low=Math.Min(r,Math.Min(g,b));
        if(v<5 || low>=27)return c;
        int l=(2*r+3*g+b+2*v)/8;
        uint bright=Light(minor,phase);
        int Mix(int shift,int source)
        {
            int dark=(int)(Shade>>shift&255),glow=(int)(bright>>shift&255);
            int tint=l<12?dark*l/12:l<24?dark+(glow-dark)*(l-12)/12:glow+(255-glow)*(l-24)/8;
            return Math.Clamp((tint*4/8+source)/5,0,31);
        }
        return (ushort)(Mix(16,r)|Mix(8,g)<<5|Mix(0,b)<<10);
    }
}
