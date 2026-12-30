using Avalonia;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Modding;
using Triforge.RomData;
using System.IO.Compression;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void BiomeMaterialTest(MainWindow w,string folder,string assets,Action<string> Log)
    {
        int passed=0;
        void Check(bool good,string what)
        {
            Log($"biome materials: {(good?"OK":"FAILED")} {what}");
            if(!good)throw new InvalidOperationException(what);
            passed++;
        }
        void Settle()=>Pump(Task.Delay(450));
        var field=FindNode(w,MapKind.Field,1);
        w.Select(field);Pump(w.Open(field));Settle();
        w.SetLayer(EditLayer.Lower);
        w.SetTool(PaintTool.Surface);
        var grid=w.MapGrid;
        bool compact=true;
        void Paint(int picker,int x,int y,int ex,int ey)
        {
            var old=w.World.Tilesets?.SingleOrDefault()?.Surfaces?.Count??0;
            w.SurfacePicker.SelectedIndex=picker;
            grid.TestPress(new(x,y),false);grid.TestDrag(new(ex,ey));grid.TestRelease(new(ex,ey));Settle();
            var count=w.World.Tilesets.Single().Surfaces.Count;
            var used=w.OpenTiles.Cast<int>().ToHashSet();
            compact &= Enumerable.Range(old,Math.Max(0,count-old)).All(i=>used.Contains(BookMap.OwnBase+i));
        }
        int[,] Copy()=>(int[,])w.OpenTiles.Clone();
        bool Same(int[,] a,int[,] b)=>a.Cast<int>().SequenceEqual(b.Cast<int>());
        int beforeBase=w.OpenTiles[0,0];
        Check(w.Save(),"native baseline saved");
        var baseline=File.ReadAllBytes(assets);
        var all=GameEngine.Run(()=>
        {
            var list=new List<uint[]>();
            for(int kind=2;kind<=15;kind++)for(int v=0;v<256;v+=11)
                list.Add(BiomeMaterial.Render(kind,v,SurfaceRecipe.LocalTile));
            return list;
        });
        Pump(all);
        Check(all.Result.Count==14*24 && all.Result.All(p=>p.Length==256&&p.All(c=>c>>24==255)),
            "14 original biomes, 24 variations each render from compatible local assets");
        Check(all.Result.Select(p=>string.Join(",",p)).Distinct().Count()>24,"distinct regional treatments");
        // (the plain ground of a floor is one color, in every version of the game: the French one's is its own)
        static uint Ground(uint[] p)=>p.GroupBy(c=>c).MaxBy(g=>g.Count()).Key;
        var skull=GameEngine.Run(()=>(Ground(BiomeMaterial.Render(10,0,SurfaceRecipe.LocalTile)),Ground(BiomeMaterial.Render(10,1,SurfaceRecipe.LocalTile))));
        Pump(skull);
        Check(skull.Result.Item1==skull.Result.Item2,"one ground color in the Dark World's Skull Woods");
        var initial=Copy();
        for(int i=0;i<14;i++)
        {
            int x=2+(i%5)*5,y=2+(i/5)*7;
            Paint(8+i,x,y,x+1,y+1);
            var set=w.World.Tilesets.Single();
            int id=w.OpenTiles[y+1,x+1]-BookMap.OwnBase;
            Check(id>=0 && set.Surfaces[id].Algorithm==3 && set.Surfaces[id].Material==i+2,RegionMaterial.Names[8+i]+" painted");
        }
        // Connect a light/dark material and one of the earlier surface palettes.
        Paint(8,6,2,6,5); // broken stone
        Paint(10,9,4,9,6); // marsh grass
        Paint(3,12,5,14,6); // rocky ground, existing surface material
        Check(compact,"intermediate new recipes compacted at each stroke end");
        var full=Copy();
        var recipes=w.World.Tilesets.Single().Surfaces;
        Check(recipes.Any(r=>r.Algorithm==3 && r.Region.Contains("2,") && r.Region.Contains("4")), "adjacent biome regions blend across strokes");
        Check(recipes.Any(r=>r.Algorithm==3 && r.Region.Contains("34")&&r.Region.Contains("4")),"surface and regional edges share one recipe");
        Check(full[15,15]==initial[15,15],"start tile remains protected");
        Paint(7,10,4,10,4);
        var restored=Copy();
        Check(restored[5,11]==beforeBase,"restore local ground recalculates biome edges");
        Pump(w.UndoStep(true));Settle();Check(Same(full,Copy()),"undo removes only restore stroke");
        Pump(w.UndoStep(false));Settle();Check(Same(restored,Copy()),"redo restores identical region map");
        w.SurfacePicker.SelectedIndex=10;w.FitMap();Settle();
        Snap(w,Path.Combine(folder,"Additional-Biomes-Actual-Editor.png"));
        Check(w.Save(),"biome project saved");
        Check(File.ReadAllBytes(assets).SequenceEqual(baseline),"native data unchanged, all biome tiles are recipes");
        var book=WorldBook.Beside(assets);
        var expected=book.Tilesets.Single().Surfaces;
        string dir=Path.GetDirectoryName(assets);
        Check(!Directory.Exists(Path.Combine(dir,BookTileset.Folder)),"no generated pictures in saved project");
        w.TestSharePath=Path.Combine(folder,"Biome-Map.tfmap");
        Pump(w.TestExportMap());
        var single=MainWindow.ReadShared(w.TestSharePath);
        Check(single is { Kind: "map", TilesetPicture: null } && single.Tileset.Surfaces.SequenceEqual(expected),"map-only file holds biome recipes, no picture");
        w.TestSharePath=null;
        string shared=Path.Combine(folder,"biome-private-test.tfgame");
        w.TestShareGamePath=shared;Pump(w.ShareMyGame());Settle();
        using(var z=ZipFile.OpenRead(shared))
            Check(z.Entries.Any(e=>e.FullName=="files/zelda3_world.json")&&!z.Entries.Any(e=>e.FullName.EndsWith(".png")||e.FullName.EndsWith(".dat")),
                "portable archive contains references, not extracted images");
        string root=Path.Combine(Path.GetDirectoryName(dir),"ROOT"),into=Path.Combine(folder,"biome-imported");
        SharedGame.Install(shared,Path.Combine(root,"zelda3_assets.dat"),Path.Combine(root,"zelda3_assets.tables"),into,"zelda3_assets.dat","zelda3_assets.tables");
        string imported=Path.Combine(into,"zelda3_assets.dat");
        var actual=WorldBook.Beside(imported);
        Check(actual.Tilesets.Single().Surfaces.SequenceEqual(expected)&&actual.Map(1).GetTiles().SequenceEqual(restored.Cast<int>()),"recipe map recreated from compatible local base");
        var again=new MainWindow(new GameDataChoice("Imported biome field","",imported)){Width=1400,Height=860};
        again.Show();Pump(again.Ready);var fn=FindNode(again,MapKind.Field,1);again.Select(fn);Pump(again.Open(fn));Settle();
        Check(Same(restored,again.OpenTiles),"fresh editor reopened every regional variant");
        var runtime=GameEngine.Run(()=>SurfaceRecipe.Image(actual.Tilesets.Single().Surfaces));Pump(runtime);
        Check(runtime.Result.FrameCount>=expected.Count && runtime.Result.GetPixels().Any(c=>c!=0),"runtime reconstructs original biome palettes");
        var registered=GameEngine.Run(()=>
        {
            if(!WorldBook.Apply(imported)||WorldBook.WorldOf(1)==null)return false;
            var registry=Triforge.Api.Game.World.Tiles;
            var field=registry.GetType().GetField("s_outPictures",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            var entries=(System.Collections.IDictionary)field.GetValue(registry);
            var maps=(Array)entries[(WorldBook.WorldOf(1),false)];
            return maps!=null && ((System.Collections.IDictionary)maps.GetValue(1)).Count==4*restored.Cast<int>().Count(id=>id>=BookMap.OwnBase);
        });Pump(registered);
        Check(registered.Result,"actual game startup registers the imported biome tiles");
        again.Close();
        var original=w.World.Tilesets.Single();
        int copy=w.CopyField(1);Settle();
        var copiedMap=w.World.Map(copy);
        var copiedSet=w.World.Tilesets.Single(t=>t.Id==copiedMap.Tileset);
        Check(copiedSet.Id!=original.Id && copiedSet.Surfaces.SequenceEqual(original.Surfaces),"copy gets its own version 3 recipes");
        var cn=FindNode(w,MapKind.Field,copy);w.Select(cn);Pump(w.Open(cn));Settle();
        Check(Same(restored,Copy()),"copied map shows the same biome floor");
        w.ChangeField(copy,copiedMap.Name,copiedMap.Folder,copiedMap.Width,copiedMap.Height,0x5b,copiedMap.Music,copiedMap.Weather);Settle();
        var changed=w.World.Tilesets.Single(t=>t.Id==w.World.Map(copy).Tileset);
        Check(changed.Surfaces.All(r=>r.Look==0x5b) && changed.Surfaces.Zip(expected).All(p=>p.First.Material==p.Second.Material && p.First.Variant==p.Second.Variant),"look change preserves regional material and variation");
        Check(original.Surfaces.SequenceEqual(expected),"original map recipes remain unchanged");
        Pump(w.DeleteNode(FindNode(w,MapKind.Field,copy)));Settle();
        Check(w.World.Map(copy)==null && w.World.Tilesets.Single().Id==original.Id,"deleting map releases its biome recipes");
        Pump(w.UndoStep(true));Settle();
        Check(w.World.Map(copy)!=null && w.World.Tilesets.Count==2,"undo restores deleted map and regional recipe list");
        Log($"biome materials: {passed} OK, 0 FAILED");
    }
}
