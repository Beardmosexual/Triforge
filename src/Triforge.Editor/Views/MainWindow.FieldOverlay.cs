using Avalonia;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // The native editor keeps one upper slot. A grove stamp can share it
    // with the bank or cliff still recorded in the lower layer's metadata.
    private DecorBook.Mark FieldMark(PixelPoint p,int layer)
    {
        if(_open?.Kind!=MapKind.Field || !_work.TryGetValue(OpenKey,out var grid) ||
            (uint)p.Y>=grid.GetLength(0) || (uint)p.X>=grid.GetLength(1))return null;
        string key=$"{OpenKey}/{layer}/{grid.GetLength(1)}/{grid.GetLength(0)}";
        var m=_decor.Depth.GetValueOrDefault(key)?.GetValueOrDefault((p.Y<<16)|p.X);
        return layer==0 && grid[p.Y,p.X]!=m?.Tile?null:m;
    }

    private bool Raised(PixelPoint p,int id,ShapeWindow preview=null)
    {
        if(_open?.Kind!=MapKind.Field || !FieldArt.Scenery(id))return false;
        var m=UpperPainting && preview!=null && preview.Output.TryGetValue(p,out var fresh)?fresh:FieldMark(p,1);
        return m?.Tile==id && m.Foot>0 && m.Stamp!=null;
    }

    private int UnderStamp(PixelPoint p,ShapeWindow preview=null)
    {
        var m=!UpperPainting && preview!=null && preview.Output.TryGetValue(p,out var fresh)?fresh:FieldMark(p,0);
        return m==null?-1:m.Detail>=0?m.Detail:m.Crown;
    }

    private uint[] FieldPixels(PixelPoint p,int id,ShapeWindow preview=null)
    {
        uint[] Get(int tile)=>preview?.TerrainPictures.GetValueOrDefault(tile)??UpperPixels(tile);
        var original=Get(id);
        if(original==null || !Raised(p,id,preview))return original;
        var back=Get(UnderStamp(p,preview));
        var art=back==null?new uint[256]:(uint[])back.Clone();
        var grass=_openPicture.TilePictures.GetValueOrDefault(52);
        uint matte=grass!=null?grass[0]:0;
        for(int i=0;i<256;i++)
            if(original[i]>>24>=128 && original[i]!=matte)art[i]=original[i];
        return art;
    }
}
