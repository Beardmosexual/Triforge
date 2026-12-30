using Avalonia;
using Triforge.Api;
using Triforge.Editor.Controls;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;

namespace Triforge.Editor;
internal static partial class SelfTest
{
    private static readonly int[] DarkTreeTiles=[2112,2113,2084,2085,2115,1960,1961,2109,2031,1967,1968,2074,1944,2041,2042,2092,1955,1981,1982,2396];
    private static void DarkArtTest(MainWindow w,string folder,string assets,Action<string> log)
    {
        var audit=GameEngine.Run(()=>{
            var matte=Game.Graphics.TilePixels((AreaId)0x40,1990,false).ToHashSet();
            var old=new uint[64*80];var native=new uint[64*80];var opaque=new uint[64*80];
            int erased=0,roots=0;
            for(int t=0;t<20;t++)
            {
                var raw=Game.Graphics.TilePixels((AreaId)0x40,DarkTreeTiles[t],false);
                var alpha=Game.Graphics.TilePixels((AreaId)0x40,DarkTreeTiles[t],true);
                for(int k=0;k<256;k++)
                {
                    int at=(t/4*16+k/16)*64+t%4*16+k%16;
                    opaque[at]=raw[k];native[at]=alpha[k];
                    if(!matte.Contains(raw[k]))old[at]=raw[k];
                    else if(alpha[k]!=0){erased++;if(t>=12)roots++;}
                }
            }
            return (old,native,opaque,erased,roots);
        });Pump(audit);
        var a=audit.Result;
        Png.Write(Path.Combine(folder,"tree-before-mask.png"),a.old,64,80);
        Png.Write(Path.Combine(folder,"tree-native-alpha.png"),a.native,64,80);
        Png.Write(Path.Combine(folder,"tree-native-opaque.png"),a.opaque,64,80);
        log($"AUDIT ground-color mask erases {a.erased} native opaque pixels, including {a.roots} in the lower two rows.");
        var tiles=GameEngine.Run(()=>{
            int[] areas=[0x40,0x43,0x70,0x5b,0x6c,0x7c];
            int[] ids=[52,1990,198,742,894,2558,225,226,218,53,201,54,527,877,878,884,885];
            var sheet=new uint[ids.Length*16*areas.Length*16];
            for(int y=0;y<areas.Length;y++)for(int x=0;x<ids.Length;x++)
            {
                var px=Game.Graphics.TilePixels((AreaId)areas[y],ids[x],false);
                for(int j=0;j<16;j++)Array.Copy(px,j*16,sheet,(y*16+j)*ids.Length*16+x*16,16);
            }
            return sheet;
        });Pump(tiles);
        Png.Write(Path.Combine(folder,"native-terrain-palette-audit.png"),tiles.Result,17*16,6*16);
        log("AUDIT palette rows: 40 Skull Woods,43 Death Mountain,70 Mire,5b ruins,6c field,7c swamp. Columns: 52,1990,198,742,894,2558,225,226,218,53,201,54,527,877,878,884,885.");
        DarkClassicTest(w,folder,assets,log);
    }
}
