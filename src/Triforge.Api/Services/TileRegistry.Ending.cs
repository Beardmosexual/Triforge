using System;
using Triforge.Snes;
namespace Triforge.Api;

public sealed partial class TileRegistry
{
    // Read the real, already-resolved field. Top layers include trees, roofs,
    // animated banks and any changes the player's actions applied to the map.
    internal uint[] EndingPicture(ModWorld world,int look,int left,int top,int width,int height)
    {
        var result=new uint[width*height];
        Array.Fill(result,0xff322039u);
        s_outPictures.TryGetValue((world,false),out var layers);
        for(int y=0;y<height;y+=8)for(int x=0;x<width;x+=8){
            int u=left+x,v=top+y;
            long key=Ppu.ExtBgKey(u>>3,v>>3);
            Ppu.ExtBgTile ground=null,upper=null;
            if(layers!=null){
                layers[1].TryGetValue(key,out ground);layers[0].TryGetValue(key,out upper);
            }
            if(ground==null && world.Tiles[0].TryGetValue((v>>4)*256+(u>>4),out var tile))
                ground=GroundArt(look,tile)[(v>>3&1)*2+(u>>3&1)];
            for(int j=0;j<8 && y+j<height;j++)for(int i=0;i<8 && x+i<width;i++){
                int n=j*8+i,c=upper?.Pixels[n]??0;
                if((c&32768)==0)c=ground?.Pixels[n]??0;
                if((c&32768)==0)continue;
                result[(y+j)*width+x+i]=0xff000000u|(uint)((c&31)*255/31|((c>>5&31)*255/31)<<8|((c>>10&31)*255/31)<<16);
            }
        }
        return result;
    }
}