using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Modding;
using Triforge.ZeldaGame;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void RoomPaintTest(MainWindow w,string folder,Action<string> log)
    {
        int count=0;
        void Check(bool pass,string what)
        {
            if(!pass) throw new InvalidOperationException("Room painting: "+what);
            log($"PASS Room painting {++count:00}: {what}");
        }
        void Wait()
        {
            if(w.Shapes!=null)Pump(w.Shapes.Pending);
            for(int i=0;i<300 && (w.RoomBusy || i<4);i++)Pump(Task.Delay(15));
        }
        Button Named(string name)=>w.GetVisualDescendants().OfType<Button>().Single(x=>x.Name==name && x.IsEffectivelyVisible);
        void Click(Button b){b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(w.WorkspaceSwitch);Wait();}
        void Tool(string name)=>Click(Named("RoomPaint"+name));
        void Stroke(int x,int y,int x2,int y2,bool right=false)
        {
            var grid=w.MapGrid;
            Point At(int u,int v)=>grid.TranslatePoint(grid.PointOf(new PixelPoint(u,v)),w)!.Value;
            var a=At(x,y);var z=At(x2,y2);
            var button=right?MouseButton.Right:MouseButton.Left;
            w.MouseMove(a);w.MouseDown(a,button);
            for(int i=1;i<=6;i++)w.MouseMove(new Point(a.X+(z.X-a.X)*i/6,a.Y+(z.Y-a.Y)*i/6),
                right?RawInputModifiers.RightMouseButton:RawInputModifiers.LeftMouseButton);
            w.MouseUp(z,button);Wait();
        }
        void Shot(string name)=>Snap(w,Path.Combine(folder,name+".png"));
        int id=w.EmptyProject?w.TestMakePlace("Dungeon paint",0,w.TestLooks(0).First().Room):0xc9;
        Wait();var node=Find(w.Maps,MapKind.Room,id);
        Pump(w.Open(node));Wait();Pump(w.EnterMapEvents());Wait();
        var original=w.RoomModel.Get(id);
        var book=w.BookModel.ToJson();
        Click(w.PaintMode);w.FitMap();w.SetGrid(false);Wait();
        Check(w.Shapes is {RoomCanvas:true} && w.PaintMode.IsChecked==true,"Paint opens directly over the room from Events");
        Check(!w.Shapes.NeedsReview && !w.Shapes.ApplyButton.IsEnabled,"no empty undo step on entry");
        Shot("panel");
        Stroke(18,18,44,18);
        Check(w.Shapes.ApplyButton.IsEnabled && w.Shapes.RoomDirty,"dragging walls produces a native preview");
        Check(original.SameAs(w.RoomModel.Get(id)),"preview has no effect on the saved room");
        Shot("walls");
        var compare=(ToggleButton)Named("RoomPaintCompare");
        compare.IsChecked=true;Wait();
        Check(!w.Shapes.ApplyButton.IsEnabled,"Original is a read-only view");
        compare.IsChecked=false;Wait();
        Check(w.Shapes.ApplyButton.IsEnabled,"leaving comparison restores the draft");
        Stroke(18,18,44,18,true);
        Check(!w.Shapes.RoomDirty,"right-drag reverses the wall brush without changing the original");
        w.TestKey(Avalonia.Input.Key.Z,KeyModifiers.Control);Wait();
        Tool("Carve");Stroke(27,18,27,18);
        Shot("cut");
        w.TestKey(Avalonia.Input.Key.Z,KeyModifiers.Control);Wait();
        Check(w.Shapes.RoomDirty,"stroke undo leaves the preceding wall in place");
        w.TestKey(Avalonia.Input.Key.Y,KeyModifiers.Control);Wait();
        Tool("ClearWalls");
        Check(!w.Shapes.RoomDirty,"clearing all painted walls restores the original empty plan");
        Tool("Fill");
        Check(((ToggleButton)Named("RoomPaintCarve")).IsChecked==true,"Fill switches to carving");
        Tool("Shape1"); Stroke(10,10,27,35);
        Stroke(33,25,52,53);
        Tool("Shape0"); Stroke(18,28,45,28);
        Check(w.Shapes.ApplyButton.IsEnabled,"overlapping rooms connected by a carved passage compile");
        Shot("carve");
        foreach(string category in new[]{"Floors","Furniture","Debris","Decor"})
        {
            Tool(category);
            var choices=w.GetVisualDescendants().OfType<ToggleButton>().Where(b=>b.Name?.StartsWith("RoomSwatch_")==true).ToList();
            log(category+" options: "+string.Join(" ",choices.Select(c=>((RoomPiece)c.Tag).Name)));
            Check(choices.Any(b=>b.IsChecked==true),category+" offers a selected visual brush");
            if(category=="Furniture")Shot("furniture");
        }
        Tool("Floors"); Tool("Shape1"); Stroke(12,12,26,20);
        Shot("floors");
        Tool("Pits"); Stroke(39,36,47,46);
        var pits=w.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Name=="RoomPaintPitReturn");
        if(w.EmptyProject)
        {
            Check(pits.IsChecked==true,"a new room without a destination defaults to a safe pit return");
            pits.IsChecked=false;Wait();
            w.TestKey(Avalonia.Input.Key.Z,KeyModifiers.Control);Wait();
            Check(pits.IsChecked==true,"Undo restores the choice of pit behavior");
        }
        Shot("pits");
        Tool("Rails");Tool("Shape0");Stroke(34,34,50,34);
        Stroke(49,34,49,47);
        if(w.EmptyProject)
        {
            Stroke(41,34,41,34,true);
            w.TestKey(Avalonia.Input.Key.Z,KeyModifiers.Control);Wait();
        }
        Tool("Debris");Stroke(34,49,46,49);
        Tool("Furniture");Stroke(14,25,14,25);
        Stroke(24,25,24,25);
        Tool("Decor");
        if(w.EmptyProject)Click(Named("RoomSwatch_2_20"));
        Stroke(40,27,40,27);
        Check(w.Shapes.ApplyButton.IsEnabled,"mixed room materials preview together");
        Shot("decor");
        w.TestKey(Avalonia.Input.Key.C);Wait();
        Check(w.Shapes.CanvasMap.Overlay!=null,"C shows the game collision overlay for the draft");
        Shot("collision");
        w.TestKey(Avalonia.Input.Key.C);Wait();
        Check(w.Shapes.CanvasMap.Overlay==null && w.Shapes.ApplyButton.IsEnabled,"hiding collision keeps the painting ready to apply");
        Tool("Apply");Pump(w.PaintCommit);Wait();
        var painted=w.RoomModel.Get(id);
        log($"Applied: {w.StateText} {w.Shapes?._count.Text}");
        Check(w.Shapes==null && !painted.SameAs(original),"Apply updates the room and returns to Stamp");
        Check(w.BookModel.ToJson()==book && original.Doors.Zip(painted.Doors).All(p=>p.First.SequenceEqual(p.Second)),"event book and door list preserved");
        Check(original.Objects[0].SequenceEqual(painted.Objects[0].Take(original.Objects[0].Count)) && original.Objects[1].SequenceEqual(painted.Objects[1]) && original.Objects[2].SequenceEqual(painted.Objects[2]),"original room objects and other layers intact");
        Check(w.OpenPicture.ByTheGame,"the game renders the committed room");
        log("Painted types: "+string.Join(" ",painted.Objects[0].Skip(original.Objects[0].Count).GroupBy(RoomObjectBytes.Id).Select(g=>$"{g.Key:X2}x{g.Count()}")));
        log("Attributes: "+string.Join(", ",new[]{(2,2),(12,12),(18,27),(32,27),(42,41),(37,34),(49,37),(26,45)}.Select(q=>$"{q.Item1},{q.Item2}={w.OpenPicture.Attributes[q.Item2*64+q.Item1]:X2}")));
        Shot("applied");
        Pump(w.UndoStep(true));Wait();
        Check(original.SameAs(w.RoomModel.Get(id)),"one map Undo restores the exact original room");
        if(w.EmptyProject)Check(!RoomBook.FromJson(w.TestRoomsJson).Room(id).PitsHurt,"map Undo includes the pit rule");
        Pump(w.UndoStep(false));Wait();
        Check(painted.SameAs(w.RoomModel.Get(id)),"Redo restores all of the painting");
        Check(w.Save(),"the painted room saves");
        var decor=DecorBook.Beside(w.DataPath);
        Check(decor.RoomPaints.TryGetValue($"{id}/0",out var saved) && saved.Matches(painted.Objects[0]),"editable metadata follows the exact native room pieces");
        log($"Saved paint: {saved.Plan.Ground.Count} floor, {saved.Plan.Rock.Count} wall, {saved.Plan.Props.Count} props, {saved.Plan.Across.Count}+{saved.Plan.Down.Count} rail");
        Check(saved.Plan.Compile().Select(RoomPaint.Pack).SequenceEqual(saved.Bytes),"recompiling the saved brush data produces exactly the same native commands");
        var altered=painted.Clone();
        altered.Objects[0].RemoveAt(saved.Start);
        Check(!saved.Matches(altered.Objects[0]),"Stamp edits cannot be silently replaced on the next paint session");
        if(w.EmptyProject)
        {
            Check(RoomBook.Beside(w.DataPath).Room(id).PitsHurt,"Redo and save retain the custom room pit rule");
            Check(saved.Plan.Ground.Values.Contains(0xc5) && saved.Plan.Ground.Values.Contains(0xa4)
                && saved.Plan.Props.Count>=3 && saved.Plan.Across.Count==17 && saved.Plan.Down.Count==14,"surfaces, decoration and both railing directions persist");
            var walk=GameEngine.Run(()=>WalkPaintedRoom(w.DataPath,id,folder));
            Pump(walk);
            foreach(var (success,label) in walk.Result)Check(success,label);
        }
        var originalWindow=w;
        var reopened=new MainWindow(new GameDataChoice("Reopen painted room","",w.DataPath)){Width=1160,Height=720};
        try
        {
            reopened.Show();Pump(reopened.Ready);Pump(reopened.Open(Find(reopened.Maps,MapKind.Room,id)));
            Check(painted.SameAs(reopened.RoomModel.Get(id)),"a fresh editor reopens exactly the saved room");
            w=reopened;w.SetLayer(EditLayer.Lower);Click(w.PaintMode);w.FitMap();Wait();
            int rock=saved.Plan.Rock.OrderBy(b=>Math.Abs(b/8-5)+Math.Abs(b%8-3)).First();
            int x=rock%8*8+3,y=rock/8*8+3;
            Tool("Carve");Stroke(x,y,x,y);
            Check(w.Shapes.RoomDirty && w.Shapes.ApplyButton.IsEnabled,"saved walls are still carveable after reopening");
            Shot("reopened");
            w.TestSwitchChoice=_=>1; Click(w.StampMode);
            Check(w.Shapes==null && painted.SameAs(w.RoomModel.Get(id)),"discarding a new draft preserves the saved room");
        }
        finally {reopened.Close();}
        if(originalWindow.EmptyProject)
        {
            w=originalWindow;
            int house=w.TestMakePlace("Furnishing studio",1,0x104);
            Wait();Pump(w.Open(Find(w.Maps,MapKind.Room,house)));Wait();
            Pump(w.EnterMapEvents());Wait();
            w.TestKey(Avalonia.Input.Key.T);Pump(w.WorkspaceSwitch);Wait();w.FitMap();Wait();
            Check(w.Shapes is {RoomCanvas:true},"T opens painting from the event layer of a house");
            Tool("Furniture");
            Shot("house");
            var bed=w.GetVisualDescendants().OfType<ToggleButton>().FirstOrDefault(c=>c.Tag is RoomPiece {Name:"Bed"});
            Check(bed!=null,"a house offers a bed from its own graphics without searching other styles");
            Click(bed);
            Check(w.MapGrid.Ghost!=null,"a furnishing follows the cursor before placement");
            Stroke(15,14,15,14);
            Tool("Apply");Pump(w.PaintCommit);Wait();
            Check(w.Shapes==null && w.RoomModel.Get(house).Objects[0].Any(o=>RoomLook.NameOf(o)=="Bed"),"the selected bed is placed as native room furniture");
            Check(w.Save(),"the house and painted dungeon save together");
        }
        log($"Room painting: {count} passed");
    }

    private static List<(bool,string)> WalkPaintedRoom(string assets,int id,string folder)
    {
        var results=new List<(bool,string)>();
        var snapshot=ZeldaRtl.CaptureState();
        var runner=MapEventRunner.Instance;
        void Frame(Buttons input=Buttons.None)
        {
            GraphicsRegistry.Instance.BeginFrame();
            ZeldaRtl.RunFrame((int)runner.Filter(input,Buttons.None));
            runner.AfterFrame(); TextRegistry.Instance.AfterFrame();
            GraphicsRegistry.Instance.SortForDrawing();
        }
        try
        {
            runner.Use(new());Ram.sram_progress_indicator=2;
            Game.World.ModWorlds.Warp(null,0x2c,18,12);
            for(int i=0;i<500 && !(i>45 && Ram.main_module_index==9 && Ram.submodule_index==0);i++)Frame();
            Game.Link.MaxHealth=160;Game.Link.Health=160;Ram.link_player_handler_state=0;
            RoomBook.Apply(assets);
            Game.World.Rooms.Enter(id,13,13);
            string map=EventBook.MapKey(true,id);
            for(int i=0;i<600 && !(i>55 && Game.World.IsIndoors && MapEventRunner.MapNow()==map && Ram.submodule_index==0);i++)Frame();
            results.Add((Game.World.IsIndoors && MapEventRunner.MapNow()==map,"the engine enters the saved custom room"));
            int Tile(int x,int y)=>Ram.Get_dung_bg2_attr_table(x+y*64);
            results.Add((Tile(12,12)==0 && Tile(32,27)==0 && Tile(26,45)==1,"the painted floor and carved passage are walkable and the filled area is solid"));
            results.Add((Tile(42,41)==0x20 && Tile(37,34)==2 && Tile(49,37)==2,"the runtime loads pit and railing collision on the painted tiles"));
            var start=MapEventRunner.LinkCell(map);
            for(int i=0;i<100 && MapEventRunner.LinkCell(map).X<18;i++)Frame(Buttons.Right);
            var after=MapEventRunner.LinkCell(map);
            results.Add((after.X>=18 && after.X>start.X,$"Link walks across the carved passage ({start} to {after})"));
            for(int i=0;i<65;i++)Frame(Buttons.Down);
            var stopped=MapEventRunner.LinkCell(map);
            results.Add((stopped.Y>after.Y && stopped.Y<17 && stopped.X==after.X,$"the painted railing stops Link before the pit ({stopped})"));
            int side=ZeldaRtl.Env.ppu.extraLeftRight,width=256+side*2;
            var buffer=new byte[width*240*4];
            ZeldaRtl.DrawPpuFrame(buffer,width*4,Triforge.Snes.Ppu.kPpuRenderFlags_NewRenderer);
            var pixels=new uint[256*224];
            for(int y=0;y<224;y++)for(int x=0;x<256;x++)
            {
                int at=(y*width+x+side)*4;
                pixels[y*256+x]=0xff000000u | (uint)buffer[at+2] | (uint)buffer[at+1]<<8 | (uint)buffer[at]<<16;
            }
            Controls.Png.Write(Path.Combine(folder,"playing.png"),pixels,256,224);
            bool returns=Triforge.ZeldaGame.Dungeon.Dungeon_IsPitThatHurtsPlayer();
            results.Add((returns,"the game registers the custom room’s pit return"));
            if(returns)
            {
                int health=Game.Link.Health;
                Game.Link.X=Game.World.Rooms.WorldX((RoomId)id,33*8);
                Game.Link.Y=Game.World.Rooms.WorldY((RoomId)id,40*8);
                for(int i=0;i<185 && Game.Link.Health==health;i++)Frame(Buttons.Right);
                for(int i=0;i<180;i++)Frame();
                var returned=MapEventRunner.LinkCell(map);
                results.Add((Game.Link.Health<health && MapEventRunner.MapNow()==map && Ram.submodule_index==0 &&
                    returned.X<18,$"Link falls, takes damage and returns to this room ({health} to {Game.Link.Health}, {returned})"));
            }
        }
        finally {runner.Use(new());ZeldaRtl.RestoreState(snapshot);}
        return results;
    }
}
