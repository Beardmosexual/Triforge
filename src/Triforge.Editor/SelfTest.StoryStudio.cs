using Avalonia.Controls;
using Avalonia.VisualTree;
using Triforge.Api;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void StoryStudioTest(MainWindow w, string folder, Action<string> log)
    {
        void Check(bool ok, string test)
        {
            if (!ok) throw new InvalidOperationException("Story Studio: " + test);
            log("PASS Story Studio " + test);
        }
        void Settle() { for (int i = 0; i < 8; i++) Pump(Task.Delay(25)); }

        const int area = 0x2c;
        var map = Find(w.Maps, MapKind.Area, area);
        w.Select(map); Pump(w.Open(map)); Settle();
        int beacon = 0, gate = 0, guide = 0;
        w.TestBook(book =>
        {
            int Add(string name, int x, int y, EventPage page)
            {
                int id = book.NewEventId();
                book.Events.Add(new ScriptEvent
                {
                    Id = id, Name = name, Map = EventBook.MapKey(false, area),
                    X = x, Y = y, Pages = [page]
                });
                return id;
            }
            book.Switches.Add("Beacon lit");
            int lit = book.Switches.Count;
            beacon = Add("Light the beacon", 6, 13, new EventPage { Commands = { EventCommand.SetSwitch(lit, true) } });
            gate = Add("Open the hill gate", 13, 18, new EventPage
            {
                Switch1 = lit, Commands = { EventCommand.Say("The path is clear.") }
            });
            guide = Add("Meet the guide", 21, 9, new EventPage
            {
                Trigger = EventTrigger.Call, Commands = { EventCommand.Say("Follow me to the summit.") }
            });
        });
        bool Linked(int from, int to) => w.StoryEdges().Any(edge => edge.From == from && edge.To == to);
        string before = w.BookModel.ToJson();
        w.ShowStory(gate); Settle();
        Check(Linked(beacon, gate) && !Linked(gate, beacon) && !Linked(gate, guide), "directed switch dependency");
        void Click(string name)
        {
            var button = w.GetVisualDescendants().OfType<Button>().Single(x => x.Name == name && x.IsEffectivelyVisible);
            button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Settle();
        }
        Click("StoryConnect");
        Click($"StoryEvent{guide}");
        Check(before == w.BookModel.ToJson(), "target selection leaves the draft unchanged");
        Click("StoryAppend");
        Check(Linked(gate, guide), "add event call");
        var commands = w.BookModel.Events.Single(e => e.Id == gate).Pages[0].Commands;
        Check(commands.Count == 2 && commands[0].Op == "text" && commands[1].Op == "callevent" &&
            commands[1].Arg(0) == guide && Linked(gate, guide), "call follows existing dialogue");
        string after = w.BookModel.ToJson();
        Check(!w.LinkStory(gate, guide, 0) && !w.LinkStory(guide, gate, 0) && !w.LinkStory(guide, guide, 0) &&
            after == w.BookModel.ToJson(), "duplicate and recursive calls refused without edits");
        Pump(w.UndoStep(true)); Settle();
        Check(w.BookModel.ToJson() == before && !Linked(gate, guide) && Linked(beacon, gate), "undo only the call");
        Pump(w.UndoStep(false)); Settle();
        Check(w.BookModel.ToJson() == after && Linked(gate, guide), "redo the call");
        w.ShowStory(gate); Settle();
        Snap(w, Path.Combine(folder, "story.png"));
        bool opened = false;
        w.TestEventWindow = window => { opened = true; window.Show(); window.Close(); };
        try { Click("StoryEdit"); for (int n = 0; n < 15 && !opened; n++) Settle(); }
        finally { w.TestEventWindow = null; }
        Settle();
        Check(opened && w.BookModel.ToJson() == after, "open and cancel the actual event editor");

        w.ShowStoryOnWorld(gate); Settle();
        var view = w._overview?.View;
        Check(view != null && view.ShowStories && view.Selected?.Id == area && view.FocusedStory?.Id == gate,
            "world focuses the requested event");
        Check(view.StoryAt(new Avalonia.Point(view.Bounds.Width / 2, view.Bounds.Height / 2))?.Id == gate,
            "focused event can be picked at center");
        Pump(w._overview.Pending); Settle();
        Snap(w, Path.Combine(folder, "world-story.png"));
        w.ShowEditor();
        Pump(w.LocateStory(gate)); Settle();
        Check(w.OpenNode.Kind == MapKind.Area && w.OpenNode.Id == area && w.ChosenEventTitle == "Open the hill gate",
            "locate selects the map event");
        Check(w.BookModel.ToJson() == after, "navigation preserves edits");
        Snap(w, Path.Combine(folder, "map-story.png"));
        Check(w.Save() && EventBook.Beside(w.DataPath).ToJson() == after, "saved story reopens with both links");
        w.TestBook(book =>
        {
            book.Common.Add(new CommonEvent { Id = beacon, Name = "Signal", Trigger = EventTrigger.Parallel, Switch = 1 });
            book.Common.Add(new CommonEvent { Id = gate, Name = "Shared", Trigger = EventTrigger.Call });
        });
        w.ShowStory(guide); Settle();
        Click("StoryConnect"); Click($"StoryEvent{-beacon}"); Click("StoryAppend");
        Check(Linked(guide, -beacon) && !Linked(guide, beacon) && Linked(beacon, -beacon), "common call and switch keep separate IDs");
        Check(w.LinkStory(-beacon, -gate, 0) && Linked(-beacon, -gate) && !w.LinkStory(-gate, gate, 0), "common call and mixed cycle guard");
        Check(w.LinkStory(-gate, beacon, 0) && Linked(-gate, beacon), "common calls map event");
        string mixed = w.BookModel.ToJson();
        w.ShowStory(-gate); Settle();
        bool selected = false;
        w.TestPropertiesWindow = window =>
        {
            window.Show(); Settle();
            selected = window.GetVisualDescendants().OfType<ListBox>().Any(list => list.SelectedIndex == 1);
            window.Close();
        };
        try { Click("StoryEdit"); }
        finally { w.TestPropertiesWindow = null; }
        Check(selected && mixed == w.BookModel.ToJson(), "common editor opens selected row and cancel preserves book");
        Check(w.Save() && EventBook.Beside(w.DataPath).ToJson() == mixed, "mixed links persist");
    }
}
