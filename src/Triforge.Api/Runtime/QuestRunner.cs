using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Triforge.Modding;
using Triforge.Presentation.Ui;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Api;

/// <summary>The mods' quests: how they go on, what is kept of them, and what the player sees while he plays.</summary>
internal static class QuestRunner
{
    private const string kFile = "Quests";

    // (steps by name where they have one: a mod's later version may put one in between)
    internal sealed record Kept(int State, string Step, int[] Has, int Done, int Time, int StepTime, bool[] Steps);
    private sealed record KeptAll(string Tracked, Dictionary<string, Kept> Quests, string[] Given = null);

    private static bool s_installed, s_reading;
    private static readonly HashSet<Quest> s_first = new();    // started as the mods loaded: every game file begins with them
    private static readonly HashSet<string> s_given = new();   // (those this game file began with already)
    private static KeptAll s_unknown;   // of mods that are not here now

    public static Quest Tracked { get; set; }

    public static void Install()
    {
        if (s_installed)
            return;
        s_installed = true;
        HudDrawings.Instance.Add("Triforge.Quest", "Quest", OnHud);
        HudDrawings.Instance.AddFixed(OnMap);
        HudDrawings.Instance.AddUnder(Way);
        GameMap.Instance.DrawOnPanel((p, place) =>
        {
            foreach (var (q, at) in Places(GameMap.Instance.IsDarkWorld))
                Mark(p, place(at.X, at.Y), 7 * p.S, q.Color, 1);
        });
    }

    private static void Call(Quest q, string what, Action call)
    {
        try { call(); }
        catch (Exception ex) { ModLog.Error(q.Mod, $"api: quest {q} {what}", ex); }
    }

    public static bool Is(Sprite s, ICreatureKind who) =>
        who is Breed b ? s.Breed == b : who is CreatureType t && s.CreatureType == t;

    // ---- how they go on

    public static bool IsOpen(Quest q)
    {
        if (q.State == QuestState.Active || q.State == QuestState.Done && !q.Repeats)
            return false;
        bool can = true;
        Call(q, "CanStart", () => can = q.CanStart?.Invoke() != false);
        return can;
    }

    public static bool Start(Quest q)
    {
        if (ModLoader.IsBeforeFiles)
        {
            s_first.Add(q);
            return true;
        }
        if (!IsOpen(q))
            return false;
        Clear(q);
        (q.State, q.Time) = (QuestState.Active, 0);
        Tracked ??= q;
        Call(q, "Started", () => q.Started?.Invoke(q));
        QuestRegistry.Instance.Started.Raise(q);
        if (q.State != QuestState.Active)
            return true;
        if (q.Tells)
            Tell(q, q.Name, (q.Current ?? q.Steps.FirstOrDefault())?.Text);
        if (q.Current == null)
            Begin(q, q.Steps.FirstOrDefault());
        return true;
    }

    private static void Tell(Quest q, string title, string sub, bool big = false) =>
        Notifications.Instance.Show(q.Icon ?? QuestPictures.Scroll, 0, title, sub, q.Color.PackedValue, big, "quest:" + q.FullId);

    public static void GoTo(Quest q, QuestStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (q.State != QuestState.Active)
        {
            Clear(q);
            q.State = QuestState.Active;
            Tracked ??= q;
        }
        Begin(q, step);
    }

    private static void Begin(Quest q, QuestStep step)
    {
        (q.Current, q.StepTime) = (step, 0);
        if (step == null)
        {
            if (q.Steps.Count != 0)
                Finish(q);
            return;
        }
        step.IsDone = false;
        foreach (var g in step.Goals)
        {
            g.Step = step;
            g.Put(0);
        }
        Call(q, "step Started", () => step.Started?.Invoke(step));
        foreach (var g in step.Goals.ToArray())
            Call(q, "goal", g.OnStarted);
    }

    /// <summary>A goal's count changed.</summary>
    public static void Changed(QuestGoal g)
    {
        if (s_reading || g.Step is not { IsActive: true } step || !step.IsReached)
            return;
        StepOver(step);
    }

    public static void StepOver(QuestStep step)
    {
        var q = step.Quest;
        step.IsDone = true;
        Call(q, "step Finished", () => { step.Finished?.Invoke(step); q.StepDone?.Invoke(step); });
        QuestRegistry.Instance.StepDone.Raise(step);
        if (q.Current != step || q.State != QuestState.Active)   // (sent elsewhere by the mod meanwhile)
            return;
        string id = null;
        Call(q, "Next", () => id = step.Next?.Invoke(step));
        int at = q.Steps.IndexOf(step);
        var next = id != null ? q.Steps.FirstOrDefault(s => s.Id == id) : at >= 0 && at + 1 < q.Steps.Count ? q.Steps[at + 1] : null;
        if (id != null && next == null)
            ModLog.Error(q.Mod, $"api: quest {q}", new ArgumentException($"no step '{id}' after '{step.Id ?? step.Text}'"));
        if (next != null && q.Tells)
            Tell(q, q.Name, next.Text);
        Begin(q, next);
    }

    public static void Finish(Quest q)
    {
        if (q.State == QuestState.Done && !q.Repeats)
            return;
        (q.State, q.Current) = (QuestState.Done, null);
        q.TimesDone++;
        bool gives = true;
        Call(q, "Rewarding", () => gives = q.Rewarding?.Invoke(q) != false);
        if (gives && q.Table != null)
            Call(q, "Rewards", () => q.Table.Give());
        if (q.Tells)
            Tell(q, q.Name, Language.Say("Quest done"), true);
        if (q.DoneSound is { } sound)
            GameSound.Instance.PlayEffect(sound);
        Call(q, "Finished", () => q.Finished?.Invoke(q));
        QuestRegistry.Instance.Finished.Raise(q);
        Leave(q);
    }

    public static void Fail(Quest q)
    {
        if (q.State != QuestState.Active)
            return;
        (q.State, q.Current) = (QuestState.Failed, null);
        if (q.Tells)
            Tell(q, q.Name, Language.Say("Quest failed"));
        Call(q, "FailedTo", () => q.FailedTo?.Invoke(q));
        QuestRegistry.Instance.Failed.Raise(q);
        Leave(q);
    }

    public static void Reset(Quest q)
    {
        Clear(q);
        (q.State, q.TimesDone, q.Time) = (QuestState.New, 0, 0);
        Leave(q);
    }

    private static void Clear(Quest q)
    {
        (q.Current, q.StepTime) = (null, 0);
        foreach (var s in q.Steps)
        {
            s.IsDone = false;
            foreach (var g in s.Goals)
            {
                g.Step = s;
                g.Put(0);
            }
        }
    }

    // The HUD goes on with another.
    private static void Leave(Quest q)
    {
        if (Tracked == q && q.State != QuestState.Active)
            Tracked = QuestRegistry.Instance.FirstOrDefault(o => o.State == QuestState.Active);
    }

    public static void AfterFrame()
    {
        if (!s_installed || !WorldRegistry.Instance.IsPlaying || ModHost.Enemies.AllHeld)
            return;
        foreach (var q in QuestRegistry.Instance.ToArray())
        {
            if (q.State != QuestState.Active)
            {
                if (q.State != QuestState.New || link_player_handler_state == 0x16)   // (not while Link lies in bed)
                    continue;
                bool first = s_first.Contains(q) && !s_given.Contains(q.FullId);
                if ((q.StartsItself || first) && Start(q) && first)
                    s_given.Add(q.FullId);
                continue;
            }
            q.Time++;
            if (q.Current is not { } step)
            {
                if (q.Steps.Count != 0)   // (its steps came later than its start)
                    Begin(q, q.Steps[0]);
                continue;
            }
            q.StepTime++;
            Call(q, "step Updated", () => step.Updated?.Invoke(step));
            foreach (var g in step.Goals.ToArray())
            {
                if (!step.IsActive)
                    break;
                g.Step = step;
                Call(q, "goal", g.OnFrame);
            }
            if (step.IsActive && step.TimeLeft == 0)
            {
                if (step.TimeOver == null)
                    Fail(q);
                else
                {
                    q.StepTime = 0;
                    Call(q, "TimeOver", () => step.TimeOver(step));
                }
            }
        }
    }

    // ---- kept in the game file, and with it in save states

    private static string NameOf(Quest q, QuestStep s) => s == null ? null : s.Id ?? q.Steps.IndexOf(s).ToString();

    public static void ToFileData()
    {
        if (!s_installed && s_unknown == null)
            return;
        var all = new Dictionary<string, Kept>(s_unknown?.Quests ?? new());
        foreach (var q in QuestRegistry.Instance)
            if (q.State != QuestState.New || q.TimesDone != 0)
                all[q.FullId] = new Kept((int)q.State, NameOf(q, q.Current), q.Current?.Goals.Select(g => g.Has).ToArray(), q.TimesDone, q.Time, q.StepTime, q.Steps.Select(s => s.IsDone).ToArray());
            else
                all.Remove(q.FullId);
        if (all.Count == 0 && s_given.Count == 0) ModLoader.CoreFileData.Remove(kFile);
        else ModLoader.CoreFileData.Set(kFile, new KeptAll(Tracked?.FullId, all, s_given.Count == 0 ? null : s_given.Order(StringComparer.Ordinal).ToArray()));
    }

    /// <summary>A game file starts, or a state was put back: the quests as they were then. Nothing is told or given again.</summary>
    public static void FromFileData()
    {
        var kept = ModLoader.CoreFileData.Get<KeptAll>(kFile, null);
        var left = new Dictionary<string, Kept>(kept?.Quests ?? new());
        s_given.Clear();
        s_given.UnionWith(kept?.Given ?? Array.Empty<string>());
        s_reading = true;
        foreach (var q in QuestRegistry.Instance)
        {
            Clear(q);
            (q.State, q.TimesDone, q.Time) = (QuestState.New, 0, 0);
            if (!left.Remove(q.FullId, out var k))
                continue;
            (q.State, q.TimesDone, q.Time, q.StepTime) = ((QuestState)k.State, k.Done, k.Time, k.StepTime);
            for (int i = 0; i < Math.Min(q.Steps.Count, k.Steps?.Length ?? 0); i++)
                q.Steps[i].IsDone = k.Steps[i];
            if (k.Step == null)
                continue;
            q.Current = q.Steps.FirstOrDefault(s => s.Id == k.Step) ?? (int.TryParse(k.Step, out int n) && n < q.Steps.Count ? q.Steps[n] : null);
            for (int i = 0; i < Math.Min(q.Current?.Goals.Count ?? 0, k.Has?.Length ?? 0); i++)
                q.Current.Goals[i].Put(k.Has[i]);
        }
        s_reading = false;
        s_unknown = left.Count > 0 ? kept with { Quests = left } : null;
        Tracked = QuestRegistry.Instance.Find(kept?.Tracked);
    }

    // ---- what is seen

    private static QuestPlace PlaceOf(Quest q) =>
        q?.Current is not { } s ? null : s.Goals.FirstOrDefault(g => !g.IsDone && g.Place != null)?.Place ?? s.Place;

    private static IEnumerable<(Quest, (int X, int Y))> Places(bool dark)
    {
        if (!QuestRegistry.Instance.ShowsOnMap)
            yield break;
        foreach (var q in QuestRegistry.Instance)
            if (q.State == QuestState.Active && q.Current is { } s)
                foreach (var place in s.Goals.Where(g => !g.IsDone).Select(g => g.Place).Append(s.Place).Where(x => x != null).Distinct())
                    if (place.OnMap(dark) is { } at)
                        yield return (q, at);
    }

    private static void OnHud(UiPainter p)
    {
        if (FightDrawing.Hidden || !QuestRegistry.Instance.ShowsOnHud || Tracked is not { State: QuestState.Active } q)
            return;
        float u = p.GameScale * HudDrawings.Instance.Size;
        float right = p.GameView.Right - 10 * u, y = p.GameView.Y + HudDrawings.Instance.Under(46) * p.GameScale, room = p.GameView.Width * 0.45f;
        if (FloorRunner.MapBottom > y)   // (under the map of a random floor, under the messages: not behind them)
            y = FloorRunner.MapBottom + 4 * u;
        if (Notifications.Instance.Bottom > y)
            y = Notifications.Instance.Bottom + 6 * u;
        if (QuestRegistry.Instance.DrawHud is { } own)
        {
            Call(q, "DrawHud", () => own(p, q, new Vector2(right, y)));
            return;
        }
        void Line(string text, float high, Color color, int most = 1)
        {
            float size = high * u;
            foreach (string line in FightDrawing.Wrapped(p, text, size, room, most))
            {
                FightDrawing.Written(p, line, right, y, size, color, 1);
                y += size + 1.5f * u;
            }
            y += 0.5f * u;
        }
        Line(q.Name, 9, q.Color);
        if (q.Current is not { } step)
            return;
        // one goal alone: its count behind the step's text
        var goals = step.Goals.Where(g => !g.Hidden || g.IsDone).ToList();
        string only = goals.Count == 1 && string.IsNullOrEmpty(goals[0].Text) ? goals[0].ToString() : null;
        Line(string.IsNullOrEmpty(only) ? step.Text : $"{step.Text}  {only}", 7.5f, Color.White, 3);
        if (only == null && !(goals.Count == 1 && goals[0].Needed == 1))
            foreach (var g in goals)
                Line(g.ToString(), 7, g.IsDone ? UiTheme.Ok : UiTheme.Teal);
        if (step.TimeLeft is { } left)
            Line($"{left / 3600}:{left / 60 % 60:00}", 9, left < 600 ? UiTheme.Bad : Color.White);
    }

    /// <summary>A diamond with a dark edge.</summary>
    internal static void Mark(UiPainter p, Vector2 at, float r, Color color, float shown)
    {
        void Diamond(float size, Color c)
        {
            for (int i = 0; i < (int)(size * 2); i++)
            {
                float half = size - Math.Abs(i - size);
                p.Fill(new Rectangle((int)(at.X - half), (int)(at.Y - size + i), Math.Max(1, (int)(half * 2)), 1), c);
            }
        }
        Diamond(r + Math.Max(1, r * 0.3f), Color.Black * (0.8f * shown));
        Diamond(r, color * shown);
        Diamond(r * 0.4f, Color.White * (0.8f * shown));
    }

    private static void OnMap(UiPainter p)
    {
        var map = GameMap.Instance;
        if (map.Presence <= 0)
            return;
        foreach (var (q, (x, y)) in Places(map.IsDarkWorld))
            if (map.PointOn(p, x, y) is { } at)
                Mark(p, at, (q == Tracked ? 6 + (float)Math.Sin(p.Time * 5) : 4) * p.GameScale * 0.7f, q.Color, map.Presence);
    }

    // Over the place, or at the picture's edge the way it lies.
    private static void Way(UiPainter p)
    {
        if (FightDrawing.Hidden || !QuestRegistry.Instance.ShowsWay || Tracked is not { State: QuestState.Active } q || PlaceOf(q) is not { } place)
            return;
        (int X, int Y)? there = null;
        Call(q, "Place", () => there = place.Here ?? (WorldRegistry.Instance.IsIndoors ? null : place.Outside?.Here));
        if (there is not { } t)
            return;
        var at = WorldRegistry.Instance.PointOn(p, t.X, t.Y);
        float u = p.GameScale;
        var view = p.GameView;
        float edge = 14 * u;
        var inside = new Rectangle((int)(view.X + edge), (int)(view.Y + edge), (int)(view.Width - 2 * edge), (int)(view.Height - 2 * edge));
        if (inside.Contains((int)at.X, (int)at.Y))
        {
            Mark(p, at - new Vector2(0, (18 + 2 * (float)Math.Sin(p.Time * 4)) * u), 4 * u, q.Color, 0.95f);
            return;
        }
        var middle = view.Center.ToVector2();
        var way = at - middle;
        if (way.LengthSquared() < 1)
            return;
        float up = middle.Y - (view.Y + Math.Max(edge, 58 * u));   // (the HUD is over what is drawn here)
        float much = Math.Min(inside.Width / 2f / Math.Max(1, Math.Abs(way.X)), (way.Y < 0 ? up : inside.Height / 2f) / Math.Max(1, Math.Abs(way.Y)));
        var tip = middle + way * much;
        way.Normalize();
        var side = new Vector2(-way.Y, way.X);
        for (int pass = 0; pass < 2; pass++)
        {
            float size = pass == 0 ? 7.5f * u : 5.5f * u;
            var color = pass == 0 ? Color.Black * 0.8f : q.Color;
            for (float i = 0; i < size * 2; i += Math.Max(1, u / 2))
            {
                float half = i * 0.36f;
                var from = tip + way * (size * 0.8f - i);
                p.Line(from - side * half, from + side * half, Math.Max(1.5f, u * 0.8f), color);
            }
        }
    }
}

internal static class QuestPictures
{
    public static ModImage Scroll { get; } = Make();
    private static ModImage Make()
    {
        string[] rows =
        {
            "................", "..############..", ".#pp#oooooooo#..", ".#pp#oooooooo#..", ".#########oooo#.", "....#oooooooo#..", "....#o--o--oo#..", "....#oooooooo#..",
            "....#o-----oo#..", "....#oooooooo#..", "....#o---ooo###.", "....#oooooo#pp#.", "....########pp#.", ".....#ooooo###..", "......#####.....", "................",
        };
        var px = new uint[256];
        for (int i = 0; i < 256; i++)
            px[i] = rows[i / 16].PadRight(16, '.')[i % 16] switch { '#' => 0xff202838, 'o' => 0xffb8e0f8, 'p' => 0xff88b8e0, '-' => 0xff506890, _ => 0u };
        return new ModImage(16, 16, px);
    }
}
