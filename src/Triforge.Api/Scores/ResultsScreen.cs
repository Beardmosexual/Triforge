using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Triforge.Modding;
using Triforge.Presentation.Ui;

namespace Triforge.Api;

/// <summary>A button of the results page (<see cref="ResultsScreen.Buttons"/>).</summary>
/// <param name="Text">What it says.</param>
/// <param name="Pressed">What it does, once the page is closed; null: it only closes it.</param>
public sealed record ResultsButton(string Text, Action Pressed = null);

/// <summary>
/// The results of a fight on a page over the game: line by line, then the points and the grade. It shows by itself with <see cref="Scoring.ResultsAfter"/>, or
/// open it for any <see cref="ScoreCard"/>:
/// <code>
/// var arena = ctx.AddScoring("arena");
/// arena.Finished = card =&gt;
/// {
///     var page = new ResultsScreen(card) { Title = "Floor 3 cleared" };
///     page.More.Add(("Rupees won", "120"));
///     page.Buttons.Add(new ResultsButton("Next floor", () =&gt; ctx.Log("on we go")));
///     Game.Ui.Screens.Open(page);
/// };
/// </code>
/// </summary>
public sealed class ResultsScreen : ModHdScreen
{
    private const double kFirst = 0.4, kEach = 0.35;
    private double _skipped;
    private int _at, _told;
    private ResultsButton _pressed;
    private readonly List<Rectangle> _areas = new();
    private static readonly ResultsButton s_continue = new(Language.Say("Continue"));

    /// <summary>A page for these results.</summary>
    public ResultsScreen(ScoreCard card) => Card = card ?? throw new ArgumentNullException(nameof(card));

    /// <summary>What it shows.</summary>
    public ScoreCard Card { get; }
    /// <summary>The title; null: the fight's name, or the scoring's.</summary>
    public string Title { get; set; }
    /// <summary>More lines under the points, with nothing to win: a name and what stands at its right.</summary>
    public IList<(string Name, string Shows)> More { get; } = new List<(string, string)>();
    /// <summary>The buttons, from the left; empty: "Continue". The Back key presses the last one.</summary>
    public IList<ResultsButton> Buttons { get; } = new List<ResultsButton>();
    /// <summary>What a new best is called.</summary>
    public string NewBest { get; set; } = Language.Say("New best!");
    /// <summary>What stands before the best there was; empty: it is not shown.</summary>
    public string BestLabel { get; set; } = Language.Say("Best so far");
    /// <summary>What the points together are called.</summary>
    public string TotalLabel { get; set; } = Language.Say("Total");
    /// <summary>The color of the title and the points.</summary>
    public Color Color { get; set; } = UiTheme.Gold;
    /// <summary>The color of the grade, by its name; null: gold for the best, then green, and red for the last.</summary>
    public Func<string, Color> GradeColor { get; set; }

    /// <summary>The game shows behind it, darker.</summary>
    public override bool ShowsGame => true;
    /// <summary>The music goes on.</summary>
    public override bool KeepsSound => true;

    private IList<ResultsButton> Shown => Buttons.Count > 0 ? Buttons : new[] { s_continue };
    private double Now => Age + _skipped;
    private double TotalAt => kFirst + (Card.Lines.Count + More.Count) * kEach;
    private bool Done => Now >= TotalAt + 0.9;

    /// <summary>Its keys.</summary>
    public override void Update(UiInput input)
    {
        int told = (int)Math.Clamp((Now - kFirst) / kEach + 1, 0, Card.Lines.Count + More.Count) + (Now >= TotalAt + 0.4 ? 1 : 0);
        if (told > _told)
            GameSound.Instance.PlayEffect(told > Card.Lines.Count + More.Count ? SoundEffect.RupeePickup : SoundEffect.MenuCursor);
        _told = told;
        int click = input.Click ? _areas.FindIndex(a => a.Contains(input.Mouse)) : -1;
        if (!Done)
        {
            if (input.Confirm || input.Back || input.Click)
                _skipped += TotalAt + 0.9 - Now;
            return;
        }
        var buttons = Shown;
        _at = Math.Clamp(_at, 0, buttons.Count - 1);
        if (input.Left) _at = (_at + buttons.Count - 1) % buttons.Count;
        if (input.Right) _at = (_at + 1) % buttons.Count;
        if (input.MouseMoved && _areas.FindIndex(a => a.Contains(input.Mouse)) is >= 0 and var over) _at = Math.Min(over, buttons.Count - 1);
        if (click >= 0) _at = Math.Min(click, buttons.Count - 1);
        if (input.Back) _at = buttons.Count - 1;
        if (input.Confirm || input.Back || click >= 0)
        {
            _pressed = buttons[_at];
            Close();
        }
    }

    /// <summary>What was pressed is done.</summary>
    public override void OnClose()
    {
        try { _pressed?.Pressed?.Invoke(); }
        catch (Exception ex) { ModLog.Error(Card.Scoring.Mod, $"api: results of {Card.Scoring}, {_pressed.Text}", ex); }
    }

    /// <summary>The page.</summary>
    public override void Draw(UiPainter p)
    {
        float S = p.S, line = p.LineHeight(UiTextSize.Normal), title = p.LineHeight(UiTextSize.Title), foot = 56 * S;
        int lines = Card.Lines.Count + More.Count;
        float row = line + 12 * S, need = 22 * S + title + 16 * S + lines * row + 14 * S + title + line + 12 * S + foot;
        float room = p.Height - 32 * S;
        if (need > room)   // many lines: closer together
            row = Math.Max(line, row - (need - room) / lines);
        int w = (int)Math.Min(p.Width - 48 * S, 820 * S), h = (int)Math.Min(room, need - lines * (line + 12 * S - row));
        var box = new Rectangle((p.Width - w) / 2, (p.Height - h) / 2, w, h);
        p.Fill(box, UiTheme.Panel * 0.94f);
        p.Frame(box, UiTheme.GoldDark, Math.Max(1, (int)(2 * S)));
        float x = box.X + 30 * S, right = box.Right - 30 * S, y = box.Y + 22 * S;
        p.TextCentered(Title ?? Card.Title ?? Card.Scoring.Name, box.Center.X, y, Color, UiTextSize.Title);
        y += title + 16 * S;

        float gradeWide = 190 * S, end = right - gradeWide - 20 * S, top = y;
        for (int i = 0; i < lines; i++, y += row)
        {
            float t = (float)Math.Clamp((Now - kFirst - i * kEach) / 0.25, 0, 1);
            if (t <= 0)
                continue;
            if (i >= Card.Lines.Count)
            {
                var (name, shows) = More[i - Card.Lines.Count];
                p.Text(name, x, y, UiTheme.Dim * t);
                p.TextRight(shows, end, y, UiTheme.Text * t);
                continue;
            }
            var l = Card.Lines[i];
            p.Text(l.Name, x, y, UiTheme.Text * t);
            p.TextRight(((int)(l.Points * t)).ToString(), end, y, Color * t);
            if (l.Shows != null)
                p.TextRight(l.Shows, end - 90 * S, y, UiTheme.Dim * t);
            var bar = new Rectangle((int)x, (int)(y + line + 1 * S), (int)(end - x), Math.Max(2, (int)(3 * S)));
            p.Fill(bar, UiTheme.BarBack);
            if (l.Most > 0)
                p.Fill(new Rectangle(bar.X, bar.Y, (int)(bar.Width * t * l.Points / l.Most), bar.Height), UiTheme.Bar);
        }
        y += 4 * S;
        float whole = (float)Math.Clamp((Now - TotalAt) / 0.4, 0, 1);
        if (whole > 0)
        {
            p.Fill(new Rectangle((int)x, (int)y, (int)(end - x), Math.Max(1, (int)S)), UiTheme.PanelLine);
            y += 6 * S;
            p.Text(TotalLabel, x, y, UiTheme.Text, UiTextSize.Large);
            p.TextRight($"{(int)(Card.Points * whole)} / {Card.Most}", end, y, Color, UiTextSize.Large);
            y += p.LineHeight(UiTextSize.Large) + 2 * S;
            if (whole >= 1 && Card.IsBest)
                p.Text(NewBest, x, y, UiTheme.Ok);
            if (whole >= 1 && Card.BestBefore is { } had && !string.IsNullOrEmpty(BestLabel))
                p.TextRight($"{BestLabel}: {had.Points} ({had.Grade})", end, y, UiTheme.Dim, UiTextSize.Small);
        }
        Grade(p, new Rectangle((int)(right - gradeWide), (int)top, (int)gradeWide, (int)gradeWide), (float)Math.Clamp((Now - TotalAt - 0.4) / 0.25, 0, 1));
        DrawButtons(p, box, S);
    }

    // It comes down large and stays.
    private void Grade(UiPainter p, Rectangle r, float t)
    {
        p.Fill(r, UiTheme.Value);
        p.Frame(r, UiTheme.PanelLine, Math.Max(1, (int)(2 * p.S)));
        if (t <= 0 || Card.Grade.Length == 0)
            return;
        var size = p.Measure(Card.Grade, UiTextSize.Title);
        float zoom = Math.Min(r.Width * 0.8f / size.X, r.Height * 0.8f / size.Y) * (1.8f - 0.8f * t);
        p.TextCentered(Card.Grade, r.Center.X, r.Center.Y - size.Y * zoom / 2, ColorOf(Card.Grade) * t, UiTextSize.Title, zoom);
    }

    private Color ColorOf(string grade)
    {
        if (GradeColor != null)
            return GradeColor(grade);
        var all = Card.Scoring.Grades.OrderByDescending(g => g.From).Select(g => g.Name).ToList();
        int i = all.IndexOf(grade);
        return i <= 0 ? UiTheme.Gold : i == all.Count - 1 ? UiTheme.Bad : UiTheme.Ok;
    }

    private void DrawButtons(UiPainter p, Rectangle box, float S)
    {
        _areas.Clear();
        if (!Done)
            return;
        var buttons = Shown;
        float h = 38 * S, gap = 14 * S;
        var wide = buttons.Select(b => p.Measure(b.Text, UiTextSize.Normal).X + 44 * S).ToList();
        float x = box.Center.X - (wide.Sum() + gap * (buttons.Count - 1)) / 2, y = box.Bottom - h - 14 * S;
        for (int i = 0; i < buttons.Count; i++)
        {
            var r = new Rectangle((int)x, (int)y, (int)wide[i], (int)h);
            _areas.Add(r);
            p.Fill(r, i == _at ? UiTheme.RowSel : UiTheme.Row);
            if (i == _at)
                p.Frame(r, Color, Math.Max(1, (int)(2 * S)));
            p.TextCentered(buttons[i].Text, r.Center.X, r.Y + (h - p.LineHeight(UiTextSize.Normal)) / 2, UiTheme.Text);
            x += wide[i] + gap;
        }
    }
}
