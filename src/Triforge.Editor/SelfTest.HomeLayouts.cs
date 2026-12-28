using Avalonia.Controls;
using Avalonia.Interactivity;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Editor.Controls;
using Triforge.Modding;
using Triforge.ZeldaGame;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Editor;
internal static partial class SelfTest
{
    private static void LayoutTest(MainWindow w,string folder,string assets,Action<string> log)
    {
        void Check(bool ok,string label){log((ok?"PASS ":"FAIL ")+label);if(!ok)throw new Exception(label);}
        w.DecorModel.Depth.Clear();
        int errors=0,checkedRooms=0;
        for(int kind=0;kind<4;kind++)
        for(int layout=2;layout<=6;layout++)
        for(int variant=0;variant<12;variant++)
        {
            int floor=variant%3,look=MainWindow.InteriorLook(kind,variant,floor);
            string tag=$"plan-{kind}-{layout}-{variant}";
            int tx=kind<2?14:30,ty=kind==2?53:21;
            var shape=MainWindow.FurnishHome(kind,3,variant,floor,w.RoomModel.Get(look).FloorByte,1+variant%7,0,true);
            var plan=MainWindow.PartitionHome(shape,kind,3,variant,floor,layout,3);
            if(floor<2)shape.Objects[0].Insert(0,RoomObjectBytes.Make(2,0x2d,tx,7));
            if(floor>0)shape.Objects[0].Insert(0,RoomObjectBytes.Make(2,0x2e,tx,ty));
            var header=(byte[])w.PropsModel.Header(look).Clone();header[0]&=0xfe;Array.Clear(header,4,10);
            if(variant<3)
            {
                var full=GameEngine.RoomTablesFull(0x203,header,shape);Pump(full);
                if(full.Result!=null)throw new Exception(tag+" "+full.Result);
            }
            var draw=GameEngine.Room(0x203,header,RoomShape.Decode(shape.Encode(out _),0,out _));Pump(draw);
            var pic=draw.Result;
            if(!pic.ByTheGame || !plan.Valid)throw new Exception($"{tag} game {pic.ByTheGame}, plan {plan.Valid}");
            var gate=plan.Doors[plan.Lock];
            var floorMap=pic.Attributes;
            HashSet<(int,int)> Flood(bool closed)
            {
                var seen=new HashSet<(int,int)>();
                var queue=new Queue<(int,int)>();
                void Add(int x,int y)
                {
                    if((uint)x>62 || (uint)y>62 || seen.Contains((x,y)))return;
                    if(closed && x+2>gate.X && x<gate.X+4 && y+2>gate.Y && y<gate.Y+4)return;
                    for(int i=x;i<x+2;i++)for(int j=y;j<y+2;j++)if(floorMap[j*64+i]!=0)return;
                    if(seen.Add((x,y)))queue.Enqueue((x,y));
                }
                Add(tx+2,16);
                while(queue.TryDequeue(out var at))
                {
                    var(x,y)=at;
                    Add(x-1,y);Add(x+1,y);Add(x,y-1);Add(x,y+1);
                }
                return seen;
            }
            var shut=Flood(true);var free=Flood(false);
            var beyond=gate.Horizontal?(gate.X+1,gate.Y+4):(gate.X+4,gate.Y+1);
            bool key=shut.Contains((plan.KeyX,plan.KeyY));
            bool locked=!shut.Contains(beyond);
            bool reached=free.Contains(beyond) && plan.Doors.All(d=>free.Contains((d.X+1,d.Y+1)));
            bool aisle=shut.Contains((tx+2,12)) && shut.Contains((tx+2,ty-2));
            if(!key || !locked || !reached || !aisle)
            {
                log($"ISSUE {tag} key {key} lock {locked} opened {reached} hall {aisle} ({shut.Count}/{free.Count})");
                File.WriteAllLines(Path.Combine(folder,tag+".txt"),Enumerable.Range(0,64).Select(y=>
                    string.Concat(Enumerable.Range(0,64).Select(x=>floorMap[y*64+x]!=0?'#':free.Contains((x,y))?'.':' '))));
                errors++;
            }
            if(variant==0)
            {
                var front=floor==0?new HomeExit(kind<2?128:256,kind==2?448:192):null;
                var art=CaveGrowth.Preview(pic.Picture,new RoomRelief("home",[]){Home=plan},front:front);
                using var png=Bitmaps.From(art);SavePng(png,Path.Combine(folder,tag+".png"));
            }
            checkedRooms++;
        }
        Check(errors==0,$"{checkedRooms} native floors with 16px routes to keys and stairs, no bypass, all doorways accessible after opening ({errors} failures)");
        for(int access=0;access<4;access++)
        {
            var types=new HashSet<string>();int locks=0;
            for(int seed=0;seed<40;seed++)
            {
                var sample=MainWindow.FurnishHome(0,2,seed,0,3,passage:true);
                var p=MainWindow.PartitionHome(sample,0,2,seed,0,0,access);
                if(p.Lock>=0)locks++;
                if(!p.Valid || p.Arches!=(access==1))throw new Exception("Invalid access setting");
                types.Add(string.Join(",",p.Doors.Select(g=>g.X)));
            }
            Check(types.Count>=5 && (access switch{0=>locks is >0 and <40,3=>locks==40,_=>locks==0}),$"Access mode {access} varies geometry, {locks} locks in 40 floors");
        }
        var operation=w.ShapePaint("Structures");Pump(Task.Delay(150));var d=w.Shapes;Pump(d.Pending);
        d.HouseTool.SelectedIndex=0;d.Storeys.SelectedIndex=2;d.HouseLayout.SelectedIndex=5;d.RoomAccess.SelectedIndex=3;
        d.Shape.SelectedIndex=1;d.CanvasMap.TestPress(new(9,5),false);d.CanvasMap.TestDrag(new(16,9));d.CanvasMap.TestRelease(new(16,9));
        Pump(d.Pending);Pump(Task.Delay(250));Snap(d,Path.Combine(folder,"options.png"));
        var before=w.TestRoomsJson;
        d.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump(operation);Pump(Task.Delay(140));
        var saved=w.TestRoomsJson;
        var book=RoomBook.FromJson(saved);
        var plans=book.Rooms.Where(r=>r.Relief?.Home!=null).ToArray();
        Check(plans.Length==3 && plans.All(r=>r.Relief.Home is {Valid:true,Lock:3}),"Generate a three-floor winding house with independent private rooms");
        Pump(w.UndoStep(true));Check(w.TestRoomsJson==before,"Undo house and locks");
        Pump(w.UndoStep(false));Check(w.TestRoomsJson==saved,"Redo house and locks");
        Check(w.Save(),"Save test copy");
        var reload=new MainWindow(new GameDataChoice("Test","",assets)){Width=1400,Height=860};
        reload.Show();Pump(reload.Ready);Pump(reload.Open(reload.OpenNode));
        Check(reload.TestRoomsJson==saved,"Reopen all floor plans, thresholds and keys");
        reload.Close();
        int id=plans.Single(t=>t.Floor==0).Id;
        var script=w.BookModel.Events;
        var door=HomeExit.Find(id,script,book);
        Check(door==new HomeExit(128,192) && !door.Near(136,168) && door.Near(120,180) && door.Near(136,180),
            "Street door is above the two exit triggers, opens for either approach and leaves the arrival clear");
        Check(plans.Where(t=>t.Floor>0).All(t=>HomeExit.Find(t.Id,script,book)==null) &&
            HomeExit.Find(id,script.Where(e=>e.X!=7),book)==null,"No false door on upper floors or broken links");
        var baseRoom=GameEngine.Room(id,w.PropsModel.Header(id),w.RoomModel.Get(id));Pump(baseRoom);
        var images=new HashSet<string>();var swings=new HashSet<string>();
        var mark=book.Room(id).Relief;var frontPlan=mark.Home;
        for(int phase=0;phase<=6;phase++)
        {
            var picture=CaveGrowth.Preview(baseRoom.Result.Picture,mark,front:door,phase:phase,motion:[phase,0,0,0]);
            string Block(int x,int y,int w,int h)=>string.Concat(Enumerable.Range(y,h)
                .Select(v=>Convert.ToHexString(picture.Bgra,(v*512+x)*4,w*4)));
            images.Add(Block(104,204,48,40));swings.Add(Block(224,128,32,32));
            using var png=Bitmaps.From(picture);SavePng(png,Path.Combine(folder,"swing-"+phase+".png"));
        }
        Check(images.Count==7 && swings.Count==7,"Seven distinct street and interior hinge positions");
        foreach(var face in Enum.GetValues<HouseWall>())
        {
            // Measure the silhouette in wall coordinates, independent of the
            // on-screen rotation. The hinge line may never slide over the floor.
            int Index(int u,int v)=>face switch
            {
                HouseWall.North=>v*32+u,HouseWall.South=>(31-v)*32+31-u,
                HouseWall.West=>(31-u)*32+v,_=>u*32+31-v
            };
            var open=HomeDoorArt.Pose(face,6).GetPixels();
            var closed=HomeDoorArt.Pose(face,0).GetPixels();
            bool aligned=true;int last=-1;
            var frames=new HashSet<string>();
            for(int k=0;k<=6;k++)
            {
                var pixels=HomeDoorArt.Pose(face,k).GetPixels();
                frames.Add(Convert.ToHexString(pixels.SelectMany(BitConverter.GetBytes).ToArray()));
                int clear=Enumerable.Range(0,32).Count(x=>pixels[Index(x,15)]==0);
                aligned&=clear>=last && (k!=0 || clear==0);last=clear;
                for(int v=5;v<32;v++)for(int u=0;u<32;u++)
                {
                    int j=Index(u,v);
                    if(open[j]!=0)aligned&=pixels[j]==open[j];
                    if(k>=4 && u is >=8 and <24)aligned&=pixels[j]==0;
                }
            }
            int Aperture(int v)=>Enumerable.Range(0,32).Count(u=>open[Index(u,v)]==0);
            Check(aligned && frames.Count==7 && Aperture(8)>Aperture(22) && Aperture(22)>Aperture(26),
                $"{face} faces the floor, fixed jambs and a full 16px passage as soon as collision opens");
            var locked=HomeDoorArt.Pose(face,0,true).GetPixels();
            Check(locked[11*32+11]!=closed[11*32+11] || locked[16*32+11]!=closed[16*32+11],
                $"{face} shows the upright lock on the closed leaves");
        }
        var sim=GameEngine.Run(()=>{
            var snapshot=ZeldaRtl.CaptureState();
            try
            {
                RoomRelief.Load(book.Rooms);
                var plan=RoomRelief.Passages(id);int opened=0;
                var pattern=Enumerable.Range(0,16*plan.Doors.Length).Select(n=>(byte)(n%7)).ToArray();
                bool Matches(int expected)=>plan.Doors.Select((d,i)=>Enumerable.Range(0,16).All(n=>
                    Get_dung_bg2_attr_table(d.Cell(n))==((expected&1<<i)==0?1:pattern[16*i+n]))).All(ok=>ok);
                MapEventRunner.SetHomeDoors(plan,pattern,opened);
                if(!Matches(0))return false;
                foreach(var door in plan.Doors)opened=plan.Approach(opened,false,door.X*8+16,door.Y*8+16);
                MapEventRunner.SetHomeDoors(plan,pattern,opened);
                if(!Matches(7) || plan.Collect(0,0) || !plan.Collect(plan.KeyX*8+8,plan.KeyY*8+8))return false;
                var last=plan.Doors.Last();
                opened=plan.Approach(opened,true,last.X*8+16,last.Y*8-12);
                MapEventRunner.SetHomeDoors(plan,pattern,opened);
                if(!Matches(15))return false;
                int visible=0;
                plan.Draw(0,(_,_,_)=>visible++);plan.Draw(1,(_,_,_)=>visible--,opened,true);
                return visible==1 && (plan with {Arches=true,Lock=-1}).Approach(0,false,0,0)==15;
            }
            finally{ZeldaRtl.RestoreState(snapshot);}
        });
        Pump(sim);Check(sim.Result,"Real collision table closes doors, allows ordinary passage, locks one room until key, restores every byte and clears key art");
        var live=GameEngine.Run(()=>{
            var snapshot=ZeldaRtl.CaptureState();
            var runner=MapEventRunner.Instance;
            var previous=runner.Book;
            string save="Passages:"+EventBook.MapKey(true,id);
            try
            {
                runner.Use(w.BookModel);RoomRelief.Load(book.Rooms);HomeExit.Load(book);
                main_module_index=7;submodule_index=0;dungeon_room_index=(ushort)id;
                int left=(id&15)*512,top=Game.World.Rooms.WorldY((RoomId)id,0);
                var gate=frontPlan.Doors.Last();
                for(int n=0;n<16;n++)Set_dung_bg2_attr_table(gate.Cell(n),0);
                void Walk(int x,int y,int frames)
                {
                    link_x_coord=(ushort)(left+x-8);link_y_coord=(ushort)(top+y-16);
                    for(int i=0;i<frames;i++){Game.Graphics.BeginFrame();runner.AfterFrame();}
                }
                bool Solid()=>Enumerable.Range(0,16).All(n=>Get_dung_bg2_attr_table(gate.Cell(n))==1);
                Walk(136,168,18);
                if(!Solid() || main_module_index!=7 || dungeon_room_index!=id)return "arrival";
                Game.Graphics.SortForDrawing();
                if(ZeldaRtl.Env.ppu.extObjs.Count<6)return "draw "+ZeldaRtl.Env.ppu.extObjs.Count;
                Walk(gate.X*8+16,gate.Y*8-12,10);
                if(!Solid())return "early entry";
                Walk(frontPlan.KeyX*8+8,frontPlan.KeyY*8+8,2);
                if((Game.Scripts.SavedValues.Get(save,0)&256)==0)return "key";
                Walk(gate.X*8+16,gate.Y*8-12,7);
                if(Solid())return "closed after key";
                Walk(gate.X*8+16,gate.Y*8+16,16);
                if(Solid())return "closed on player";
                Walk(gate.X*8+16,gate.Y*8+68,8);
                if(!Solid())return "failed to close";
                runner.Reset();
                Walk(gate.X*8+16,gate.Y*8+44,7);
                return Solid()?"re-entry":"ok";
            }
            finally
            {
                runner.Reset();Game.Scripts.SavedValues.Remove(save);Game.Graphics.BeginFrame();
                if(previous!=null)runner.Use(previous);
                ZeldaRtl.RestoreState(snapshot);
            }
        });
        Pump(live);Check(live.Result=="ok","Event runner checks arrival, key, closing, reopening and re-entry. "+live.Result);
    }
}
