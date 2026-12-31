using Avalonia;
using Avalonia.Controls;
using Triforge.Editor.Views;
using Triforge.Editor.Engine;
using Triforge.Modding;
using MW=Triforge.Editor.Views.MainWindow;
namespace Triforge.Editor;
internal static partial class SelfTest
{
    private static void NativeSmartTest(MW w,string folder,string assets,Action<string> log)
    {
        void Check(bool ok,string label){log((ok?"PASS ":"FAIL ")+label);if(!ok)throw new Exception(label);}
        void Wait()=>Pump(Task.Delay(150));
        w.SetAuthoringStyle(true);Check(w.VanillaOnly,"Native mode enabled");
        var original=(int[,])w.OpenTiles.Clone();var count=w.TilesModel.Count;
        w.OpenGenerator();Wait();var d=w.Shapes;Pump(d.Pending);
        Check(d!=null && d.Style=="Native field" && d.ApplyButton.IsEnabled,"Native smart generator opens actual preview");
        void Ready(){Pump(d.Pending);log("Native masks: "+string.Join(", ",d.Output.GroupBy(x=>x.Value.Terrain).Select(g=>$"{g.Key??"ground"} {g.Count()}")));}
        bool Native()=>d.NewTiles.Count==0 && d.Extra.Count==0 && d.Output.Values.All(m=>m.Tile>=0 && m.Tile<w.TilesModel.GameCount);
        Ready();Check(Native() && original.Cast<int>().SequenceEqual(w.OpenTiles.Cast<int>()),"Mixed preview uses original tiles and never modifies source");
        Check(d.Output.Values.Any(m=>m.Terrain=="auto:lake"),"Mixed native generation paints connected water");
        Check(d.Output.Values.Any(m=>m.Terrain=="auto:cliff"),"Mixed native generation paints cliffs");
        Check(d.Output.Values.Any(m=>m.Terrain=="auto:path"),"Mixed native generation paints paths");
        Check(d.Output.Values.Any(m=>m.Terrain=="native:vegetation"),"Native generation places whole vegetation stamps");
        Snap(w,Path.Combine(folder,"native-mixed.png"));SavePng(d.CanvasMap.Bitmap,Path.Combine(folder,"native-mixed-map.png"));
        d.NativeLandscape.SelectedIndex=2;Ready();Check(Native() && d.Output.Values.Any(m=>m.Terrain=="auto:lake"),"Coast profile creates native shoreline");
        Check(d.Output.Any(k=>k.Key.X==0 && k.Value.Terrain=="auto:lake"),"Coast touches edge");
        Snap(w,Path.Combine(folder,"native-coast.png"));
        d.NativeLandscape.SelectedIndex=1;Ready();Check(Native() && d.Output.Values.Any(m=>m.Terrain=="auto:cliff"),"Mountain profile creates native cliff mask");
        Check(d.Output.Values.All(m=>m.Terrain!="auto:lake"),"Mountain profile has no water unless enabled");
        d.NativeLandscape.SelectedIndex=3;Ready();Check(Native() && d.Output.Values.Any(m=>m.Terrain=="auto:lake"),"Wetland profile creates native pools");
        d.NativeLandscape.SelectedIndex=4;Ready();Check(Native(),"Settlement profile keeps native references");
        var hasBuilding=d.Output.Values.Any(m=>m.Terrain=="native:building");Check(hasBuilding,"Settlement places a complete native house in compatible look");
        Snap(w,Path.Combine(folder,"native-settlement.png"));
        d.NativeLandscape.SelectedIndex=0;Ready();w.TestKey(Avalonia.Input.Key.Enter);Pump(w.PaintCommit);Wait();
        Check(w.Shapes==null && w.TilesModel.Count==count && w.OpenTiles.Cast<int>().All(t=>t>=0 && t<w.TilesModel.GameCount),"Apply uses original tiles without allocating new art");
        var generated=(int[,])w.OpenTiles.Clone();var marks=w.DecorModel.ToJson();Pump(w.UndoStep(true));Check(original.Cast<int>().SequenceEqual(w.OpenTiles.Cast<int>()),"Undo restores whole unmodified field");
        Pump(w.UndoStep(false));Check(generated.Cast<int>().SequenceEqual(w.OpenTiles.Cast<int>()),"Redo restores native landscape");
        Check(w.Save(),"Save native landscape");var reload=new MW(new GameDataChoice("Native test","",assets)){Width=1400,Height=860};reload.Show();Pump(reload.Ready);Pump(reload.Open(reload.OpenNode));Wait();
        Check(reload.VanillaOnly && reload.DecorModel.ToJson()==marks && generated.Cast<int>().SequenceEqual(reload.OpenTiles.Cast<int>()),"Save and reopen retain native mode and appearance");
        reload.Close();Pump(w.UndoStep(true));
        foreach(string brush in new[]{"Lake","Cliff","Dirt path"})
        {
            var edit=w.ShapePaint(brush);Wait();var paint=w.Shapes;Pump(paint.Pending);paint.Shape.SelectedIndex=1;
            paint.CanvasMap.TestPress(new(3,3),false);paint.CanvasMap.TestDrag(new(12,11));paint.CanvasMap.TestRelease(new(12,11));Pump(paint.Pending);
            Check(paint.ApplyButton.IsEnabled && paint.Output.Count>0 && paint.NewTiles.Count==0 && paint.Extra.Count==0 && paint.Output.Values.All(m=>m.Tile>=0&&m.Tile<w.TilesModel.GameCount),"Smart "+brush+" brush uses native corners without generating art");
            paint.Close();Pump(edit);
        }
    }
}
