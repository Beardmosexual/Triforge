using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Triforge.Modding;
using Triforge.Presentation.Ui;

namespace Triforge.Api;

/// <summary>Draws the cards, the row on the HUD and the item menu's page. It looks at the perks and never changes them.</summary>
internal static class PerkDrawing
{
    private static readonly HashSet<(object, string)> s_told = new();

    private static void Safe(Mod mod, object of, string what, Action draw)
    {
        try { draw(); }
        catch (Exception ex)
        {
            if (s_told.Add((of, what)))
                ModLog.Error(mod, $"api: perks {of} {what} (told once)", ex);
        }
    }

    private static Rectangle R(double x, double y, double w, double h) => new((int)Math.Round(x), (int)Math.Round(y), (int)Math.Round(w), (int)Math.Round(h));

    // ---- the cards

    public static void Cards(UiPainter p)
    {
        if (FightDrawing.Hidden || PerkRegistry.Instance.Choosing is not { Now: { } c } set)
            return;
        var look = set.Look;
        float u = p.GameScale;
        var view = p.GameView;
        int n = c.Cards.Count;
        // (many cards, or a narrow picture: smaller, all of them on it)
        double fit = Math.Min(1, (view.Width / u - 12) / (n * look.Width + (n - 1) * look.Gap)), k = u * Math.Min(fit, (view.Height / u - 30) / look.Height);
        double wide = (n * look.Width + (n - 1) * look.Gap) * k, left = view.Center.X - wide / 2, top = view.Center.Y - look.Height * k / 2 - 6 * u;
        float shown = Math.Min(1, c.Age / 12f) * (c.Taken > kTakenFor - 10 ? Math.Max(0, (kTakenFor - c.Taken) / 10f) : 1);
        if (look.DrawBehind != null)
            Safe(set.Mod, set, "DrawBehind", () => look.DrawBehind(p, c.Age));
        else
        {
            p.Fill(new Rectangle(0, 0, p.Width, p.Height), look.Behind * shown);
            if (look.Title is { Length: > 0 } title)
                FightDrawing.Written(p, title, view.Center.X, (float)(top + (look.Height + 7) * k), 11 * u, look.Color * shown, 0.5f);
        }
        for (int i = 0; i < n; i++)
        {
            bool at = i == c.At;
            if (c.Taken > 16 && !at)
                continue;
            double rise = 1 - Math.Clamp((c.Age - 4 - i * 6) / 16.0, 0, 1);
            rise *= rise * rise;
            double x = left + i * (look.Width + look.Gap) * k, y = top + (view.Bottom - top) * rise - (at && rise == 0 ? 4 * k : 0);
            if (c.Taken > 16)   // the one taken goes to the middle
                x += (view.Center.X - look.Width * k / 2 - x) * Math.Min(1, (c.Taken - 16) / 14.0);
            var area = R(x, y, look.Width * k, look.Height * k);
            if (rise >= 1 || area.Width < 1)
                continue;
            var perk = c.Cards[i];
            var stage = R(x + 8 * k, y + 20 * k, (look.Width - 16) * k, (look.Height * 0.4) * k);
            var card = new PerkCard(perk, set.Count(perk) + 1, area, stage, (float)k, at, c.Age, at ? c.Taken : -1);
            float was = p.Alpha;
            if (c.Taken > kTakenFor - 10)
                p.Alpha *= shown;
            if (look.DrawCard != null)
                Safe(set.Mod, set, "DrawCard", () => look.DrawCard(p, card));
            else
                Ready(p, look, card);
            p.Alpha = was;
        }
    }

    public const int kTakenFor = 64;

    private static void Ready(UiPainter p, PerkLook look, PerkCard c)
    {
        float k = c.Unit;
        int line = Math.Max(1, (int)Math.Round(k));
        bool flash = c.Taken is >= 0 and < 16 && c.Taken / 4 % 2 == 0;
        var area = c.Area;
        p.Fill(new Rectangle(area.X - line, area.Y - line, area.Width + 2 * line, area.Height + 2 * line), Color.Black);
        p.Fill(area, flash ? Color.Lerp(look.Card, Color.White, 0.5f) : look.Card);
        p.Fill(new Rectangle(area.X, area.Y, area.Width, (int)(17 * k)), Color.Lerp(look.Card, Color.Black, 0.35f));
        p.Frame(area, c.IsAt ? look.Color : Color.Lerp(look.Color, look.Card, 0.6f), c.IsAt ? 2 * line : line);
        p.Fill(c.Stage, Color.Lerp(look.Card, Color.Black, 0.55f));
        if (c.Perk.DrawStage != null)
            Safe(c.Perk.Mod, c.Perk, "DrawStage", () => c.Perk.DrawStage(p, c));
        else
        {
            float hop = c.IsAt ? 2 * k * (float)Math.Abs(Math.Sin(c.Age / 14.0)) : 0;
            Icon(p, c.Perk.Icon ?? FightIcons.Star, new Rectangle(c.Stage.X, c.Stage.Y - (int)hop, c.Stage.Width, c.Stage.Height), 0.8f);
        }
        Fitted(p, c.Perk.Name, area.Center.X, area.Y + 4 * k, 9 * k, area.Width - 8 * k, look.Color);
        float y = c.Stage.Bottom + 5 * k, high = 8 * k;
        // (longer than the card: smaller letters)
        var lines = Lines(p, c.Perk.TextFor(c.Count), high, area.Width - 10 * k);
        while (lines.Count * (high + 1.5f * k) > area.Bottom - 12 * k - y && high > 4 * k)
        {
            high -= 0.5f * k;
            lines = Lines(p, c.Perk.TextFor(c.Count), high, area.Width - 10 * k);
        }
        foreach (string text in lines)
        {
            FightDrawing.Written(p, text, area.Center.X, y, high, Color.White, 0.5f);
            y += high + 1.5f * k;
        }
        Steps(p, c, area.Center.X, area.Bottom - 7 * k, k, look.Color);
    }

    // A pip for each time he can take it: filled those he has, the next one bright.
    private static void Steps(UiPainter p, PerkCard c, float cx, float y, float k, Color color)
    {
        int n = Math.Max(c.Perk.Most, c.Count);
        if (n is < 2 or > 12)
            return;
        float side = 4 * k, gap = 2 * k, x = cx - (n * side + (n - 1) * gap) / 2;
        for (int i = 1; i <= n; i++, x += side + gap)
            p.Fill(R(x, y, side, side), i < c.Count ? Color.Lerp(color, Color.Black, 0.35f) : i == c.Count ? Color.Lerp(color, Color.White, 0.5f) : Color.Black * 0.6f);
    }

    private static void Fitted(UiPainter p, string text, float cx, float y, float high, float width, Color color)
    {
        float wide = FightDrawing.TextWide(p, text, high);
        float to = wide > width ? high * width / wide : high;
        FightDrawing.Written(p, text, cx, y + (high - to) / 2, to, color, 0.5f);
    }

    private static List<string> Lines(UiPainter p, string text, float high, float width)
    {
        var lines = new List<string>();
        foreach (string part in text.Split('\n'))
        {
            string line = "";
            foreach (string word in part.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string longer = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && FightDrawing.TextWide(p, longer, high) > width)
                {
                    lines.Add(line);
                    longer = word;
                }
                line = longer;
            }
            lines.Add(line);
        }
        return lines;
    }

    // As big as whole pixels let it be, in the middle.
    private static void Icon(UiPainter p, ModImage image, Rectangle r, float much)
    {
        float fit = Math.Min(r.Width * much / image.FrameWidth, r.Height * much / image.FrameHeight), k = fit >= 1 ? (int)fit : fit;
        p.Image(image, image.FrameCount > 1 ? (int)(ModHooks.Frame / 8 % image.FrameCount) : 0, R(r.Center.X - image.FrameWidth * k / 2, r.Center.Y - image.FrameHeight * k / 2, image.FrameWidth * k, image.FrameHeight * k));
    }

    // ---- on the HUD

    public static void Row(UiPainter p, PerkSet set)
    {
        if (FightDrawing.Hidden || !set.IsRunning || set.Mine.Count == 0)
            return;
        Safe(set.Mod, set, "OnHud", () =>
        {
            float u = p.GameScale * HudDrawings.Instance.Size, side = 12 * u, gap = 2 * u;
            var view = p.GameView;
            float x = view.X + 8 * u, y = view.Bottom - 8 * u - side;
            foreach (var held in set.Mine.Where(h => set.OnHud?.Invoke(h) ?? true))
            {
                if (x + side > view.Right - 8 * u)
                    (x, y) = (view.X + 8 * u, y - side - gap);
                var r = R(x, y, side, side);
                Icon(p, held.Perk.Icon ?? FightIcons.Star, r, 1);
                if (held.Count > 1)
                    FightDrawing.Written(p, held.Count.ToString(), r.Right, r.Bottom - 6 * u, 7 * u, Color.White, 0.5f);
                x += side + gap;
            }
        });
    }
}

/// <summary>What Link has of a set, as a page of the item menu.</summary>
internal sealed class PerkPage : InventoryPage
{
    private readonly PerkSet _set;
    private int _top;
    private int _rows = 1;

    public PerkPage(PerkSet set) => _set = set;

    public bool Shown { get; set; } = true;
    public override string Title => _set.Name;
    public override bool IsShown => Shown && _set.IsRunning && _set.Mine.Count > 0;

    public override void Update(Buttons pressed, Buttons held)
    {
        if ((pressed & Buttons.Down) != 0) _top++;
        if ((pressed & Buttons.Up) != 0) _top--;
        _top = Math.Clamp(_top, 0, Math.Max(0, _set.Mine.Count - _rows));
    }

    public override void Draw(UiPainter p, Rectangle area)
    {
        float S = p.S, name = p.LineHeight(UiTextSize.Normal), row = name * 2.1f, x = area.X + 14 * S, y = area.Y + 8 * S;
        _rows = Math.Max(1, (int)((area.Bottom - y) / row));
        _top = Math.Clamp(_top, 0, Math.Max(0, _set.Mine.Count - _rows));
        foreach (var held in _set.Mine.Skip(_top).Take(_rows))
        {
            int side = (int)(row * 0.8f);
            var icon = held.Perk.Icon ?? FightIcons.Star;
            float k = Math.Min((float)side / icon.FrameWidth, (float)side / icon.FrameHeight);
            p.Image(icon, 0, new Rectangle((int)x, (int)y, (int)(icon.FrameWidth * k), (int)(icon.FrameHeight * k)));
            float tx = x + side + 10 * S, right = area.Right - 14 * S;
            p.Text(held.Count > 1 ? $"{held.Perk.Name} x{held.Count}" : held.Perk.Name, tx, y, UiTheme.Gold);
            p.Text(p.Ellipsis(held.Perk.TextFor(held.Count).Replace('\n', ' '), right - tx, UiTextSize.Small), tx, y + name, UiTheme.Text, UiTextSize.Small);
            y += row;
        }
        if (_set.Mine.Count > _rows)
            p.TextRight($"{_top + 1}-{Math.Min(_set.Mine.Count, _top + _rows)} / {_set.Mine.Count}", area.Right - 14 * S, area.Y + 8 * S, UiTheme.Dim, UiTextSize.Small);
    }
}
