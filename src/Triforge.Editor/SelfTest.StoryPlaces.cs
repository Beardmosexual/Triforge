using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;
using Triforge.Modding;
using Triforge.ZeldaGame;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void StoryMapChecks(MainWindow w,string folder,Action<string> log)
    {
        void Check(bool ok,string text)
        {
            if (!ok) throw new InvalidOperationException("Story places: "+text);
            log("PASS Story places "+text);
        }
        void Flush() { for (int i=0;i<6;i++) Pump(Task.Delay(25)); }
        T Field<T>(string name) where T:Control => w.GetVisualDescendants().OfType<T>().Single(t=>t.Name==name);
        MainWindow.StorySurface Map()
        {
            Flush();
            var map=Field<MainWindow.StorySurface>("StoryMapSurface");
            Pump(map.Pending); Flush();
            return map;
        }
        void Click(string name)
        {
            var b=Field<Button>(name);
            if (!b.IsEffectivelyVisible || !b.IsEffectivelyEnabled) throw new InvalidOperationException(name+" unavailable");
            b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Flush();
        }
        string before=w.BookModel.ToJson();
        ScriptEvent Scene(string name)=>w.StoryNodes().Single(n=>n.Pages[0].Scene==name);
        var uncle=Scene("UncleLeftHouse");
        var priest=Scene("PriestSentLink");
        Check(MainWindow.StoryPortrait(uncle.Pages[0])!=MainWindow.StoryPortrait(priest.Pages[0]) &&
            uncle.Pages[0].Sprite<0 && priest.Pages[0].Sprite<0,"shared native sprite uses distinct role portraits without changing pages");
        w.ShowStory(uncle.Id);
        var map=Map();
        Check(map.Ready && map.Key=="room:104" && map.Objects.Count>0 && map.Writable,"current room and actual map objects");
        Check(map.TileAt(map.Center(26,23))==new PixelPoint(26,23) && map.TileAt(new Point(-1,-1))==null,"tile and gutter hit testing");
        map.Zoom(1.5,map.Center(26,23));
        Check(map.TileAt(map.Center(26,23))==new PixelPoint(26,23),"pointer zoom preserves coordinates");
        map.Fit();
        Check(Field<TextBlock>("StoryListCount").Text.Contains("1 of 1") &&
            Field<TextBlock>("StoryGraphCount").Text.Contains("linked elsewhere"),"one-map graph includes external context");
        Snap(w,Path.Combine(folder,"story-house.png"));
        w.ShowStory(priest.Id);
        map=Map();
        Check(map.Key=="room:012" && Field<TextBlock>("StoryListCount").Text.Contains("3 of 3"),"all overlapping Sanctuary scenes visible in scope");
        Check(!w.MoveStoryEvent(uncle.Id,map.Key,new PixelPoint(4,6)) && w.BookModel.ToJson()==before,"original actor remains anchored");
        Snap(w,Path.Combine(folder,"story-sanctuary.png"));
        Field<ComboBox>("StoryMapRange").SelectedIndex=2;
        Flush();
        Check(Field<TextBlock>("StoryListCount").Text.Contains("24 of 24"),"world includes common events");
        Click("StoryInventory");
        Click("StoryAdd");
        map.Drop(0,new PixelPoint(8,9));
        Flush();
        Click("DraftCancel");
        Check(before==w.BookModel.ToJson(),"cancel map placement leaves source unchanged");
        map=Map();
        Click("StoryAdd"); map.Drop(0,new PixelPoint(9,10)); Flush();
        Field<TextBox>("DraftName").Text="Remember the rescue";
        Click("DraftAddtext");
        Field<TextBox>("DraftText0").Text="You made it here!";
        Flush();
        Click("DraftApply");
        map=Map();
        if (!w.BookModel.Events.Any(e=>e.Name=="Remember the rescue")) Snap(w,Path.Combine(folder,"apply-error.png"));
        var custom=w.BookModel.Events.Single(e=>e.Name=="Remember the rescue");
        Check(custom.X==9 && custom.Y==10 && custom.Map=="room:012","draft created at chosen tile");
        int eventId=custom.Id;
        string placed=w.BookModel.ToJson();
        Field<ComboBox>("StoryMapRange").SelectedIndex=0;
        Flush();
        var selector=Field<Button>("StoryChooseMap");
        var flyout=(Avalonia.Controls.Flyout)selector.Flyout;
        flyout.ShowAt(selector); Flush();
        var menu=(Control)flyout.Content;
        var find=menu.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="StoryMapSearch");
        find.Text="room:104"; Flush();
        menu.GetVisualDescendants().OfType<CheckBox>().Single(b=>b.Name=="PinMaproom104").IsChecked=true;
        find.Text="room:012"; Flush();
        menu.GetVisualDescendants().OfType<CheckBox>().Single(b=>b.Name=="PinMaproom012").IsChecked=true;
        menu.GetVisualDescendants().OfType<Button>().Single(b=>b.Content as string=="Show selected")
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Flush();
        Check(Field<TextBlock>("StoryListCount").Text.Contains("5 of 5"),"search internal IDs and combine two selected rooms");
        Snap(w,Path.Combine(folder,"selected-maps.png"));
        Click("StoryEvent"+uncle.Id);
        map=Map();
        Check(map.Key==uncle.Map && map.Ready,"cross-map navigation follows the selected card");
        map.Drop(eventId,new PixelPoint(12,19));
        map=Map();
        Check(custom.Map==uncle.Map && custom.X==12 && custom.Y==19 &&
            custom.Pages[0].Commands[0].T=="You made it here!","relocation preserves event ID and commands");
        string moved=w.BookModel.ToJson();
        Check(!w.MoveStoryEvent(eventId,uncle.Map,new PixelPoint(-1,2)) && w.BookModel.ToJson()==moved,"out-of-bounds drop rejected");
        Pump(w.UndoStep(true)); Flush();
        Check(w.BookModel.ToJson()==placed,"one undo restores previous location");
        Pump(w.UndoStep(false)); Flush();
        Check(w.BookModel.ToJson()==moved,"redo restores moved location");
        Pump(w.UndoStep(true)); Flush();
        w.ShowStory(uncle.Id);
        map=Map();
        Click("StoryConnect"); Click("StoryEvent"+eventId);
        Check(!Field<Button>("StoryAppend").IsVisible && Field<Button>("StoryGate").IsVisible &&
            w.BookModel.ToJson()==placed,"scene connection offers only a safe, uncommitted switch");
        Click("StoryStop");
        Check(w.BookModel.ToJson()==placed,"cancel a connection across rooms");
        Click("StoryConnect"); Click("StoryEvent"+eventId);
        Snap(w,Path.Combine(folder,"story-connect.png"));
        Click("StoryGate");
        map=Map();
        int gate=w.BookModel.Events.Single(e=>e.Id==eventId).Pages[0].Switch1;
        Check(gate>0 && w.StoryEdges().Any(x=>x.From==uncle.Id && x.To==eventId && x.Label.StartsWith("Switch")),"native scene unlocks a custom page through a named switch");
        var linked=w.BookModel.ToJson();
        Field<Expander>("StoryEarlier").IsExpanded=true; Flush();
        Check(Field<TextBlock>("StoryStateResult").Text.StartsWith("No active"),"preview starts with the switch off");
        Field<CheckBox>("StoryTrySwitch"+gate).IsChecked=true; Flush();
        Check(Field<TextBlock>("StoryStateResult").Text.StartsWith("Page 1") && w.BookModel.ToJson()==linked,"preview can try an earlier decision without writing to the book");
        Snap(w,Path.Combine(folder,"story-state.png"));
        var simulation=EventBook.FromJson(linked);
        bool plays=false;
        Pump(GameEngine.Run(()=>
        {
            var game=MapEventRunner.Instance;
            var original=Ram.g_ram.ToArray();
            try
            {
                game.Use(simulation);
                game.SetSwitch(gate,false);
                bool hidden=game.PageOf(eventId,0)==null;
                GameStory.Instance.OnEventForTest((int)StoryEvent.UncleLeftHouse);
                plays=hidden && game.Switch(gate) && game.PageOf(eventId,0)!=null;
                game.SetSwitch(gate,false);
            }
            finally { game.Reset(); original.CopyTo(Ram.g_ram,0); }
            return true;
        }));
        Check(plays,"actual engine resolves the saved condition after the native scene");
        Pump(w.UndoStep(true)); Flush();
        Check(w.BookModel.ToJson()==placed,"both ends of a connection undo together");
        Pump(w.UndoStep(true)); Flush();
        Check(w.BookModel.ToJson()==before,"original book restored after authoring tests");
        w.ShowEditor();
    }
}
