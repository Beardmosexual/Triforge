using Avalonia;
using Triforge.Editor.Engine;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    private async Task NatureSounds()
    {
        if(_worldBroken || _painting || _picking || Shapes!=null || WorldDialog!=null)return;
        int previous=Math.Clamp(_project.NatureVolume??100,0,150);
        var sun=new CheckBox{Content="Day and night lighting outdoors",IsChecked=!_project.FixedDaylight};
        var routines=new CheckBox{Content="Villager routines and shop hours",IsChecked=!_project.FixedVillageHours};
        var window=new Window{Title="Nature sounds, lighting and village life",Width=450,SizeToContent=SizeToContent.Height,
            ShowInTaskbar=false,CanResize=false,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var level=new Slider{Minimum=0,Maximum=150,TickFrequency=5,IsSnapToTickEnabled=true,Value=previous};
        var label=new TextBlock{FontSize=17,FontWeight=FontWeight.SemiBold};
        void ShowLevel()=>label.Text=level.Value==0?"Nature sounds off":$"Nature sounds  ·  {level.Value:0}%";
        level.ValueChanged+=(_,_)=>ShowLevel();
        ShowLevel();
        var reset=new Button{Content="Default"};
        reset.Click+=(_,_)=>{level.Value=100;sun.IsChecked=true;routines.IsChecked=true;};
        var apply=new Button{Content="Apply",IsDefault=true,Classes={"accent"}};
        var cancel=new Button{Content="Cancel",IsCancel=true};
        apply.Click+=(_,_)=>window.Close(true);
        cancel.Click+=(_,_)=>window.Close(false);
        window.Content=new StackPanel{Margin=new Thickness(20),Spacing=12,Children={
            label,level,
            new TextBlock{Text="Birds, crickets and owls follow the sun. Rain changes under a roof. Set the volume to zero to mute nature sounds.",TextWrapping=TextWrapping.Wrap},
            sun,new TextBlock{Text="Sunsets, moonlight, village windows and torches follow the same clock. Without a running world clock, a day lasts 24 minutes of play. Lighting works with sound muted.",TextWrapping=TextWrapping.Wrap},
            routines,new TextBlock{Text="Generated villagers go out during the day and sleep at home. Shops sell from 8 AM to 6 PM. You can still visit after hours. Turn this off for all-day sales.",TextWrapping=TextWrapping.Wrap},
            new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,
                Spacing=8,Children={reset,cancel,apply}}}};
        if(!await window.ShowDialog<bool>(this))return;
        int value=(int)Math.Round(level.Value);
        bool fixedLight=sun.IsChecked!=true;
        bool fixedHours=routines.IsChecked!=true;
        if(value==previous && fixedLight==_project.FixedDaylight && fixedHours==_project.FixedVillageHours)return;
        var step=Begin("Nature sounds and lighting",new[]{"world"},MapNode.None,session:false);
        _project.NatureVolume=value==100?null:value;
        _project.FixedDaylight=fixedLight;
        _project.FixedVillageHours=fixedHours;
        End(step);
        _state.Text=$"Nature sounds at {value}%. Lighting {(fixedLight?"off":"on")}. Village routines {(fixedHours?"off":"on")}. Ctrl+Z undoes the change.";
    }
}
