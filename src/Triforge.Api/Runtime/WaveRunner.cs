using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Modding;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Api;

/// <summary>The fights in waves going on, frame by frame.</summary>
internal static class WaveRunner
{
    private static readonly List<WaveRun> s_runs = new();

    public static IReadOnlyList<WaveRun> All => s_runs;
    public static WaveRun Of(WaveSet waves) => s_runs.Find(r => r.Waves == waves);

    /// <summary>The game plays: no text, no menu, no door on its way.</summary>
    public static bool Playing => main_module_index is 7 or 9 && submodule_index == 0 && !ModHost.Enemies.AllHeld;

    private static int AreaHere => player_is_indoors != 0 ? -1 : overworld_area_index;
    private static int RoomHere => player_is_indoors != 0 ? WorldRegistry.Instance.LoadedRoomNumber : -1;

    // Rooms joined into one are one place.
    public static bool SameRoom(int a, int b) => a == b || a >= 0 && b >= 0 &&
        RoomRegistry.Instance.BigRoomOf(a) is { } x && RoomRegistry.Instance.BigRoomOf(b) is { } y && x.TopLeftRoom == y.TopLeftRoom;
    private static bool SamePlace(WaveRun r) => r.AreaNumber == AreaHere && SameRoom(r.Room, RoomHere);

    public static WaveRun Start(WaveSet waves, int number)
    {
        if (Of(waves) is { } before)
        {
            if (ModHooks.SpritesAreBack)
                return before;   // (a saved moment is back, in the middle of it: a mod that starts it as the room is ready)
            Stop(before, true);
        }
        var run = new WaveRun(waves, number) { Room = RoomHere, AreaNumber = AreaHere };
        s_runs.Add(run);
        ScoreRunner.With(waves.Scoring, waves, waves.Id);
        return run;
    }

    public static void Stop(WaveRun run, bool takeAway)
    {
        if (!s_runs.Remove(run))
            return;
        run.Waves.EndedAs = run.State = WaveState.Stopped;
        run.Pending.Clear();
        run.Coming.Clear();
        if (takeAway)
            foreach (var (_, s) in run.There)
                if (s.Exists)
                    s.Remove();
        run.There.Clear();
        ScoreRunner.Over(run.Waves, false);
    }

    public static void AfterFrame()
    {
        if (s_runs.Count == 0)
            return;
        foreach (var run in s_runs.ToArray())
        {
            if (main_module_index is 7 or 9 && !SamePlace(run) || main_module_index is 0 or 1 or 5)
                Stop(run, false);   // (Link left: the game took them away with the place)
            else if (Playing)
                Step(run);
        }
    }

    private static void Step(WaveRun run)
    {
        run.Time++;
        var waves = run.Waves;
        if (run.State == WaveState.Resting)
        {
            See(run);   // (those left of a wave whose time was over)
            if (run.Time <= (run.Wave?.Rest ?? waves.Rest))
                return;
            Begin(run);
            if (run.State != WaveState.Fighting)
                return;
        }
        See(run);
        foreach (var c in run.Coming.ToArray())
        {
            if (waves.Warning > 0 && c.Left % 4 == 0)
                Glitter.At(Glitter.Stars, c.X, c.Y, 2);
            if (--c.Left <= 0)
                Bring(run, c);
        }
        if (run.State != WaveState.Fighting)
            return;
        if (run.Wait > 0)
            run.Wait--;
        else if (run.Pending.Count > 0 && run.There.Count + run.Coming.Count < Math.Max(1, run.Wave?.MaxAtOnce ?? waves.MaxAtOnce))
            Announce(run);
        if (run.Left == 0)
            Beaten(run);
        else if ((run.Wave?.TimeLimit ?? waves.TimeLimit) is { } limit && run.Time >= limit && run.Number != waves.Last)
            Next(run);
    }

    private static void Begin(WaveRun run)
    {
        (run.State, run.Time, run.Wait) = (WaveState.Fighting, 0, 0);
        if (run.Wave is { } wave)
            for (int i = 0; i < wave.Groups.Count; i++)
                run.Pending.AddRange(Enumerable.Repeat(i, wave.Groups[i].Count));
        else
            Call(run, "Budget", () => run.Pending.AddRange(run.Waves.Budget.Buy(run.Number, run.Number - run.Waves.List.Count)));
        if (!run.Waves.InOrder)
            GameRandom.Instance.Shuffle(run.Pending);
        Call(run, "WaveStarted", run.Waves.WaveStarted);
        if (run.IsRunning) Call(run, "Started", run.Wave?.Started);
        if (run.IsRunning) EventHub.Instance.World.WaveStarted.Raise(new WaveArgs(run));
    }

    private static void Beaten(WaveRun run)
    {
        Call(run, "wave Cleared", run.Wave?.Cleared);
        if (run.IsRunning) Call(run, "WaveCleared", run.Waves.WaveCleared);
        if (run.IsRunning) EventHub.Instance.World.WaveCleared.Raise(new WaveArgs(run));
        if (!run.IsRunning)
            return;   // (stopped by a mod)
        if (run.Waves.Last is not { } last || run.Number < last)
        {
            Next(run);
            return;
        }
        s_runs.Remove(run);
        run.Waves.EndedAs = run.State = WaveState.Cleared;
        Call(run, "Cleared", run.Waves.Cleared);
        ScoreRunner.Over(run.Waves, true);
        EventHub.Instance.World.WavesCleared.Raise(new WaveArgs(run));
    }

    private static void Next(WaveRun run)
    {
        // (those announced appear at once; those of it that had no place yet don't come any more)
        foreach (var c in run.Coming.ToArray())
            Bring(run, c);
        run.Coming.Clear();
        run.Pending.Clear();
        (run.State, run.Time, run.Came) = (WaveState.Resting, 0, 0);
        run.Number++;
    }

    private static void Announce(WaveRun run)
    {
        (int X, int Y)? place = null;
        Call(run, "Where", () => place = (run.Wave?.Where ?? run.Waves.Where).Pick(run));
        if (place is not { } p)
        {
            run.Wait = 10;
            return;
        }
        run.Coming.Add(new WaveRun.Comer { Entry = run.Pending[0], X = p.X, Y = p.Y, Left = Math.Max(1, run.Waves.Warning) });
        run.Pending.RemoveAt(0);
        run.Came++;
        run.Wait = Math.Max(0, (run.Wave?.Every ?? run.Waves.Every) - 1);
    }

    private static (ICreatureKind Kind, IReadOnlyList<Trait> Traits)? Entry(WaveRun run, int i)
    {
        if (run.Wave is { } w)
            return i < w.Groups.Count ? (w.Groups[i].Kind, w.Groups[i].Traits) : null;
        return run.Waves.Budget is { } b && i < b.Choices.Count ? (b.Choices[i].Kind, b.Choices[i].Traits) : null;
    }

    private static void Bring(WaveRun run, WaveRun.Comer c)
    {
        if (Entry(run, c.Entry) is not var (kind, traits))
        {
            run.Coming.Remove(c);   // (a data file changed meanwhile)
            return;
        }
        var behavior = run.Wave?.Behavior ?? run.Waves.Behavior;
        Sprite came = null;
        Call(run, "Spawn", () => came = kind.Spawn(c.X, c.Y, s =>
        {
            if (traits.Count > 0) s.Traits.Add(traits.ToArray());
            if (behavior != null) s.Behavior = behavior;
            if (run.Waves.Spawned != null)
                BehaviorRunner.Safe(s, $"waves {run.Waves} Spawned", () => run.Waves.Spawned(run, s));
        }));
        if (came == null)
        {
            c.Left = 10;   // every slot is taken: a little later
            return;
        }
        run.Coming.Remove(c);
        run.There.Add((c.Entry, came));
    }

    // Who of them is gone: beaten, or taken away by the game (outdoors, far from the view), which come again.
    private static void See(WaveRun run)
    {
        for (int i = run.There.Count - 1; i >= 0; i--)
        {
            var (entry, s) = run.There[i];
            if (s.Exists && s.IsAlive)
                continue;
            run.There.RemoveAt(i);
            if (!s.Exists && run.Far.Remove(s) && run.State == WaveState.Fighting)
            {
                run.Pending.Add(entry);
                continue;
            }
            run.Beaten++;
        }
        run.Far.Clear();
        if (AreaHere < 0)
            return;
        var v = WorldRegistry.Instance.View;
        foreach (var (_, s) in run.There)
            if (s.X < v.X - 32 || s.X > v.X + v.Width + 32 || s.Y < v.Y - 32 || s.Y > v.Y + v.Height + 32)
                run.Far.Add(s);
    }

    private static void Call(WaveRun run, string what, Action<WaveRun> call)
    {
        if (call != null)
            Call(run, what, () => call(run));
    }

    private static void Call(WaveRun run, string what, Action call)
    {
        try { call(); }
        catch (Exception ex) { ModLog.Error(run.Waves.Mod, $"api: waves {run.Waves} {what}", ex); }
    }

    // ---- saved states

    internal sealed record Kept(string Waves, int Number, int State, int Time, int Beaten, int Came, int Wait, int Room, int Area, int[] Pending, int[][] Coming, int[][] There);

    public static List<Kept> Keep() => s_runs.Count == 0 ? null : s_runs.Select(r => new Kept(r.Waves.FullId, r.Number, (int)r.State, r.Time, r.Beaten, r.Came, r.Wait, r.Room, r.AreaNumber,
        r.Pending.ToArray(), r.Coming.Select(c => new[] { c.Entry, c.X, c.Y, c.Left }).ToArray(),
        r.There.Where(t => t.Sprite.Exists).Select(t => new[] { t.Entry, t.Sprite.Slot }).ToArray())).ToList();

    /// <summary>The sprites of a saved moment are back: the fights with them (null: it has none).</summary>
    public static void PutBack(List<Kept> kept)
    {
        foreach (var r in s_runs)
            r.State = WaveState.Stopped;
        s_runs.Clear();
        if (kept == null)
            return;
        ActorTable.LookAgain();
        foreach (var k in kept)
        {
            if (WaveRegistry.Instance.Find(k.Waves) is not { } waves || k.Number > (waves.Last ?? int.MaxValue))
                continue;
            var run = new WaveRun(waves, k.Number)
                { State = (WaveState)k.State, Time = k.Time, Beaten = k.Beaten, Came = k.Came, Wait = k.Wait, Room = k.Room, AreaNumber = k.Area };
            run.Pending.AddRange(k.Pending);
            run.Coming.AddRange(k.Coming.Select(c => new WaveRun.Comer { Entry = c[0], X = c[1], Y = c[2], Left = c[3] }));
            foreach (var t in k.There)
                if (ActorTable.At(t[1]) is { } s)
                {
                    run.There.Add((t[0], s));
                    if ((run.Wave?.Behavior ?? waves.Behavior) is { } behavior)
                        s.Behavior = behavior;
                }
            s_runs.Add(run);
        }
    }
}
