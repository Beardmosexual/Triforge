using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Triforge.Modding;
using Triforge.ZeldaGame;
using static Triforge.ZeldaGame.Ram;
using GameDungeon = Triforge.ZeldaGame.Dungeon;

namespace Triforge.Api;

/// <summary>
/// Every kind of room there is (<c>Game.RoomTypes</c>): the ready ones, which are like any mod's and may be changed, and the mods'
/// (<see cref="ModContext.AddRoomType"/>). Give them to rooms with <see cref="Room.Types"/>.
/// <code>Game.World.Rooms[RoomId.LinksHouse].Types.Add(Game.RoomTypes.Survive, ("seconds", 30)).Add(Game.RoomTypes.FallingFloor);</code>
/// </summary>
public sealed class RoomTypeRegistry : IEnumerable<RoomType>
{
    internal static RoomTypeRegistry Instance { get; } = new();
    private readonly List<RoomType> _all = new();

    private RoomTypeRegistry()
    {
        Clear = Ready("clear", "Beat them all", t =>
        {
            t.ShutsDoors = true;
            t.ReachedWhen = p => p.Time > 30 && RoomPlayRunner.IsClear();
        });
        Waves = Ready("waves", "Waves", t =>
        {
            t.ShutsDoors = true;
            t.Settings.Set("from", 1);
            t.Started = p => WavesOf(p)?.Start(Math.Max(1, p.Get("from", 1)));
            t.ReachedWhen = p => WavesOf(p) is not { } w || w.Running == null && w.EndedAs == WaveState.Cleared;
            t.Ended = p => WavesOf(p)?.Running?.Stop();
        });
        Survive = Ready("survive", "Survive", t =>
        {
            t.ShutsDoors = true;
            t.Settings.Set("seconds", 60);
            t.TimeLeft = Clock;
            t.ReachedWhen = p => Clock(p) <= 0;
        });
        TimeLimit = Ready("timeLimit", "Against the clock", t =>
        {
            t.Settings.Set("seconds", 60);
            t.TimeLeft = Clock;
            t.LostWhen = p => Clock(p) <= 0;
        });
        NoHits = Ready("noHits", "No hits", t =>
        {
            t.Settings.Set("hits", 0);
            t.LostWhen = p => p.Hits > p.Get("hits", 0);
        });
        TorchesInOrder = Ready("torchesInOrder", "Torches in order", t =>
        {
            t.Updated = InOrder;
            t.ReachedWhen = p => p.Data.Get("lit", 0) is > 0 and var lit && lit == OrderOf(p).Length;
        });
        FallingFloor = Ready("fallingFloor", "The floor falls away", t =>
        {
            t.Settings.Set("after", 3);
            t.Settings.Set("every", 40);
            t.Settings.Set("warning", 40);
            t.Settings.Set("most", 60);
            t.Updated = Falls;
        });
    }

    private RoomType Ready(string id, string name, Action<RoomType> with)
    {
        var t = new RoomType(null, id) { Name = name };
        with(t);
        _all.Add(t);
        return t;
    }

    /// <summary>Won when every enemy of the room is beaten. Its doors shut.</summary>
    public RoomType Clear { get; }
    /// <summary>Won when all the waves are beaten: setting "waves", a <see cref="WaveSet"/> or its id, and "from", the wave it starts with. Its doors shut.</summary>
    public RoomType Waves { get; }
    /// <summary>Won when Link has held out for "seconds" (60). Its doors shut.</summary>
    public RoomType Survive { get; }
    /// <summary>Lost when "seconds" (60) are over before the other goals are reached.</summary>
    public RoomType TimeLimit { get; }
    /// <summary>Lost when Link is hurt more often than "hits" (0).</summary>
    public RoomType NoHits { get; }
    /// <summary>
    /// Won when the room's torches are lit one after the other in the right order: a wrong one, and they all go out. Setting "order", their numbers in the
    /// room, 0 the first (as they are listed when left out). Those lit rightly burn on.
    /// </summary>
    public RoomType TorchesInOrder { get; }
    /// <summary>
    /// The floor falls away piece by piece, never right under Link: the first after "after" seconds (3), one "every" so many frames (40), "most" pieces (60),
    /// dust over each for "warning" frames (40). It has no goal of its own. Say in the room what its pits do (<see cref="RoomDefinition.PitsHurt"/>).
    /// </summary>
    public RoomType FallingFloor { get; }

    /// <summary>The room Link is in, when it has types; null: it has none.</summary>
    public RoomPlay Playing => RoomPlayRunner.Current;

    /// <summary>One by its full id ("MyMod.collect", "survive"), capitals or not; null: there is none.</summary>
    public RoomType Find(string fullId) => _all.FirstOrDefault(t => string.Equals(t.FullId, fullId, StringComparison.OrdinalIgnoreCase));

    internal RoomType Add(Mod mod, string id)
    {
        var t = new RoomType(mod, id);
        if (Find(t.FullId) != null)
            throw new ArgumentException($"the room type '{t.FullId}' was already added");
        _all.Add(t);
        return t;
    }

    /// <summary>All of them.</summary>
    public IEnumerator<RoomType> GetEnumerator() => _all.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    // ---- the ready ones' code

    private static int? Clock(RoomPart p) => (int)Math.Round(p.Get("seconds", 60.0) * 60) - p.Time;

    private static WaveSet WavesOf(RoomPart p)
    {
        string id = p.Get<string>("waves");
        var waves = id == null ? null : WaveRegistry.Instance.Find(id);
        if (waves == null && s_noWaves.Add($"{p.Play.Room.Number} {id}"))   // (nothing to beat: the room is won, Link is not shut in)
            ModLog.Write(p.Type.Mod?.Id ?? "api", id == null ? $"{p.Play.Room}: the room type \"waves\" needs the setting \"waves\"" : $"{p.Play.Room}: no waves \"{id}\"");
        return waves;
    }

    private static readonly HashSet<string> s_noWaves = new();

    private static int[] OrderOf(RoomPart p) => p.Get<int[]>("order") ?? Enumerable.Range(0, RoomPlayRunner.Torches().Count).ToArray();

    // Lit: how many of the order burn rightly; wrong: all go out, one each frame.
    private static void InOrder(RoomPart p)
    {
        var torches = RoomPlayRunner.Torches();
        var order = OrderOf(p);
        int lit = p.Data.Get("lit", 0);
        bool Burns(int n) => n >= 0 && n < torches.Count && RoomPlayRunner.Burns(torches[n]);
        if (!p.Data.Get("wrong", false))
        {
            if (lit < order.Length && Burns(order[lit]))
                p.Data.Set("lit", ++lit);
            for (int i = 0; i < torches.Count; i++)
                if (Burns(i) && Array.IndexOf(order, i) is var at && (at < 0 || at >= lit))
                {
                    p.Data.Set("wrong", true);
                    p.Data.Set("lit", 0);
                    sound_effect_1 = 60;
                    return;
                }
            for (int i = 0; i < lit; i++)
                if (order[i] < torches.Count)
                    Set_dung_torch_timers(RoomPlayRunner.TorchNumber(torches[order[i]]), 0xc0);
            return;
        }
        int next = Enumerable.Range(0, torches.Count).FirstOrDefault(Burns, -1);
        if (next < 0)
            p.Data.Set("wrong", false);
        else
            GameDungeon.PutOutTorch(RoomPlayRunner.TorchNumber(torches[next]));
    }

    private static void Falls(RoomPart p)
    {
        int time = p.Time - (int)(p.Get("after", 3.0) * 60), warning = Math.Max(1, p.Get("warning", 40));
        if (p.Data.Get<int[]>("next") is { } next)
        {
            int left = next[2] - 1;
            if (left % 4 == 0)
                Glitter.At(Glitter.Dust, next[0], next[1], 1);
            if (left > 0)
                p.Data.Set("next", new[] { next[0], next[1], left });
            else if (Math.Abs(next[0] - Game.Link.X) >= 14 || Math.Abs(next[1] - Game.Link.Y - 8) >= 14)   // (Link stands on it: it waits for him to go)
            {
                p.Play.DropFloor(next[0], next[1]);
                p.Data.Remove("next");
            }
            return;
        }
        if (time < 0 || p.Play.FloorGone >= p.Get("most", 60) || time < p.Data.Get("again", 0))
            return;
        p.Data.Set("again", time + Math.Max(1, p.Get("every", 40)));
        for (int i = 0; i < 24; i++)
        {
            int x = Game.Link.X - 96 + Game.Random.Next(13) * 16 & ~15, y = Game.Link.Y - 88 + Game.Random.Next(12) * 16 & ~15;
            if (!RoomPlayRunner.IsWhole(x, y))
                continue;
            p.Data.Set("next", new[] { x, y, warning });
            return;
        }
    }
}
