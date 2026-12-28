using Triforge.Api;
using Triforge.Editor.Views;
using Triforge.Modding;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void PuzzleRoutes(MainWindow w,Action<string> log)
    {
        var studio=new MainWindow.ShapeWindow(w,studio:true);
        var families=new HashSet<int>();
        int tested=0;
        try
        {
            for(int x=2;x<=5;x++)for(int y=2;y<=5;y++)foreach(int sea in new[]{0,50,100})
            {
                int seed=10993+x*823+y*313+sea;
                var plan=studio.PlanContinent(x,y,seed,sea,100-sea);
                var dark=studio.PlanNight(plan);
                var sites=new MainWindow.WorldSites(plan,new(false,false,false,true,false,true,true),dark);
                var owned=new HashSet<int>();
                var reached=new HashSet<int>{plan.Home};
                for(int round=0;round<=plan.Hubs.Length;round++)
                {
                    foreach(var c in sites.Chests)
                        if(c.Tool!=null && reached.Contains(c.Region))owned.Add(c.Tool.Key);
                    foreach(var edge in plan.Links)
                    {
                        void Step(int from,int to)
                        {
                            var key=sites.Lock(from,to);
                            if(reached.Contains(from) && (key==null || owned.Contains(key.Key)))reached.Add(to);
                        }
                        Step(edge.A,edge.B);Step(edge.B,edge.A);
                    }
                }
                if(reached.Count!=plan.Hubs.Length || owned.Count!=sites.Keys.Count ||
                    sites.Keys[0].Family!=EnchantedRoad.Ice || sites.Chests[0].Region!=plan.Home)
                    throw new InvalidOperationException($"Unsolvable seed {seed}");
                foreach(var tool in sites.Keys.Where(k=>k.Family!=0))
                {
                    families.Add(tool.Family);
                    var chest=sites.Chests.Single(c=>c.Tool==tool);
                    if(sites.Depth[chest.Region]!=sites.Keys.IndexOf(tool))throw new Exception("Late key");
                    for(int face=1;face<=4;face++)
                    {
                        var r=new RoadTrial(ItemId.None,face,0,tool.Family);
                        if(!r.Valid || r.Gap!=(tool.Span?2:0))throw new Exception("Invalid crossing");
                    }
                }
                foreach(var link in dark.Links)foreach(bool forward in new[]{true,false})
                {
                    int from=forward?link.A:link.B,to=forward?link.B:link.A;
                    int level=Math.Min(sites.Keys.Count,sites.Depth[to]);
                    var need=level>sites.Depth[from]?sites.Keys[level-1]:null;
                    if(sites.Lock(from,to)!=need)throw new Exception("Dark shortcut");
                }
                for(int file=0;file<16;file++)
                {
                    var deck=new HashSet<int>();
                    foreach(var k in sites.Keys.Where(t=>t.Family>0))
                    {
                        var fixedGear=RelicRoll.Make(seed,90000+k.Family,file,k.Family);
                        if((int)fixedGear.Shape.Kind+1!=k.Family || !deck.Add(k.Family))throw new Exception("Missing required family");
                    }
                    foreach(var c in sites.Chests.Where(c=>c.Relic>=0))
                    {
                        var roll=RelicRoll.Make(seed,c.Relic,file,0,sites.ReservedFamilies);
                        if(!deck.Add(1+(int)roll.Shape.Kind))throw new Exception("Optional gear duplicates a key");
                    }
                }
                tested++;
            }
            if(families.Count!=5)throw new Exception("Insufficient road variety");
            log($"PASS {tested} world plans and {tested*16} inventories across {families.Count} enchanted puzzles, all reachable from empty pockets");
        }
        finally{studio.Close();}
    }
}
