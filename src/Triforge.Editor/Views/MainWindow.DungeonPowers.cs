using Triforge.Api;
using Avalonia.Controls;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // The final entrance list includes side dungeons, their dark counterparts
    // and the campaign. Do this once, before recording the generation undo step.
    private void AssignDungeonPowers(List<WorldBatch> batches,HashSet<int> previous)
    {
        if(!batches.Any(b=>b.Requests?.Any(r=>r.Rogue)==true))return;
        var fields=new Dictionary<string,(WorldRequest Rule,int Map)>();
        foreach(var b in batches)
        for(int i=0;i<b.Fields.Count;i++)
            if(b.Requests?[i] is {Rogue:true} r)
                fields[EventBook.FieldKey(b.Fields[i].Id)]=(r,b.Fields[i].Id);
        var created=_places.Places.Where(p=>p.Kind==Triforge.Modding.PlaceKind.Dungeon && !previous.Contains(p.Id)).ToList();
        var byId=created.ToDictionary(p=>p.Id);
        var entrances=_places.Rooms.Where(r=>byId.ContainsKey(r.Place)).ToDictionary(r=>r.Id,r=>byId[r.Place]);
        var order=new List<int>();
        if(batches.FirstOrDefault()?.Plan.Sites?.Chapters is {} route)
            foreach(var ch in route)
                order.Add(batches.First(b=>b.Plan.Dark==ch.Dark).Fields[ch.Lot.Region].Id);
        int[] progress=created.Where(p=>p.GuardianSwitch>0 && p.CampaignMap.HasValue && order.Contains(p.CampaignMap.Value))
            .Select(p=>p.GuardianSwitch).Distinct().ToArray();
        foreach(var ev in _book.Events)
        {
            if(!fields.TryGetValue(ev.Map,out var f))continue;
            foreach(var cmd in ev.Pages.SelectMany(page=>page.Commands))
            {
                if(cmd.Op!="transfer" || cmd.Arg(0)!=2 || !entrances.TryGetValue(cmd.Arg(1),out var p) || p.Powers!=null)continue;
                int chapter=p.CampaignMap==f.Map?order.IndexOf(f.Map)+1:0;
                p.Powers=new DungeonPowers(f.Rule.Biome,unchecked(f.Rule.Seed*109+cmd.Arg(1)),chapter,order.Count,progress);
            }
        }
    }

    internal sealed partial class DungeonWindow
    {
        internal readonly CheckBox RogueRooms=new(){Content="Roguelike enemies & bosses"};
        internal readonly ComboBox PowerBiome=Pick(ContinentWindow.Kinds.Select(Continent.Biome).ToArray());
        internal void PowerTools(StackPanel left)
        {
            if(_extend || Cave)return;
            var tip=Note("");
            void Update(){
                tip.IsVisible=PowerBiome.IsVisible=RogueRooms.IsChecked==true;
                if(PowerBiome.SelectedIndex<0)return;
                var t=new DungeonPowers(ContinentWindow.Kinds[PowerBiome.SelectedIndex],0).Theme;
                tip.Text=$"{t.Name} · {t.First} + {t.Second}. Later guardians add powers and change attacks at half health.";
            }
            RogueRooms.IsCheckedChanged+=(_,_)=>Update();
            PowerBiome.SelectionChanged+=(_,_)=>Update();
            left.Children.Add(RogueRooms);left.Children.Add(PowerBiome);left.Children.Add(tip);Update();
        }
        internal void AssignPowers(List<BookPlace> places)
        {
            if(_extend || Cave || RogueRooms.IsChecked!=true || PowerBiome.SelectedIndex<0)return;
            int[] flags=places.Where(p=>p.GuardianSwitch>0).Select(p=>p.GuardianSwitch).ToArray();
            for(int i=0;i<places.Count;i++)
                places[i].Powers=new DungeonPowers(ContinentWindow.Kinds[PowerBiome.SelectedIndex],KeyValue+i*617,
                    i+1,places.Count,flags);
        }
    }
}
