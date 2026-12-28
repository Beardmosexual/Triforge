using Triforge.Api;

namespace Triforge.Modding;

// Six small, tile-aligned targets. The road, the key room, the guardian
// shield and the editor preview use the same palette and silhouettes.
internal static partial class RoadArt
{
    internal static ModImage Guard=>ArsenalArt.Guard;
    private static ModImage ArsenalMark(ItemId tool,int frame)=>ArsenalArt.Mark(tool,frame);
    private static class ArsenalArt
    {
        internal static readonly ModImage Guard=Carve(
            ".......00.......",".....009900.....","...0099AA9900...","..099555555990..",
            "..095011110590..","..09517AA71590..","..0851AAAA1580..","..07517AA71570..",
            "..075117711570..","...0751111570...","...0675115760...","....06755760....",
            ".....066660.....","......0110......",".......00.......");
        private static readonly ModImage Bullseye=Carve(
            ".....000000.....","...0055555400...","..054AAAAAA430..",".054AABBBBAA430.",
            ".04ABBBCCBBBA30.","04ABBCAAAACBBA20","04ABCAABBAACBA20","04ABCA9EEAACBA20",
            "03ABCABBBBACBA20","03ABCAABBAACBA20","02ABBCAAAACBBA10",".03ABBBBBBBBA10.",
            ".023AAAAAAAA210.","..012333332110..","...0011111100...",".....000000.....");
        private static readonly ModImage Fracture=Carve(
            "....00000000....","..00999A099900..",".09889800988870.","0998880088888870",
            "0988870888777880","0877700088777870","0878777000888770","0777778870088770",
            "0777877700087770","0677787007000770","0677770077770070","0666700777666000",
            "0666007666666600","0160066666666610",".00011111111110.","..000000000000..");
        private static readonly ModImage Crystal=Ice();
        private static ModImage Ice()
        {
            var block=Carve(
                "..000000000000..",".09EE9EEEE99990.","09EE999EE9999800","0EE999EE99988870",
                "0E999EE999888870","0999EE9998888E70","099EE9998888E870","09EE9998888E8870",
                "0EE9998888E88870","0E9998888E888870","09998888E8888870","0898888E88888770",
                "078888E888877760","0777777777766660",".06666666666660.","..000000000000..");
            var p=block.GetPixels();
            for(int i=0;i<p.Length;i++)p[i]=p[i]==Colors[9]?Ink(0x9de7ed):p[i]==Colors[8]?Ink(0x579dd9):
                p[i]==Colors[7]?Ink(0x39579e):p[i]==Colors[6]?Ink(0x293468):p[i];
            return new(16,16,p);
        }
        private static readonly ModImage Plate=Carve(
            "..000000000000..",".09999999999980.","0987777777777860","0871111111111760",
            "0871000000001760","08710BBBBBB01760","08710BCAACB01760","08710BCAACB01760",
            "08710BCCCCB01760","08710BBBBBB01760","0871000000001760","0871111111111760",
            "0766666666666670","0666666666666610",".01111111111110.","..000000000000..");
        private static readonly ModImage[] Rotor=[
            Carve("......0000......",".....055540.....",".....034430.....",".....023320.....",
                  ".....012210.....",".00000000000000.","0532108888012350","0543209AA9043450",
                  "0543207887023440","0432106666012330",".00000000000000.",".....012210.....",
                  ".....023320.....",".....034430.....",".....044430.....","......0000......"),
            Carve("................","..0000....0000..",".055540..045550.",".054320..023450.",
                  ".04331000013340.",".03210888801230.","..00009AA90000..","....00788700....",
                  "....00666600....","..000000000000..",".03210000001230.",".043310..013340.",
                  ".054320..023450.",".055540..045550.","..0000....0000..","................")];
        private static readonly ModImage[] Hearth=[Burn(0),Burn(1)];
        private static ModImage Burn(int frame)
        {
            var pixels=new uint[256];
            var bowl=Bowl.GetPixels();
            System.Array.Copy(bowl,0,pixels,16*6,16*10);
            var fire=Fire[frame].GetPixels();
            for(int i=0;i<fire.Length;i++)if(fire[i]!=0)pixels[i]=fire[i];
            return new(16,16,pixels);
        }
        internal static ModImage Mark(ItemId tool,int frame)=>tool switch
        {
            ItemId.Bow=>Bullseye,ItemId.Bombs=>Fracture,ItemId.FireRod=>Crystal,ItemId.IceRod=>Hearth[frame],
            ItemId.CaneOfSomaria=>Plate,ItemId.Boomerang=>Rotor[frame],_=>null
        };
    }
}
