using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Triforge.Api;
using Triforge.Editor.Controls;
using Triforge.Editor.Engine;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class ShapeWindow
    {
        private void FurnitureHint()
        {
            string name=Furniture.SelectedItem as string;
            var kit=HomeKits.GetValueOrDefault(name??"");
            _note.Text=kit?.Group switch{
                "Walls"=>"Click along the top wall to hang a piece. Stairs and doorways stay clear.",
                "Rugs"=>"Click bare floor to lay a rug. Click an existing rug to change the weave. The runner stays walkable.",
                _ when name=="Clear furniture"=>"Touch any part of a set to remove it, including its matching trim.",
                _ when name=="Mix furniture"=>"Draw a space to arrange furniture. Shuffle tries another layout.",
                _=>kit==null?"Click once or drag to repeat.":$"{kit.Width} × {kit.Height} cells  ·  Click once or drag to repeat."};
        }

        // Icons are assembled from the current room's native graphics. Only
        // request them for the domestic pack, once per paint window.
        internal Task TrayReady=Task.CompletedTask;
        internal readonly Dictionary<string,Button> KitButtons=new();
        private void BuildKitTray()
        {
            var tray=new WrapPanel{Orientation=Orientation.Horizontal};
            var tabs=new StackPanel{Orientation=Orientation.Horizontal,Spacing=4};
            var choices=new Dictionary<string,Button>();
            var images=new List<IDisposable>();
            bool closed=false;
            string page="Sets";
            void Show(string group)
            {
                page=group;
                foreach(var pair in choices)pair.Value.Foreground=pair.Key==page?Ui.Gold:Ui.Muted;
                tray.Children.Clear();
                foreach(var pair in KitButtons)
                {
                    if(HomeKits[pair.Key].Group!=page)continue;
                    pair.Value.BorderBrush=Equals(Furniture.SelectedItem,pair.Key)?Ui.Gold:Brushes.Transparent;
                    tray.Children.Add(pair.Value);
                }
            }
            foreach(string group in new[]{"Sets","Pieces","Rugs","Walls"})
            {
                var tab=ActionButton(group,()=>Show(group));
                tab.Padding=new Thickness(8,5);tab.FontSize=13;
                choices.Add(group,tab);tabs.Children.Add(tab);
            }
            Furniture.SelectionChanged+=(_,_)=>{
                if(Furnishing)FurnitureHint();
                Show(HomeKits.GetValueOrDefault(Furniture.SelectedItem as string??"")?.Group??page);
            };
            _kitTray.Children.Add(tabs);_kitTray.Children.Add(tray);
            Closed+=(_,_)=>{closed=true;foreach(var bmp in images)bmp.Dispose();};
            int id=_w._open.Id;
            var header=_w._props.Header(id);
            int floor=_w._ro.Get(id).FloorByte;
            async Task Draw()
            {
                try
                {
                    var icons=await GameEngine.Run(()=>
                    {
                        Game.Graphics.UseLook(id,header,floor);
                        var result=new Dictionary<string,Picture>();
                        foreach(var kit in HomeKits.Values)
                        {
                            var icon=new Picture(kit.Width*8,kit.Height*8);
                            foreach(var part in kit.Parts)
                            {
                                var p=Game.Graphics.Object(id,part.Family,part.Id,part.SizeX,part.SizeY,0);
                                if(p.IsEmpty)continue;
                                for(int y=0;y<p.H*8;y++)for(int x=0;x<p.W*8;x++)
                                {
                                    int u=(p.X0+part.X)*8+x,v=(p.Y0+part.Y)*8+y;
                                    if((uint)u>=icon.Width || (uint)v>=icon.Height)continue;
                                    uint c=p.Rgba[y*p.W*8+x];if(c==0)continue;
                                    int j=(v*icon.Width+u)*4;
                                    icon.Bgra[j]=(byte)(c>>16);icon.Bgra[j+1]=(byte)(c>>8);
                                    icon.Bgra[j+2]=(byte)c;icon.Bgra[j+3]=255;
                                }
                            }
                            result.Add(kit.Name,icon);
                        }
                        return result;
                    });
                    if(closed)return;
                    foreach(var (name,pic) in icons)
                    {
                        var bmp=Bitmaps.From(pic);images.Add(bmp);
                        var button=ActionButton("",()=>Furniture.SelectedItem=name);
                        button.Content=Fitted(bmp,pic.Width,pic.Height,36);
                        button.Padding=new Thickness(1);button.Margin=new Thickness(1);
                        button.Width=button.Height=42;button.BorderThickness=new Thickness(1);
                        Avalonia.Automation.AutomationProperties.SetName(button,name);
                        ToolTip.SetTip(button,name);KitButtons.Add(name,button);
                    }
                    Show(page);
                }
                catch(Exception)
                {
                    // The full text chooser is independent of image generation.
                    tabs.IsVisible=tray.IsVisible=false;
                }
            }
            TrayReady=Draw();
        }
    }
}
