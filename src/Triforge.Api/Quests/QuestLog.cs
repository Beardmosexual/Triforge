using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Triforge.Presentation.Ui;

namespace Triforge.Api;

/// <summary>
/// The quests on a page: those that go on, those to take on, those that are over; the steps, what they ask for and what there is to win. Open it with
/// <see cref="QuestRegistry.OpenLog"/>, from a menu, or with a control. Derive from it for a look of your own.
/// <code>
/// ctx.AddMenu("Quests", () => new QuestLog { Which = q => q.Mod == ctx.Mod });
/// </code>
/// </summary>
public class QuestLog : ModHdScreen
{
    private Quest _quest;       // the one chosen
    private int _at, _button;   // (where it is in the list, and the button chosen under it)
    private readonly List<(Rectangle Area, int Index)> _rows = new();
    private readonly List<Rectangle> _buttons = new();

    /// <summary>The page's title.</summary>
    public string Title { get; set; } = Language.Say("Quests");
    /// <summary>Which quests it lists, besides those not to be seen yet. Null: all.</summary>
    public Func<Quest, bool> Which { get; set; }
    /// <summary>Those that are over are listed too (true).</summary>
    public bool ShowsDone { get; set; } = true;
    /// <summary>What it says when there is none.</summary>
    public string Empty { get; set; } = Language.Say("No quests yet.");

    /// <summary>The game shows behind it, darker.</summary>
    public override bool ShowsGame => true;
    /// <summary>The music goes on.</summary>
    public override bool KeepsSound => true;

    /// <summary>The quests it lists, in the order it lists them.</summary>
    public IReadOnlyList<Quest> Quests => Game.Quests
        .Where(q => q.State == QuestState.Active || (q.IsOpen ? q.Offered || q.State == QuestState.Failed : q.State != QuestState.New && ShowsDone))
        .Where(q => Which?.Invoke(q) != false)
        .OrderBy(q => q.State == QuestState.Active ? 0 : q.IsOpen ? 1 : 2).ThenBy(GroupOf, StringComparer.Ordinal).ToList();

    /// <summary>The one chosen; null: none.</summary>
    public Quest Chosen => Find(Quests);

    // The one chosen stays the one chosen as it begins, ends, goes to another part of the list.
    private Quest Find(IReadOnlyList<Quest> all)
    {
        int at = all.ToList().IndexOf(_quest);
        _at = at >= 0 ? at : Math.Clamp(_at, 0, Math.Max(0, all.Count - 1));
        return _quest = all.Count > 0 ? all[_at] : null;
    }

    private static string GroupOf(Quest q) => q.Group ?? q.Mod.Name;
    private static string Under(Quest q) => q.State == QuestState.Active ? GroupOf(q) : q.IsOpen ? Language.Say("To take on") : Language.Say("Over");

    // What the player can do with it: the buttons under it.
    private static List<(string Text, Action Press)> ButtonsOf(Quest q)
    {
        var all = new List<(string, Action)>();
        if (q == null)
            return all;
        if (q.State == QuestState.Active)
        {
            all.Add((q.IsTracked ? Language.Say("Hide on the HUD") : Language.Say("Show on the HUD"), () => q.IsTracked = !q.IsTracked));
            if (q.CanGiveUp)
                all.Add((Language.Say("Give up"), () => UiScreens.Open(new ConfirmScreen(
                    new Question(q.Name, Language.Say("Give this quest up? What was done of it is lost."), Array.Empty<(string, string)>(), Language.Say("Give up"), EngineTexts.PauseBack.Text), q.Fail))));
        }
        else if (q.IsOpen)
            all.Add((Language.Say("Take it on"), () =>
            {
                if (q.Start())
                    q.IsTracked = true;
            }));
        return all;
    }

    /// <summary>Its keys.</summary>
    public override void Update(UiInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var all = Quests;
        Find(all);
        var (was, wasButton) = (_at, _button);
        if (all.Count > 0)
        {
            if (input.Up) _at = (_at + all.Count - 1) % all.Count;
            if (input.Down) _at = (_at + 1) % all.Count;
            _at = Math.Clamp(_at - input.Wheel, 0, all.Count - 1);
        }
        bool press = input.Confirm;
        if (input.Click && _rows.FindIndex(r => r.Area.Contains(input.Mouse)) is >= 0 and var row)
            _at = Math.Min(_rows[row].Index, Math.Max(0, all.Count - 1));
        if (_at != was)
            _button = 0;
        _quest = all.Count > 0 ? all[_at] : null;
        var buttons = ButtonsOf(_quest);
        _button = Math.Clamp(_button, 0, Math.Max(0, buttons.Count - 1));
        if (buttons.Count > 0 && (input.Left || input.Right))
            _button = (_button + (input.Left ? buttons.Count - 1 : 1)) % buttons.Count;
        if ((input.Click || input.MouseMoved) && _at == was && _buttons.FindIndex(b => b.Contains(input.Mouse)) is >= 0 and var over && over < buttons.Count)
        {
            _button = over;
            press |= input.Click;
        }
        if (press && buttons.Count > 0)
        {
            GameSound.Instance.PlayEffect(SoundEffect.MenuCursor);
            buttons[_button].Press();
        }
        else if (_at != was || _button != wasButton)
            GameSound.Instance.PlayEffect(SoundEffect.MenuCursor);
        if (input.Back)
            Close();
    }

    /// <summary>The page.</summary>
    public override void Draw(UiPainter p)
    {
        ArgumentNullException.ThrowIfNull(p);
        float S = p.S, small = p.LineHeight(UiTextSize.Small);
        int w = (int)Math.Min(p.Width - 48 * S, 1040 * S), h = (int)Math.Min(p.Height - 40 * S, 600 * S), pad = (int)(24 * S);
        bool narrow = p.Height > p.Width;   // (a phone held upright: the list, and the quest under it)
        if (narrow)
            h = (int)Math.Min(p.Height - 40 * S, 1100 * S);
        var box = new Rectangle((p.Width - w) / 2, (p.Height - h) / 2, w, h);
        p.Fill(box, UiTheme.Panel * 0.95f);
        p.Frame(box, UiTheme.GoldDark, Math.Max(1, (int)(2 * S)));
        float y = box.Y + 18 * S;
        p.TextCentered(Title, box.Center.X, y, UiTheme.Gold, UiTextSize.Title);
        y += p.LineHeight(UiTextSize.Title) + 14 * S;
        float foot = box.Bottom - small - 16 * S;
        var all = Quests;
        _rows.Clear();
        _buttons.Clear();
        if (all.Count == 0)
        {
            p.TextCentered(Empty, box.Center.X, box.Center.Y, UiTheme.Dim);
            p.Hints(box.X + pad, foot, (EngineTexts.KeysBack.Text, EngineTexts.HintBack.Text));
            return;
        }
        var quest = Find(all);
        int high = (int)(foot - 12 * S - y), gap = (int)(28 * S);
        var list = new Rectangle(box.X + pad, (int)y, narrow ? w - 2 * pad : (int)(w * 0.36f), narrow ? (int)(high * 0.3f) : high);
        var side = narrow ? new Rectangle(list.X, list.Bottom + gap, list.Width, high - list.Height - gap) : new Rectangle(list.Right + gap, list.Y, box.Right - pad - list.Right - gap, high);
        List(p, all, list);
        int thin = Math.Max(1, (int)S);
        p.Fill(narrow ? new Rectangle(list.X, list.Bottom + gap / 2, list.Width, thin) : new Rectangle(list.Right + gap / 2, list.Y, thin, high), UiTheme.PanelLine);
        var buttons = ButtonsOf(quest);
        if (buttons.Count > 0)
        {
            _button = Math.Clamp(_button, 0, buttons.Count - 1);
            int between = (int)(12 * S), each = (side.Width - between * (buttons.Count - 1)) / buttons.Count, tall = (int)ConfirmScreen.ButtonHeight(p);
            bool stacked = buttons.Any(b => p.Measure(b.Text, UiTextSize.Normal).X > each - 16 * S);
            int rows = stacked ? buttons.Count : 1, top = side.Bottom - rows * tall - (rows - 1) * between;
            for (int i = 0; i < buttons.Count; i++)
            {
                _buttons.Add(stacked ? new Rectangle(side.X, top + i * (tall + between), side.Width, tall) : new Rectangle(side.X + i * (each + between), top, each, tall));
                ConfirmScreen.Button(p, _buttons[i], buttons[i].Text, i == _button);
            }
            side.Height = top - (int)(16 * S) - side.Y;
        }
        DrawQuest(p, quest, side);
        var hints = new List<(string, string)> { ((buttons.Count > 1 ? EngineTexts.KeysArrows : EngineTexts.KeysUpDown).Text, EngineTexts.HintChoose.Text) };
        if (buttons.Count > 0) hints.Add((EngineTexts.KeysConfirm.Text, EngineTexts.HintSelect.Text));
        hints.Add((EngineTexts.KeysBack.Text, EngineTexts.HintBack.Text));
        p.Hints(box.X + pad, foot, hints.ToArray());
    }

    private void List(UiPainter p, IReadOnlyList<Quest> all, Rectangle area)
    {
        float S = p.S, line = p.LineHeight(UiTextSize.Normal), row = Math.Max(44 * S, line + 12 * S), head = p.LineHeight(UiTextSize.Small) + 10 * S;
        // the chosen one in view
        float before = 0;
        string last = null;
        for (int i = 0; i <= _at; i++)
        {
            if (Under(all[i]) != last) { before += head; last = Under(all[i]); }
            before += row;
        }
        float y = area.Y - Math.Max(0, before - area.Height);
        last = null;
        p.Clip(area);
        for (int i = 0; i < all.Count; i++)
        {
            var q = all[i];
            if (Under(q) != last)
            {
                last = Under(q);
                p.Text(last, area.X, y + 4 * S, UiTheme.Section, UiTextSize.Small);
                y += head;
            }
            var r = new Rectangle(area.X, (int)y, area.Width, (int)(row - 4 * S));
            if (y + row > area.Y && y < area.Bottom)
            {
                _rows.Add((Rectangle.Intersect(r, area), i));
                p.Fill(r, i == _at ? UiTheme.RowSel : UiTheme.Row);
                if (i == _at) p.Fill(new Rectangle(r.X, r.Y, Math.Max(2, (int)(4 * S)), r.Height), UiTheme.Gold);
                float tx = r.X + 12 * S;
                if (q.IsTracked)
                {
                    QuestRunner.Mark(p, new Vector2(tx + 6 * S, r.Center.Y), 6 * S, q.Color, 1);
                    tx += 20 * S;
                }
                var color = q.State switch { QuestState.Done when !q.IsOpen => UiTheme.Ok, QuestState.Failed when !q.IsOpen => UiTheme.Bad, _ => UiTheme.Text };
                p.Text(p.Ellipsis(q.Name, r.Right - tx - 8 * S, UiTextSize.Normal), tx, r.Y + (r.Height - line) / 2, color);
            }
            y += row;
        }
        p.Clip(null);
    }

    /// <summary>One quest's side of the page, over its buttons: change it to show more or less.</summary>
    protected virtual void DrawQuest(UiPainter p, Quest q, Rectangle area)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(q);
        float S = p.S, line = p.LineHeight(UiTextSize.Normal), y = area.Y, x = area.X;
        if (q.Icon is { } icon)
        {
            int size = (int)(40 * S);
            p.Image(icon, 0, new Rectangle((int)x, (int)y, size * icon.FrameWidth / Math.Max(icon.FrameWidth, icon.FrameHeight), size * icon.FrameHeight / Math.Max(icon.FrameWidth, icon.FrameHeight)));
            x += size + 12 * S;
        }
        p.Text(p.Ellipsis(q.Name, area.Right - x, UiTextSize.Large), x, y, q.Color, UiTextSize.Large);
        y += Math.Max(q.Icon == null ? 0 : 44 * S, p.LineHeight(UiTextSize.Large)) + 8 * S;
        x = area.X;
        if (!string.IsNullOrEmpty(q.About))
            y += p.Paragraph(q.About, x, y, area.Width, UiTheme.HelpText, UiTextSize.Normal, 4) + 12 * S;
        float rewards = q.Table is { Entries.Count: > 0 } ? line * 1.6f + 34 * S : 0;
        foreach (var step in q.Steps)
        {
            // (what is still to come is not given away)
            if (!step.IsDone && !step.IsActive || y > area.Bottom - rewards - line)
                continue;
            if (step.IsDone && !step.IsActive)
                p.Check(new Vector2(x + 8 * S, y + line / 2), 7 * S, UiTheme.GoldDark);
            else
                QuestRunner.Mark(p, new Vector2(x + 8 * S, y + line / 2), 6 * S, q.Color, 1);
            y += Math.Max(line, p.Paragraph(step.Text ?? "", x + 26 * S, y, area.Width - 26 * S, step.IsActive ? UiTheme.Text : UiTheme.Dim, UiTextSize.Normal, 2)) + 3 * S;
            if (!step.IsActive)
                continue;
            if (!string.IsNullOrEmpty(step.Details))
                y += p.Paragraph(step.Details, x + 26 * S, y, area.Width - 26 * S, UiTheme.Dim, UiTextSize.Small, 3) + 3 * S;
            foreach (var g in step.Goals.Where(g => !g.Hidden || g.IsDone))
            {
                string text = g.ToString();
                if (text.Length == 0)
                    continue;
                p.Text(p.Ellipsis(text + (g.Optional ? " " + Language.Say("(if you like)") : ""), area.Width - 40 * S, UiTextSize.Normal), x + 40 * S, y, g.IsDone ? UiTheme.Ok : UiTheme.Teal);
                y += line + 2 * S;
                if (g.Needed > 1)
                {
                    var bar = new Rectangle((int)(x + 40 * S), (int)y, (int)(area.Width * 0.5f), Math.Max(3, (int)(5 * S)));
                    p.Fill(bar, UiTheme.BarBack);
                    p.Fill(new Rectangle(bar.X, bar.Y, bar.Width * g.Has / g.Needed, bar.Height), g.IsDone ? UiTheme.Ok : UiTheme.Bar);
                    y += 10 * S;
                }
            }
        }
        if (rewards <= 0)
            return;
        y = area.Bottom - rewards;
        p.Text(Language.Say("Reward"), x, y, UiTheme.Section, UiTextSize.Small);
        y += line * 1.1f;
        foreach (var e in q.Table.Entries)
        {
            float size = 30 * S;
            if (e.What?.Picture is { } picture)
            {
                float zoom = size / Math.Max(picture.FrameWidth, picture.FrameHeight);
                p.Image(picture, 0, new Rectangle((int)x, (int)(y + (size - picture.FrameHeight * zoom) / 2), (int)(picture.FrameWidth * zoom), (int)(picture.FrameHeight * zoom)));
                x += picture.FrameWidth * zoom + 6 * S;
            }
            string name = (e.What?.Name ?? e.From?.Name ?? "") + (e.Max > 1 ? $" x{e.Max}" : "") + (e.Always ? "" : "?");
            if (x + p.Measure(name, UiTextSize.Normal).X > area.Right)
                break;
            x += p.Text(name, x, y + (size - line) / 2, q.State == QuestState.Done ? UiTheme.Dim : UiTheme.Text) + 20 * S;
        }
    }
}
