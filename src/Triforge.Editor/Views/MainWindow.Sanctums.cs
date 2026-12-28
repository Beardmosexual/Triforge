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
        private List<DungeonDraft.Patrol> ThemePatrols=>InteriorTheme?.Foes(_patrols)??_patrols;
        private void AddThemes(StackPanel left,List<(string Name,int Room)> looks)
        {
            ThemeChoice=Pick(["Custom · keep settings",..Themes.Select(t=>t.Name)]);
            ThemeChoice.MaxDropDownHeight=320;
            var note=Note("");
            left.Children.Insert(0,note);
            left.Children.Insert(0,ThemeChoice);
            left.Children.Insert(0,Head(Cave?"Cave theme":"Temple or dungeon theme"));
            ToolTip.SetTip(ThemeChoice,"Set the architecture, encounters, atmosphere and enemy mix. You can adjust individual controls afterward. Custom restores your previous settings.");
            note.IsVisible=false;
            int look=0,style=0,mode=0,air=0,foes=0,loot=0,power=0;
            bool rogue=false,chosen=false;
            ThemeChoice.SelectionChanged+=(_,_)=>{
                if(_mute || _closed || _busy || ThemeChoice.SelectedIndex<0)return;
                _mute=true;
                try
                {
                    var theme=InteriorTheme;
                    if(!chosen && theme!=null)
                    {
                        look=Appearance.SelectedIndex;style=Style.SelectedIndex;mode=Adventure.SelectedIndex;
                        air=Air.SelectedIndex;foes=Dial("Enemies");loot=Dial("Treasure");
                        rogue=RogueRooms.IsChecked==true;power=PowerBiome.SelectedIndex;
                    }
                    chosen=theme!=null;
                    int index=theme?.LookIndex(looks)??look;
                    if(index<0)index=look;
                    if(!_extend && index>=0){Appearance.SelectedIndex=index;_look=looks[index].Room;}
                    Style.SelectedIndex=theme?.Style??style;
                    Adventure.SelectedIndex=chosen?1:mode;
                    Air.SelectedIndex=chosen?7:air;
                    Sliders["Enemies"].Value=theme==null?foes:theme.Warped?88:Cave?38:60;
                    Sliders["Treasure"].Value=theme==null?loot:theme.Warped?63:40;
                    if(!Cave && !_extend)
                    {
                        int biome=theme==null?power:Array.IndexOf(ContinentWindow.Kinds,theme.Region);
                        PowerBiome.SelectedIndex=biome<0?power:biome;
                        RogueRooms.IsChecked=theme==null?rogue:theme.Warped || rogue;
                    }
                    note.Text=theme?.Hint??"";
                    note.IsVisible=chosen;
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
