using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Triforge.Modding;
using Triforge.Presentation.Ui;
using Triforge.ZeldaGame;

namespace Triforge.Api;

/// <summary>
/// Draws the health bars, the damage numbers and the wave counters. It looks at the game and never changes it: what it remembers from frame to
/// frame (what was just lost, who was attacked last) is only for the eye, and is in no saved state.
/// </summary>
internal static class FightDrawing
{
    private sealed class Seen { public double Shown = 1; public int Hold; public long AttackedAt = long.MinValue / 2; }
    private sealed class Number { public Actor On; public float X, Y; public string Text; public Color Color; public int Age, Time; public float Size, Side; }
    private sealed class Pack { public readonly HashSet<Sprite> All = new(); public int Most; }
    private readonly record struct Row(Sprite Sprite, double Share, double Before);

    private static readonly List<HealthBars> s_bars = new();
    private static readonly List<DamageNumbers> s_numbers = new();
    private static readonly List<WaveCounter> s_counters = new();
    private static readonly Dictionary<Sprite, Seen> s_seen = new();
    private static readonly Dictionary<(HealthBars, CreatureType), Pack> s_packs = new();
    private static readonly List<Number> s_flying = new();
    private static readonly HashSet<object> s_failed = new();
    private static Sprite s_attacked;
    private static long s_frame;
    private static bool s_installed;

    public static void Add(HealthBars b) { Install(); s_bars.Add(b); }
    public static void Add(DamageNumbers n) { Install(); s_numbers.Add(n); }
    public static void Add(WaveCounter c) { Install(); s_counters.Add(c); }
    public static void Remove(HealthBars b) => s_bars.Remove(b);
    public static void Remove(DamageNumbers n) => s_numbers.Remove(n);
    public static void Remove(WaveCounter c) => s_counters.Remove(c);

    private static void Install()
    {
        if (s_installed)
            return;
        s_installed = true;
        HudDrawings.Instance.AddUnder(Under);
        HudDrawings.Instance.AddFixed(Announced);
        EventHub.Instance.Sprites.Damaged.Subscribe(e => Hurt(e.Sprite, e.Amount));
        EventHub.Instance.Player.Damaged.Subscribe(e => OnLink(e.Amount, true));
        EventHub.Instance.Player.Healed.Subscribe(e => OnLink(e.Amount, false));
        EventHub.Instance.Frame.Ended.Subscribe(_ => Frame());
    }

    // ---- who

    public static bool IsThere(Sprite s) => s.Exists && s.IsAlive && s.Health > 0 && !s.IsShot && !s.IsScout;

    private static bool IsFoe(Sprite s) => s.Kind is ActorKind.Enemy or ActorKind.Boss;

    public static bool Shows(BarsFor show, Func<Sprite, bool> which, Sprite s, int attackedFor) => show switch
    {
        BarsFor.All => IsFoe(s),
        BarsFor.Bosses => s.Kind == ActorKind.Boss,
        BarsFor.Attacked => IsFoe(s) && ReferenceEquals(s, s_attacked) && s_frame - Of(s).AttackedAt <= attackedFor,
        BarsFor.Custom => which != null,
        _ => false,
    } && (which == null || which(s));

    private static Seen Of(Sprite s) => s_seen.TryGetValue(s, out var seen) ? seen : s_seen[s] = new Seen { Shown = ShareOf(s) };

    private static double ShareOf(Sprite s) => s.MaxHealth <= 0 ? 0 : Math.Clamp((double)s.Health / s.MaxHealth, 0, 1);

    /// <summary>A weapon of Link's reached that sprite.</summary>
    public static void Attacked(int k)
    {
        if (!s_installed || ActorTable.At(k) is not { } s || !IsFoe(s))
            return;
        s_attacked = s;
        Of(s).AttackedAt = s_frame;
    }

    // ---- each frame of the game

    private static void Frame()
    {
        s_frame++;
        foreach (var (s, seen) in s_seen.ToArray())
        {
            if (!s.Exists)
            {
                s_seen.Remove(s);
                continue;
            }
            double share = ShareOf(s);
            if (share >= seen.Shown)
                (seen.Shown, seen.Hold) = (share, 18);
            else if (seen.Hold > 0)
                seen.Hold--;
            else
                seen.Shown = Math.Max(share, seen.Shown - 0.03);
            if (share >= seen.Shown)
                seen.Hold = 18;
        }
        for (int i = s_flying.Count - 1; i >= 0; i--)
            if (++s_flying[i].Age >= s_flying[i].Time)
                s_flying.RemoveAt(i);
        foreach (var b in s_bars)
            if (b.Together)
                Safe(b, () => Packs(b));
    }

    // The bodies of a kind seen since the fight began: those beaten since still count in the whole.
    private static void Packs(HealthBars b)
    {
        foreach (var s in Game.Actors.Sprites)
            if (b.Has(s))
            {
                var key = (b, s.CreatureType);
                if (!s_packs.TryGetValue(key, out var pack))
                    s_packs[key] = pack = new Pack();
                pack.All.Add(s);
            }
        foreach (var (key, pack) in s_packs.ToArray())
            if (key.Item1 == b)
            {
                if (!pack.All.Any(IsThere))
                    s_packs.Remove(key);
                else
                    pack.Most = Math.Max(pack.Most, pack.All.Where(IsThere).Sum(s => s.MaxHealth));
            }
    }

    // ---- numbers

    private static void Hurt(Sprite s, int amount)
    {
        if (amount <= 0)
            return;
        foreach (var n in s_numbers)
            Safe(n, () =>
            {
                if (!Shows(n.Show, n.Which, s, 2))
                    return;
                string text = n.Text != null ? n.Text(s, amount) : amount.ToString();
                Fly(s, text, n.Color?.Invoke(s, amount) ?? Color.White, n);
            });
    }

    private static void OnLink(int amount, bool lost)
    {
        foreach (var n in s_numbers)
            if (lost ? n.OnLink : n.Healing)
                Fly(Game.Link, $"{(lost ? "-" : "+")}{amount / 8.0:0.##}", lost ? n.LinkColor : n.HealingColor, n);
    }

    private static void Fly(Actor on, string text, Color color, DamageNumbers n)
    {
        if (string.IsNullOrEmpty(text) || n.Time <= 0)
            return;
        if (s_flying.Count >= 64)
            s_flying.RemoveAt(0);
        // (one after the other: beside each other, not on top)
        int beside = s_flying.Count(f => ReferenceEquals(f.On, on) && f.Age < f.Time * 0.8);
        s_flying.Add(new Number { On = on, X = on.X + 8, Y = TopOf(on, on.Y - on.Z) - OverBar(on), Text = text, Color = color, Time = n.Time, Size = (float)n.Size, Side = beside % 3 switch { 0 => 0, 1 => 11, _ => -11 } });
    }

    // Over a bar at its head, and over the name on it.
    private static int OverBar(Actor on) => on is Sprite s && s_bars.Where(b => b.Place == BarsPlace.OverEnemy && b.Has(s)).ToList() is { Count: > 0 } bars
        ? bars.Any(b => b.Parts.Any(q => q.Side == BarSide.Above)) ? 16 : 6 : 0;

    // How high its picture reaches, about: over its head.
    private static float TopOf(Actor a, float y)
    {
        double scale = a.ActiveScale;
        float top = y + 16 - (float)(26 * scale);
        if (a is Sprite s && s.HitBox is { Height: > 0 } box)
            top = Math.Min(top, box.Y - s.Y + y);
        return top;
    }

    // ---- over the world, in its picture

    private static void Under(UiPainter p)
    {
        if (Hidden)
            return;
        foreach (var b in s_bars.ToArray())
            if (b.Place == BarsPlace.OverEnemy && b.Show != BarsFor.None)
                Safe(b, () =>
                {
                    float u = p.GameScale * (float)b.Size;
                    int w = Px((b.Width ?? 24) * u), h = Px((b.Height ?? 2) * u);
                    foreach (var s in Game.Actors.Sprites.OrderBy(s => s.Y).ToArray())
                    {
                        if (!b.Has(s) || !Game.World.IsOnScreen(s.X - 16, s.Y - 32, 48, 64))
                            continue;
                        var (x, y) = s.ShownAt;
                        var at = Game.World.PointOn(p, x + 8, TopOf(s, y) - b.Lift);
                        int wide = Math.Max(w, Px(Math.Min((b.Width ?? 24) * s.ActiveScale, 64) * u));
                        float below = b.Parts.Any(q => q.Side == BarSide.Below && q.MarksOf(s).Any()) ? 9 * u : 0;
                        Bar(p, b, new Row(s, ShareOf(s), Of(s).Shown), new Rectangle(Px(at.X) - wide / 2, Px(at.Y - 3 * u - h - below), wide, h), u);
                    }
                });
        float unit = p.GameScale;
        foreach (var f in s_flying)
        {
            float t = f.Age / (float)f.Time, up = 16 * (1 - (1 - t) * (1 - t));
            var at = Game.World.PointOn(p, f.X, f.Y);
            float pop = f.Age < 5 ? 1.6f - 0.12f * f.Age : 1;
            Written(p, f.Text, at.X + f.Side * unit, at.Y - (up + 10) * unit, 10 * unit * f.Size * pop, f.Color * Math.Min(1, (1 - t) * 4), 0.5f);
        }
    }

    private static int Px(double v) => (int)Math.Round(v);

    // ---- one bar and what is round it; returns nothing drawn past `box` but its parts

    private static void Bar(UiPainter p, HealthBars b, Row row, Rectangle box, float u)
    {
        var s = row.Sprite;
        int edge = Math.Max(1, Px(u * 0.75));
        if (b.Draw != null)
            b.Draw(p, new BarView(s, box, row.Share, row.Before, u));
        else
        {
            p.Fill(Grown(box, edge), b.Edge);
            p.Fill(box, b.Empty);
            int now = row.Share <= 0 ? 0 : Math.Max(1, Px(box.Width * row.Share)), before = Px(box.Width * Math.Max(row.Share, row.Before));
            if (before > now)
                p.Fill(new Rectangle(box.X + now, box.Y, before - now, box.Height), b.Lost);
            var color = b.ColorOf(s, row.Share);
            p.Fill(new Rectangle(box.X, box.Y, now, box.Height), color);
            if (box.Height >= 3)   // a line of light along its top
                p.Fill(new Rectangle(box.X, box.Y, now, Math.Max(1, box.Height / 3)), Color.Lerp(color, Color.White, 0.4f));
        }
        float icon = 9 * u, gap = 1.5f * u;
        Marks(p, b, s, BarSide.Above, (marks, wide) => Line(p, marks, box.Center.X - wide / 2, box.Y - edge - gap - icon, icon, u));
        Marks(p, b, s, BarSide.Below, (marks, wide) => Line(p, marks, box.Center.X - wide / 2, box.Bottom + edge + gap, icon, u));
        Marks(p, b, s, BarSide.Before, (marks, wide) => Line(p, marks, box.X - edge - gap - wide, box.Center.Y - icon / 2, icon, u));
        Marks(p, b, s, BarSide.After, (marks, _) => Line(p, marks, box.Right + edge + gap, box.Center.Y - icon / 2, icon, u));

        void Marks(UiPainter p, HealthBars b, Sprite s, BarSide side, Action<List<BarMark>, float> draw)
        {
            var marks = MarksOf(b, s, side);
            if (marks.Count > 0)
                draw(marks, WideOf(p, marks, icon, u));
        }
    }

    private static List<BarMark> MarksOf(HealthBars b, Sprite s, BarSide side) => b.Parts.Where(q => q.Side == side).SelectMany(q => q.MarksOf(s)).ToList();

    private static Rectangle Grown(Rectangle r, int by) => new(r.X - by, r.Y - by, r.Width + 2 * by, r.Height + 2 * by);

    private static float ImageWide(ModImage image, float icon) => icon * image.FrameWidth / image.FrameHeight;

    private static float WideOf(UiPainter p, List<BarMark> marks, float icon, float u)
    {
        float w = 0;
        foreach (var m in marks)
        {
            if (m.Image != null) w += ImageWide(m.Image, icon) + u;
            if (!string.IsNullOrEmpty(m.Text)) w += TextWide(p, m.Text, icon) + 2 * u;
        }
        return Math.Max(0, w - u);
    }

    private static void Line(UiPainter p, List<BarMark> marks, float x, float y, float icon, float u)
    {
        foreach (var m in marks)
        {
            if (m.Image != null)
            {
                float w = ImageWide(m.Image, icon);
                var at = new Rectangle(Px(x), Px(y), Px(w), Px(icon));
                p.Image(m.Image, m.Frame, at);
                if (m.Count > 1)
                    Written(p, m.Count.ToString(), at.Right, at.Bottom - icon * 0.6f, icon * 0.75f, Color.White, 0.5f);
                if (m.Left is { } left)
                {
                    int h = Math.Max(1, Px(u));
                    p.Fill(new Rectangle(at.X, at.Bottom + h / 2, at.Width, h), Color.Black * 0.7f);
                    p.Fill(new Rectangle(at.X, at.Bottom + h / 2, Px(at.Width * left), h), m.IsGood ? new Color(0x60, 0xe0, 0x60) : new Color(0xf0, 0x60, 0x50));
                }
                x += w + u;
            }
            if (!string.IsNullOrEmpty(m.Text))
            {
                Written(p, m.Text, x, y, icon, m.Color ?? Color.White, 0);
                x += TextWide(p, m.Text, icon) + 2 * u;
            }
        }
    }

    private static float Zoom(UiPainter p, float high) => high / p.LineHeight(UiTextSize.Normal) * 1.15f;
    internal static float TextWide(UiPainter p, string text, float high) => p.Measure(text, UiTextSize.Normal).X * Zoom(p, high);
    // It on as many lines as it needs in that width, so many at most.
    internal static List<string> Wrapped(UiPainter p, string text, float high, float wide, int most) =>
        string.IsNullOrEmpty(text) ? new() : most > 1 ? p.Wrap(text, wide / Zoom(p, high), UiTextSize.Normal, most) : new() { p.Ellipsis(text, wide / Zoom(p, high), UiTextSize.Normal) };

    // A text that many pixels high with a dark edge, readable on anything; from: 0 its left at x, 0.5 its middle.
    internal static void Written(UiPainter p, string text, float x, float y, float high, Color color, float from)
    {
        float zoom = Zoom(p, high), d = Math.Max(1, high / 11);
        x -= TextWide(p, text, high) * from;
        y -= high * 0.08f;
        var dark = Color.Black * (color.A / 255f);
        foreach (var (dx, dy) in stackalloc (int, int)[] { (-1, 0), (1, 0), (0, -1), (0, 1), (1, 1) })
            p.Text(text, x + dx * d, y + dy * d, dark, UiTextSize.Normal, zoom);
        p.Text(text, x, y, color, UiTextSize.Normal, zoom);
    }

    // ---- in a list on the HUD

    public static void List(UiPainter p, HealthBars b)
    {
        if (b.Place == BarsPlace.OverEnemy || b.Show == BarsFor.None || Hidden)
            return;
        Safe(b, () =>
        {
            var rows = Rows(b).Take(Math.Max(0, b.Most)).ToList();
            if (rows.Count == 0)
                return;
            float u = p.GameScale * HudDrawings.Instance.Size * (float)b.Size;
            bool side = b.Place is BarsPlace.Left or BarsPlace.Right;
            int w = Px((b.Width ?? (side ? 64 : 128)) * u), h = Px((b.Height ?? 4) * u);
            var view = p.GameView;
            float icon = 9 * u, gap = 1.5f * u;
            // each row's height over and under its bar
            var sizes = rows.Select(r => (
                Above: Math.Max(MarksOf(b, r.Sprite, BarSide.Above).Count > 0 ? icon + gap : 0, MarksOf(b, r.Sprite, BarSide.Before).Count + MarksOf(b, r.Sprite, BarSide.After).Count > 0 ? (icon - h) / 2 : 0),
                Below: MarksOf(b, r.Sprite, BarSide.Below).Count > 0 ? icon + gap + 2 * u : 0,
                Before: WideOf(p, MarksOf(b, r.Sprite, BarSide.Before), icon, u) + gap * 2,
                After: WideOf(p, MarksOf(b, r.Sprite, BarSide.After), icon, u) + gap * 2)).ToList();
            float all = sizes.Sum(z => z.Above + h + z.Below + 5 * u) - 5 * u;
            float y = b.Place switch
            {
                BarsPlace.Top => view.Y + HudDrawings.Instance.Under(52) * p.GameScale,
                BarsPlace.Bottom => view.Bottom - 10 * u - all,
                _ => view.Y + HudDrawings.Instance.Under(66) * p.GameScale,
            };
            // (a name can be wider than the bar under it)
            float past = rows.Max(r => Math.Max(WideOf(p, MarksOf(b, r.Sprite, BarSide.Above), icon, u), WideOf(p, MarksOf(b, r.Sprite, BarSide.Below), icon, u)) - w) / 2;
            float before = Math.Max(past, sizes.Max(z => z.Before)), after = Math.Max(past, sizes.Max(z => z.After));
            float x = b.Place switch
            {
                BarsPlace.Left => view.X + 8 * u + before,
                BarsPlace.Right => view.Right - 8 * u - after - w,
                _ => view.Center.X - w / 2f,
            };
            for (int i = 0; i < rows.Count; i++)
            {
                y += sizes[i].Above;
                Bar(p, b, rows[i], new Rectangle(Px(x), Px(y), w, h), u);
                y += h + sizes[i].Below + 5 * u;
            }
        });
    }

    // (not over the maps and the item menu, nor before the game has begun)
    internal static bool Hidden => !(Ram.main_module_index is 0x07 or 0x09 or 0x0b || Ram.main_module_index == 0x0e && Ram.submodule_index == 2);

    private static IEnumerable<Row> Rows(HealthBars b)
    {
        var there = Game.Actors.Sprites.Where(b.Has).OrderBy(s => s.Slot).ToList();
        if (!b.Together)
            return there.Select(s => new Row(s, ShareOf(s), Of(s).Shown));
        return there.GroupBy(s => s.CreatureType).Select(g =>
        {
            int most = Math.Max(s_packs.TryGetValue((b, g.Key), out var pack) ? pack.Most : 0, g.Sum(s => s.MaxHealth));
            return most == 0 ? new Row(g.First(), 0, 0) : new Row(g.First(), g.Sum(s => s.Health) / (double)most, g.Sum(s => Of(s).Shown * s.MaxHealth) / most);
        });
    }

    // ---- waves

    private static WaveRun RunOf(WaveCounter c) => c.Shown ? c.Waves != null ? c.Waves.Running : Game.Waves.Running.FirstOrDefault() : null;

    public static void Counter(UiPainter p, WaveCounter c)
    {
        if (Hidden || RunOf(c) is not { IsRunning: true } run)
            return;
        Safe(c, () =>
        {
            float u = p.GameScale * HudDrawings.Instance.Size * (float)c.Size, y = p.GameView.Y + HudDrawings.Instance.Under(24) * p.GameScale;
            float x = p.GameView.Center.X;
            if (c.TitleOf(run) is { Length: > 0 } title)
                Written(p, title, x, y, 12 * u, c.Color, 0.5f);
            if (c.LineOf(run) is { Length: > 0 } line)
                Written(p, line, x, y + 13 * u, 9 * u, Color.White, 0.5f);
        });
    }

    private const int kAnnounced = 100;

    private static void Announced(UiPainter p)
    {
        if (Hidden)
            return;
        foreach (var c in s_counters)
            if (c.Announces && RunOf(c) is { State: WaveState.Fighting, Time: < kAnnounced } run)
                Safe(c, () =>
                {
                    float u = p.GameScale * (float)c.Size, t = run.Time;
                    float shown = Math.Min(Math.Min(1, t / 10f), Math.Min(1, (kAnnounced - t) / 20f));
                    Written(p, c.AnnouncementOf(run), p.GameView.Center.X, p.GameView.Y + p.GameView.Height * 0.3f, 24 * u * (1.4f - 0.4f * Math.Min(1, t / 10f)), c.Color * shown, 0.5f);
                });
    }

    // ---- a mod's function that throws: said once, and its thing is not drawn this time

    private static void Safe(object of, Action draw)
    {
        try { draw(); }
        catch (Exception ex)
        {
            if (s_failed.Add(of))
                ModLog.Error(of switch { HealthBars b => b.Mod, DamageNumbers n => n.Mod, WaveCounter c => c.Mod, _ => null }, $"api: {of.GetType().Name} {of}", ex);
        }
    }
}
