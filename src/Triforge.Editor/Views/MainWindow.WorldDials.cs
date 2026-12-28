using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class ContinentWindow
    {
        private readonly DispatcherTimer _geographyTimer=new(){Interval=TimeSpan.FromMilliseconds(175)};
        private bool _adjusting;
        private readonly Slider[] _weights=new Slider[16];
        private readonly TextBlock[] _shares=new TextBlock[16];
        private readonly StackPanel[] _palettes=[new(){Spacing=3},new(){Spacing=3}];
        private readonly TextBlock _landReport=FinePrint("");
        private readonly TextBlock _mixHeader=Section("Light World");
        private readonly Button _swapMix=SmallButton("Dark World");
        private Slider _sea,_extra,_scenery,_coasts,_hills,_rain,_patches,_rivers,_breadth,_bends;
        private static TextBlock FinePrint(string s)=>new(){Text=s,FontSize=12,TextWrapping=TextWrapping.Wrap};
        private static TextBlock Section(string s)=>new(){Text=s,Classes={"title"},FontSize=16};
        private static Button SmallButton(string s)=>new(){Content=s,Padding=new Thickness(9,6),FontSize=13,
            HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Center};
        private WorldGeography ReadLandscape()
        {
            int[] weights=Enumerable.Repeat(100,16).ToArray();
            foreach(int k in Kinds)weights[k]=(int)_weights[k].Value;
            return new((int)_coasts.Value,(int)_hills.Value,(int)_rain.Value,(int)_patches.Value,
                (int)_rivers.Value,(int)_breadth.Value,(int)_bends.Value,weights);
        }

        private Control WorldPages(StackPanel world,Action preview)
        {
            void Later()
            {
                if(_adjusting || Busy)return;
                Generate.IsEnabled=false;
                _geographyTimer.Stop();_geographyTimer.Start();
            }
            _geographyTimer.Tick+=(_,_)=>{_geographyTimer.Stop();preview();};
            Closed+=(_,_)=>_geographyTimer.Stop();

            StackPanel Page()=>new(){Spacing=5,Margin=new Thickness(0,0,9,0)};
            var terrain=Page();var mix=Page();var library=Page();
            var editors=new[]{world,terrain,mix,library};
            var pages=new Grid();
            var nav=new Grid{ColumnDefinitions=new("*,*"),RowDefinitions=new("Auto,Auto"),RowSpacing=4,ColumnSpacing=4};
            var labels=new[]{"World","Terrain","Biomes","Presets"};
            var tabs=labels.Select(SmallButton).ToArray();
            var outer=new Grid{RowDefinitions=new("Auto,*"),RowSpacing=10};
            Grid.SetRow(pages,1);outer.Children.Add(nav);outer.Children.Add(pages);
            void Select(int index)
            {
                for(int n=0;n<tabs.Length;n++)
                {
                    pages.Children[n].IsVisible=n==index;
                    if(n==index)tabs[n].Classes.Add("gold");else tabs[n].Classes.Remove("gold");
                }
            }
            for(int n=0;n<tabs.Length;n++)
            {
                int id=n;
                var button=tabs[n];Grid.SetColumn(button,n%2);Grid.SetRow(button,n/2);
                button.Name="WorldPage"+labels[n];button.Click+=(_,_)=>Select(id);
                nav.Children.Add(button);
                pages.Children.Add(new ScrollViewer{Content=editors[n],HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled});
            }
            Select(0);
            Slider Dial(StackPanel into,string title,string id,int start,int min=0,int max=100,int step=1,string suffix="%")
            {
                var caption=FinePrint("");
                var dial=new Slider{Name="Atlas"+id,Minimum=min,Maximum=max,Value=start,TickFrequency=step,
                    IsSnapToTickEnabled=true,Height=24,SmallChange=step,LargeChange=Math.Max(step,(max-min)/10)};
                void Value()=>caption.Text=$"{title}  ·  {(int)dial.Value}{suffix}";
                dial.ValueChanged+=(_,_)=>{Value();Later();};Value();
                into.Children.Add(caption);into.Children.Add(dial);return dial;
            }
            terrain.Children.Add(Section("Land & water"));
            terrain.Children.Add(_landReport);
            _sea=Dial(terrain,"Sea level","Sea",50);
            _coasts=Dial(terrain,"Coast roughness","Coasts",50);
            _hills=Dial(terrain,"Hill coverage","Hills",50);
            _rain=Dial(terrain,"Rainfall","Rain",50);
            _scenery=Dial(terrain,"Scenery density","Scenery",58);
            ToolTip.SetTip(_scenery,"Trees, bushes and small details appear when you create the world.");
            ToolTip.SetTip(_hills,"Zero removes natural terraces. Required mountain passes are independent.");
            terrain.Children.Add(Section("Rivers"));
            _rivers=Dial(terrain,"Sources","Rivers",1,0,8,1,"");
            _breadth=Dial(terrain,"River width","Breadth",100,75,200,5);
            _rivers.ValueChanged+=(_,_)=>_breadth.IsEnabled=_rivers.Value>0;
            terrain.Children.Add(FinePrint("Streams can merge. Small islands may fit fewer sources."));
            terrain.Children.Add(Section("Roads"));
            _extra=Dial(terrain,"Extra roads","Roads",40);
            _bends=Dial(terrain,"Winding paths","Bends",50);
            terrain.Children.Add(FinePrint("Every region keeps a connecting road. Extra roads add loops where the land allows."));
            var restore=SmallButton("Reset terrain");
            restore.Click+=(_,_)=>ChangeTogether(()=>ApplyLand(new LandSettings(),false),preview);
            terrain.Children.Add(restore);

            mix.Children.Add(Section("Biome frequency"));
            _patches=Dial(mix,"Biome size","Patches",50);
            mix.Children.Add(FinePrint("Weights shift natural boundaries. 100% keeps the usual preference. Zero removes a biome. The right column shows actual land share."));
            mix.Children.Add(new DockPanel{Children={Docked(_swapMix,Dock.Right),_mixHeader}});
            _swapMix.Click+=(_,_)=>ShowNight.IsChecked=!Shown.Dark;
            foreach(var panel in _palettes)mix.Children.Add(panel);
            uint[] colors=[0,0,0x978783,0x98ac72,0x457e73,0x5c9980,0xc99758,0xe4c080,0x306340,0x79a557,
                0x475342,0x746073,0x326267,0x935f58,0x694783,0xbf4828];
            foreach(int k in Kinds)
            {
                var panel=_palettes[k<10?0:1];
                var label=FinePrint("");
                var swatch=new Border{Background=new SolidColorBrush(Color.FromUInt32(0xff000000u|colors[k])),
                    Width=12,Height=12,CornerRadius=new CornerRadius(3),Margin=new Thickness(0,0,6,0)};
                var share=_shares[k]=FinePrint("");
                var bar=new DockPanel{Children={Docked(swatch,Dock.Left),Docked(share,Dock.Right),label}};
                panel.Children.Add(bar);
                var dial=_weights[k]=new Slider{Name="BiomeWeight"+k,Minimum=0,Maximum=300,Value=100,
                    TickFrequency=5,SmallChange=5,LargeChange=25,Height=23,IsSnapToTickEnabled=true};
                void Caption()=>label.Text=Continent.Biome(k)+"  ·  "+(dial.Value==0?"Off":$"{(int)dial.Value}%");
                Caption();
                dial.ValueChanged+=(_,e)=>{
                    if(!_adjusting && dial.Value==0 && Kinds.Where(i=>(i<10)==(k<10)).All(i=>_weights[i].Value==0))
                    {
                        dial.Value=Math.Max(5,e.OldValue);
                        _mixHeader.Text="Keep one biome";
                        return;
                    }
                    Caption();Later();
                };
                panel.Children.Add(dial);
            }
            var restoreMix=SmallButton("Reset this world’s weights");
            restoreMix.Click+=(_,_)=>ChangeTogether(()=>{
                foreach(int k in Kinds)if((k>=10)==Shown.Dark)_weights[k].Value=100;
            },preview);
            mix.Children.Add(restoreMix);
            mix.Children.Add(FinePrint("Keep at least one biome per world. Population settings follow the dominant biome of each region."));
            PresetPage(library,preview);
            return outer;
        }

        private void ChangeTogether(Action change,Action preview)
        {
            _geographyTimer.Stop();
            _adjusting=true;
            try{change();}
            finally{_adjusting=false;}
            preview();
        }
        private void ReportLandscape()
        {
            var a=Shown;
            var counts=new int[16];
            int land=0,hills=0,total=a.Width*a.Height;
            for(int y=0;y<a.Height;y++)for(int x=0;x<a.Width;x++)
            {
                if(a.Water.Contains(new(x,y)))continue;
                land++;counts[a.Soil[y,x]]++;
                if(a.Rise[y,x]>0)hills++;
            }
            _landReport.Text=$"{(a.Dark?"Dark":"Light")}  ·  {100d*land/total:0}% land  ·  {100d*hills/Math.Max(1,land):0}% hilly\n"+
                $"{a.Springs} river sources  ·  {a.Links.Count} road links";
            _mixHeader.Text=a.Dark?"Dark World":"Light World";
            _swapMix.Content=a.Dark?"View Light":"View Dark";
            _swapMix.IsVisible=Night!=null;
            _palettes[0].IsVisible=!a.Dark;_palettes[1].IsVisible=a.Dark;
            foreach(int k in Kinds)_shares[k].Text=counts[k]==0?"—":$"{100d*counts[k]/Math.Max(1,land):0.#}%";
        }
    }
}
