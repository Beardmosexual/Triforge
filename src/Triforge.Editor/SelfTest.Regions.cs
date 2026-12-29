using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
namespace Triforge.Editor;
internal static partial class SelfTest
{
    private static void RegionTest(MainWindow w,string folder,string assets,Action<string> log)
    {
        void Check(bool ok,string what){log((ok?"PASS ":"FAIL ")+what);if(!ok)throw new Exception(what);}
        void Wait()=>Pump(Task.Delay(180));
        void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var original=(int[,])w.OpenTiles.Clone();
        // Remove the earlier stamp test’s depth marks on matching grass tiles.
        w.DecorModel.Depth.Clear();
        var action=w.ShapePaint();Wait();var d=w.Shapes;
        void Open(){d.Material.SelectedItem="Blend biomes";d.Shape.SelectedIndex=1;Pump(d.Pending);}
        void Paint(int kind,int x,int y,int u,int v,bool erase=false,int shape=1)
        {
            d.RegionPicker.SelectedIndex=kind;d.Shape.SelectedIndex=shape;
            d.CanvasMap.TestPress(new(x,y),erase);d.CanvasMap.TestDrag(new(u,v));d.CanvasMap.TestRelease(new(u,v));
            Pump(d.Pending);
        }
        void Capture(string name){Wait();Snap(d,Path.Combine(folder,name+".png"));}
        Open();
        Paint(8,0,0,4,4);
        Check(d.Output.Count>0 && d.Output.Values.Any(m=>m.Biome==152),"Selected palette tile");
        d.ClearRegions();Pump(d.Pending);
        Paint(6,0,0,14,14);Paint(0,15,0,29,14);
        Paint(2,0,15,14,29);Paint(4,15,15,29,29);
        Check(d.ApplyButton.IsEnabled && d.Output.Count==900,"Four regions meet at the center");

        Capture("cross");
        Paint(3,9,10,19,20,false,2);Paint(7,6,3,10,21,false,2);
        Paint(1,15,1,25,10,false,2);Paint(5,21,14,28,24,false,2);
        Paint(4,11,12,11,12);
        Check(d.Output.Values.Select(m=>m.Biome).Distinct().Count()==8,"Eight regional surfaces");
        Capture("regions");
        Check(d._extraTypes.Count==0,"Walkable floors");
        d.ClearRegions();Pump(d.Pending);
        Check(!d.ApplyButton.IsEnabled && d.Output.Count==0,"Clear draft");
        d.UndoMask();Pump(d.Pending);Check(d.Output.Count==900,"Undo clear");
        Paint(0,0,0,29,29,true);Check(d.Output.Count==0,"Right-drag lifts sketch");
        d.UndoMask();Pump(d.Pending);Check(d.Output.Count==900,"Undo right-drag");
        Check(original.Cast<int>().SequenceEqual(w.OpenTiles.Cast<int>()),"Draft preserves map");
        Click(d.ApplyButton);Pump(action);Wait();
        var applied=(int[,])w.OpenTiles.Clone();
        Pump(w.UndoStep(true));Wait();Check(original.Cast<int>().SequenceEqual(w.OpenTiles.Cast<int>()),"Undo all strokes");
        Pump(w.UndoStep(false));Wait();Check(applied.Cast<int>().SequenceEqual(w.OpenTiles.Cast<int>()),"Redo all strokes");
        Check(w.Save(),"Save mixed field");
        var reopened=new MainWindow(new GameDataChoice("Test","",assets)){Width=1400,Height=860};
        reopened.Show();Pump(reopened.Ready);Pump(reopened.Open(reopened.OpenNode));Wait();
        Check(applied.Cast<int>().SequenceEqual(reopened.OpenTiles.Cast<int>()),"All mixed tiles reopen");
        action=reopened.ShapePaint();Wait();d=reopened.Shapes;Open();
        Paint(0,2,3,5,8);
        Check(d.Output.Keys.Any(p=>p.X==1) && d.Output.Keys.All(p=>p.X>=1 && p.X<=6 && p.Y>=2 && p.Y<=9),"Reflow saved neighbors locally");
        Capture("repaint");
        Paint(9,0,0,29,29);Check(d.Output.Count==900 && d.Output.Values.All(k=>k.Tile==52 && k.Biome==0),"Restore original ground");
        d.Close();Pump(action);Wait();reopened.Close();
        action=w.ShapePaint();Wait();d=w.Shapes;Open();
        Paint(0,0,0,3,3);
        Paint(0,3,3,7,7,false,0);
        Paint(1,8,8,10,10);
        Paint(6,3,2,5,5);
        Check(d.Output.Count>0,"Freehand and overlapping strokes");
        d.Close();Pump(action);Wait();
        Check(applied.Cast<int>().SequenceEqual(w.OpenTiles.Cast<int>()),"Cancel preserves mixed field");
        action=w.ShapePaint();Wait();d=w.Shapes;Open();
        Paint(6,0,0,29,29);
        Paint(7,2,1,18,23,false,2);
        Paint(1,14,0,29,16,false,2);
        Paint(0,17,0,28,12,false,2);
        Paint(0,22,2,29,9,false,2);
        Paint(2,0,13,16,29,false,2);
        Paint(2,0,18,11,29);
        Paint(3,2,17,12,24,false,2);
        Paint(3,0,22,7,28,false,2);
        Paint(5,12,15,29,29,false,2);
        Paint(5,22,19,29,29);
        Paint(4,18,18,29,26,false,2);
        Paint(4,18,24,25,29,false,2);
        Capture("landscape");
        Click(d.ApplyButton);Pump(action);Wait();
        action=w.ShapePaint();Wait();d=w.Shapes;
        d.Material.SelectedItem="Biome brush";Paint(0,2,1,13,13);
        Check(d.Output.Values.Any(m=>m.Terrain=="wild:tree" && m.Biome>0),"Trees remember biome below");
        Click(d.ApplyButton);Pump(action);Wait();
        var crowns=(int[,])w.OpenUpper.Clone();
        action=w.ShapePaint();Wait();d=w.Shapes;Open();Paint(5,0,0,14,14);
        Check(d.Output.Values.Any(m=>m.Terrain=="wild:tree" && m.Tile!=m.Under)
            && d._extraTypes.Values.Any(t=>t==1) && d.Canopy.Count==0,"Repainting retains trunks and canopies");
        Click(d.ApplyButton);Pump(action);Wait();
        Check(crowns.Cast<int>().SequenceEqual(w.OpenUpper.Cast<int>()),"Tree foreground unchanged");
        action=w.ShapePaint();Wait();d=w.Shapes;Open();
        for(int i=0;i<8;i++)Paint(i,i*3,0,i*3+2,29);
        for(int i=0;i<8;i++)Paint(i,0,i*3,23,i*3);
        Check(d.Output.Values.Select(m=>m.Biome).Distinct().Count()>=8,"All pairings and one-tile strips");
        Capture("matrix");
        d.Close();Pump(action);Wait();
        action=w.ShapePaint();Wait();d=w.Shapes;d.Material.SelectedItem="Lake";
        Paint(0,14,10,28,26,false,2);
        Check(d.Output.Values.Any(m=>m.Terrain=="auto:lake" && m.Under>=0),"Water retains regional floor");
        Capture("shore");
        d.Close();Pump(action);Wait();
        foreach(int look in new[]{0,3,48,60})
        {
            int id=w.CopyArea(look);
            Pump(w.Open(Find(w.Maps,MapKind.Field,id)));Wait();
            var before=(int[,])w.OpenTiles.Clone();
            action=w.ShapePaint();Wait();d=w.Shapes;Open();
            Paint(look switch { 0=>4,3=>6,48=>2,_=>0 },0,0,before.GetLength(1)-1,before.GetLength(0)-1,false,2);
            Check(d.ApplyButton.IsEnabled && d.Output.Count>0 && d.Output.Count<before.Length,"Original map copy "+look);
            Check(d.Output.Keys.All(p=>d.Output[p].Tile==before[p.Y,p.X] || w.TilesModel.Types(before[p.Y,p.X]).All(t=>t is 0 or 0x40 or 0x48 or 0x4a or 0x4b)),"Only walkable map floors "+look);
            Capture("original-"+look);
            d.Close();Pump(action);Wait();
            Check(before.Cast<int>().SequenceEqual(w.OpenTiles.Cast<int>()),"Copy preview preserved "+look);
        }
    }
}
