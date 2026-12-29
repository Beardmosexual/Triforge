using System;
using Triforge.Editor.Engine;
using Triforge.Modding;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    private void BorderMenu(int id,int folder,Action<string,Action> offer)
    {
        var grid=OpenBorders.Addresses(_project,_book);
        var group=grid.FirstOrDefault(k=>id!=0?k.Key==id:_project.Map(k.Key)?.Folder==folder);
        if(group.Value==null)return;
        bool enabled=!group.Value.Open;
        offer(enabled?"Open borders between maps":"Limit travel to road exits",()=>SetBorders(group.Key,enabled));
    }

    internal void SetBorders(int id,bool enabled)
    {
        var grid=OpenBorders.Addresses(_project,_book);
        if(!grid.TryGetValue(id,out var target))return;
        var groups=new HashSet<int>{target.Group};
        foreach(var entry in grid.Where(k=>k.Value.Group==target.Group))
            if(grid.TryGetValue(OppositeField(entry.Key),out var twin))groups.Add(twin.Group);
        var step=Begin(enabled?"Open borders":"Use road exits",new[]{"world"},MapNode.None,session:false);
        int count=0;
        foreach(var (map,address) in grid)
            if(groups.Contains(address.Group))
            {
                _project.Map(map).Region=address with{Open=enabled};
                count++;
            }
        End(step);
        _state.Text=enabled?$"Open borders on {count} maps. Walk off a dry edge into the neighboring region.":
            $"Road exits only on {count} maps.";
    }
}
