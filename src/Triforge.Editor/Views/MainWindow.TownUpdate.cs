using Avalonia;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // A single changed command means the player owns this conversation.
    // Rebuild the earlier generator's possible scripts and compare every
    // opcode, operand and line, including names, bottled goods and mirror lore.
    private bool OriginalDialogue(ScriptEvent e)
    {
        if(e.Pages.Count!=1 || e.Villager is not {Traits.Length:3} who || who.Home<=0)return false;
        var line=e.Pages[0].Commands;
        if(!line.Any(c=>c.Op=="choices" && c.T.Contains("A secret")))return false;
        string Host(int home)=>_book.Events.FirstOrDefault(v=>v.Map==EventBook.MapKey(true,home) &&
            v.Villager?.Home==home && v.RescuedFrom==0)?.Villager.Name;
        string neighbor=who.Role=="Neighbor"?Host(who.Home):null;
        var wares=_book.Events.Where(v=>v.Map==e.Map).SelectMany(v=>v.Pages).SelectMany(p=>p.Commands)
            .Where(c=>c.Op=="displayware").Select(c=>c.Arg(0)).ToList();
        if(who.Role!="Shopkeeper")wares.Clear();
        foreach(bool night in new[]{false,true})
        {
            var set=night?NightVoices:Voices;
            var traits=who.Traits.Select(t=>set.FirstOrDefault(v=>v.Name==t)).ToArray();
            if(traits.Any(t=>t==null))continue;
            string counterpart=night && neighbor==null && PairedRoom(who.Home) is >0 and var id?Host(id):null;
            for(int job=0;job<3;job++)
            {
                var sample=HouseholdScript(who,traits[0],traits[1],traits[2],wares,neighbor,night,counterpart,()=>job);
                if(e.RescuedFrom>0)sample.Insert(0,EventCommand.Say("You got me out of that cell. This is home now!"));
                if(sample.Count==line.Count && sample.Zip(line).All(pair=>pair.First.Op==pair.Second.Op &&
                    pair.First.T==pair.Second.T && pair.First.N.SequenceEqual(pair.Second.N)))return true;
            }
        }
        return false;
    }

    private async Task OfferStories(int id)
    {
        if(_painting || _picking || WorldDialog!=null || Shapes!=null || _bookBroken || _placesBroken || _worldBroken)return;
        if(await Dialogs.Ask(this,"Give villagers stories",
            "Add local rumors, personal requests and special offers to the original villagers in this region and its paired world? Custom conversations, completed jobs and existing treasures stay in place. Undo reverts the whole edit.",
            "Write stories","Cancel")!=0)return;
        try
        {
            int count=UpgradeStories(id);
            _state.Text=count>0?$"Gave {count} villagers new stories. Ctrl+Z undoes the change.":"No untouched older villagers here.";
        }
        catch(Exception ex){await Dialogs.Ask(this,"Village stories",ex.Message,"Close");}
    }

    internal int UpgradeStories(int id)
    {
        SyncWorldTiles();
        var grid=OpenBorders.Addresses(_project,_book);
        var ids=new HashSet<int>{id};
        if(grid.TryGetValue(id,out var home))
            foreach(var entry in grid.Where(p=>p.Value.Group==home.Group))ids.Add(entry.Key);
        foreach(int n in ids.ToArray())if(OppositeField(n) is >0 and var other)ids.Add(other);
        var fields=new List<District>();
        foreach(int n in ids.Order())
        {
            if(_project.Map(n) is not {} map)continue;
            var address=grid.GetValueOrDefault(n);
            bool dark=_decor.WorldPairs?.Any(p=>p.Dark==n)==true || map.Campaign?.Dark==true;
            var origin=address==null?default:new PixelPoint(address.Column*map.Width,address.Row*map.Height);
            var hub=_project.Start is {Room:null} start && start.Map==n?new PixelPoint(start.X,start.Y):
                new PixelPoint(map.Width/2,map.Height/2);
            var marks=_decor.Depth.GetValueOrDefault($"{FieldKey(map.Id)}/0/{map.Width}/{map.Height}");
            int kind=marks?.Values.Where(m=>m.Biome>=0).GroupBy(m=>m.Biome).OrderByDescending(g=>g.Count()).FirstOrDefault()?.Key??-1;
            string land=kind<0?"the village":kind==12?"the mire":kind==6?"the desert":"the "+Continent.Biome(kind).ToLowerInvariant();
            fields.Add(new(map,origin,hub,land,dark));
        }
        var copy=EventBook.FromJson(_book.ToJson());
        var skip=_book.Events.Where(e=>e.Villager!=null && !OriginalDialogue(e)).Select(e=>e.Id).ToHashSet();
        var board=new TownBoard(this,copy,_places,fields,skip);
        int changed=board.Write(false,null,retrofit:true);
        if(changed==0)return 0;
        var step=Begin("Give villagers stories",new[]{"book"},MapNode.None,session:false);
        _book=copy;
        End(step);
        return changed;
    }
}
