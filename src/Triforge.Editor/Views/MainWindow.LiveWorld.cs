using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Triforge.Editor.Engine;
using Triforge.Editor.Controls;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class ShapeWindow
    {
        // Sample the same two layers as PreviewRegion, without allocating a
        // 10240 x 10240 bitmap or collision masks for a large atlas.
        internal async Task<Picture> TerrainThumbnail(Continent land,Action check)
        {
            int size=Math.Clamp(1920/Math.Max(land.Width,land.Height),2,16);
            var pic=new Picture(land.Width*size,land.Height*size);
            uint[] Pixels(int id)=>id>=BookMap.OwnBase?Extra[id-BookMap.OwnBase]:ArtFor(id);
            int[] sample=Enumerable.Range(0,size).Select(i=>(2*i+1)*8/size).ToArray();
            for(int y=0;y<land.Height;y++)
            {
                if(y%16==0)
                {
                    await Dispatcher.UIThread.InvokeAsync(()=>{},DispatcherPriority.Background);
                    check();
                }
                for(int x=0;x<land.Width;x++)
                {
                    var m=Output[new(x,y)];
                    var floor=Pixels(m.Tile);
                    int above=m.Cascade?.Art??(m.Detail>=0?m.Detail:m.Crown);
                    var top=above<0?null:Pixels(above);
                    for(int j=0;j<size;j++)
                    {
                        int dst=((y*size+j)*pic.Width+x*size)*4;
                        for(int i=0;i<size;i++)
                        {
                            int k=sample[j]*16+sample[i];
                            uint c=top!=null && top[k]>>24>=128?top[k]:floor[k];
                            pic.Bgra[dst++]=(byte)(c>>16);
                            pic.Bgra[dst++]=(byte)(c>>8);
                            pic.Bgra[dst++]=(byte)c;
                            pic.Bgra[dst++]=255;
                        }
                    }
                }
            }
            return pic;
        }
    }

    internal sealed partial class ContinentWindow
    {
        internal readonly CheckBox LiveTerrain=new(){Content="Live terrain",IsChecked=true,Margin=new Thickness(0,0,12,0)};
        internal readonly Image TerrainImage=new(){Stretch=Avalonia.Media.Stretch.Uniform};
        internal Continent RenderedLand;
        internal Task LiveDrawing=Task.CompletedTask;
        internal string LiveState=>$"Ready={Generate.IsEnabled}, pending={_sliderPending}, drawing={_liveWorking}, revision={_liveRevision}, {_liveLegend.Text}";
        private bool _liveClosed,_liveWorking;
        private int _liveRevision;
        private readonly TextBlock _liveLegend=new(){TextWrapping=Avalonia.Media.TextWrapping.Wrap,FontSize=13};
        private readonly Dictionary<bool,WorldArtSource> _worldSources=new();

        private void ReplaceImage(Picture pic)
        {
            var old=TerrainImage.Source as WriteableBitmap;
            TerrainImage.Source=Bitmaps.From(pic);
            old?.Dispose();
        }

        private void ScheduleTerrain(MainWindow owner,Picture plan)
        {
            _liveRevision++;
            if(!LiveTerrain.IsChecked.GetValueOrDefault() || RenderedLand==null ||
                RenderedLand.Dark!=Shown.Dark || RenderedLand.Width!=Shown.Width || RenderedLand.Height!=Shown.Height)
            {
                RenderedLand=null;
                ReplaceImage(plan);
            }
            if(LiveTerrain.IsChecked!=true)return;
            _liveLegend.Text=RenderedLand==null?"Drawing terrain…":"Updating terrain…";
            if(!_liveWorking)LiveDrawing=RenderLatest(owner);
        }

        private async Task RenderLatest(MainWindow owner)
        {
            _liveWorking=true;
            try
            {
                // One renderer per dialog. Only keep the latest pending request.
                while(!_liveClosed && LiveTerrain.IsChecked==true && !Busy)
                {
                    await Task.Delay(55);
                    if(_liveClosed || LiveTerrain.IsChecked!=true || Busy)return;
                    int version=_liveRevision;
                    var target=Shown;
                    void Check()
                    {
                        if(_liveClosed || Busy || LiveTerrain.IsChecked!=true || version!=_liveRevision)
                            throw new OperationCanceledException();
                    }
                    ShapeWindow canvas=null;
                    try
                    {
                        var copy=target.CopyLand(target.Seed);
                        copy.Forest.UnionWith(target.Forest);
                        copy.Bare.UnionWith(target.Bare);
                        canvas=new ShapeWindow(owner,studio:true,continent:copy);
                        if(!_worldSources.TryGetValue(copy.Dark,out var source))
                            _worldSources[copy.Dark]=source=new();
                        await canvas.DrawContinent(copy,(int)_scenery.Value,_=>Check(),source:source);
                        Check();
                        var image=await canvas.TerrainThumbnail(copy,Check);
                        Check();
                        ReplaceImage(image);
                        RenderedLand=target;
                        _liveLegend.Text=_sliderPending?"Updating terrain…":(target.Dark?"Dark World":"Light World")+" terrain   ·   Inspect & paint to zoom or sketch. Turn off Live terrain for planning markers.";
                        return;
                    }
                    catch(OperationCanceledException) when(version!=_liveRevision || _liveClosed || Busy || LiveTerrain.IsChecked!=true){}
                    catch(Exception error)
                    {
                        if(version!=_liveRevision)continue;
                        _liveLegend.Text="Preview unavailable. "+error.Message;
                        return;
                    }
                    finally{canvas?.CanvasMap.Bitmap?.Dispose();canvas?.Close();}
                }
            }
            finally{_liveWorking=false;}
        }
    }

    // Only immutable source art survives a render. No generated tiles or
    // project state are shared between renderers or across world palettes.
    internal sealed class WorldArtSource
    {
        internal (byte[][] Squares,uint[][] Colors)? Atlas;
        internal uint[][] Regions;
    }
}
