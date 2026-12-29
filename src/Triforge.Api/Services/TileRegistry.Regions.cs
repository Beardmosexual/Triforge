using System;
using System.Collections.Generic;
using Triforge.Modding;
using Triforge.Snes;

namespace Triforge.Api;

public sealed partial class TileRegistry
{
    // Cache only the fringe of the field in use. References to the neighbor's
    // own upper tiles keep animating. Never write to the collision dictionaries.
    private Dictionary<long,Ppu.ExtBgTile>[] _extended;
    private readonly List<(int Layer,long Key)> _fringe=new();
    private readonly HashSet<(int X,int Y)> _strips=new();
    private readonly Dictionary<(int Look,int Tile),Ppu.ExtBgTile[]> _baseArt=new();

    private void ClearNeighbors()
    {
        if(_extended==null)return;
        foreach(var (layer,key) in _fringe)_extended[layer].Remove(key);
        _strips.Clear();
        _fringe.Clear();
        _extended=null;
    }

    private Ppu.ExtBgTile[] GroundArt(int look,int tile)
    {
        if(_baseArt.TryGetValue((look,tile),out var art))return art;
        var image=new ModImage(16,16,Game.Graphics.TilePixels((AreaId)look,tile,false));
        art=new Ppu.ExtBgTile[4];
        for(int q=0;q<4;q++)
        {
            var pixels=new ushort[64];
            for(int j=0;j<8;j++)
                Array.Copy(image.Pixels.Pixels,(q>>1)*128+(q&1)*8+j*16,pixels,j*8,8);
            art[q]=new(){Pixels=pixels};
        }
        return _baseArt[(look,tile)]=art;
    }

    private void DrawNeighbors(Dictionary<long,Ppu.ExtBgTile>[] maps)
    {
        if(_extended!=maps){ClearNeighbors();_extended=maps;}
        if(Triforge.ZeldaGame.ZeldaRtl.RegionView is not {} camera)return;
        int cx=camera.X+128,cy=camera.Y+112;
        int reachX=RegionScroll.Reach,reachY=288;
        foreach(var n in RegionScroll.Visible)
        {
            int w=n.Map.Width*16,h=n.Map.Height*16;
            int left=Math.Max(0,cx-n.X-reachX),top=Math.Max(0,cy-n.Y-reachY);
            int right=Math.Min(w,cx-n.X+reachX),bottom=Math.Min(h,cy-n.Y+reachY);
            if(left>=right || top>=bottom)continue;
            s_outPictures.TryGetValue((n.World,false),out var layers);
            for(int sy=top&~63;sy<bottom;sy+=64)
            for(int sx=left&~63;sx<right;sx+=64)
            {
                if(!_strips.Add((n.X+sx,n.Y+sy)))continue;
                for(int y=sy;y<Math.Min(h,sy+64);y+=8)
                for(int x=sx;x<Math.Min(w,sx+64);x+=8)
                {
                    long src=Ppu.ExtBgKey(x>>3,y>>3);
                    long dst=Ppu.ExtBgKey((n.X+x)>>3,(n.Y+y)>>3);
                    var ground=layers?[1].GetValueOrDefault(src);
                    if(ground==null && n.World.Tiles[0].TryGetValue((y>>4)*256+(x>>4),out var id))
                        ground=GroundArt(n.Map.Look,id)[(y>>3&1)*2+(x>>3&1)];
                    if(ground!=null && maps[1].TryAdd(dst,ground))_fringe.Add((1,dst));
                    if(layers?[0].GetValueOrDefault(src) is {} upper && maps[0].TryAdd(dst,upper))
                        _fringe.Add((0,dst));
                }
            }
        }
    }
}
