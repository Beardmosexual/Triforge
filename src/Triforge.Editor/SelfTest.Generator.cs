using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Api;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void GeneratorTest(MainWindow w,string folder,string assets,Action<string> log)
    {
        void Check(bool ok,string label){log((ok?"PASS ":"FAIL ")+label);if(!ok)throw new Exception(label);}
        void Wait()=>Pump(Task.Delay(145));
        void Image(string name){Wait();Snap(w,Path.Combine(folder,name+".png"));}
        w.DecorModel.Depth.Clear();
        var actor=new ScriptEvent{Id=w.BookModel.NewEventId(),Name="Terrain landing",Map=EventBook.FieldKey(w.OpenNode.Id),X=10,Y=12};
        w.BookModel.Events.Add(actor);
        Pump(w.Open(w.OpenNode));
        var original=(int[,])w.OpenTiles.Clone();
        var unedited=w.DecorModel.ToJson();
        Image("tools");
        if(Environment.GetCommandLineArgs().Contains("--regional-generate"))
        {
            w.GenerateMode.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(w.WorkspaceSwitch);Wait();
            Check(w.GeneratorButtons.TryGetValue("Castle",out var castleButton)&&castleButton.IsEnabled,"Castle is an explicit Generate gallery entry");
            castleButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Wait();
        }
        else w.OpenGenerator();
        var d=w.Shapes;
        void Ready()
        {
            Pump(d.Pending);
            log("Generator | "+d.GeneratorStatus.Text+" | "+string.Join(", ",d.Output.GroupBy(k=>k.Value.Terrain).Select(g=>$"{g.Key} {g.Count()}")));
        }
        HashSet<PixelPoint> Find(Func<DecorBook.Mark,bool> f)=>d.Output.Where(k=>f(k.Value)).Select(k=>k.Key).ToHashSet();
        HashSet<PixelPoint> Water()=>Find(m=>m.Terrain is "auto:lake" or "dark:pool");
        HashSet<PixelPoint> Paths()=>Find(m=>m.Terrain=="auto:path");
        HashSet<PixelPoint> Plants()=>Find(m=>m.Terrain is "wild:tree" or "wild:plant" && m.Plant is not (9 or 19 or 26));
        if(Environment.GetCommandLineArgs().Contains("--regional-wilderness"))
        {
            w.FinishGenerator(false);Wait();
            var action=w.ShapePaint("Wilderness");Wait();d=w.Shapes;Pump(d.Pending);
            d.Climate.SelectedIndex=5;d.RegionalGeneration.SelectedItem="Death Mountain";d.RegionalAmount.Value=100;
            d.GenerateLand.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(d.Pending);Wait();
            Check(d.Output.Values.Any(m=>m.Piece?.Type is 45 or 68),"Wilderness generator uses mountain Build modules");
            Check(d.Output.Values.Where(m=>m.Piece!=null).All(m=>m.Crossing==null && !m.Ramp),"Wilderness modules protect crossings and ramps");
            d.Close();Pump(action);return;
        }
        if(Environment.GetCommandLineArgs().Contains("--regional-generate"))
        {
            Ready();Check(d.RegionalGeneration.SelectedItem as string=="Castle" && d.RegionalAmount.Value==85,"Dedicated Castle generator selects fortress generation automatically");d.RegionalAmount.Value=65;Ready();
            Check(d.Output.Values.Any(m=>m.Piece?.Type==69) && d.Output.Values.Any(m=>m.Piece?.Type==82),"Castle compound fits a reserved clearing with full-width smart-wall perimeter");
            var entrance=d.Output.First(k=>k.Value.Piece is {Type:69,Panel:1}).Key;
            var startPaving=new PixelPoint(entrance.X+4,entrance.Y+8);
            var paved=d.Output.Where(k=>k.Value.Piece?.Type==26).Select(k=>k.Key).ToHashSet();
            var connected=new HashSet<PixelPoint>();var queue=new Queue<PixelPoint>();queue.Enqueue(startPaving);
            while(queue.TryDequeue(out var p))if(paved.Contains(p)&&connected.Add(p))
                foreach(var step in new[]{new PixelPoint(1,0),new PixelPoint(-1,0),new PixelPoint(0,1),new PixelPoint(0,-1)})queue.Enqueue(new(p.X+step.X,p.Y+step.Y));
            Check(connected.Any(p=>d.Output[p].Terrain=="auto:path"),"Castle courtyard joins a generated road");
            Image("castle-landscape");
            foreach(string key in new[]{"Hill frequency","Cliffs","Lake size","Rivers","Tree density","Underbrush","Flowers","Rocks","Crystals","Vines","Connections"})d.Sliders[key].Value=0;
            Ready();
            var pieces=Find(m=>m.Piece!=null);
            log("Castle types "+string.Join(" ",d.Output.Where(k=>k.Value.Piece!=null).GroupBy(k=>k.Value.Piece.Type).Select(g=>$"{g.Key}:{g.Count()}")));
            Check(pieces.Count>30 && d.Output.Values.Any(m=>m.Piece?.Type==69) && d.Output.Values.Any(m=>m.Piece?.Type==26),"Castle generator builds fortified keeps with paved courtyards from Build modules");
            Check(new[]{new PixelPoint(actor.X,actor.Y),new PixelPoint(w.World.Start.X,w.World.Start.Y)}.All(p=>
                !d.Output.TryGetValue(p,out var m) || m.Piece==null || m.Tile==m.Piece.Ground),
                "Regional construction keeps actor and start walkable, including paving");
            Check(d.Output.Values.Where(m=>m.Piece?.Type==26).All(m=>m.Tile==m.Piece.Ground),"Generated castle paving remains walkable");
            Image("generated-castle");
            var signature=d.Output.Where(k=>k.Value.Piece!=null).ToDictionary(k=>k.Key,k=>k.Value.Piece);
            d.Compare.IsChecked=true;Ready();d.Compare.IsChecked=false;Ready();
            Check(signature.Count==Find(m=>m.Piece!=null).Count && signature.All(k=>d.Output[k.Key].Piece==k.Value),"Compare preserves identical regional placements");
            d.RegionalGeneration.SelectedItem="Eastern Ruins";Ready();
            Check(d.Output.Values.Any(m=>m.Piece?.Type==67) && d.Output.Values.Any(m=>m.Piece?.Type==38),"Eastern Ruins uses actual regional shrine and courtyard pieces");Image("generated-ruins");
            d.RegionalGeneration.SelectedItem="Death Mountain";Ready();
            Check(d.Output.Values.Any(m=>m.Piece?.Type is 45 or 68),"Mountain generator places native boulders and stone objects");
            d.RegionalGeneration.SelectedItem="Village";d.Sliders["Connections"].Value=1;Ready();
            Check(d.Output.Values.Any(m=>m.Piece?.Type==33 && m.Terrain=="auto:path"),"Village terrain paints native streets on planned paths");
            d.RegionalGeneration.SelectedItem="Castle";d.Sliders["Connections"].Value=0;Ready();
            var gateCell=d.Output.First(k=>k.Value.Piece?.Type==69).Key;
            d.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(w.GeneratorCommit);Wait();
            Check(w.Save() && w.DecorModel.Depth.Values.Any(v=>v.Values.Any(m=>m.Piece?.Type==69)),"Save generated editable modules");
            var reopen=new MainWindow(new GameDataChoice("Test","",assets)){Width=1400,Height=860};
            reopen.Show();Pump(reopen.Ready);Pump(reopen.Open(reopen.OpenNode));Wait();
            Check(reopen.DecorModel.ToJson()==w.DecorModel.ToJson(),"Generated footprints survive save and reopen");
            var action=reopen.ShapePaint("Structures");Wait();d=reopen.Shapes;d.HouseTool.SelectedIndex=69;d.Shape.SelectedIndex=0;Pump(d.Pending);
            d.CanvasMap.TestPress(gateCell,true);d.CanvasMap.TestRelease(gateCell);Pump(d.Pending);
            Check(d.Output.TryGetValue(gateCell,out var erased)&&erased.Piece==null && d.Output.Count(k=>k.Value.Piece==null)>=96,"Build removes the whole generated keep");
            d.Close();Pump(action);reopen.Close();
            return;
        }
        Ready();Check(d.RegionalGeneration.SelectedIndex==1,"Expanded terrain includes regional scenery by default");d.RegionalGeneration.SelectedIndex=0;Ready();Image("generator");
        Check(d.Studio && d.Sliders.Count==28 && d.Locks.Count==7,"All controls available in the editor");
        Check(d.ApplyButton.IsEnabled && d.Output.Count>0,"First preview");
        Check(original.Cast<int>().SequenceEqual(w.OpenTiles.Cast<int>()) && w.DecorModel.ToJson()==unedited,"Preview does not edit the map");
        d.Sliders["Rivers"].Value=45;d.Sliders["Hill frequency"].Value=61;d.Sliders["Cliffs"].Value=0;
        d.Sliders["Connections"].Value=2;d.Sliders["Width"].Value=2;
        Check(!d.ApplyButton.IsEnabled,"No stale apply during a slider burst");
        Ready();
        var lakes=Water();var paths=Paths();var hills=Find(m=>m.Rise>0);
        Check(lakes.Count>0 && hills.Count>0 && paths.Count>0,"Hills, roads and water coexist");
        d.Locks["Water"].IsChecked=d.Locks["Paths"].IsChecked=d.Locks["Elevation"].IsChecked=true;
        d.Pins["Flowers"].IsChecked=true;
        int blooms=(int)d.Sliders["Flowers"].Value;
        d.Climate.SelectedIndex=2;
        d.WildSeed.Value=70319;
        Ready();Image("locked");
        Check(lakes.SetEquals(Water()) && paths.SetEquals(Paths()) && hills.SetEquals(Find(m=>m.Rise>0)),"Locked masks survive preset and seed changes");
        Check((int)d.Sliders["Flowers"].Value==blooms && !d.Sliders["Flowers"].IsEnabled,"Pinned slider survives presets");
        var growth=Plants();
        Check(growth.Count>0,"Vegetation generated");
        d.Locks["Vegetation"].IsChecked=true;d.WildSeed.Value=4077;Ready();
        Check(growth.SetEquals(Plants()),"Locked vegetation footprints survive a reroll");
        var stamps=d.Output.Values.Where(m=>m.Stamp!=null).Select(m=>m.Stamp).ToHashSet();
        d.Compare.IsChecked=true;Ready();Check(!d.ApplyButton.IsEnabled && d.Output.Count==0,"Compare is read only");
        d.Compare.IsChecked=false;Ready();Check(lakes.SetEquals(Water()),"Compare returns to locked terrain");
        Check(stamps.SetEquals(d.Output.Values.Where(m=>m.Stamp!=null).Select(m=>m.Stamp)),"Compare preserves exact stamp identities");
        d.ShowSlopes.IsChecked=true;Ready();Check(growth.SetEquals(Plants()),"Ledge overlay preserves layout");
        w.FinishGenerator(false);Wait();
        Check(w.Shapes==null && original.Cast<int>().SequenceEqual(w.OpenTiles.Cast<int>()) && w.DecorModel.ToJson()==unedited,"Cancel discards every preview");
        w.OpenGenerator();d=w.Shapes;d.RegionalGeneration.SelectedIndex=0;Ready();
        d.Sliders["Coverage"].Value=0;Ready();
        Check(d.Output.Count==0 && !d.ApplyButton.IsEnabled,"Zero coverage leaves the map alone");
        d.Sliders["Coverage"].Value=100;
        d.DarkCollection.SelectedIndex=1;Ready();for(int i=0;i<12;i++)
        {
            d.Climate.SelectedIndex=i;Ready();
            Check(d.ApplyButton.IsEnabled,"Preset "+d.Climate.SelectedItem);
            Check(d.Output.All(k=>k.Value.Terrain is not ("wild:tree" or "wild:plant") || !k.Value.Ramp && k.Value.Surface<=0),"No plants on ramps or walls "+i);
            SavePng(d.CanvasMap.Bitmap,Path.Combine(folder,"land-"+i+".png"));
            if(i is 1 or 5 or 8 or 11)Image("preset-"+i);
            log("Flora studio "+i+" "+string.Join(" ",d.Output.Values.GroupBy(m=>m.Plant).Select(g=>g.Key+"="+g.Count())));
            Check(d.Output.Values.All(m=>m.Plant is not (26 or 27) || m.Tile==m.Under && m.Detail>=0 && m.Terrain=="wild:plant"),"Native pickups "+i);
        }
        Check(d.Output.Values.Any(m=>m.Plant==25) && d.Output.Values.Any(m=>m.Plant==24),"Crystal Fen uses local mushrooms and seams");
        Check(w.World.Start is {} home && d.Output.TryGetValue(new(home.X,home.Y),out var start) && start.Terrain=="wild:soil" && start.Surface<1 && start.Crown<0,"Starting grass blends without blocking movement");
        var floor=d.Output[new(actor.X,actor.Y)];
        var startFloor=d.Output[new(w.World.Start.X,w.World.Start.Y)];
        foreach(var replace in new[]{(true,false),(false,true),(true,true)})
        {
            d.OverwriteHeight.IsChecked=replace.Item1;d.OverwriteTerrain.IsChecked=replace.Item2;Ready();
            Check(d.Output.GetValueOrDefault(new(actor.X,actor.Y))==floor &&
                d.Output.GetValueOrDefault(new(w.World.Start.X,w.World.Start.Y))==startFloor,
                $"Replacement {replace} keeps continuous walkable floor at the actor and player start");
        }
        d.OverwriteHeight.IsChecked=d.OverwriteTerrain.IsChecked=false;Ready();
        d.Climate.SelectedIndex=5;
        d.Sliders["Hill frequency"].Value=90;d.Sliders["Rivers"].Value=0;d.Sliders["Lake size"].Value=0;
        d.Sliders["Connections"].Value=0;d.Sliders["Steepness"].Value=100;
        d.Sliders["Ramps"].Value=100;d.Sliders["Height"].Value=3;Ready();
        Check(d.Output.Values.Any(m=>m.Rise==3) && d.Output.Values.Any(m=>m.Ramp),"Tall hills provide a ramp");
        d.Sliders["Vines"].Value=100; Ready();
        Check(d.Output.Values.Any(m=>m.Plant==85 && m.Rise>0 && m.Surface>0 && !m.Ramp),"Blue spruce ledges");
        d.Sliders["Vines"].Value=0; Ready();
        Check(!d.Output.Values.Any(m=>m.Plant==85),"Zero vines clears cliff growth");
        Check(Paths().Count==0 && Water().Count==0,"Disable roads, rivers and lakes");
        d.Sliders["Ramps"].Value=0;d.Sliders["Height"].Value=1;Ready();
        Check(d.Output.Values.All(m=>m.Rise<=1 && !m.Ramp),"Height and ramps respond independently");
        d.Climate.SelectedIndex=0;d.Sliders["Lake size"].Value=36;d.Sliders["Crystals"].Value=18;
        d.Sliders["Hill frequency"].Value=51;Ready();
        Check(d.Output.Values.Any(m=>m.Terrain=="wild:tree" && m.Tile!=m.Under && m.Crown>=0 && m.Foot>0),"Y-sorted stamps with solid feet");
        Image("field");
        d.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(w.GeneratorCommit);Wait();
        var applied=(int[,])w.OpenTiles.Clone();var marks=w.DecorModel.ToJson();
        Check(!original.Cast<int>().SequenceEqual(applied.Cast<int>()) && marks!=unedited,"Apply writes the preview");
        Pump(w.UndoStep(true));Wait();
        Check(original.Cast<int>().SequenceEqual(w.OpenTiles.Cast<int>()),"Undo whole generation");
        Pump(w.UndoStep(false));Wait();
        Check(applied.Cast<int>().SequenceEqual(w.OpenTiles.Cast<int>()) && marks==w.DecorModel.ToJson(),"Redo terrain and scenery together");
        Check(w.Save(),"Save generated field");
        var reopened=new MainWindow(new GameDataChoice("Test","",assets)){Width=1400,Height=860};
        reopened.Show();Pump(reopened.Ready);Pump(reopened.Open(reopened.OpenNode));Wait();
        Check(applied.Cast<int>().SequenceEqual(reopened.OpenTiles.Cast<int>()) && marks==reopened.DecorModel.ToJson(),"Generated field and layers survive reopening");
        reopened.OpenGenerator();d=reopened.Shapes;d.RegionalGeneration.SelectedIndex=0;Ready();
        var saved=reopened.DecorModel.Depth.Values.SelectMany(v=>v.Keys).ToHashSet();
        Check(d.Output.Keys.All(p=>!saved.Contains(p.X|(p.Y<<16))),"Existing saved features stay protected");
        reopened.FinishGenerator(false);reopened.Close();
    }
}
