using Avalonia;
using Triforge.Editor.Controls;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // The picture source for each journal state is immutable. Saving an edit
    // must not change the pixels available to a later Undo or Redo.
    private readonly List<string> _blendTemps=new();
    private string BlendTemp()
    {
        string name=Path.Combine(Path.GetTempPath(),"tf-blend-"+Guid.NewGuid().ToString("N")+".png");
        _blendTemps.Add(name);
        return name;
    }
    private void ReleaseBlends()
    {
        foreach(var path in _blendTemps)
            try { File.Delete(path); } catch(Exception e) when(e is IOException or UnauthorizedAccessException) { }
    }

    private sealed record SheetState(int Map,int Attached,int Generated,BookTileset Sheet,string Source);
    private void RestoreSheet(SheetState s)
    {
        var m=_project.Map(s.Map);
        if(m==null)return;
        m.Tileset=s.Attached;
        _project.Tilesets ??= new();
        int index=_project.Tilesets.FindIndex(t=>t.Id==s.Generated);
        if(s.Sheet==null)
        {
            if(index>=0)_project.Tilesets.RemoveAt(index);
            _tilesetSources.Remove(s.Generated);
        }
        else
        {
            if(index<0)_project.Tilesets.Add(s.Sheet);
            else _project.Tilesets[index]=s.Sheet;
            _tilesetSources[s.Generated]=s.Source;
        }
        _drawn.Remove((MapKind.Field,s.Map));
        _thumbs.Remove((MapKind.Field,s.Map));
    }

    private sealed record BlendChange(SheetState Before,SheetState After,int[,] Upper);
    private BlendChange PrepareBlend(ShapeWindow win)=>PrepareBlend(_open.Id,win.Existing,win.Extra,win._extraTypes)
        with {Upper=win.Canopy.Count==0?null:(int[,])UpperOf(OpenKey).Clone()};
    private BlendChange PrepareBlend(int mapId,List<uint[]> existing,List<uint[]> extra,Dictionary<int,int> extraTypes)
    {
        SheetState before=null,after=null;
        if(extra.Count>0)
        {
            var map=_project.Map(mapId);
            var sets=_project.Tilesets??new();
            var current=sets.FirstOrDefault(t=>t.Id==map.Tileset);
            bool extend=current!=null && current.Picture==$"{BookTileset.Folder}/blend-{map.Id}-{current.Id}.png"
                && !_project.Maps.Any(other=>other.Id!=map.Id && other.Tileset==current.Id);
            int id=extend?current.Id:sets.Select(t=>t.Id).DefaultIfEmpty().Max()+1;
            string saved=null;
            if(extend)
            {
                saved=TilesetFile(current);
                if(!_blendTemps.Contains(saved)) { var path=BlendTemp(); File.Copy(saved,path); saved=path; }
            }
            before=new(map.Id,map.Tileset,id,extend?current:null,saved);
            var pictures=existing.Concat(extra).ToList();
            int cols=Math.Min(32,pictures.Count),rows=(pictures.Count+cols-1)/cols;
            var pixels=new uint[cols*rows*256];
            var types=new int[cols*rows];
            if(current?.Types!=null) Array.Copy(current.Types,types,Math.Min(current.Types.Length,existing.Count));
            foreach(var (index,type) in extraTypes)types[index]=type;
            for(int i=0;i<pictures.Count;i++)
                for(int y=0;y<16;y++) Array.Copy(pictures[i],16*y,pixels,(i/cols*16+y)*cols*16+i%cols*16,16);
            string source=BlendTemp();
            Png.Write(source,pixels,cols*16,rows*16);
            var set=new BookTileset { Id=id,Name=extend?current.Name:"Terrain blends · "+map.Name,
                Picture=$"{BookTileset.Folder}/blend-{map.Id}-{id}.png", Types=types };
            after=new(map.Id,id,id,set,source);
        }
        return new(before,after,null);
    }

    internal sealed partial class ShapeWindow
    {
        internal readonly Dictionary<PixelPoint,int> Canopy=new();
        internal readonly List<uint[]> Extra=new();
        internal List<uint[]> Existing;
        private int[] _existingTypes;
        private readonly Dictionary<int,List<int>> _variants=new();
        private bool CustomField => _w._open.Kind==MapKind.Field && !_w.UpperPainting && !_w._worldBroken;
        private static int PixelKey(uint[] px)
        {
            uint h=2166136261;
            foreach(uint c in px) h=unchecked((h^c)*16777619);
            return (int)h;
        }
        private void IndexVariant(int hash,int index)
        {
            if(!_variants.TryGetValue(hash,out var list))_variants[hash]=list=new();
            list.Add(index);
        }
        internal readonly Dictionary<int,int> _extraTypes=new();
        private int Variant(uint[] px,int type=0)
        {
            if(Existing==null)
            {
                var map=_w._project.Map(_w._open.Id);
                var set=_w._project.Tilesets?.FirstOrDefault(t=>t.Id==map.Tileset);
                _existingTypes=set?.Types;
                Existing=set==null?new():CutTiles(_w.TilesetFile(set));
                if(map.Tileset!=0 && (Existing.Count==0 || (set?.Types?.Length??0)>Existing.Count))
                    throw new InvalidOperationException("This field's tileset is missing or incomplete. Restore it before blending.");
            }
            if(_variants.Count==0)
            {
                var set=_w._project.Tilesets?.FirstOrDefault(t=>t.Id==_w._project.Map(_w._open.Id).Tileset);
                for(int i=0;i<Existing.Count;i++)
                    IndexVariant(HashCode.Combine(PixelKey(Existing[i]),set?.Types?.ElementAtOrDefault(i)??0),i);
                // A restored terrain preview already has a sheet prefix. Reuse
                // identical tiles only when their collision types also match.
                for(int i=0;i<Extra.Count;i++)
                    IndexVariant(HashCode.Combine(PixelKey(Extra[i]),_extraTypes.GetValueOrDefault(Existing.Count+i)),Existing.Count+i);
            }
            int hash=HashCode.Combine(PixelKey(px),type);
            if(_variants.TryGetValue(hash,out var matches))foreach(int i in matches)
            {
                int existingType=i<Existing.Count?_existingTypes?.ElementAtOrDefault(i)??0:_extraTypes.GetValueOrDefault(i);
                if(existingType!=type)continue;
                var candidate=i<Existing.Count?Existing[i]:Extra[i-Existing.Count];
                if(candidate.AsSpan().SequenceEqual(px))return BookMap.OwnBase+i;
            }
            int index=Existing.Count+Extra.Count;
            // A temporary world is split and checked against the format limit per exported sheet in WriteRegion.
            if(index>=16384 && !_worldCanvas)throw new InvalidOperationException("The blend sheet is full. Use a simpler shape or switch off custom blends.");
            IndexVariant(hash,index);
            if(type!=0)_extraTypes[index]=type;
            Extra.Add(px);
            TerrainPictures[BookMap.OwnBase+index]=px;
            return BookMap.OwnBase+index;
        }
    }
}
