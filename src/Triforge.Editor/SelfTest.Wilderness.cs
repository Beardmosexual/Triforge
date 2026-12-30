using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void WildernessTest(MainWindow w,string folder,string assets,Action<string> log)
    {
        void Check(bool ok,string what){log((ok?"PASS ":"FAIL ")+what);if(!ok)throw new Exception(what);}
        void Wait()=>Pump(Task.Delay(190));
        void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var original=(int[,])w.OpenTiles.Clone();
        var action=w.ShapePaint();Wait();var d=w.Shapes;
        d.Material.SelectedItem="Biome brush";d.Shape.SelectedIndex=1;
        d.CanvasMap.TestPress(new(1,1),false);d.CanvasMap.TestDrag(new(12,12));d.CanvasMap.TestRelease(new(12,12));
        Pump(d.Pending);
        var normal=d.WildTree(3,0);
        foreach(int t in new[]{0,1,2})for(int v=0;v<4;v++)
        {
            var brush=d.WildTree(t,v);
            Check(brush.SequenceEqual(d.RegionalTree(t+1,v,t==2)) && brush.Length==(t==2?96*112:64*80),
                "Named tree matches generator "+t+"/"+v);
            Check(brush.Any(c=>c==0) && !normal.TakeLast(1024).Select(c=>c==0).SequenceEqual(brush.TakeLast(1024).Select(c=>c==0)),
                "Distinct root silhouette "+t+"/"+v);
        }
        var preview=new uint[320*120];
        Array.Fill(preview,d.SourceGrass);
        int left=8;
        foreach(int kind in new[]{3,0,1,2})
        {
            int width=kind==2?96:64,height=kind==2?112:80;
            var px=d.WildTree(kind,1);
            for(int y=0;y<height;y++)for(int x=0;x<width;x++)
                if(px[y*width+x]!=0)preview[(116-height+y)*320+left+x]=px[y*width+x];
            left+=width+6;
        }
        var large=new uint[960*360];
        for(int y=0;y<360;y++)for(int x=0;x<960;x++)large[y*960+x]=preview[y/3*320+x/3];
        Controls.Png.Write(Path.Combine(folder,"tree-preview.png"),large,960,360);
        for(int i=0;i<19;i++)
        {
            if(i is 10 or 11)continue;
            d.Species.SelectedIndex=i;Pump(d.Pending);
            Check(d.ApplyButton.IsEnabled && d.Output.Count>0,"Brush "+d.Species.SelectedItem);
            Check(d.Output.Keys.All(p=>p.X>=1 && p.X<=12 && p.Y>=1 && p.Y<=12),"Within selection "+i);
            if(i==18)Check(d.Output.Values.Any(m=>m.Surface==0x9999),"Wadeable swamp water");
        }
        d.Close();Pump(action);Wait();
        action=w.ShapePaint();Wait();d=w.Shapes;d.Material.SelectedItem="Wilderness";
        void Ready(){Pump(d.Pending);Wait();}
        Ready();
        Check(d.ApplyButton.IsEnabled && d.Output.Count>220,"Whole-field wilderness");
        foreach(int biome in new[]{0,1,2,3,4,5,6,7})
        {
            d.Climate.SelectedIndex=biome;Ready();
            Check(d.Output.Count>220 && d.ApplyButton.IsEnabled,"Biome "+biome);
            Snap(d,Path.Combine(folder,"biome-"+biome+".png"));
            log($"Biome {biome}: {d.Extra.Count} tiles, {d.Output.Values.Count(m=>m.Terrain=="auto:lake")} water, {d.Output.Values.Where(m=>m.Stamp!=null).Select(m=>m.Stamp).Distinct().Count()} trees");
        }
        d.Climate.SelectedIndex=0;Ready();
        var first=d.Extra.SelectMany(t=>t).ToArray();
        d.WildSeed.Value=268;Ready(); Check(!first.SequenceEqual(d.Extra.SelectMany(t=>t)),"Seed changes artwork");
        d.WildSeed.Value=1842;Ready();Check(first.SequenceEqual(d.Extra.SelectMany(t=>t)),"Seed replay");
        var wet=d.Output.Where(k=>k.Value.Terrain=="auto:lake").Select(k=>k.Key).ToHashSet();
        var trees=d.Output.Where(k=>k.Value.Terrain=="wild:tree").Select(k=>k.Key).ToHashSet();
        Check(trees.Count>0 && wet.Count>0 && d._extraTypes.Values.Any(t=>t==1),"Water, trees and solid bases");
        var plants=d.Output.Where(k=>k.Value.Terrain=="wild:plant").Select(k=>k.Key).ToHashSet();
        d.Scope.SelectedIndex=1;Click(d.Improve);Ready();
        Check(wet.SetEquals(d.Output.Where(k=>k.Value.Terrain=="auto:lake").Select(k=>k.Key)),"Refine preserves water");
        Check(trees.SetEquals(d.Output.Where(k=>k.Value.Terrain=="wild:tree").Select(k=>k.Key)),"Plant pass preserves trunks");
        Check(!plants.SetEquals(d.Output.Where(k=>k.Value.Terrain=="wild:plant").Select(k=>k.Key)),"Plant pass rearranges plants");
        Snap(d,Path.Combine(folder,"refine.png"));
        Check(original.Cast<int>().SequenceEqual(w.OpenTiles.Cast<int>()),"Preview is non-destructive");
        Click(d.ApplyButton);Pump(action);Wait();
        var applied=(int[,])w.OpenTiles.Clone();var over=(int[,])w.OpenUpper.Clone();
        Check(!original.Cast<int>().SequenceEqual(applied.Cast<int>()),"Applied biome");
        Pump(w.UndoStep(true));Wait();Check(original.Cast<int>().SequenceEqual(w.OpenTiles.Cast<int>()),"Undo landscape");
        Pump(w.UndoStep(false));Wait();Check(applied.Cast<int>().SequenceEqual(w.OpenTiles.Cast<int>()) && over.Cast<int>().SequenceEqual(w.OpenUpper.Cast<int>()),"Redo both layers");
        Check(w.Save(),"Wilderness save");
        var reopened=new MainWindow(new GameDataChoice("Test","",assets)){ Width=1400,Height=860 };
        reopened.Show();Pump(reopened.Ready);Pump(reopened.Open(reopened.OpenNode));Wait();
        Check(applied.Cast<int>().SequenceEqual(reopened.OpenTiles.Cast<int>()) && over.Cast<int>().SequenceEqual(reopened.OpenUpper.Cast<int>()),"Saved map and foreground");
        Snap(reopened,Path.Combine(folder,"reload.png"));reopened.Close();
        action=w.ShapePaint();Wait();d=w.Shapes;d.Material.SelectedItem="Wilderness";Ready();d.Scope.SelectedIndex=1;Click(d.Improve);Ready();
        Check(d.Output.Count>0 && !d.Output.Keys.Any(p=>wet.Contains(p)||trees.Contains(p)),"Refine existing plants with protected shoreline and trees");
        d.Close();Pump(action);Wait();
        Check(applied.Cast<int>().SequenceEqual(w.OpenTiles.Cast<int>()),"Cancel refinement");
        action=w.ShapePaint();Wait();d=w.Shapes;d.Material.SelectedItem="Biome brush";d.Shape.SelectedIndex=1;
        d.CanvasMap.TestPress(new(0,0),false);d.CanvasMap.TestDrag(new(29,29));d.CanvasMap.TestRelease(new(29,29));
        foreach(int plant in new[]{10,11})
        {
            d.Species.SelectedIndex=plant;Pump(d.Pending);
            Check(d.Output.Count>0 && d.Output.Keys.All(wet.Contains),"Only water for "+d.Species.SelectedItem);
        }
        d.Close();Pump(action);Wait();
        var marks=w.DecorModel.Depth.Values.SelectMany(a=>a).Where(k=>k.Value.Terrain=="wild:tree").ToList();
        var root=marks.First(m=>m.Value.Under>=0 && m.Value.Tile!=m.Value.Under);
        var trunk=new PixelPoint(root.Key&65535,root.Key>>16);
        action=w.ShapePaint();Wait();d=w.Shapes;d.Material.SelectedItem="Dirt path";d._size.Value=1;
        d.CanvasMap.TestPress(trunk,false);d.CanvasMap.TestRelease(trunk);Pump(d.Pending);
        Check(d.Output.Count>1 && marks.Where(m=>m.Value.Stamp==root.Value.Stamp).All(m=>d.Output.TryGetValue(new(m.Key&65535,m.Key>>16),out var next)&&next.Crown<0),"Painting through trunk removes the whole tree");
        d.Close();Pump(action);Wait();
    }
}
