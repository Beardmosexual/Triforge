using Avalonia.Controls;
using Triforge.Editor.Engine;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    internal sealed partial class DungeonWindow
    {
        internal ComboBox ThemeChoice;
        private Sanctum[] Themes=>Cave?Sanctum.Caves:Sanctum.Halls;
        internal Sanctum InteriorTheme=>ThemeChoice?.SelectedIndex is >0?Themes[ThemeChoice.SelectedIndex-1]:null;
        private void AddThemes(StackPanel left,List<(string Name,int Room)> looks)
        {
            ThemeChoice=Pick(["Custom · keep settings",..Themes.Select(t=>t.Name)]);
            ThemeChoice.MaxDropDownHeight=320;
            left.Children.Insert(0,ThemeChoice);
            left.Children.Insert(0,Head(Cave?"Cave theme":"Temple or dungeon theme"));
            ToolTip.SetTip(ThemeChoice,"Choose an architectural style. Custom restores your settings.");
            int look=0,style=0;
            bool chosen=false;
            ThemeChoice.SelectionChanged+=(_,_)=>{
                if(_mute || _closed || _busy || ThemeChoice.SelectedIndex<0)return;
                _mute=true;
                try
                {
                    var theme=InteriorTheme;
                    if(!chosen && theme!=null)
                    {
                    look=Appearance.SelectedIndex;style=Style.SelectedIndex;
                    }
                    chosen=theme!=null;
                    int index=theme?.LookIndex(looks)??look;
                    if(index<0)index=look;
                    if(!_extend && index>=0){Appearance.SelectedIndex=index;_look=looks[index].Room;}
                    Style.SelectedIndex=theme?.Style??style;
                }
                finally{_mute=false;}
                Refresh();
            };
        }
    }

    internal sealed partial class ShapeWindow
    {
        private static readonly Sanctum[] Dedications=Sanctum.Halls.Take(14).Concat(Sanctum.Halls.Where(t=>t.Warped)).ToArray();
        internal readonly ComboBox Dedication=Options(["Temple · traditional",..Dedications.Select(t=>t.Name)]);
        internal Sanctum TempleTheme=>Dedication.SelectedIndex>0?Dedications[Dedication.SelectedIndex-1]:null;
    }
}
