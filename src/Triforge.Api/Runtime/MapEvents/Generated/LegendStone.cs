using Triforge.Api;

namespace Triforge.Modding;

// A small slate stele with a brass arch and an inlaid eye. It occupies no
// enemy slot. Its light changes when the realm's blessing is restored.
internal static class LegendStone
{
    private static readonly ModImage Dormant=Carve(false),Lit=Carve(true);
    private static ModImage Carve(bool awake)
    {
        string[] rows=[
            "     ######     ",
            "   ##llllll##   ",
            "  #llbbbbbbll#  ",
            "  #lbaaaaaabs#  ",
            "  #laaaggaaass# ",
            "  #laggwwggas#  ",
            "  #lagwggwgas#  ",
            "  #laaggwggas#  ",
            "  #laaagGaaas#  ",
            "  #laaaaaaaas#  ",
            "  #laggggggas#  ",
            "  #laaaaaaaas#  ",
            "  #laggggaaas#  ",
            "  #laaaaaaaas#  ",
            "  #lbssssssbs#  ",
            " #llllllllllls# ",
            " #bssbbsbbbsss# ",
            "##ssbbbsssbbss##",
            "#ggssbbbbbssggg#",
            " ############## "];
        uint[] pixels=new uint[16*20];
        for(int i=0;i<pixels.Length;i++)
        {
            uint rgb=rows[i/16][i%16] switch {
                '#'=>0x201c29u,'l'=>0xc2b997u,'b'=>0x91826du,'a'=>0x534c53u,'s'=>0x393340u,
                'g'=>awake?0x87e6c9u:0xe6a252u,'w' or 'G'=>awake?0xf7fff4u:0xffe097u,_=>0u};
            if(rgb!=0)pixels[i]=0xff000000u|(rgb&255)<<16|rgb&0xff00|rgb>>16;
        }
        return new(16,20,pixels);
    }

    internal static void Draw(ScriptEvent stone,bool lit)
        =>Game.Graphics.DrawWorldStanding(lit?Lit:Dormant,0,stone.X*16,stone.Y*16-4,stone.Y*16+15);
}
