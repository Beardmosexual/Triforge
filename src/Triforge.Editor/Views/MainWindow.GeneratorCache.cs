using Avalonia;
using Triforge.Editor.Engine;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class ShapeWindow
    {
        // A tile number is only meaningful with the exact sheet that produced it.
        // Keep the marks, sheet and collision types together. Pixel buffers are
        // immutable here. Shore motion writes to a separate display picture.
        private sealed class PreviewLayer(ShapeWindow owner)
        {
            private readonly Dictionary<PixelPoint,DecorBook.Mark> _marks=new(owner.Output);
            private readonly Dictionary<PixelPoint,int> _upper=new(owner.Canopy);
            private readonly Dictionary<int,uint[]> _art=new(owner.TerrainPictures);
            private readonly Dictionary<int,int> _types=new(owner._extraTypes);
            private readonly uint[][] _tiles=owner.Extra.ToArray();
            private readonly ushort[][] _words=owner.NewTiles.ToArray();
            private readonly int _falls=owner._fallCount;
            private readonly int _regions=owner.OpenRegions;
            private readonly string _summary=owner.RouteSummary;
            private readonly PixelPoint[] _isolatedCells=owner._isolated.ToArray();

            internal void Restore(ShapeWindow w)
            {
                foreach(var (p,m) in _marks)w.Output.Add(p,m);
                foreach(var (p,id) in _upper)w.Canopy.Add(p,id);
                foreach(var (id,px) in _art)w.TerrainPictures.Add(id,px);
                foreach(var (id,type) in _types)w._extraTypes.Add(id,type);
                w.Extra.AddRange(_tiles);
                w.NewTiles.AddRange(_words);
                w._fallCount=_falls;w.OpenRegions=_regions;w.RouteSummary=_summary;
                w._isolated.Clear();w._isolated.UnionWith(_isolatedCells);
            }
        }

        private PreviewLayer _finishedLayer,_landLayer;
        private int[] _landKey;
        internal int ReusedLand,ReusedPreview;
        private bool CanReuse=>Studio && !ResetHeights && !ResetTerrain;
        private int[] PreviewKey()=>[(int)(WildSeed.Value??0),Climate.SelectedIndex,BankStyle.SelectedIndex,ClassicDark?1:0,
            HillsEnabled?1:0,ResetHeights?1:0,ResetTerrain?1:0,Routing?1:0,Cascades?1:0,
            SpanSaved.IsChecked==true?1:0,RegionalGeneration.SelectedIndex,RegionalDensity,..Dials.Select(d=>Dial(d.name))];

        private int[] TerrainKey(int[] settings)
        {
            var key=new int[settings.Length+Sections.Length];
            settings.CopyTo(key,0);
            for(int i=0;i<Sections.Length;i++)key[settings.Length+i]=Frozen(Sections[i])?1:0;
            // Vines and minerals in the fen can attach to a cliff face, so
            // those controls still require the ledge art to be drawn again.
            for(int i=0;i<Dials.Length;i++)
                if(Dials[i].name is "Tree density" or "Saplings" or "Tree spacing" or "Clustering" or
                    "Flowers" or "Underbrush" or "Rocks" or "Spacing")
                    key[settings.Length-Dials.Length+i]=0;
            return key;
        }

        private int NextPreviewDelay()
        {
            if(Comparing)return 1;
            if(!CanReuse || _lastWorld==null)return 48;
            var key=PreviewKey();
            if(key.SequenceEqual(_lastSettings))return 1;
            return _landKey!=null && TerrainKey(key).SequenceEqual(_landKey)?16:48;
        }
    }
}
