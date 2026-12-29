using Avalonia.Controls;
using Avalonia.Interactivity;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Modding;
using Triforge.ZeldaGame;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Editor;
internal static partial class SelfTest
{
    private static void GrowthTest(MainWindow w,string folder,string assets,Action<string> log)
    {
        void Check(bool ok,string text){log((ok?"PASS ":"FAIL ")+text);if(!ok)throw new Exception(text);}
        Pump(w.Open(w.Find(MapKind.Field,1)));var before=w.TestRoomsJson;
        w.StartCaveSketch();var d=w.DungeonTool;
        void Ready(){Pump(d.Pending);Pump(Task.Delay(70));}
        Ready();d.Seed.Value=2537;d.Sliders["Rooms"].Value=8;Ready();
        int inspected=0,wet=0,rocks=0,wall=0;
        var kinds=new HashSet<CaveForm>();
        var savedMarks=new Dictionary<int,CaveMark[]>();
        void Shot(Picture p,string name)
        {
            using var bitmap=Controls.Bitmaps.From(p);SavePng(bitmap,Path.Combine(folder,name+".png"));
        }
        void Inspect(string name,bool shots=false)
        {
            int count=0,water=0,ceiling=0;
            savedMarks.Clear();
            foreach(var f in d.Levels)
            foreach(var (cell,baseRoom) in f.Rooms)
            {
                int id=f.Id(cell);
                var original=baseRoom.Shape.Encode(out _);
                var load=GameEngine.Room(id,baseRoom.Header,baseRoom.Shape);Pump(load);
                var raw=load.Result;
                var fit=CaveGrowth.Fit(f,cell,baseRoom,(int)d.Seed.Value.Value,(int)d.Sliders["Details"].Value,d.InteriorTheme,raw);
                Pump(fit);var (room,pic)=fit.Result;
                var marks=room.Relief?.Growth??[];
                string issue=f.Draft.CheckPaths(cell,room,pic.Attributes,false);
                if(!pic.ByTheGame || issue!=null)throw new Exception($"{id} {name} {issue}");
                var tables=GameEngine.RoomTablesFull(id,room.Header,room.Shape);Pump(tables);
                if(tables.Result!=null)throw new Exception(tables.Result);
                if(!original.SequenceEqual(baseRoom.Shape.Encode(out _)))throw new Exception("Preview mutated the underlying room.");
                var expected=(byte[])raw.Attributes.Clone();
                foreach(var m in marks)
                {
                    if(!CaveGrowth.HasBase(m,pic.Attributes))throw new Exception("Missing native footprint.");
                    kinds.Add(m.Form);
                    if(m.Wall)
                    {
                        if(raw.Attributes[m.X+64*m.Y]==0)throw new Exception("Wall formation over empty space.");
                        wall++;ceiling++;continue;
                    }
                    bool pool=m.Form is CaveForm.Pool or CaveForm.Spring;
                    if(pool){wet++;water++;}else rocks++;
                    for(int y=m.Y;y<m.Y+(pool?4:2);y++)
                    for(int x=m.X;x<m.X+(m.Form==CaveForm.Pool?8:pool?4:2);x++)
                    {
                        if(expected[x+64*y]!=0 || x is >=29 and <35 || y is >=29 and <35)
                            throw new Exception("Occupied floor or central aisle.");
                        expected[x+y*64]=(byte)(pool?9:0x27);
                    }
                }
                if(!expected.SequenceEqual(pic.Attributes))throw new Exception("Collision changed outside native props.");
                if(marks.Length>40)throw new Exception("Too many formations.");
                if(cell==f.Draft.Start)
                {
                    var again=CaveGrowth.Fit(f,cell,baseRoom,(int)d.Seed.Value.Value,(int)d.Sliders["Details"].Value,d.InteriorTheme,raw);
                    Pump(again);
                    if(!marks.SequenceEqual(again.Result.Room.Relief?.Growth??[]) || !again.Result.Room.Shape.SameAs(room.Shape))
                        throw new Exception("Same seed produced different cave growth.");
                    var preview=CaveGrowth.Preview(pic.Picture,room.Relief,0);
                    if(shots)
                    {
                        Shot(raw.Picture,name+"-before");Shot(preview,name);
                        for(int t=1;t<=8;t++)Shot(CaveGrowth.Preview(pic.Picture,room.Relief,t*32),name+"-frame"+t);
                    }
                    if(!preview.Bgra.SequenceEqual(CaveGrowth.Preview(pic.Picture,room.Relief,256).Bgra))throw new Exception("Animation did not loop.");
                    if(marks.Any(m=>m.Form is CaveForm.Pool or CaveForm.Spring) &&
                        preview.Bgra.SequenceEqual(CaveGrowth.Preview(pic.Picture,room.Relief,96).Bgra))throw new Exception("Static pool.");
                    if(marks.Any(m=>!m.Wall))
                    {
                        var edit=room.Shape.Clone();edit.Objects[0].RemoveAll(o=>o.B2 is 0x5e or 0xc8);
                        if(CaveGrowth.Retain(room.Relief,edit)?.Growth.Any(m=>!m.Wall)==true)throw new Exception("Orphaned floor art.");
                    }
                }
                savedMarks[id]=marks;
                count+=marks.Length;inspected++;
            }
            Check(d.ApplyButton.IsEnabled && (d.Sliders["Details"].Value==0?count==0:ceiling>0),
                $"{name} routes, native footprints, repeatability and collision. {count} details, {ceiling} on walls, {water} pools.");
            if(d.InteriorTheme?.Motif is "lava" or "furnace" or "sun")Check(water==0,"Dry biome");
            if(d.InteriorTheme?.Motif is "tide" or "bog" or "roots")Check(water>0,"Damp biome");
        }
        for(int i=1;i<=3;i++){d.Style.SelectedIndex=i;Ready();Inspect("layout"+i,true);}
        for(int i=1;i<=Sanctum.Caves.Length;i++){d.ThemeChoice.SelectedIndex=i;Ready();Inspect("biome"+i,true);}
        Check(kinds.Count==Enum.GetValues<CaveForm>().Length && rocks>0 && wet>0 && wall>0,"All cave growth and water variants represented");
        d.ThemeChoice.SelectedIndex=0;d.Sliders["Details"].Value=0;Ready();Inspect("bare");
        d.Sliders["Details"].Value=100;d.FloorCount.Value=2;d.ThemeChoice.SelectedIndex=4;Ready();Inspect("depths",true);
        d.Inspect(d.Plan.Start);Ready();Snap(d,Path.Combine(folder,"preview.png"));
        Check(w.TestRoomsJson==before,"Preview leaves project unchanged");
        d.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Ready();
        Check(d.Accepted,"Commit with stairs and landings. "+d.Notice);Pump(w.DungeonFinished);
        var saved=w.TestRoomsJson;var book=RoomBook.FromJson(saved);
        Check(savedMarks.All(k=>k.Value.SequenceEqual(book.Room(k.Key)?.Relief?.Growth??[])),"Saved art matches every preview");
        Pump(w.UndoStep(true));Check(w.TestRoomsJson==before,"Undo cave details");
        Pump(w.UndoStep(false));Check(w.TestRoomsJson==saved,"Redo cave details");
        Check(w.Save(),"Save test copy");
        var reload=new MainWindow(new GameDataChoice("Test","",assets)){Width=1400,Height=860};
        reload.Show();Pump(reload.Ready);Pump(reload.Open(reload.OpenNode));
        Check(reload.TestRoomsJson==saved,$"Reopened all details. Inspected {inspected} rooms with {wet} pools, {rocks} solid formations and {wall} wall clusters.");
        reload.Close();
        // Exercise the real runtime draw queue on the test engine. A shallow
        // pool and wall outcrop always stay behind the actor, a freestanding
        // spire occludes only when the actor's feet are above its base.
        var depth=GameEngine.Run(()=>
        {
            var snapshot=ZeldaRtl.CaptureState();
            const int id=0x377;
            try
            {
                for(int i=0;i<16;i++)Set_sprite_state(i,0);
                link_z_coord=0;
                var mark=new RoomRelief("stone",[]){Growth=[
                    new(18,18,CaveForm.Spires,0),new(24,24,CaveForm.Spring,1),
                    new(4,15,CaveForm.Quartz,2,CaveFace.West)]};
                RoomRelief.Load([new BookRoom{Id=id,Relief=mark}]);
                if(!RoomRelief.Any)return false;
                bool Frame(int offset,bool behind)
                {
                    int left=(id&15)*512,top=Game.World.Rooms.WorldY((RoomId)id,0);
                    link_x_coord=(ushort)(left+18*8);
                    link_y_coord=(ushort)(top+18*8+offset);
                    Game.Graphics.BeginFrame();RoomRelief.Frame(id);Game.Graphics.SortForDrawing();
                    var list=ZeldaRtl.Env.ppu.extObjs;
                    return list.Count==3 && !list[0].Shadow && (list[0].FrontRects!=null)==behind &&
                        list[1].Shadow && list[2].Shadow;
                }
                return Frame(-16,true) && Frame(16,false);
            }
            finally
            {
                Game.Graphics.BeginFrame();ZeldaRtl.RestoreState(snapshot);
                RoomRelief.Load(book.Rooms);
            }
        });
        Pump(depth);Check(depth.Result,"Runtime depth switches in front of and behind a spire. Water and wall art stay below actors.");
    }
}
