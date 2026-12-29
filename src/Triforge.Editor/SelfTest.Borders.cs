using System.Text.Json;
using Triforge.Api;
using Triforge.Editor.Views;
using Triforge.Modding;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void CheckBorders(MainWindow w,Action<string> log)
    {
        void Check(bool ok,string message){log((ok?"PASS ":"FAIL ")+message);if(!ok)throw new Exception(message);}
        var terrain=JsonSerializer.Deserialize<FieldTerrain.Book>(w.DecorModel.ToJson());
        var paths=OpenBorders.Build(w.World,w.BookModel,terrain).Paths;
        var grid=OpenBorders.Addresses(w.World,w.BookModel);
        Check(grid.Count==w.World.Maps.Count-1 && grid.Values.All(p=>p.Open),"Saved open borders on every generated map");
        Check(paths.Count>grid.Count*3,$"{paths.Count} walkable edge lanes across {grid.Count} maps");
        var sets=new HashSet<Facing>();
        var examples=new HashSet<(bool,Facing)>();
        int free=0;
        foreach(var ((map,side,i),to) in paths)
        {
            var back=(Facing)((int)side^1);
            var a=grid[map];var b=grid[to.Map];
            if(a.Group!=b.Group || Math.Abs(a.Column-b.Column)+Math.Abs(a.Row-b.Row)!=1 ||
                !paths.TryGetValue((to.Map,back,i),out var reverse) || reverse.Map!=map)
                throw new Exception("One-way crossing or a shortcut between non-neighbors");
            var field=w.World.Map(map);
            if(to.Y<2)throw new Exception("Unsafe landing along the north edge");
            if(side is Facing.Left or Facing.Right?to.Y!=i:to.X!=i)throw new Exception("Misaligned crossing");
            sets.Add(side);
            bool road=w.BookModel.Events.Any(e=>e.Name.StartsWith("Road · ") && e.Map==EventBook.FieldKey(map) &&
                e.Pages.Last().Commands.Any(c=>c.Op=="transfer" && c.Arg(1)==to.Map));
            if(!road)free++;
            if(i<5 || i>=(side is Facing.Up or Facing.Down?field.Width:field.Height)-5)continue;
            if(!paths.ContainsKey((map,side,i-1)) || !paths.ContainsKey((map,side,i+1)))continue;
            int dx=side==Facing.Left?-1:side==Facing.Right?1:0,dy=side==Facing.Up?-1:side==Facing.Down?1:0;
            int x=reverse.X-dx,y=reverse.Y-dy;
            if(!terrain.Depth[$"{0x100000+map}/0/{field.Width}/{field.Height}"].TryGetValue(y<<16|x,out var mark) ||
                mark.Surface>0 || mark.Terrain!="wild:soil")continue;
            if(examples.Add((road,side)))
                log($"EDGE {side} m:{map:X}:{x}:{y-1}:1 leads to m:{to.Map:X} at {to.X},{to.Y} shared road {road}");
        }
        Check(sets.Count==4 && free>0,$"Four directions and {free} lanes between regions without a shared road");
        var before=w.TestWorldJson();var old=WorldBook.FromJson(before);
        foreach(var m in old.Maps)m.Region=null;
        Check(OpenBorders.Build(old,w.BookModel,terrain).Paths.Count==paths.Count,"Existing generated grids gain the same exits");
        Check(OpenBorders.Addresses(old,new EventBook()).Count==0,"Unrelated hand-made maps stay independent");
        int id=grid.Keys.First();
        w.SetBorders(id,false);
        Check(OpenBorders.Build(w.World,w.BookModel,terrain).Paths.Count==0,"Road-only option applies to both worlds");
        Pump(w.UndoStep(true));
        Check(w.TestWorldJson()==before,"One Undo restores all open borders");
    }
}
