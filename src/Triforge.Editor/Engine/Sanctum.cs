using Triforge.Api;
using Triforge.Modding;

using A=Triforge.Modding.AtmosphereKind;
using Level=Triforge.Editor.Views.MainWindow.DungeonWindow.Level;

namespace Triforge.Editor.Engine;

// A theme supplies defaults and encounter priorities. Explicit room purposes,
// stairs, keys and quest rewards still belong to the ordinary floor planner.
internal sealed record Sanctum(string Name,string Look,int Style,int Region,string Motif,A Air,A Accent,
    bool Warped=false)
{
    internal static readonly Sanctum[] Caves=[
        new("Stone cave","Cave",0,2,"stone",A.Dust,A.Fog),
        new("Volcanic cave","Cave",3,15,"furnace",A.Embers,A.Dust),
        new("Crystal cave","Grotto",3,14,"crystal",A.Stardust,A.Magic),
        new("Overgrown cave","Hideout",2,8,"roots",A.Leaves,A.Spores),
        new("Lava cave","Cave",1,15,"lava",A.Embers,A.Wisps),
        new("Water cave","Grotto",3,7,"tide",A.Fog,A.Stardust),
        new("Swamp cave","Hideout",2,4,"bog",A.Spores,A.Fog),
        new("Desert cave","Cave",2,6,"sun",A.Dust,A.Embers),
        new("Dark · Mirror geode","Grotto",3,14,"crystal",A.UpwardRain,A.Magic,true),
        new("Dark · Hungering hollow","Hideout",1,12,"eye",A.Wisps,A.Spores,true),
        new("Dark · Inverted caldera","Cave",1,15,"lava",A.UpwardRain,A.Embers,true)
    ];
    internal static readonly Sanctum[] Halls=[
        new("Woodland temple","Eastern",2,8,"roots",A.Leaves,A.Spores),
        new("Marsh temple","Swamp",5,4,"bog",A.Spores,A.Fog),
        new("Desert temple","Desert",7,6,"sun",A.Dust,A.Stardust),
        new("Mountain temple","Hera",4,2,"stone",A.Dust,A.Fog),
        new("Blossom temple","Eastern",1,1,"petal",A.Blossoms,A.Wisps),
        new("Fire temple","Turtle",5,15,"lava",A.Embers,A.Dust),
        new("Water temple","Swamp",2,7,"tide",A.Fog,A.Stardust),
        new("Ice temple","Ice",6,3,"frost",A.Stardust,A.Fog),
        new("Storm temple","Hera",9,3,"storm",A.UpwardRain,A.Wisps),
        new("Earth temple","Desert",3,2,"stone",A.Dust,A.Leaves),
        new("Avara · Goddess of dawn","Eastern",7,1,"sun",A.Stardust,A.Embers),
        new("Nym · God of dreams","Ice",6,14,"moon",A.Magic,A.Wisps),
        new("Oris · God of graves","Skull",5,13,"eye",A.Wisps,A.Fog),
        new("Vela · Goddess of rivers","Swamp",2,7,"tide",A.Blossoms,A.Fog),
        new("Fallen fortress","Castle",5,2,"banner",A.Dust,A.Embers),
        new("Prison block","Castle",4,13,"chain",A.Dust,A.Wisps),
        new("Abandoned manor","Thieves",8,13,"shutter",A.Dust,A.Fog),
        new("Mysterious library","Eastern",5,14,"books",A.Magic,A.Dust),
        new("Overgrown ruins","Skull",8,8,"roots",A.Leaves,A.Blossoms),
        new("Dark · Shattered observatory","Dark",6,14,"eye",A.UpwardRain,A.Magic,true),
        new("Dark · Thorn cathedral","Skull",7,10,"roots",A.Wisps,A.Spores,true),
        new("Dark · Cinder bastion","Turtle",4,15,"lava",A.Embers,A.UpwardRain,true),
        new("Dark · Drowned archive","Swamp",8,12,"books",A.UpwardRain,A.Wisps,true)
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
}
