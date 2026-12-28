using Triforge.Api;
using Triforge.Modding;
using T=Triforge.Api.TrialKind;
using A=Triforge.Modding.AtmosphereKind;
using Level=Triforge.Editor.Views.MainWindow.DungeonWindow.Level;

namespace Triforge.Editor.Engine;

// A theme supplies defaults and encounter priorities. Explicit room purposes,
// stairs, keys and quest rewards still belong to the ordinary floor planner.
internal sealed record Sanctum(string Name,string Look,int Style,int Region,string Motif,A Air,A Accent,
    string Guardian,T[] Trials,bool Warped=false)
{
    internal static readonly Sanctum[] Caves=[
        new("Stone cave","Cave",0,2,"stone",A.Dust,A.Fog,"Burrow King",[T.Spikes,T.SpikePit,T.Dark,T.Reward]),
        new("Volcanic cave","Cave",3,15,"furnace",A.Embers,A.Dust,"Cinder Maw",[T.Fire,T.Spikes,T.Waves,T.SpikePit]),
        new("Crystal cave","Grotto",3,14,"crystal",A.Stardust,A.Magic,"The Glass Moth",[T.Beam,T.Runes,T.Ice,T.Hoard]),
        new("Overgrown cave","Hideout",2,8,"roots",A.Leaves,A.Spores,"Briar Mother",[T.Water,T.Spikes,T.Waves,T.Runes]),
        new("Lava cave","Cave",1,15,"lava",A.Embers,A.Wisps,"Heart of the Caldera",[T.SpikePit,T.Fire,T.SpikePit,T.Champion]),
        new("Water cave","Grotto",3,7,"tide",A.Fog,A.Stardust,"Undertow",[T.Water,T.Runes,T.Water,T.Ice]),
        new("Swamp cave","Hideout",2,4,"bog",A.Spores,A.Fog,"Mire Eater",[T.Water,T.Dark,T.Spikes,T.Waves]),
        new("Desert cave","Cave",2,6,"sun",A.Dust,A.Embers,"The Sand Warden",[T.Spikes,T.SpikePit,T.Runes,T.Beam]),
        new("Dark · Mirror geode","Grotto",3,14,"crystal",A.UpwardRain,A.Magic,"The Split Reflection",[T.Beam,T.Ice,T.Waves,T.Runes],true),
        new("Dark · Hungering hollow","Hideout",1,12,"eye",A.Wisps,A.Spores,"The Hollow Inside",[T.Runes,T.Dark,T.Spikes,T.Champion],true),
        new("Dark · Inverted caldera","Cave",1,15,"lava",A.UpwardRain,A.Embers,"The Unsetting Sun",[T.SpikePit,T.Fire,T.Beam,T.Waves],true)
    ];
    internal static readonly Sanctum[] Halls=[
        new("Woodland temple","Eastern",2,8,"roots",A.Leaves,A.Spores,"Keeper of the Glade",[T.Runes,T.Water,T.Spikes,T.Waves]),
        new("Marsh temple","Swamp",5,4,"bog",A.Spores,A.Fog,"Saint of Reeds",[T.Water,T.Spikes,T.Dark,T.Runes]),
        new("Desert temple","Desert",7,6,"sun",A.Dust,A.Stardust,"The Sun Oracle",[T.Spikes,T.Fire,T.Beam,T.Runes]),
        new("Mountain temple","Hera",4,2,"stone",A.Dust,A.Fog,"Warden of the Pass",[T.SpikePit,T.Waves,T.Spikes,T.Beam]),
        new("Blossom temple","Eastern",1,1,"petal",A.Blossoms,A.Wisps,"The Last Gardener",[T.Runes,T.Water,T.Beam,T.Champion]),
        new("Fire temple","Turtle",5,15,"lava",A.Embers,A.Dust,"Lord of the Forge",[T.Fire,T.SpikePit,T.Waves,T.Fire]),
        new("Water temple","Swamp",2,7,"tide",A.Fog,A.Stardust,"Voice of the Deep",[T.Water,T.Runes,T.Water,T.Beam]),
        new("Ice temple","Ice",6,3,"frost",A.Stardust,A.Fog,"Glacier Queen",[T.Ice,T.Beam,T.Ice,T.Spikes]),
        new("Storm temple","Hera",9,3,"storm",A.UpwardRain,A.Wisps,"Thunderhead",[T.Beam,T.Water,T.Waves,T.Runes]),
        new("Earth temple","Desert",3,2,"stone",A.Dust,A.Leaves,"The Stone Choir",[T.SpikePit,T.Spikes,T.Runes,T.Waves]),
        new("Avara · Goddess of dawn","Eastern",7,1,"sun",A.Stardust,A.Embers,"Avara’s Herald",[T.Beam,T.Fire,T.Runes,T.Reward]),
        new("Nym · God of dreams","Ice",6,14,"moon",A.Magic,A.Wisps,"Nym’s Dreamer",[T.Runes,T.Dark,T.Ice,T.Beam]),
        new("Oris · God of graves","Skull",5,13,"eye",A.Wisps,A.Fog,"Hand of Oris",[T.Waves,T.Dark,T.Champion,T.Spikes]),
        new("Vela · Goddess of rivers","Swamp",2,7,"tide",A.Blossoms,A.Fog,"Vela’s Ferryman",[T.Water,T.Runes,T.Beam,T.Hoard]),
        new("Fallen fortress","Castle",5,2,"banner",A.Dust,A.Embers,"The Last Marshal",[T.Waves,T.Spikes,T.Champion,T.Fire]),
        new("Prison block","Castle",4,13,"chain",A.Dust,A.Wisps,"The Gaoler",[T.Prisoner,T.Spikes,T.Waves,T.Dark]),
        new("Abandoned manor","Thieves",8,13,"shutter",A.Dust,A.Fog,"The Empty Heir",[T.Dark,T.SpikePit,T.Prisoner,T.Waves]),
        new("Mysterious library","Eastern",5,14,"books",A.Magic,A.Dust,"Archivist of Echoes",[T.Runes,T.Beam,T.Dark,T.Hoard]),
        new("Overgrown ruins","Skull",8,8,"roots",A.Leaves,A.Blossoms,"The Rootbound Knight",[T.Water,T.Spikes,T.Runes,T.Champion]),
        new("Dark · Shattered observatory","Dark",6,14,"eye",A.UpwardRain,A.Magic,"The Many-Eyed Star",[T.Beam,T.Runes,T.Ice,T.Waves],true),
        new("Dark · Thorn cathedral","Skull",7,10,"roots",A.Wisps,A.Spores,"The Thorn Saint",[T.Spikes,T.Waves,T.Runes,T.Dark],true),
        new("Dark · Cinder bastion","Turtle",4,15,"lava",A.Embers,A.UpwardRain,"The Cinder Tyrant",[T.Fire,T.SpikePit,T.Waves,T.Beam],true),
        new("Dark · Drowned archive","Swamp",8,12,"books",A.UpwardRain,A.Wisps,"The Unwritten One",[T.Runes,T.Water,T.Beam,T.Dark],true)
    ];

    internal static Sanctum Regional(bool cave,int region,bool night,int seed)
    {
        int Pick(params int[] choices)=>choices[(int)((uint)seed%(uint)choices.Length)];
        if(cave)return Caves[night?region switch{11 or 15=>10,14=>8,10 or 12=>9,_=>Pick(8,9,10)}:
            region switch{2 or 3=>Pick(0,1,2),4 or 5=>6,6=>7,7=>5,8=>3,14=>2,15=>Pick(1,4),_=>Pick(0,2,3,5)}];
        return Halls[night?region switch{10=>20,11 or 15=>21,12=>22,14=>19,_=>Pick(19,20,21,22)}:
            region switch{2 or 3=>Pick(3,7,8,9,14),4 or 5=>Pick(1,6,13),6=>Pick(2,10,15),7=>Pick(6,13,8),
                8=>Pick(0,4,18),13=>Pick(14,15,16,17),14=>Pick(11,17),15=>5,_=>Pick(4,10,11,12,14,15,16,17,18)}];
    }
    internal int LookIndex(List<(string Name,int Room)> looks)=>looks.FindIndex(k=>k.Name.Contains(Look,StringComparison.OrdinalIgnoreCase));
    internal FieldOverlay Sky=>new(Air,Warped?38:31,Air==A.Leaves?24:8,Warped?85:65){Second=Accent,SecondAmount=Warped?23:14};
    internal string Hint=>Guardian+"  ·  "+string.Join(" / ",Trials.Take(2).Select(t=>t switch{
        T.SpikePit when Motif=="lava"=>"Lava",T.SpikePit=>"Pits",T.Beam when Warped=>"Crossfire",_=>t.ToString()}));
    internal List<DungeonDraft.Patrol> Foes(List<DungeonDraft.Patrol> all)
    {
        bool Fits(SpriteId t)=>Motif switch {
            "banner" or "chain" or "shutter"=>t is SpriteId.GreenSwordSoldier or SpriteId.GreenSpearSoldier or SpriteId.BlueSwordSoldier,
            "roots" or "bog" or "tide" or "petal"=>t is SpriteId.Rope or SpriteId.Rat or SpriteId.Keese,
            "eye" or "moon" or "books"=>t is SpriteId.Stalfos or SpriteId.GreenStalfos or SpriteId.Keese,
            _=>t is SpriteId.GreenStalfos or SpriteId.Keese or SpriteId.GreenSpearSoldier};
        var subset=all.Select(p=>new DungeonDraft.Patrol(p.Sheet,p.Types.Where(t=>Fits((SpriteId)t)).ToArray()))
            .Where(p=>p.Types.Length>0).ToList();
        return subset.Count==0?all:subset;
    }
    internal void Dress(Level level,bool cave,int detail,bool artOnly=false)
    {
        foreach(int cell in level.Rooms.Keys.ToArray())
        {
            var r=level.Rooms[cell];
            var t=r.Trial;
            bool automatic=level.Draft.Role(cell)==DungeonDraft.Purpose.Auto;
            if(!artOnly && t!=null && automatic)
            {
                t=t with {Warped=Warped,Molten=Motif=="lava" && t.Kind==T.SpikePit,
                    Title=t.Kind==T.Boss?Guardian:t.Title};
                r=r with {Trial=t,Name=t.Molten?"Lava channels":Warped && t.Kind==T.Beam?"Crossfire":
                    Warped && t.Kind==T.Fire?"Threefold flame":r.Name};
                if(Warped && t.Kind==T.Hoard && r.Prize!=null)
                {
                    var prizes=new[]{r.Prize.Value}.Concat(r.ExtraLoot).ToList();
                    foreach(var prize in new[]{ReceiptId.OneHundredRupees,ReceiptId.PieceOfHeart,ReceiptId.FiftyRupees})
                        if(!prizes.Contains(prize))prizes.Add(prize);
                    prizes=prizes.OrderByDescending(p=>p==ReceiptId.PieceOfHeart?3:p==ReceiptId.OneHundredRupees?2:p==ReceiptId.FiftyRupees?1:0).ToList();
                    r=r with {Prize=prizes[0],ExtraLoot=prizes.Skip(1).Take(r.ExtraLoot.Length).ToArray()};
                }
            }
            if(!artOnly && cave && t!=null && automatic)
            {
                // Trials replace the room contents. Rebuild short rock shoulders
                // clear of every plate, channel, doorway and arena spawn.
                var list=r.Shape.Objects[0];
                list.RemoveAll(o=>RoomObjectBytes.Family(o)==1 && RoomObjectBytes.Id(o)==0x39 &&
                    o.X is 13 or 48 && o.Y is 12 or 46);
                void Edge(int id,int x,int y,int n)=>list.Add(RoomObjectBytes.Make(1,id,x,y,n>>2,n&3));
                int a=7+(cell&3),b=10-(cell&3);
                Edge(0x0d,2,3+a,a-6);Edge(0xa0,2,4,a-5);
                Edge(0x0e,2,58-b,b-6);Edge(0xa1,2,63-b,b-5);
                Edge(0x0f,62-b,4,b-6);Edge(0xa2,63-b,4,b-5);
                Edge(0x10,62-a,57,a-6);Edge(0xa3,63-a,61,a-5);
            }
            // Campaign guardians retain their native sprite, vault and victory switch.
            // Explicit arena assignments keep their room role. A temple home or
            // an ordinary enemy never acquires a boss profile from its decor.
            if(GuardianStyle.Find(Guardian) is {} style && (cell==level.Boss ||
                !artOnly && t?.Kind is T.Boss or T.Champion))
            {
                r=r with {Regent=Guardian};
                if(!artOnly && t?.Kind is T.Boss or T.Champion)
                    r=r with {Trial=t with {Title=style.Title(t.Kind==T.Champion)}};
            }
            if(detail>0)
            {
                var points=new List<int>();
                // Inner jambs stay clear of the central door and the stairs.
                if(!level.Ways.ContainsKey(cell))points.AddRange([24+5*64,38+5*64]);
                foreach(var o in r.Shape.Objects[0])
                {
                    if(points.Count>=10)break;
                    if(RoomObjectBytes.Family(o)!=1 || RoomObjectBytes.Id(o) is not (0xbb or 0x39))continue;
                    if(o.X is <5 or >56 || o.Y is <9 or >54 || o.X is >=28 and <=35)continue;
                    points.Add(o.X+64*o.Y);
                }
                if(points.Count!=0)r=r with {Relief=new RoomRelief(Motif,points.ToArray(),Warped)};
            }
            level.Rooms[cell]=r;
        }
    }
}
