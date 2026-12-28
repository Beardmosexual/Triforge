using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Triforge.Modding;

namespace Triforge.Api;

/// <summary>
/// A fight in waves (<see cref="ModContext.AddWaves"/>): those a mod listed one after the other, then those a <see cref="Budget"/> picks, in any room or
/// area. Start it, and it goes on by itself until the last is beaten or Link leaves.
/// <code>
/// var pit = ctx.AddWaves("pit");
/// pit.Add().With(Game.Enemies[EnemyId.Octorok], 4);
/// pit.Add().With(Game.Enemies[EnemyId.Octorok], 3).With(Game.Enemies[EnemyId.Octorok], 1, Game.Traits.Huge);
/// pit.Cleared = run => Game.Link.Rupees += 50;
/// Game.Events.World.RoomReady.Subscribe(e => { if (e.Room.Id == RoomId.LinksHouse) pit.Start(); });
/// </code>
/// </summary>
public sealed class WaveSet : IEnumerable<Wave>
{
    private readonly List<Wave> _list = new();

    internal WaveSet(Mod mod, string id) => (Mod, Id, Name) = (mod, id, id);

    /// <summary>The mod that added it.</summary>
    public Mod Mod { get; }
    /// <summary>Its name among the mod's.</summary>
    public string Id { get; }
    /// <summary>Its name among all: "MyMod.pit".</summary>
    public string FullId => $"{Mod.Id}.{Id}";
    /// <summary>A name to show; its id until one is given.</summary>
    public string Name { get; set; }

    /// <summary>The waves listed, in their order.</summary>
    public IList<Wave> List => _list;
    /// <summary>What picks the waves after those listed; null: there are none after them.</summary>
    public WaveBudget Budget { get; set; }
    /// <summary>How many waves in all, those of the <see cref="Budget"/> included; null: those listed, and with a budget they never end.</summary>
    public int? Total { get; set; }

    /// <summary>Frames of rest before each wave, the first too.</summary>
    public int Rest { get; set; } = 120;
    /// <summary>Most of a wave there at once: the others come as those are beaten.</summary>
    public int MaxAtOnce { get; set; } = 8;
    /// <summary>Frames between two that come.</summary>
    public int Every { get; set; } = 15;
    /// <summary>Frames after which the next wave starts though some are left (those there stay, and count for it; those not there yet don't come); null: only when all are beaten. The last wave has none.</summary>
    public int? TimeLimit { get; set; }
    /// <summary>Frames a glitter shows where one is about to appear; 0: none.</summary>
    public int Warning { get; set; } = 40;
    /// <summary>Where they appear: anywhere in sight, away from Link, unless changed.</summary>
    public WavePlaces Where { get; set; } = WavePlaces.Anywhere();
    /// <summary>What they do instead of their kind's behavior, a <see cref="Squad"/> for one, so a wave fights as one; null: as their kind.</summary>
    public IBehavior Behavior { get; set; }
    /// <summary>They come in the order they are listed in their wave, instead of mixed.</summary>
    public bool InOrder { get; set; }

    /// <summary>How the fight is scored: counted from its start to the last wave beaten; null: it is not.</summary>
    public Scoring Scoring { get; set; }

    /// <summary>A wave starts.</summary>
    public Action<WaveRun> WaveStarted { get; set; }
    /// <summary>A wave is beaten.</summary>
    public Action<WaveRun> WaveCleared { get; set; }
    /// <summary>The last wave is beaten.</summary>
    public Action<WaveRun> Cleared { get; set; }
    /// <summary>One came, set up and with its traits.</summary>
    public Action<WaveRun, Sprite> Spawned { get; set; }

    /// <summary>A new wave after those listed, to fill.</summary>
    public Wave Add(string name = null)
    {
        var w = new Wave { Name = name };
        _list.Add(w);
        return w;
    }

    /// <summary>The fight going on with these waves; null: none.</summary>
    public WaveRun Running => WaveRunner.Of(this);

    /// <summary>Starts them where Link is, from the first or another (one of these already going on is stopped).</summary>
    public WaveRun Start(int fromWave = 1)
    {
        if (fromWave < 1)
            throw new ArgumentOutOfRangeException(nameof(fromWave), "1 or more");
        if (Budget == null && _list.Count == 0)
            throw new InvalidOperationException($"the waves '{FullId}' are empty: Add one, or give them a Budget");
        return WaveRunner.Start(this, fromWave);
    }

    internal WaveState EndedAs;   // how the last fight with them went
    internal int? Last => Total ?? (Budget == null ? _list.Count : null);
    internal Wave Listed(int number) => number <= _list.Count ? _list[number - 1] : null;

    /// <summary>The waves listed.</summary>
    public IEnumerator<Wave> GetEnumerator() => _list.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    /// <summary>Its full id.</summary>
    public override string ToString() => FullId;
}

/// <summary>Every fight in waves the mods made (<c>Game.Waves</c>).</summary>
public sealed class WaveRegistry : IEnumerable<WaveSet>
{
    internal static WaveRegistry Instance { get; } = new();
    private readonly List<WaveSet> _all = new();
    private WaveRegistry() { }

    /// <summary>One by its full id ("MyMod.pit"), capitals or not; null: there is none.</summary>
    public WaveSet Find(string fullId) => _all.FirstOrDefault(w => string.Equals(w.FullId, fullId, StringComparison.OrdinalIgnoreCase));

    /// <summary>The fights going on now.</summary>
    public IReadOnlyList<WaveRun> Running => WaveRunner.All;

    internal WaveSet Add(Mod mod, string id)
    {
        var w = new WaveSet(mod, id);
        if (Find(w.FullId) != null)
            throw new ArgumentException($"the waves '{w.FullId}' were already added");
        _all.Add(w);
        return w;
    }

    /// <summary>All of them.</summary>
    public IEnumerator<WaveSet> GetEnumerator() => _all.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
