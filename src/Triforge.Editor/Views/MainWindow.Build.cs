using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Triforge.Api;
using Triforge.Editor.Controls;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class ShapeWindow
    {
        internal readonly bool BuildWorkspace;
        internal readonly Dictionary<int,Button> Catalog=[];
        internal readonly ComboBox BuildRegionPicker=Options(["Village",..RegionNames.Where(n=>n!="Village"),"All regions"]);
        private readonly List<Bitmap> _samples=[];
        private Bitmap _buildingGhost;
        private Control BuildCatalog()
        {
            var cards=new WrapPanel{ItemSpacing=4,LineSpacing=4};
            var pieces=new WrapPanel{ItemSpacing=4,LineSpacing=4,IsVisible=false};
            void Card(int type,string title)
            {
                var card=Catalog[type]=new Button{Content=title,Tag=title,Width=type>=26?116:84,Height=type>=26?84:65,Padding=new Thickness(2),
                    HorizontalContentAlignment=HorizontalAlignment.Center};
                card.Click+=(_,_)=>{
                    if((type<0 || !Building) && !ReadyToChangeTool())return;
                    Material.SelectedItem=type<0?"Bridges & tunnels":"Structures";
                    if(type<0)CrossTool.SelectedIndex=-1-type;else HouseTool.SelectedIndex=type;
                    RefreshGhost();_w._map.Focus();
                };
                (type>=13?pieces:cards).Children.Add(card);
            }
            Card(0,"House");Card(1,"Shop");Card(8,"Hut");Card(2,"Castle");Card(3,"Temple");Card(4,"Block");
            Card(-1,"Bridge");Card(-2,"Tunnel");
            var names=PieceNames;
            foreach(int kind in Enumerable.Range(13,names.Length).OrderBy(k=>IsWallNetwork(k)?-5:IsSmartPiece(k)?-4:k is 71 or 70 or 28 or 65?-3:k is >=72 and <=81?-2:0))
                Card(kind,names[kind-13]);
            var parts=new WrapPanel{ItemSpacing=4,LineSpacing=4};
            foreach(var (index,label) in new[]{(12,"Roof"),(7,"Finish"),(5,"Height"),(10,"Open interior")})
            {
                var part=Catalog[index]=new Button{Content=label};
                part.Click+=(_,_)=>{
                    if(!Building && !ReadyToChangeTool())return;
                    Material.SelectedItem="Structures";HouseTool.SelectedIndex=index;RefreshGhost();_w._map.Focus();
                };
                parts.Children.Add(part);
            }
            foreach(var picker in new[]{Material,HouseTool,Storeys,RoofChoice,EntryChoice,FinishChoice,CrossTool})
                picker.SelectionChanged+=(_,_)=>RefreshGhost();
            _size.ValueChanged+=(_,_)=>{if(Building && IsWallNetwork(HouseTool.SelectedIndex))RefreshGhost();};
            var mode=new Button{Content="Buildings"};
            var kit=PiecesTab=new Button{Content="Pieces"};
            var editing=Head("Edit building");
            var hint=Muted("Click to place or drag a footprint.");
            var sculpt=new Button{Content="Sculpt hills & ramps",HorizontalAlignment=HorizontalAlignment.Stretch};
            sculpt.Click+=(_,_)=>{
                if(!ReadyToChangeTool())return;
                Material.SelectedItem="Hills & ramps";RefreshGhost();_w._map.Focus();
            };
            ToolTip.SetTip(sculpt,"Create actual elevation, cliffs and traversable ramps with the existing terrain tool.");

            BuildRegionPicker.SelectedIndex=0;
            ToolTip.SetTip(BuildRegionPicker,"Choose the original region whose architecture and scenery you want to build with.");
            void Filter()
            {
                string region=BuildRegionPicker.SelectedItem as string??"Village";
                foreach(var (type,card) in Catalog.Where(c=>c.Key>=13))
                    card.IsVisible=region=="All regions" || PieceGroup(type)==region;
            }
            BuildRegionPicker.SelectionChanged+=(_,_)=>Filter();
            Filter();
            void Page(bool modular)
            {
                pieces.IsVisible=BuildRegionPicker.IsVisible=sculpt.IsVisible=modular;
                cards.IsVisible=editing.IsVisible=parts.IsVisible=!modular;
                hint.Text=modular?"Choose a region. Smart tools stretch native sections; right-drag to remove.":"Click to place or drag a footprint.";
                mode.Classes.Set("gold",!modular);kit.Classes.Set("gold",modular);
            }
            Page(false);
            kit.Click+=(_,_)=>{if(!Building && !ReadyToChangeTool())return;
                Material.SelectedItem="Structures";HouseTool.SelectedIndex=13;Page(true);RefreshGhost();};
            mode.Click+=(_,_)=>{if(Building && HouseTool.SelectedIndex>=13)HouseTool.SelectedIndex=0;Page(false);};
            HouseTool.SelectionChanged+=(_,_)=>{
                int type=HouseTool.SelectedIndex;Page(type>=13);
                if(type>=13 && BuildRegionPicker.SelectedItem is string r && r!="All regions" && r!=PieceGroup(type))
                    BuildRegionPicker.SelectedItem=PieceGroup(type);
            };
            return new StackPanel{Spacing=6,Children={Head("Build"),new StackPanel{Orientation=Orientation.Horizontal,Spacing=5,Children={mode,kit}},cards,BuildRegionPicker,sculpt,pieces,hint,editing,parts}};
        }
        private House Example(int tool,bool sample)
        {
            int kind=tool==8?0:tool;
            int width=kind==2?12:kind==3?8:6,depth=kind==2?7:kind==3?6:4;
            int floors=sample?1:Storeys.SelectedIndex+1;
            int finish=tool==8?2:sample || FinishChoice.SelectedIndex==9?0:FinishChoice.SelectedIndex;
            int roof=finish is 1 or 2?3:sample?1:Math.Max(1,RoofChoice.SelectedIndex);
            return new House(0,depth+2*(floors-1),width,depth,kind,floors,roof,sample || kind>=2?0:EntryChoice.SelectedIndex,"preview",finish);
        }
        private Bitmap HouseBitmap(House house)
        {
            var tiles=DrawBuilding(house);DressStructure(tiles,house,house.Finish);
            return SpriteBitmap(tiles,house.Width*16);
        }
        private static Bitmap SpriteBitmap(uint[] tiles,int width)
        {
            var pic=new Picture(width,tiles.Length/width);
            for(int i=0;i<tiles.Length;i++)
            {
                var c=tiles[i];if(c>>24<128)continue;
                pic.Bgra[i*4]=(byte)(c>>16);pic.Bgra[i*4+1]=(byte)(c>>8);
                pic.Bgra[i*4+2]=(byte)c;pic.Bgra[i*4+3]=255;
            }
            return Bitmaps.From(pic);
        }
        private void FillCatalog()
        {
            foreach(var (type,card) in Catalog)
            {
                if(type is 5 or 7 or 10 or 12)continue;
                var title=card.Tag as string??card.Content as string;
                Control symbol;
                if(type>=13 || type is 0 or 1 or 2 or 3 or 8)
                {
                    var pic=type>=13?PieceBitmap(type,true):HouseBitmap(Example(type,true));_samples.Add(pic);
                    symbol=new Image{Source=pic,Height=38,Width=type>=26?106:74,Stretch=Stretch.Uniform};
                    RenderOptions.SetBitmapInterpolationMode(symbol,BitmapInterpolationMode.None);
                }
                else symbol=Ui.Icon(type==-1?Ui.LayerUpper:type==-2?Ui.LayerLower:Ui.Grid,24,Ui.Gold);
                card.Content=new StackPanel{Children={symbol,new TextBlock{Text=title,HorizontalAlignment=HorizontalAlignment.Center,TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap,FontSize=12}}};
                if(type>=26)ToolTip.SetTip(card,title+" • "+PieceGroup(type)+" • "+(IsSmartPiece(type)?"Smart construction / drag to size":IsWallNetwork(type)?"Joins all four directions":IsRegionalArea(type)?"Paint area":RegionPart(type)?.Mode=="strip"?"Repeat section":"Complete footprint"));
            }
            RefreshGhost();
        }
        private void RefreshGhost()
        {
            if(!BuildWorkspace || _w.Shapes!=this)return;
            int tool=Building?HouseTool.SelectedIndex:Style=="Bridges & tunnels"?-1-CrossTool.SelectedIndex:-9;
            foreach(var (id,card) in Catalog)
                if(id==tool)card.Classes.Add("gold");else card.Classes.Remove("gold");
            _w._map.HidePlacedGhost=tool>=13;
            _w._map.Ghost=null;_buildingGhost?.Dispose();_buildingGhost=null;
            if(_masonry!=null && tool>=13)
            {
                _w._map.Ghost=_buildingGhost=PieceBitmap(tool,false);
                var (w,h,x,y)=Footprint(tool);
                if(IsWallNetwork(tool)){w=(int)_size.Value;h=w+2;x=w/2;y=h/2;}
                _w._map.GhostRect=new Rect(-16*x,-16*y,16*w,16*h);
            }
            else if(_masonry!=null && tool is 0 or 1 or 2 or 3 or 8)
            {
                var h=Example(tool,false);
                _w._map.Ghost=_buildingGhost=HouseBitmap(h);
                _w._map.GhostRect=new Rect(-(h.Width/2)*16,-h.Front*16,h.Width*16,(h.Front+1)*16);
            }
            _w._map.InvalidateVisual();
        }
        internal void ClearBuildingPreview()
        {
            if(!BuildWorkspace)return;
            _w._map.HidePlacedGhost=false;
            _w._map.Ghost=null;_buildingGhost?.Dispose();
            foreach(var image in _samples)image.Dispose();
        }
    }
}
