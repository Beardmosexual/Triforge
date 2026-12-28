using Triforge.Editor.Views;
using Triforge.Modding;
using System.Text.Json;

namespace Triforge.Editor;
internal static partial class SelfTest
{
    private static void TestUnlockedEdges(MainWindow w,Action<bool,string> check,Action<string> log)
    {
        var terrain=JsonSerializer.Deserialize<FieldTerrain.Book>(w.DecorModel.ToJson());
        var paths=OpenBorders.Build(w.World,w.BookModel,terrain);
        var grid=OpenBorders.Addresses(w.World,w.BookModel);
        int locked=0;
        foreach(var ((from,side,lane),to) in paths.Paths)
        {
            var src=grid[from];
            var dest=grid[to.Map];
            if(dest.Route!=src.Route || dest.Route==0 ||
                paths.Unlocked(to.Map,src.Stage)!=(dest.Stage<=src.Stage) ||
                !paths.Unlocked(to.Map,dest.Stage))
                throw new Exception("Incorrect frontier from "+from+" to "+to.Map);
            if(dest.Stage>src.Stage)locked++;
        }
        check(locked>0,$"Checked {paths.Paths.Count} two-way edge lanes, {locked} protected until first arrival");
        log("World travel shares discovery across "+grid.Count+" maps.");
    }

    private static void TestCrossings(MainWindow.ContinentWindow d,Action<bool,string> check)
    {
        d.SelectCrossing(d.Plan.Home);
        check(!d.Crossing.IsEnabled,"Starting area stays open");
        d.SelectCrossing(d.Plan.Sites.Depth.First(kv=>kv.Value==1).Key);
        var initial=d.Plan.Sites.Keys.Select(t=>t.Key).ToArray();
        int count=d.Crossing.ItemCount;
        check(d.Crossing.IsEnabled && count>=3,"Select a frontier in the map preview");
        for(int i=1;i<count;i++)
        {
            string label=d.Crossing.Items[i].ToString();
            d.Crossing.SelectedIndex=i;
            var sites=d.Plan.Sites;
            check(d.Generate.IsEnabled && sites.Keys[0].Label==label &&
                sites.Keys.Select(t=>t.Key).Distinct().Count()==sites.Keys.Count &&
                sites.Chests.Any(c=>c.Tool?.Key==sites.Keys[0].Key && sites.Depth[c.Region]==0),
                "Guaranteed source for "+label+" before its frontier");
        }
        d.Crossing.SelectedIndex=0;
        check(initial.SequenceEqual(d.Plan.Sites.Keys.Select(t=>t.Key)),"Automatic restores seeded route");
    }
}
