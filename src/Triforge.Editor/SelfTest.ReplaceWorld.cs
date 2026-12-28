using Avalonia.Controls;
using Avalonia.Interactivity;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Modding;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void ReplaceWorldTest(MainWindow w,string assets,Action<string> log)
    {
        void Check(bool ok,string label)
        {
            log((ok?"PASS ":"FAIL ")+label);
            if(!ok)throw new Exception(label);
        }
        void Wait()=>Pump(Task.Delay(50));
        RoomBook Rooms()=>RoomBook.FromJson(w.TestRoomsJson);
        void Field()
        {
            var node=Find(w.Maps,MapKind.Field,1);
            w.Select(node);Pump(w.Open(node));Wait();
        }
        void Generate(int seed)
        {
            Field();
            var launch=w.OpenContinent();Wait();
            var d=w.WorldDialog;
            d.Across.SelectedIndex=d.Down.SelectedIndex=d.Extent.SelectedIndex=0;
            d.Seed.Value=seed;d.Pair.IsChecked=false;d.Adventure.IsChecked=true;
            d.Locals.IsChecked=true;d.Move.IsChecked=true;
            Check(d.Generate.IsEnabled && d.Plan.Sites.Settlements.Count>0,"Planned a town at seed "+seed);
            d.Generate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<2400 && d.Busy;i++)Wait();
            if(d.Failure!=null)throw d.Failure;
            Check(!d.Busy,"Created world at seed "+seed);
            Pump(launch);Wait();
        }
        MapNode Folder(IEnumerable<MapNode> nodes,int id)
        {
            foreach(var n in nodes)
            {
                if(n.OwnFolder && n.Id==id)return n;
                if(Folder(n.Children,id) is {} child)return child;
            }
            return null;
        }
        var original=new ScriptEvent{Id=w.BookModel.NewEventId(),Map=EventBook.FieldKey(1),Name="Keep this event"};
        w.BookModel.Events.Add(original);
        Generate(808120);
        var rooms=Rooms();
        var prior=w.BookModel.ToJson();
        var first=rooms.Room(0x200);
        Check(first!=null && w.BookModel.Events.Any(e=>e.Map=="room:200" && e.Name.StartsWith("Leave")),"First shop owns its exits");
        var place=rooms.Place(first.Place);
        var owned=rooms.Rooms.Where(r=>r.Place==place.Id).Select(r=>EventBook.MapKey(true,r.Id)).ToHashSet();
        Field();
        w.TestDeleteRoom(first.Id);
        Check(Rooms().Room(first.Id)==null && !w.BookModel.Events.Any(e=>e.Map=="room:200"),"Deleting one room removes its events");
        Pump(w.UndoStep(true));Wait();
        Check(Rooms().Room(first.Id)!=null && prior==w.BookModel.ToJson(),"Undo restores the room and its scripts");
        w.TestDeletePlace(place.Id);
        Check(Rooms().Place(place.Id)==null && !w.BookModel.Events.Any(e=>owned.Contains(e.Map)),"Deleting a place removes all its indoor events");
        Pump(w.UndoStep(true));Wait();
        Check(prior==w.BookModel.ToJson(),"Undo restores the place's events");
        void Clean()=>Check(Rooms().Rooms.Count==0 && w.BookModel.Events.Count==1 &&
            w.BookModel.Events[0].Id==original.Id && w.World.Maps.Count==1,"Deleted folder leaves only the original field and script");
        void Remove()=>Pump(w.DeleteNode(Folder(w.Maps,w.World.Folders.Single().Id)));
        Remove();Wait();Clean();
        Pump(w.UndoStep(true));Wait();
        Check(prior==w.BookModel.ToJson() && Rooms().Rooms.Count==rooms.Rooms.Count,"Folder undo restores every room and event");
        Pump(w.UndoStep(false));Wait();Clean();
        Generate(237598);
        Check(Rooms().Room(0x200)!=null,"Safe reuse of a clean floor");
        Field();Remove();Wait();Clean();

        // Simulate the earlier folder deletion, retaining real indoor events
        // and an unrelated hand-authored transfer to an otherwise empty bank.
        var legacy=EventBook.FromJson(prior).Events.Where(e=>e.Map.StartsWith("room:")).ToList();
        w.BookModel.Events.AddRange(legacy);
        var link=new ScriptEvent{Id=w.BookModel.NewEventId(),Map=original.Map,Name="Custom destination",X=1};
        link.Pages[0].Commands.Add(new("transfer",null,2,0xb00,7,10,1,1));
        w.BookModel.Events.Add(link);
        var before=w.BookModel.ToJson();
        Generate(237598);
        var kept=legacy.Select(e=>e.Map).ToHashSet();
        Check(Rooms().Rooms.All(r=>!kept.Contains(EventBook.MapKey(true,r.Id)) && (r.Id>>8)!=0xb),"Legacy rooms and custom destinations remain reserved");
        Check(w.Save(),"Saved replacement");
        var saved=EventBook.Beside(assets);
        var stored=RoomBook.Beside(assets);
        Check(saved.Events.Count(e=>kept.Contains(e.Map))==legacy.Count &&
            legacy.All(e=>saved.Events.Any(s=>s.Id==e.Id && s.Map==e.Map && s.Name==e.Name)),"Old scripts preserved without attaching them to new rooms");
        var exits=saved.Events.Where(e=>e.Name.StartsWith("Leave") && !kept.Contains(e.Map)).ToList();
        Check(exits.Count>0 && exits.All(e=>stored.Rooms.Any(r=>EventBook.MapKey(true,r.Id)==e.Map)) &&
            exits.GroupBy(e=>(e.Map,e.X,e.Y)).All(g=>g.Count()==1),"Saved exits are unique and belong to live rooms");
        Pump(w.UndoStep(true));Wait();
        Check(w.BookModel.ToJson()==before && Rooms().Rooms.Count==0,"Undo replacement preserves original scripts");
        Pump(w.UndoStep(false));Wait();
        Check(w.BookModel.ToJson()==saved.ToJson() && Rooms().Rooms.Count==stored.Rooms.Count,"Redo replacement restores saved rooms and exits");
    }
}
