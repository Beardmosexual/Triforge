using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Triforge.Presentation.Ui;

namespace Triforge.Api;

/// <summary>
/// The quests on a page: those that go on, those to take on, those done; the steps, what they ask for and what there is to win. Open it with
/// <see cref="QuestRegistry.OpenLog"/>, from a menu, or with a control. Derive from it for a look of your own.
/// <code>
/// ctx.AddMenu("Quests", () => new QuestLog { Which = q => q.Mod == ctx.Mod });
/// </code>
/// </summary>
public class QuestLog : ModHdScreen
{
    private int _at;
    private readonly List<(Rectangle Area, int Index)> _rows = new();
    private Rectangle _button, _giveUp;

    /// <summary>The page's title.</summary>
    public string Title { get; set; } = "Quests";
    /// <summary>Which quests it lists, besides those not to be seen yet. Null: all.</summary>
    public Func<Quest, bool> Which { get; set; }
    /// <summary>Those done are listed too (true).</summary>
    public bool ShowsDone { get; set; } = true;
    /// <summary>What it says when there is none.</summary>
    public string Empty { get; set; } = "No quests yet.";

    /// <summary>The game shows behind it, darker.</summary>
    public override bool ShowsGame => true;
    /// <summary>The music goes on.</summary>
    public override bool KeepsSound => true;

    /// <summary>The quests it lists, in the order it lists them.</summary>
    public IReadOnlyList<Quest> Quests => Game.Quests
        .Where(q => q.State is QuestState.Active || q.State == QuestState.Done && !q.IsOpen && ShowsDone || q.State == QuestState.Failed && !q.IsOpen && ShowsDone || q.Offered && q.IsOpen)
        .Where(q => Which?.Invoke(q) != false)
        .OrderBy(q => q.State == QuestState.Active ? 0 : q.IsOpen ? 1 : 2).ThenBy(GroupOf, StringComparer.Ordinal).ToList();

    /// <summary>The one chosen; null: none.</summary>
    public Quest Chosen => Quests is { Count: > 0 } all ? all[Math.Clamp(_at, 0, all.Count - 1)] : null;

    private static string GroupOf(Quest q) => q.Group ?? q.Mod.Name;
    private static string Under(Quest q) => q.State == QuestState.Active ? GroupOf(q) : q.IsOpen ? "To take on" : "Over";

    /// <summary>Its keys.</summary>
    public override void Update(UiInput input)
    {
        var all = Quests;
        _at = Math.Clamp(_at, 0, Math.Max(0, all.Count - 1));
        int was = _at;
        if (input.Up && all.Count > 0) _at = (_at + all.Count - 1) % all.Count;
        if (input.Down && all.Count > 0) _at = (_at + 1) % all.Count;
        bool main = input.Confirm, giveUp = input.Right && Chosen is { State: QuestState.Active, CanGiveUp: true } && _asks == Chosen;
        if (input.Click)
        {
            int row = _rows.FindIndex(r => r.Area.Contains(input.Mouse));
            if (row >= 0) _at = _rows[row].Index;
            main |= _button.Contains(input.Mouse);
            if (_giveUp.Contains(input.Mouse)) { giveUp = _asks == Chosen; _asks = Chosen; }
        }
        else if (input.Left || input.Right)
            _asks = _asks == null && input.Right && Chosen is { State: QuestState.Active, CanGiveUp: true } ? Chosen : giveUp ? _asks : null;
        if (_at != was)
        {
            _asks = null;
            GameSound.Instance.PlayEffect(SoundEffect.MenuCursor);
        }
        if (giveUp && Chosen is { } leave)
        {
            leave.Fail();
            _asks = null;
        }
        else if (main && Chosen is { } q)
        {
            if (q.State == QuestState.Active) q.IsTracked = !q.IsTracked;
            else if (q.IsOpen && q.Start()) q.IsTracked = true;
            GameSound.Instance.PlayEffect(SoundEffect.MenuCursor);
        }
        if (input.Back)
            Close();
    }

    private Quest _asks;

    /// <summary>The page.</summary>
    public override void Draw(UiPainter p)
    {
        float S = p.S, line = p.LineHeight(UiTextSize.Normal), small = p.LineHeight(UiTextSize.Small);
        int w = (int)Math.Min(p.Width - 48 * S, 1040 * S), h = (int)Math.Min(p.Height - 40 * S, 600 * S);
        var box = new Rectangle((p.Width - w) / 2, (p.Height - h) / 2, w, h);
        p.Fill(box, UiTheme.Panel * 0.95f);
        p.Frame(box, UiTheme.GoldDark, Math.Max(1, (int)(2 * S)));
        float y = box.Y + 18 * S;
        p.TextCentered(Title, box.Center.X, y, UiTheme.Gold, UiTextSize.Title);
        y += p.LineHeight(UiTextSize.Title) + 14 * S;
        float foot = box.Bottom - small - 16 * S;
        var all = Quests;
        _rows.Clear();
        (_button, _giveUp) = (default, default);
        if (all.Count == 0)
        {
            p.TextCentered(Empty, box.Center.X, box.Center.Y, UiTheme.Dim);
            p.Hints(box.X + 24 * S, foot, ("Back", "Close"));
            return;
        }
        _at = Math.Clamp(_at, 0, all.Count - 1);
        int listWide = (int)(w * 0.36f);
        List(p, all, new Rectangle(box.X + (int)(20 * S), (int)y, listWide, (int)(foot - 10 * S - y)));
        float x = box.X + listWide + 44 * S, right = box.Right - 26 * S;
        p.Fill(new Rectangle((int)(x - 14 * S), (int)y, Math.Max(1, (int)S), (int)(foot - 10 * S - y)), UiTheme.PanelLine);
        DrawQuest(p, all[_at], new Rectangle((int)x, (int)y, (int)(right - x), (int)(foot - 10 * S - y)));
        var chosen = all[_at];
        var hints = new List<(string, string)> { ("Up/Down", "Choose") };
        if (chosen.State == QuestState.Active) hints.Add(("Confirm", chosen.IsTracked ? "Hide on the HUD" : "Show on the HUD"));
        else if (chosen.IsOpen) hints.Add(("Confirm", "Take it on"));
        if (chosen is { State: QuestState.Active, CanGiveUp: true }) hints.Add(("Right", _asks == chosen ? "Again: give it up" : "Give up"));
        hints.Add(("Back", "Close"));
        p.Hints(box.X + 24 * S, foot, hints.ToArray());
    }

    private void List(UiPainter p, IReadOnlyList<Quest> all, Rectangle area)
    {
        float S = p.S, line = p.LineHeight(UiTextSize.Normal), row = line + 12 * S, head = p.LineHeight(UiTextSize.Small) + 10 * S;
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
                _rows.Add((r, i));
                p.Fill(r, i == _at ? UiTheme.RowSel : UiTheme.Row);
                if (i == _at) p.Frame(r, UiTheme.Gold, Math.Max(1, (int)(2 * S)));
                float tx = r.X + 10 * S;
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

    /// <summary>One quest's side of the page: change it to show more or less.</summary>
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
                p.Text(p.Ellipsis(text + (g.Optional ? " (if you like)" : ""), area.Width - 40 * S, UiTextSize.Normal), x + 40 * S, y, g.IsDone ? UiTheme.Ok : UiTheme.Teal);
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
        if (q.State == QuestState.Active || q.IsOpen)
        {
            _button = q.IsOpen || q.State == QuestState.Active ? new Rectangle(area.X, area.Y, area.Width, (int)(44 * S)) : default;
        }
        if (rewards <= 0)
            return;
        y = area.Bottom - rewards;
        p.Text("Reward", x, y, UiTheme.Section, UiTextSize.Small);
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
