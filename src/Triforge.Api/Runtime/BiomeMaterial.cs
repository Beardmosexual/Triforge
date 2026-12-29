using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Triforge.Modding;

/// <summary>Aza's original regional floor recipes. Native donors are identified by look/tile numbers only;
/// the user's own game data supplies every texture. No surface image is written to disk.</summary>
internal static class BiomeMaterial
{
    private const int Stone=2,Upland=3,Marsh=4,Reeds=5,Dunes=6,Sand=7,Woods=8,Glade=9;
    internal static readonly (int Look,int Tile)[] Sources =
    {
        (3,198),(3,52),(60,742),(51,894),(48,1767),(48,1710),(0,4),
        (0,52),(0,53),(60,748),(60,749),(48,1710),(3,201),(59,450),
        (0x40,52),(0x40,1990),(0x43,198),(0x70,742),(0x7c,894),(0x5b,2558),(0x40,225),
        (0x40,226),(0x40,218),(0x40,53),(0x40,198),(0x43,52),(0x43,201),(0x6c,54),
        (0x40,2112),(0x40,2113),(0x40,2084),(0x40,2085),(0x40,2115),(0x40,1960),(0x40,1961),
        (0x40,2109),(0x40,2031),(0x40,1967),(0x40,1968),(0x40,2074),(0x40,1944),(0x40,2041),
        (0x40,2042),(0x40,2092),(0x40,1955),(0x40,1981),(0x40,1982),(0x40,2396),(44,52),
        (44,527),(44,877),(44,878),(44,884),(44,885),(44,550),(44,551),
        (44,552),(44,553)
    };

    private sealed class DonorArt(Func<int,int,uint[]> source)
    {
        private readonly Dictionary<int,uint[]> cache=new();
        internal uint[] this[int i]
        {
            get
            {
                if(cache.TryGetValue(i,out var known))return known;
                var pair=Sources[i];var px=source(pair.Look,pair.Tile);
                if(px?.Length!=256)throw new InvalidDataException("A local biome texture is unavailable.");
                return cache[i]=i==11?px.Reverse().ToArray():px;
            }
        }
    }

    internal static uint[] Render(int kind,int v,Func<int,int,uint[]> source)
    {
        if(kind is <2 or >15 || v is <0 or >255)throw new InvalidDataException("Unknown biome material or variation.");
        var art=new DonorArt(source);
        if(kind is >=10 and <=15)return ShadowFloor(kind,v,art);
        if((kind==Stone && v<62) || (kind==Marsh && v>184) || (kind==Dunes && v<52))return RegionAccent(kind,v%6,art);
        if(kind==Marsh && v<75)return art[v<35?9:10];
        if(kind==Sand && v<45)return art[11];
        if(kind==Glade && v<48)return art[8];
        if(kind==Woods && v<42 || kind==Upland && v<41)
        {
            uint grass=art[7][0],baseColor=art[kind-Stone][0];
            return art[8].Select(c=>c==grass?baseColor:Shade(baseColor,74)).ToArray();
        }
        return art[kind-Stone].ToArray();
    }

    private static int Fleck(int x,int y,int n=0)=>RegionMaterial.Fleck(x,y,n);
    private static int ValueOf(uint c)=>(int)((c&255)*3+(c>>8&255)*6+(c>>16&255))/10;
    private static uint Gem(uint rgb)=>0xff000000 | (rgb&0xf80000)>>16 | (rgb&0xf800) | (rgb&0xf8)<<16;
    private static uint Shade(uint c,int n)
    {
        uint Adjust(int shift)=>(uint)Math.Clamp((int)((c>>shift)&255)*n/100,0,255)<<shift;
        return 0xff000000u|Adjust(0)|Adjust(8)|Adjust(16);
    }

    private static uint[] RegionAccent(int kind,int variant, DonorArt art)
    {
        var pixels=(uint[])art[kind-Stone].Clone();
        for(int y=1;y<15;y++)for(int x=1;x<15;x++)
        {
            int i=16*y+x,grain=Fleck(x,y,variant);
            int dx=x-6-variant%4,dy=y-7-(variant>>1)%3;
            if(kind==Stone)
            {
                // Small exposed strata, shaded on the lower lip.
                int a=Math.Abs(2*dx+dy)+Math.Abs(4*dy);
                int b=Math.Abs(3*(dx-4))+Math.Abs(5*(dy+4));
                int r=Math.Min(a-10,b-5);
                if(r<1)pixels[i]=Tint(pixels[i],art[12][i],dy>0?72:46);
                else if(r<4)pixels[i]=Shade(pixels[i],dy>=0?75:120);
                else if(r<9 && grain>230)pixels[i]=Shade(pixels[i],81);
            }
            else if(kind==Marsh)
            {
                int r=Math.Abs(dx)*2+Math.Abs(3*dy+dx/2);
                if(r<9+grain%3)pixels[i]=Tint(art[13][i],art[3][i],65);
                else if(r<13+grain%3)pixels[i]=Tint(pixels[i],art[13][i],40);
            }
            else if(kind==Dunes && Math.Abs(dx)+Math.Abs(dy)<6+grain%2)
                pixels[i]=Tint(pixels[i],art[5][i],grain<185?39:70);
        }
        return pixels;
    }

    private static uint[] ShadowFloor(int kind,int variant, DonorArt src)
    {
        int v=variant%9;
        var native=src[kind switch {10=>v==0?15:14,11=>16,12=>17,13=>19,_=>24}];
        var tile=new uint[256];
        for(int i=0;i<256;i++)
        {
            uint c=native[i];
            // Use the local 16-pixel textures, including the Dark World's
            // special grass, reed and masonry patterns, in dusky palettes.
            if(kind==10 && v is 2 or 6 && src[23][i]!=src[14][0])c=src[23][i];
            if(kind==12 && v<3 && src[23][i]!=src[14][0])c=src[18][i];
            tile[i]=kind switch {
                10=>Tint(Shade(c,85),Gem(0x182840),48),
                11=>Tint(c,Gem(0x302040),42),
                12=>Tint(Shade(c,82),Gem(0x103048),54),
                13=>Tint(Shade(c,83),Gem(0x503848),45),
                15=>Tint(Shade(c,65),Gem(0x482030),58),
                _=>Tint(Shade(c,72),Gem(0x382060),68)};
            if(kind==15 && v is 0 or 4 or 6)
            {
                int x=i%16,y=i/16;
                int chip=(v==4?15-x:x)+(v==6?15-y:y)*16;
                if(src[16][chip]!=src[16][0] && Math.Abs(x-7)+Math.Abs(y-8)<8)
                    tile[i]=Tint(tile[i],Gem(0xb84018),v==0?56:29);
            }
            if(kind==14 && src[16][i]!=src[16][0] && v<4)
                tile[i]=Tint(tile[i],Gem(0x785098),32);
        }
        if(kind==14)
        {
            // Low drifts of mineral gravel and wisps of lichen, using
            // the game's existing chips and tiny native sprig.
            var pattern=src[54+v%4];
            for(int y=2;y<14;y++)for(int x=2;x<14;x++)
            {
                int k=16*y+x;
                if(v is 2 or 6 && src[23][k]!=src[14][0])
                    tile[k]=Tint(tile[k],Gem(y>9?0x282040u:0x507880u),65);
                else if(v is 0 or 3 or 7 && pattern[k]!=src[48][0] &&
                    Math.Abs(x-7)+Math.Abs(y-8)<6 && (x+y*2+v)%5<2)
                    tile[k]=Tint(tile[k],Gem(0xa080b8),ValueOf(pattern[k])<75?14:33);
            }
        }
        return tile;
    }

    private static uint Tint(uint a,uint b,int amount)
    {
        // Stay on the 5-bit colour steps used by the source palettes.
        uint C(int s)
        {
            int n=((int)(a>>s&255)*(100-amount)+(int)(b>>s&255)*amount+50)/100;
            return (uint)(n&248|n>>5)<<s;
        }
        return 0xff000000|C(0)|C(8)|C(16);
    }
}
