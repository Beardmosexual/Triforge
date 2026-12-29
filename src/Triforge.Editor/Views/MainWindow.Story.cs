using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Triforge.Api;
using Triforge.Editor.Controls;
using Triforge.Editor.Engine;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    private readonly ToggleButton _storyTab = new() { Content = "Story Overview", Name = "StoryTab" };
    private Control _storyView;
    private double _storyRail = 255, _storyInspector = 392;

    // Keep the same adjustable layout when moving among events, the NPC roster and puzzles.
    private Control StoryPanes(Control rail, Control graph, Control inspector)
    {
        rail.Width = inspector.Width = double.NaN;
        var grid = new Grid { Background = Ui.Bg, ColumnDefinitions = new ColumnDefinitions("Auto,6,*,6,Auto") };
        var left = grid.ColumnDefinitions[0];
        var right = grid.ColumnDefinitions[4];
        left.MinWidth=170; left.MaxWidth=410;
        right.MinWidth=275; right.MaxWidth=640;
        left.Width=new GridLength(_storyRail); right.Width=new GridLength(_storyInspector);
        var first = new GridSplitter { Name="StoryListSizer", Background=Ui.Line, ResizeDirection=GridResizeDirection.Columns };
        var last = new GridSplitter { Name="StoryInspectorSizer", Background=Ui.Line, ResizeDirection=GridResizeDirection.Columns };
        foreach (var grip in new[] { first,last })
        {
            grip.HorizontalAlignment=HorizontalAlignment.Stretch;
            grip.VerticalAlignment=VerticalAlignment.Stretch;
            grip.PointerEntered+=(_,_)=>grip.Background=Ui.Gold;
            grip.PointerExited+=(_,_)=>grip.Background=Ui.Line;
            ToolTip.SetTip(grip,"Drag to resize. Double-click to reset both panels.");
            grip.DoubleTapped+=(_,_)=> { left.Width=new GridLength(255);right.Width=new GridLength(392); };
        }
        foreach (var control in new Control[] { rail,first,graph,last,inspector })
        {
            Grid.SetColumn(control,grid.Children.Count);
            grid.Children.Add(control);
        }
        grid.SizeChanged+=(_,_)=>{
            var free=Math.Max(445,grid.Bounds.Width-320);
            left.MaxWidth=Math.Clamp(free*.39,170,410);
            right.MaxWidth=Math.Clamp(free*.61,275,640);
        };
        grid.DetachedFromVisualTree+=(_,_)=>{
            if(left.ActualWidth>=170) _storyRail=left.ActualWidth;
            if(right.ActualWidth>=275) _storyInspector=right.ActualWidth;
        };
        return grid;
    }
    private int _storyId;
    private int _storyScope;
    private bool? _focusStory;
    private string _storySearch = "";

    private void CloseStory()
    {
        if (_storyView != null)
        {
            _pages.Children.Remove(_storyView);
            _tourTargets["menu"].IsEnabled = true;
        }
        _storyView = null;
        _storyTab.IsChecked = false;
    }

    private MapNode StoryMap(string key)
    {
        if (key?.Split(':') is not [var type, var number] || !int.TryParse(number, System.Globalization.NumberStyles.HexNumber, null, out int id)) return null;
        return type switch { "map" => Find(MapKind.Field, id), "room" => Find(MapKind.Room, id), "area" => Find(MapKind.Area, id), _ => null };
    }

    internal async Task LocateStory(int id)
    {
        if (Script(id) is not { } s || StoryMap(s.Map) is not { } map) return;
        ShowEditor();
        if (map != _open) { HideGenerators(); await Open(map); ShowInTree(map); }
        if (OpenMapKey != s.Map) return;
        SetLayer(EditLayer.Events);
        if (_events.FirstOrDefault(e => e.Source is ScriptRef r && r.Id == id) is not { } ev) return;
        ChooseOnly(ev);
        OpenInspector(SideTab.Edit);
        BuildEditPanel();
        ShowMarkers();
        _mapScroll.UpdateLayout();
        var vp = _mapScroll.Viewport;
        if (_map.TranslatePoint(new Point(ev.X * _map.Scale, ev.Y * _map.Scale), _mapScroll) is { } pt)
            _mapScroll.Offset += new Vector(pt.X - vp.Width / 2, pt.Y - vp.Height / 2);
        _storyId = id;
    }

    // Graph keys only. Positive IDs are map events. Negative IDs project common
    // events without inventing map locations or changing their stored IDs.
    internal List<ScriptEvent> StoryNodes() => _book.Events.Concat(_book.Common.Select(c => new ScriptEvent
    {
        Id = -c.Id, Name = c.Name, Map = "Common",
        Pages = new() { new EventPage
        {
            Trigger = c.Trigger, Scene = c.Scene, Commands = c.Commands,
            Switch1 = c.Trigger is EventTrigger.Autorun or EventTrigger.Parallel ? c.Switch : 0
        } }
    })).ToList();

    private static string StoryKey(int id) => id < 0 ? $"C{-id}" : $"#{id}";
    private static int StoryCall(EventCommand c) => c.Op switch
    {
        "common" when c.Arg(0) > 0 => -c.Arg(0),
        "callevent" when c.Arg(0) > 0 => c.Arg(0),
        _ => 0
    };

    private async Task EditStory(int id)
    {
        if (id < 0)
        {
            await EditCommonEvents(this, -id);
            ShowStory(id);
            return;
        }
        await LocateStory(id);
        if (_chosenEvent?.Source is ScriptRef r && r.Id == id && _storyView == null)
        {
            await EditEvent(_chosenEvent);
            ShowStory(id);
        }
    }

    // Explicit calls append a real command. Never rewrite an existing branch or create recursion.
    internal bool LinkStory(int from, int to, int pageIndex)
    {
        var nodes = StoryNodes().ToDictionary(e => e.Id);
        if (!nodes.TryGetValue(from, out var source) || !nodes.TryGetValue(to, out var target) ||
            target.Pages.Count == 0 || target.Pages.Any(p => p.Trigger == EventTrigger.Scene) ||
            (uint)pageIndex >= source.Pages.Count || source.Pages[pageIndex].Trigger == EventTrigger.Scene) return false;
        var commands = source.Pages[pageIndex].Commands;
        if (commands.Any(c => StoryCall(c) == to)) return false;
        var pending = new Stack<int>();
        var seen = new HashSet<int>();
        pending.Push(to);
        while (pending.TryPop(out var id))
        {
            if (id == from) return false;
            if (!seen.Add(id) || !nodes.TryGetValue(id, out var current)) continue;
            foreach (var command in current.Pages.SelectMany(p => p.Commands))
            {
                int next = StoryCall(command);
                if (next != 0) pending.Push(next);
            }
        }
        var step = Begin("Connect story events", new[] { "book" }, MapNode.None);
        commands.Add(to < 0 ? new EventCommand("common", null, -to) : new EventCommand("callevent", null, to, 0));
        End(step);
        return true;
    }

    internal void ShowStory(int id, bool puzzles = false)
    {
        if (_openPicture == null || _painting || _picking || _committingPaint || PaintingOnMap || Shapes != null)
        {
            _storyTab.IsChecked = false;
            _state.Text = "Finish the current map tool before opening Story Overview.";
            return;
        }
        ShowEditor();
        _inspector?.Close();
        _pages.Children[0].IsVisible = _mapTools.IsVisible = false;
        _editorTab.IsChecked = false;
        _storyTab.IsChecked = true;
        _tourTargets["menu"].IsEnabled = false;
        if (puzzles) { BuildRoomPuzzles(); return; }
        var events = StoryNodes();
        ScriptEvent Node(int key) => events.FirstOrDefault(e => e.Id == key);
        var edges = StoryEdges();
        _storyId = (Node(id) ?? events.FirstOrDefault(s => s.Map == OpenMapKey) ?? events.FirstOrDefault())?.Id ?? 0;
        var roles = new[] { "All NPCs", "Villager", "Shopkeeper", "Innkeeper" };
        var npcs = events.Where(e => NpcRole(e) != null).ToList();
        if (_npcStudio && id != 0 && Node(id) is { } selected && NpcRole(selected) == null) _npcStudio = false;
        if (_npcStudio && !npcs.Any(e => e.Id == _storyId)) _storyId = npcs.FirstOrDefault()?.Id ?? 0;
        var left = new StackPanel { Spacing = 6 };
        var info = new StackPanel { Spacing = 10, Margin = new Thickness(12) };
        var list = new StackPanel { Spacing = 4 };
        var finder = new TextBox { Text = _npcStudio ? _npcSearch : _storySearch, PlaceholderText = _npcStudio ? "Find a person or home" : "Find an event or map" };
        var bar = new WrapPanel { Margin = new Thickness(6) };
        var graph = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
        var focus = new CheckBox { Name = "StoryFocus", Content = "Focus links", IsChecked = _focusStory ?? events.Count > 12, Margin = new Thickness(5) };
        var notice = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Ui.Muted, Margin = new Thickness(10, 5) };
        int? connecting = null;
        int page = 0;
        var confirm = new Button { Name = "StoryAppend", Content = "Append call", Classes = { "gold" } };
        var stop = new Button { Content = "Cancel link" };
        static Button ActionButton(string label, Action action)
        {
            var b = new Button { Content = label, Margin = new Thickness(3) };
            b.Click += (_, _) => action();
            return b;
        }
        var scope = new ComboBox { Name = "StoryScope", ItemsSource = _npcStudio ? roles : new[] { "All events", "Game scenes", "Common events", "Map events" }, SelectedIndex = _npcStudio ? _npcRole : _storyScope, HorizontalAlignment = HorizontalAlignment.Stretch };
        var resultCount = new TextBlock { Name = "StoryListCount", Foreground = Ui.Muted, TextWrapping = TextWrapping.Wrap, FontSize = 13 };
        var reset = ActionButton("Clear list filters", () =>
        {
            scope.SelectedIndex = 0;
            finder.Text = "";
        });
        reset.Name = "StoryResetFilters";
        var graphCount = new TextBlock { Name = "StoryGraphCount", Foreground = Ui.Cream, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 2) };
        var showAll = ActionButton("Show all nodes", () => focus.IsChecked = false);
        showAll.Name = "StoryShowAll";
        ToolTip.SetTip(focus, "Limit the graph to the selected event and its direct connections. Search only filters the list.");
        var visibleNpcs = new List<ScriptEvent>();
        var voices = ActionButton("Give voices", () => VillageVoices(visibleNpcs));
        voices.Name = "VoiceBatch";
        void Filter()
        {
            list.Children.Clear();
            reset.IsVisible = scope.SelectedIndex > 0 || !string.IsNullOrWhiteSpace(finder.Text);
            if (_npcStudio)
            {
                var matches = npcs.Where(e => (_npcRole == 0 || roles[_npcRole] == NpcRole(e)) &&
                    $"{e.Name} {NpcRole(e)} {NpcHome(e)} {VoiceOf(e)?.Name} {e.Map} #{e.Id}".Contains(_npcSearch, StringComparison.OrdinalIgnoreCase)).ToList();
                visibleNpcs = matches;
                resultCount.Text = $"Roster · {matches.Count} of {npcs.Count}";
                Inspect();
                voices.IsEnabled = matches.Any(UntouchedResident);
                voices.Content = $"Give voices ({matches.Count(UntouchedResident)})";
                ToolTip.SetTip(voices, "Preview names and lines for visible residents who still have default dialogue and names.");
                graph.Content = NpcRoster(matches, Pick);
                foreach (var npc in matches)
                {
                    var row = ActionButton("", () => Pick(npc.Id));
                    row.Content = EventRow(npc, $"#{npc.Id}  {(npc.Name == "Resident" ? NpcHome(npc) : npc.Name)}");
                    row.HorizontalAlignment = HorizontalAlignment.Stretch;
                    row.Background = npc.Id == _storyId ? Ui.Sel : Ui.Island;
                    list.Children.Add(row);
                }
                return;
            }
            foreach (var ev in events.Where(e => $"{e.Name} {e.Map} {StoryKey(e.Id)} {string.Join(" ", e.Pages.Select(p => p.Scene + " " + TriggerLabel(p.Trigger)))}".Contains(_storySearch, StringComparison.OrdinalIgnoreCase)))
            {
                if (_storyScope == 1 && !ev.Pages.Any(p => p.Trigger == EventTrigger.Scene) ||
                    _storyScope == 2 && ev.Id > 0 || _storyScope == 3 && ev.Id < 0) continue;
                var row = ActionButton("", () => Pick(ev.Id));
                row.Content = EventRow(ev,$"{StoryKey(ev.Id)}  {EventTitle(ev)}");
                row.Name = $"StoryEvent{ev.Id}";
                row.HorizontalAlignment = HorizontalAlignment.Stretch;
                row.Background = ev.Id == _storyId ? Ui.Sel : Ui.Island;
                ToolTip.SetTip(row, ev.Id < 0 ? "Common event" : $"{ev.Map}  ({ev.X}, {ev.Y})");
                list.Children.Add(row);
            }
            resultCount.Text = $"List · {list.Children.Count} of {events.Count}";
            if (list.Children.Count == 0 && events.Count > 0) list.Children.Add(Wrap("No matches. Clear the list filters to see all events."));
        }
        void Inspect()
        {
            info.Children.Clear();
            if (_npcStudio && visibleNpcs.Count == 0)
            {
                info.Children.Add(Wrap(npcs.Count > 0 ? "Clear the filters or search for another person." : "Choose + Villager or + Shopkeeper and click a tile on the map."));
                return;
            }
            if (_npcStudio && !visibleNpcs.Any(e => e.Id == _storyId))
            {
                info.Children.Add(Wrap("The selected person is outside this filter. Select a visible person or clear the filters."));
                return;
            }
            var s = Node(_storyId);
            var inspector = StoryInspector(s, edges, Pick, () => _ = EditStory(s.Id), () => _ = LocateStory(s.Id));
            info.Children.Add(inspector);
            if (s == null) return;
            if (_npcStudio) info.Children.Insert(0, Wrap($"{NpcRole(s)}  /  {NpcHome(s)}"));
            var extra = new WrapPanel();
            if (s.Id > 0 && s.Map?.StartsWith("room:") == false)
                extra.Children.Add(ActionButton("Show in world", () => { if (!ShowStoryOnWorld(s.Id)) ShowStory(s.Id); }));
            if (!_npcStudio && s.Pages.Any(p => p.Trigger != EventTrigger.Scene) && events.Count > 1)
            {
                var pages = new ComboBox { ItemsSource = Enumerable.Range(1, s.Pages.Count).Select(n => $"Page {n}").ToArray(), SelectedIndex = 0 };
                var connect = ActionButton("Add call", () =>
                {
                    if (pages.SelectedIndex < 0 || s.Pages[pages.SelectedIndex].Trigger == EventTrigger.Scene)
                    { notice.Text = "Scene calls can delay native story changes. Choose a regular page."; return; }
                    connecting = s.Id;
                    DrawGraph();
                    page = pages.SelectedIndex;
                    notice.Text = $"Choose a target for {s.Name}, page {page + 1}. Confirm to append a call.";
                    confirm.IsVisible = false;
                    stop.IsVisible = true;
                });
                connect.Name = "StoryConnect";
                extra.Children.Add(pages);
                extra.Children.Add(connect);
            }
            info.Children.Insert(0, extra);
            if (s.Id > 0 && StoryMap(s.Map) == null) info.Children.Insert(0, Wrap("Map unavailable. Check the event location."));
        }
        void Pick(int target)
        {
            if (connecting is int from)
            {
                if (target == from) { notice.Text = "Choose a different event."; confirm.IsVisible = false; return; }
                if (Node(target)?.Pages.Any(p => p.Trigger == EventTrigger.Scene) == true)
                { notice.Text = "The game triggers this scene. Calling its commands would skip native actions."; confirm.IsVisible = false; return; }
                confirm.Tag = target;
                confirm.IsVisible = true;
                notice.Text = $"After {Node(from)?.Name} (page {page + 1}), run the active commands of {Node(target)?.Name} here. This does not move the player.";
                return;
            }
            if (_npcStudio && !visibleNpcs.Any(e => e.Id == target))
            {
                _npcStudio = false;
                ShowStory(target);
                return;
            }
            _storyId = target;
            Filter();
            if (!_npcStudio) Inspect();
            if (!_npcStudio && focus.IsChecked == true) DrawGraph();
            else HighlightStoryNode(graph.Content as Control, target);
        }
        const string help = "Gold calls run commands. Green state links and blue routes are inferred. Select a card to inspect its links.";
        void StopLink()
        {
            HighlightStoryNode(graph.Content as Control, _storyId);
            bool wasConnecting = connecting != null;
            connecting = null;
            if (wasConnecting) DrawGraph();
            stop.IsVisible = confirm.IsVisible = false;
            notice.Text = _npcStudio ? "Select a person to inspect their home and actions. Edit to change dialogue or stock." : help;
        }
        void Place(int kind = -1)
        {
            ShowEditor();
            SetLayer(EditLayer.Events);
            _placing = new PlaceBrush(PlaceKind.Script, kind, "Story event");
            SetTool(PaintTool.Pencil);
            _state.Text = kind switch { -2 => "Click a tile to place a villager.", -3 => "Click a tile to place a shopkeeper.", _ => "Click a tile to place a story event." };
        }
        async Task History(bool undo)
        {
            await UndoStep(undo);
            if (_storyView != null) ShowStory(_storyId);
        }
        left.Children.Add(new TextBlock { Text = _npcStudio ? $"NPC Studio  ({npcs.Count})" : $"Story events  ({events.Count})", Classes = { "title" }, FontSize = 16 });
        left.Children.Add(scope);
        scope.SelectionChanged += (_, _) => { if (scope.SelectedIndex < 0) return; if (_npcStudio) _npcRole = scope.SelectedIndex; else _storyScope = scope.SelectedIndex; Filter(); };
        left.Children.Add(finder);
        left.Children.Add(resultCount);
        left.Children.Add(reset);
        finder.TextChanged += (_, _) => { if (_npcStudio) _npcSearch = finder.Text?.Trim() ?? ""; else _storySearch = finder.Text?.Trim() ?? ""; Filter(); };
        var roster = ActionButton(_npcStudio ? "Story graph" : "NPC Studio", () =>
        {
            _npcStudio = !_npcStudio;
            ShowStory(_npcStudio && !npcs.Any(n => n.Id == _storyId) ? npcs.FirstOrDefault()?.Id ?? 0 : _storyId);
        });
        roster.Name = "NpcToggle";
        bar.Children.Add(roster);
        var puzzlesButton = ActionButton("Puzzles", () => ShowStory(_storyId, true));
        puzzlesButton.Name = "RoomPuzzles";
        bar.Children.Add(puzzlesButton);
        if (!_npcStudio) { bar.Children.Add(focus); bar.Children.Add(showAll); }
        focus.IsCheckedChanged += (_, _) => { _focusStory = focus.IsChecked; DrawGraph(); };
        var add = ActionButton(_npcStudio ? "+ Villager" : "+ Place event", () => Place(_npcStudio ? -2 : -1));
        add.IsEnabled = CanEditEvents;
        add.Classes.Add("gold");
        bar.Children.Add(add);
        var shared = _npcStudio ? ActionButton("+ Shopkeeper", () => Place(-3)) : ActionButton("+ Common", NewSharedStory);
        shared.IsEnabled = !_npcStudio || CanEditEvents;
        shared.Name = "StoryNewCommon";
        bar.Children.Add(shared);
        if (_npcStudio) bar.Children.Add(voices);
        bar.Children.Add(ActionButton("Undo", () => _ = History(true)));
        bar.Children.Add(ActionButton("Redo", () => _ = History(false)));
        bar.Children.Add(stop);
        bar.Children.Add(confirm);
        stop.Click += (_, _) => StopLink();
        confirm.Click += (_, _) =>
        {
            if (connecting is int from && confirm.Tag is int to)
            {
                if (LinkStory(from, to, page)) ShowStory(from);
                else notice.Text = "Cannot add this call. Check for a duplicate, recursive call or missing page.";
            }
        };
        StopLink();
        var rail = new DockPanel { Width = 218, Margin = new Thickness(10), Children = { Docked(left, Dock.Top), new ScrollViewer { Content = list } } };
        var right = new ScrollViewer { Width = 404, Content = info };
        graphCount.IsVisible = !_npcStudio;
        var center = new DockPanel { Background = Ui.MapBack, Children = { Docked(bar, Dock.Top), Docked(graphCount, Dock.Top), Docked(notice, Dock.Top), graph } };
        _storyView = StoryPanes(rail,center,right);
        _pages.Children.Add(_storyView);
        void DrawGraph()
        {
            if (_npcStudio) return;
            bool near = focus.IsChecked == true && connecting == null;
            var links = near ? edges.Where(e => e.From == _storyId || e.To == _storyId).ToList() : edges;
            var ids = links.SelectMany(e => new[] { e.From, e.To }).Append(_storyId).ToHashSet();
            var shown = near && links.Count > 0 ? events.Where(e => ids.Contains(e.Id)).ToList() : events;
            showAll.IsVisible = shown.Count < events.Count;
            focus.IsEnabled = connecting == null && events.Count > 0;
            graphCount.Text = $"Graph · {shown.Count} of {events.Count}" + (near && events.Count > 0
                ? (links.Count > 0 ? $" · Links to {EventTitle(Node(_storyId))}" : " · No direct links, showing all events")
                : "");
            graph.Content = events.Count == 0 ? Empty("Place an event on the current map to start your story.") :
                StoryCanvas(shown, near && links.Count == 0 ? edges : links, _storyId, Pick,
                    target => { if (connecting == null) StoryForm(Node(target)); });
        }
        DrawGraph();
        Filter();
        if (!_npcStudio) Inspect();
    }
}