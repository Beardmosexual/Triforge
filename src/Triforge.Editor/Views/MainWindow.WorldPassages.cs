using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Triforge.Api;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    private static IEnumerable<WorldTool> CrossingTools(bool regional,bool enchanted)
    {
        yield return new(ItemId.Hammer,ReceiptId.Hammer,"Hammer","Hammer a stake down");
        yield return new(ItemId.Hookshot,ReceiptId.Hookshot,"Hookshot","Hookshot to the post");
        if(!regional)yield return new(ItemId.Lamp,ReceiptId.Lamp,"Lamp","Use Lamp on both fires");
        if(enchanted)
            foreach(int f in new[]{EnchantedRoad.Ice,EnchantedRoad.Sun,EnchantedRoad.Wind,EnchantedRoad.Earth,EnchantedRoad.Fire})
                yield return WorldTool.Magic(f);
    }

    // A campaign may pin any tool taught before its finale. A tool
    // found for the first time inside the final dungeon cannot guard its
    // approach or be moved into an early roadside chest by a preset.
    internal static IEnumerable<WorldTool> CampaignCrossings(bool regional,bool enchanted,WorldTool[] chapters)
    {
        var stock=CrossingTools(regional,enchanted);
        if(chapters is not {Length:>=3} || chapters[1]==null)return stock;
        var earned=chapters.Skip(1).SkipLast(1).Where(t=>!regional || t.Item!=ItemId.Lamp);
        return stock.Where(t=>t.Item!=chapters[^1].Item).Concat(earned).DistinctBy(t=>t.Key);
    }

    // A requirement belongs to the whole frontier, including alternative roads
    // in either world. Reorder the rewards before choosing any chest sites.
    private static void ChooseCrossings(List<WorldTool> keys,WorldOptions options,bool natural,WorldTool[] chapters)
    {
        if(options.Crossings==null || keys.Count==0)return;
        var available=CampaignCrossings(natural,options.Gear && options.Puzzles,chapters).ToDictionary(t=>t.Key);
        foreach(var (step,key) in options.Crossings.OrderBy(p=>p.Key))
        {
            if(step<1 || step>keys.Count || !available.TryGetValue(key,out var tool))continue;
            int prior=keys.FindIndex(t=>t.Key==key);
            if(prior>=0)keys[prior]=keys[step-1];
            keys[step-1]=tool;
        }
    }

    internal sealed partial class ContinentWindow
    {
        private readonly Dictionary<int,int> _crossings=new();
        private readonly TextBlock _destination=new(){TextWrapping=TextWrapping.Wrap};
        internal readonly ComboBox Crossing=new(){HorizontalAlignment=HorizontalAlignment.Stretch};
        private WorldTool[] _offered=[];
        private int _field=-1,_step;
        private bool _updating;
        private Control PassagePanel(Action replan)
        {
            Crossing.SelectionChanged+=(_,_)=>{
                if(_updating || _step<1 || Crossing.SelectedIndex<0)return;
                _crossings.Remove(_step);
                if(Crossing.SelectedIndex>0)
                {
                    int key=_offered[Crossing.SelectedIndex-1].Key;
                    foreach(var other in _crossings.Where(p=>p.Value==key).ToArray())_crossings.Remove(other.Key);
                    _crossings[_step]=key;
                }
                replan();
            };
            var clear=new Button{Content="Reset crossings"};
            clear.Click+=(_,_)=>{_crossings.Clear();_field=-1;replan();};
            var panel=new StackPanel{Spacing=5,Children={
                new TextBlock{Text="Crossing tool",FontSize=16,Classes={"title"}},
                new TextBlock{Text="Click a map to choose the tool for its whole frontier. Each tool can guard one frontier. The planner puts it within reach first.",
                    FontSize=12,TextWrapping=TextWrapping.Wrap},_destination,Crossing,clear}};
            void Visible()=>panel.IsVisible=Locks.IsChecked==true && (Adventure.IsChecked==true || Extent.SelectedIndex>0);
            Locks.IsCheckedChanged+=(_,_)=>Visible();
            Adventure.IsCheckedChanged+=(_,_)=>Visible();
            Extent.SelectionChanged+=(_,_)=>Visible();
            Visible();
            return panel;
        }
        internal void SelectCrossing(int field)
        {
            _field=field;
            UpdateCrossing();
        }
        private void UpdateCrossing()
        {
            _updating=true;
            try
            {
                _step=0;Crossing.IsEnabled=false;
                if(Plan?.Sites is not {} sites || sites.Keys.Count==0)
                {_destination.Text="No locked frontier on this map.";Crossing.ItemsSource=null;return;}
                if(_field<0 || _field>=Plan.Hubs.Length)
                    _field=sites.Depth.First(p=>p.Value==1).Key;
                _step=Math.Min(sites.Depth[_field],sites.Keys.Count);
                _destination.Text=(Shown??Plan).Name(_field)+(_step==0?" · open from the start":$" · frontier {_step}");
                if(_step==0){Crossing.ItemsSource=null;return;}
                _offered=CampaignCrossings(sites.Natural,Adventure.IsChecked==true && Gear.IsChecked==true && Puzzles.IsChecked==true,sites.ChapterTools).ToArray();
                Crossing.ItemsSource=_offered.Select(t=>t.Label).Prepend("Automatic · "+sites.Keys[_step-1].Label).ToArray();
                Crossing.SelectedIndex=_crossings.TryGetValue(_step,out int id)?1+Array.FindIndex(_offered,t=>t.Key==id):0;
                Crossing.IsEnabled=true;
            }
            finally{_updating=false;}
        }
    }
}
