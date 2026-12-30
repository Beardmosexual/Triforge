using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Triforge.Api;
using Triforge.Modding;
using Triforge.Editor.Engine;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    private Control _storyDraft;

    private void PlaceStoryDraft(int x, int y, int kind)
    {
        ShowStory(0);
        if (_storyView == null) return;
        var e = new ScriptEvent { Map = OpenMapKey, Name = "New event", X = x, Y = y };
        if (kind is -2 or -3)
        {
            e.Name = kind == -3 ? "Shopkeeper" : "Villager";
            e.Pages[0].Sprite = (int)SpriteId.KakarikoAdult;
            e.Pages[0].Commands.Add(kind == -3 ? new EventCommand("shop", "", (int)ReceiptId.ThreeBombs, 30,
                (int)ReceiptId.TenArrows, 20) : EventCommand.Say("Welcome!"));
        }
        StoryForm(e, true);
    }

    private void NewSharedStory() => StoryForm(new ScriptEvent
    {
        Id = -1, Map = "Common", Name = "New common event",
        Pages = new() { new EventPage { Trigger = EventTrigger.Call } }
    }, true);

    private void StoryForm(ScriptEvent source, bool fresh = false, EventCommand guard = null, int guardPage = 0)
    {
        if (_storyDraft != null || _storyView == null || source == null || source.Pages.Count == 0) return;
        bool shared = source.Id < 0;
        var pages = source.Pages.Select(p => PageFrom(PageJson(p))).ToList();
        var voice = VoiceOf(source);
        var voicePage = pages.FirstOrDefault(p => p.Commands.Any(c => ReadVoice(c) != null));
        voicePage?.Commands.RemoveAll(c => ReadVoice(c) != null);
        var profile = new TextBlock { Foreground = Ui.Gold, FontSize = 13, TextWrapping = TextWrapping.Wrap };
        void Profile(Voice v)
        {
            voice = v;
            profile.IsVisible = v != null;
            profile.Text = v == null ? "" : $"{v.Name}  /  {v.Habit}";
        }
        Profile(voice);
        int index = guardPage;
        if (guard!=null)
        {
            // This is a private copy until Apply. Preserve existing nested branches.
            pages[index].Commands.Insert(0,guard);
            pages[index].Commands.Add(new EventCommand("end"));
        }
        var name = new TextBox { Name = "DraftName", Text = source.Name, PlaceholderText = "Event name" };
        var body = new StackPanel { Spacing = 8, Margin = new Thickness(0, 0, 10, 0) };
        var scroll = new ScrollViewer { Content = body };
        var problem = Label("", Ui.Bad);
        var header = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 0, 10) };
        var footer = new StackPanel { Spacing = 5, Margin = new Thickness(0, 8, 0, 0) };
        var actions = new WrapPanel();
        var apply = ButtonFor("Apply changes", "DraftApply", () => _ = Apply());
        apply.Classes.Add("gold");
        actions.Children.Add(apply);
        ToolTip.SetTip(apply, "Update the project. Use Save to keep the changes on disk.");
        actions.Children.Add(ButtonFor("Cancel", "DraftCancel", () => Finish(_storyId)));
        footer.Children.Add(problem);
        footer.Children.Add(actions);
        header.Children.Add(Label(shared ? "Common event  ·  available everywhere" :
            $"{StoryMap(source.Map)?.Name ?? source.Map}  ·  tile {source.X}, {source.Y}", Ui.Gold));
        header.Children.Add(name);
        if (guard!=null) header.Children.Add(Label("Review condition · "+EventCommands.Describe(guard,_book),Ui.Gold));
        header.Children.Add(profile);
        var tabs = new WrapPanel();
        if (!shared) header.Children.Add(new ScrollViewer { Content = tabs, MaxHeight = 90 });
        static TextBlock Label(string text, IBrush brush) => new()
        { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = brush, FontSize = 13 };
        static Button ButtonFor(string title, string key, Action click)
        {
            var button = new Button { Content = title, Name = key, Margin = new Thickness(0, 0, 4, 2) };
            button.Click += (_, _) => click();
            return button;
        }
        void Finish(int key)
        {
            _pages.Children.Remove(_storyDraft);
            _storyDraft = null;
            _editorTab.IsEnabled = OverviewTab.IsEnabled = _storyTab.IsEnabled = true;
            ShowStory(key);
        }
        async Task Apply()
        {
            problem.Text = "";
            if (string.IsNullOrWhiteSpace(name.Text)) { problem.Text = "Give this event a name."; return; }
            foreach (var p in pages)
            {
                if (shared && p.Trigger is EventTrigger.Parallel or EventTrigger.Autorun && p.Switch1 < 1)
                { problem.Text = "Choose a switch to start this event."; return; }
                if (p.Trigger == EventTrigger.Scene && !GameScenes.AtOnce(p.Commands) &&
                    PageJson(p) != PageJson(source.Pages[pages.IndexOf(p)]))
                { problem.Text = "This scene has delayed actions. Review the timing in Advanced."; return; }
                if (Problems(p.Commands, $"Page {pages.IndexOf(p) + 1}", p.Trigger) is string issue)
                { problem.Text = issue; return; }
                if (p.Commands.Any(c => c.Op == "text" && string.IsNullOrWhiteSpace(c.T)))
                { problem.Text = "Write the dialogue or remove the empty line."; return; }
            }
            int id = source.Id;
            var step = Begin(fresh ? "Create story event" : "Edit story event", new[] { "book" }, MapNode.None);
            if (shared)
            {
                var c = fresh ? new CommonEvent { Id = _book.NewCommonId() } : _book.Common.Single(c => c.Id == -id);
                if (fresh) _book.Common.Add(c);
                id = -c.Id;
                c.Name = name.Text.Trim();
                c.Trigger = pages[0].Trigger;
                if (c.Trigger is EventTrigger.Parallel or EventTrigger.Autorun) c.Switch = pages[0].Switch1;
                c.Commands = pages[0].Commands;
            }
            else
            {
                if (fresh) { source.Id = id = _book.NewEventId(); _book.Events.Add(source); }
                source.Name = name.Text.Trim();
                if (voice != null) RememberVoice(voicePage ?? pages[0], voice);
                source.Pages = pages;
            }
            End(step);
            _storyDraft.IsEnabled = false;
            try { if (_open != null) await LoadEvents(_open); }
            finally { Finish(id); }
        }

        static ComboBox Pick(string key, IEnumerable<(int, string)> items, int value, Action<int> set)
        {
            var options = items.ToList();
            if (!options.Any(c => c.Item1 == value)) options.Insert(0, (value, $"Current value {value}"));
            var box = new ComboBox { Name = key, ItemsSource = options.Select(c => c.Item2).ToArray(),
                SelectedIndex = options.FindIndex(c => c.Item1 == value), HorizontalAlignment = HorizontalAlignment.Stretch };
            box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0) set(options[box.SelectedIndex].Item1); };
            return box;
        }
        static NumericUpDown Number(string key, int min, int max, int value, Action<int> set)
        {
            var field = new NumericUpDown { Name = key, Minimum = Math.Min(min, value), Maximum = Math.Max(max, value),
                Value = value, Increment = 1, FormatString = "0", HorizontalAlignment = HorizontalAlignment.Stretch };
            field.ValueChanged += (_, _) => { if (field.Value is decimal v) set((int)v); };
            return field;
        }
        static void Field(Panel panel, string title, Control control)
        {
            panel.Children.Add(Label(title, Ui.Muted));
            panel.Children.Add(control);
        }

        void Draw(int expanded = -1, bool top = false)
        {
            problem.Text = "";
            tabs.Children.Clear();
            body.Children.Clear();
            if (top) scroll.Offset = default;
            for (int i = 0; i < pages.Count; i++)
            {
                int pos = i;
                var tab = ButtonFor($"Page {i + 1}", $"DraftPage{i}", () => { index = pos; Draw(top: true); });
                if (index == i) tab.Classes.Add("gold");
                tabs.Children.Add(tab);
            }
            if (!pages.Any(q => q.Trigger == EventTrigger.Scene))
                tabs.Children.Add(ButtonFor("+ Page", "DraftNewPage", () =>
                {
                    pages.Add(new EventPage()); index = pages.Count - 1; Draw(top: true);
                }));
            var p = pages[index];
            bool scene = p.Trigger == EventTrigger.Scene;
            if (shared && !scene) body.Children.Add(Label("Shared event · Changes apply wherever this event is called.", Ui.Gold));
            if (scene)
            {
                body.Children.Add(Label(GameScenes.Of(p.Scene)?.Words ?? p.Scene, Ui.Gold));
                body.Children.Add(Label("The game controls this scene. Only immediate actions can be added here.", Ui.Muted));
            }
            else
            {
                var triggers = shared ? new[] { ((int)EventTrigger.Call, "Called by another event"), ((int)EventTrigger.Parallel, "While a switch is on"), ((int)EventTrigger.Autorun, "Autorun while a switch is on") } :
                    kTriggers.Where(t => t.Item1 != (int)EventTrigger.Scene).ToArray();
                var trigger = Pick("DraftTrigger", triggers, (int)p.Trigger, n => { p.Trigger = (EventTrigger)n; Draw(); });
                trigger.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<string>((text,_) =>
                    new DockPanel { Children = {
                        Docked(new TriggerTile((EventTrigger)triggers.FirstOrDefault(x=>x.Item2==text).Item1), Dock.Left),
                        new TextBlock { Text=text, VerticalAlignment=Avalonia.Layout.VerticalAlignment.Center }
                    } });
                Field(body, "When it happens", trigger);
                if (p.Trigger == EventTrigger.Hit)
                    Field(body, "Respond to", Pick("DraftHitBy", HitChoices, (int)(p.HitBy ?? BlowKind.Any), n=>p.HitBy=(BlowKind)n));
                if (shared && p.Trigger != EventTrigger.Call)
                    Field(body, "Start switch", Pick("DraftStart", SwitchChoices(true), p.Switch1, v => p.Switch1 = v));
            }
            if (!shared)
            {
                var who = new StackPanel { Spacing = 5 };
                if (!scene && !p.GameBehavior)
                {
                    var picture = new Image { Width = 48, Height = 48 };
                    if (p.Sprite >= 0) _ = ShowSprite(picture, p.Sprite);
                    body.Children.Add(Label("Character", Ui.Muted));
                    var actor = Pick("DraftActor", new[] { (-1, "Invisible trigger") }.Concat(Choices(ParamKind.Sprite)), p.Sprite, v =>
                    {
                        p.Sprite = v;
                        picture.Source = null;
                        if (v >= 0) _ = ShowSprite(picture, v);
                    });
                    body.Children.Add(new DockPanel { Children = { Docked(picture, Dock.Left), actor } });
                    var movement = new[] { (0,"Stay here"), (1,"Wander"), (2,"Approach player") };
                    Field(who, "Movement", Pick("DraftMove", movement, (int)p.Move, v => p.Move = (EventMove)v));
                    Field(who, "Speed", Number("DraftSpeed", 1, 4, p.Speed, v => p.Speed = v));
                    Field(who, "Layer", Pick("DraftLayer", new[] { (0,"Same as player"), (1,"Below"), (2,"Above") }, (int)p.Priority, v => p.Priority = (EventPriority)v));
                    body.Children.Add(new Expander { Header = "Movement and layer", Content = who });
                }
                else if (p.GameBehavior) body.Children.Add(Label("Uses the game's character behavior.", Ui.Muted));
                var req = new StackPanel { Spacing = 5 };
                Field(req, "Switch on", Pick("DraftSwitch", SwitchChoices(true), p.Switch1, v => p.Switch1 = v));
                Field(req, "Second switch on", Pick("DraftSwitch2", SwitchChoices(true), p.Switch2, v => p.Switch2 = v));
                Field(req, "Required item", Pick("DraftItem", GameItemChoices(true), p.Item, v => p.Item = v));
                Field(req, "Self switch on", Pick("DraftSelf", new[] { (0,"None"), (1,"A"), (2,"B"), (3,"C"), (4,"D") },
                    " ABCD".IndexOf(string.IsNullOrEmpty(p.SelfSwitch) ? ' ' : p.SelfSwitch[0]), v => p.SelfSwitch = v == 0 ? "" : " ABCD"[v].ToString()));
                Field(req, "Variable", Pick("DraftVar", VariableChoices(true), p.Variable, v => p.Variable = v));
                Field(req, "Minimum value", Number("DraftMin", -999999, 999999, p.VariableAtLeast, v => p.VariableAtLeast = v));
                var active = p.Switch1 > 0 || p.Switch2 > 0 || p.Variable > 0 || p.Item >= 0 || !string.IsNullOrEmpty(p.SelfSwitch);
                body.Children.Add(new Expander { Header = active ? "Requirements · active" : "Requirements", Content = req });
                if (pages.Count > 1) body.Children.Add(Label("The last matching page runs. Set requirements on later pages.", Ui.Muted));
            }

            body.Children.Add(Label("What happens  ·  in order", Ui.Gold));
            var commands = p.Commands;
            var supported = "text message shop inn transfer wait switch variable selfswitch item equip follower rupees hearts fullheal maxhearts magic bombs arrows keys doors story sprite waitenemies erase sound music flash musicvolume memorizemusic resumemusic shake weather camera fade savemenu gameover endgame title comment".Split(' ');
            bool CanEdit(EventCommand c) => supported.Contains(c.Op) && (!scene || GameScenes.AtOnce(new[] { c })) &&
                (c.Op != "variable" || c.Arg(3) == 0) && (c.Op is not ("switch" or "variable") || c.Arg(0) == c.Arg(1));
            bool Plain(EventCommand c) => CanEdit(c) && !EventCommands.Kind(c.Op).OpensBlock;
            int depth = 0;
            for (int i = 0; i < commands.Count; i++)
            {
                int at = i;
                var c = commands[i];
                var k = EventCommands.Kind(c.Op);
                if (c.Op == "end") depth = Math.Max(0, depth - 1);
                var card = new StackPanel { Spacing = 5 };
                var border = new Border { Child = card, Background = Ui.Island, Padding = new Thickness(8),
                    CornerRadius = new CornerRadius(8), Margin = new Thickness(Math.Min(depth, 4) * 9, 0, 0, 0) };
                body.Children.Add(border);
                if (k?.OpensBlock == true) depth++;
                var summary = Label($"{i + 1}.  {EventCommands.Describe(c, _book, Word)}", Ui.Cream);
                if (!CanEdit(c))
                {
                    card.Children.Add(summary);
                    card.Children.Add(Label(k?.SceneOnly == true ? "Game reference" : "Preserved · Advanced", Ui.Muted));
                    continue;
                }
                var toggle = ButtonFor("", $"DraftAction{i}", () => Draw(expanded == at ? -1 : at));
                toggle.Content = expanded == at ? Label($"{i + 1}.  {k.Name}   −", Ui.Gold) : summary;
                toggle.HorizontalAlignment = HorizontalAlignment.Stretch;
                toggle.HorizontalContentAlignment = HorizontalAlignment.Left;
                card.Children.Add(toggle);
                if (expanded != i) continue;
                if (c.Op != "shop") card.Children.Add(Label(k.Help, Ui.Muted));
                if (k.TextLabel != null)
                {
                    var line = new TextBox { Name = $"DraftText{i}", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
                        MinHeight = c.Op is "shop" or "inn" ? 42 : 80, Text = c.T, PlaceholderText = c.Op == "shop" ? "What will you buy?" : c.Op == "inn" ? "Rest here?" : "Write dialogue…" };
                    line.TextChanged += (_, _) => c.T = line.Text ?? "";
                    if (c.Op is "shop" or "inn") card.Children.Add(Label("Customer greeting", Ui.Muted));
                    card.Children.Add(line);
                    if (!scene && !shared && (c.Op == "shop" || c.Op == "text" && (p.Sprite >= 0 || NpcRole(source) != null)))
                        card.Children.Add(VoicePicker(c, line, voice, Profile));
                }
                void Set(int j, int value)
                {
                    if (c.N.Length <= j) c.N = CommandNumbers(c, k).Take(k.Params.Length).ToArray();
                    c.N[j] = value;
                    if (j == 0 && c.Op is "switch" or "variable") c.N[1] = value;
                }
                if (c.Op == "shop") ShopFields(card, c, Set);
                if (c.Op == "transfer")
                {
                    var destinations = new List<(int, string)> { (0,"Overworld"), (1,"Entrance"), (2,"Room") };
                    if (FieldChoices.Count > 0) destinations.Add((3, "Project map"));
                    List<(int, string)> Places(int kind) => kind switch
                    {
                        1 => EntranceChoicesNow,
                        2 => RoomChoices.Concat(OwnRoomChoices).DistinctBy(x => x.Item1).ToList(),
                        3 => FieldChoices,
                        _ => AreaChoices
                    };
                    void ChangePlace(int destination)
                    {
                        Set(1, destination);
                        if (c.Arg(0) == 3 && _project.Map(destination) is { } field)
                        {
                            Set(2, Math.Clamp(c.Arg(2), 0, field.Width - 1));
                            Set(3, Math.Clamp(c.Arg(3), 0, field.Height - 1));
                        }
                        Draw(at);
                    }
                    Field(card, "Travel to", Pick("DraftDestination", destinations, c.Arg(0), kind =>
                    {
                        Set(0, kind);
                        Set(2, kind == 2 ? 8 : 16);
                        Set(3, c.Arg(2));
                        ChangePlace(Places(kind).FirstOrDefault().Item1);
                    }));
                    Field(card, "Destination", Pick("DraftPlace", Places(c.Arg(0)), c.Arg(1), ChangePlace));
                    if (c.Arg(0) != 1)
                    {
                        int maxX = c.Arg(0) == 2 ? 31 : 63, maxY = maxX;
                        if (c.Arg(0) == 3 && _project.Map(c.Arg(1)) is { } field)
                        { maxX = field.Width - 1; maxY = field.Height - 1; }
                        var locate = ButtonFor("Choose arrival on map", "DraftArrival", () => _ = Arrival());
                        async Task Arrival()
                        {
                            var picture = await MapPictureOf(c.Arg(0) == 3 ? EventBook.FieldKey(c.Arg(1)) : EventBook.MapKey(c.Arg(0) == 2, c.Arg(1)));
                            if (picture == null || TopLevel.GetTopLevel(card) == null) return;
                            var picker = new PlacePickWindow("Where the player arrives", picture, 16, new PixelPoint(c.Arg(2), c.Arg(3)));
                            await picker.ShowDialog(this);
                            if (picker.Chosen is { } pos)
                            {
                                Set(2, Math.Clamp(pos.X, 0, maxX));
                                Set(3, Math.Clamp(pos.Y, 0, maxY));
                                Draw(at);
                            }
                        }
                        card.Children.Add(locate);
                        Field(card, "Tile X", Number("DraftX", 0, maxX, c.Arg(2), v => Set(2, v)));
                        Field(card, "Tile Y", Number("DraftY", 0, maxY, c.Arg(3), v => Set(3, v)));
                    }
                    Field(card, "Facing", Pick("DraftFace", new[] { "Keep direction" }.Concat(EventCommands.Ways).Select((s,n) => (n,s)), c.Arg(4), v => Set(4,v)));
                    Field(card, "Transition", Pick("DraftFade", new[] { (0,"Normal"), (1,"Fade") }, c.Arg(5), v => Set(5,v)));
                }
                for (int j = 0; c.Op is not ("transfer" or "shop") && j < k.Params.Length; j++)
                {
                    int field = j;
                    var param = k.Params[j];
                    if (c.Op is "switch" or "variable" && j == 1 || c.Op == "variable" && j is 3 or 5) continue;
                    string caption = param.Label;
                    if (c.Op is "switch" or "variable" && j == 0) caption = c.Op == "switch" ? "Switch" : "Variable";
                    if (c.Op == "variable" && j == 4) caption = "Amount";
                    var items = Choices(param.Kind);
                    if (param.Kind == ParamKind.Variable) items.RemoveAll(x => GameState.Variable(x.Item1)?.ReadOnly == true);
                    var options = (c.Op, j) switch
                    {
                        ("variable", 2) => new[] { "Set", "Add", "Subtract", "Multiply", "Divide", "Remainder" },
                        ("doors", 0) => new[] { "Open", "Close" },
                        ("fade", 0) => new[] { "Fade out", "Fade in" },
                        ("camera", 0) => new[] { "Go to tile", "Return to player" },
                        ("story", 0) => new[] { "Beginning", "Uncle's sword", "Zelda rescued", "Agahnim beaten" },
                        _ => null
                    };
                    if (options != null) items = options.Select((label, n) => (n, label)).ToList();
                    string key = $"DraftArg{i}_{j}";
                    Field(card, caption, items == null
                        ? Number(key, param.Min, param.Max, c.Arg(j), v => Set(field, v))
                        : Pick(key, items, c.Arg(j), v => Set(field, v)));
                }
                var tools = new WrapPanel();
                void Move(int to)
                {
                    commands.RemoveAt(at);
                    commands.Insert(to, c);
                    Draw(to);
                }
                if (i > 0 && Plain(commands[i - 1])) tools.Children.Add(ButtonFor("↑", "Up", () => Move(at - 1)));
                if (i + 1 < commands.Count && Plain(commands[i + 1])) tools.Children.Add(ButtonFor("↓", "Down", () => Move(at + 1)));
                tools.Children.Add(ButtonFor("Remove", "DraftRemove", () => { commands.RemoveAt(at); Draw(); }));
                tools.Children.Add(ButtonFor("Done", "DraftDone", () => Draw()));
                card.Children.Add(tools);
            }
            var library = supported.Where(op => !shared || op is not ("selfswitch" or "erase"))
                .Where(op => !scene || GameScenes.AtOnce(new[] { new EventCommand(op) }))
                .Select(EventCommands.Kind).OrderBy(k => k.Group).ThenBy(k => k.Name).ToList();
            var choose = new ComboBox { Name = "DraftLibrary", ItemsSource = library.Select(k => $"{k.Group} · {k.Name}").ToArray(),
                HorizontalAlignment = HorizontalAlignment.Stretch, PlaceholderText = "Choose an action…" };
            void Append(CommandKind kind)
            {
                var cmd = new EventCommand(kind.Op, "", kind.Params.Select(x => x.Default).ToArray());
                if (kind.Op == "transfer") cmd.N[1] = 0x2c;
                int insert=guard!=null && index==guardPage && commands.LastOrDefault()?.Op=="end"
                    ? commands.Count-1 : commands.Count;
                commands.Insert(insert,cmd);
                Draw(insert);
                Avalonia.Threading.Dispatcher.UIThread.Post(() => scroll.ScrollToEnd(), Avalonia.Threading.DispatcherPriority.Loaded);
            }
            choose.SelectionChanged += (_, _) => { if (choose.SelectedIndex >= 0) Append(library[choose.SelectedIndex]); };
            var quick = new WrapPanel();
            if (!shared && !scene && pages.Count == 1 && p.SelfSwitch == "" &&
                !commands.Any(c => c.Op is "selfswitch" or "if" or "loop" or "choices" or "exit" or "jump" or "transfer" or "endgame" or "gameover" or "title"))
            {
                var once = ButtonFor("Run once", "DraftOnce", () =>
                {
                    commands.Add(new EventCommand("selfswitch", null, 0, 1));
                    pages.Add(new EventPage { SelfSwitch = "A", Through = true });
                    Draw();
                });
                ToolTip.SetTip(once, "After running, switch to an empty second page. Edit that page to add follow-up dialogue.");
                quick.Children.Add(once);
            }
            foreach (var (op, text) in new[] { ("text", "Dialogue"), ("shop", "Shop"), ("item", "Item"), ("switch", "Switch"), ("rupees", "Rupees") })
                if (library.Any(k => k.Op == op))
                    quick.Children.Add(ButtonFor("+ " + text, "DraftAdd" + op, () => Append(EventCommands.Kind(op))));
            body.Children.Add(quick);
            body.Children.Add(choose);
        }
        int initial = guard!=null && fresh ? 1 : _npcStudio ? pages[0].Commands.FindIndex(c => c.Op is "shop" or "inn" or "text") : -1;
        Draw(initial, true);
        if (initial >= 0 && pages[0].Commands[initial].Op == "shop")
            Avalonia.Threading.Dispatcher.UIThread.Post(() => scroll.Offset = new Vector(0, 148), Avalonia.Threading.DispatcherPriority.Loaded);
        _storyDraft = new Border { Background = Ui.Bg, Width = 404, HorizontalAlignment = HorizontalAlignment.Right,
            Padding = new Thickness(14), Child = new DockPanel { Children = { Docked(header, Dock.Top), Docked(footer, Dock.Bottom), scroll } } };
        _editorTab.IsEnabled = OverviewTab.IsEnabled = _storyTab.IsEnabled = _storyView.IsEnabled = false;
        _pages.Children.Add(_storyDraft);
    }
}
