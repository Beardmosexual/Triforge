using System;
using System.Collections.Generic;
using System.Linq;

namespace Triforge.Api;

/// <summary>Where a fight in waves is.</summary>
public enum WaveState
{
    /// <summary>The rest before a wave.</summary>
    Resting,
    /// <summary>A wave is there, or still coming.</summary>
    Fighting,
    /// <summary>The last wave was beaten.</summary>
    Cleared,
    /// <summary>It was stopped: by a mod, or Link left.</summary>
    Stopped,
}

/// <summary>A fight in waves going on (<see cref="WaveSet.Start"/>). Saved states keep it.</summary>
public sealed class WaveRun
{
    internal sealed class Comer { public int Entry, X, Y, Left; }

    internal readonly List<int> Pending = new();     // entries of the wave (or the budget's choices) still to come
    internal readonly List<Comer> Coming = new();    // announced where they appear
    internal readonly List<(int Entry, Sprite Sprite)> There = new();
    internal readonly HashSet<Sprite> Far = new();   // alive and out of sight the frame before
    internal int Came, Wait, Room, AreaNumber;

    internal WaveRun(WaveSet waves, int number) => (Waves, Number) = (waves, number);

    /// <summary>What is fought.</summary>
    public WaveSet Waves { get; }
    /// <summary>Which wave: 1 the first (the one to come, in the rest before it).</summary>
    public int Number { get; internal set; }
    /// <summary>How many there are in all; null: they never end.</summary>
    public int? Total => Waves.Last;
    /// <summary>The wave listed; null: one the budget picked.</summary>
    public Wave Wave => Waves.Listed(Number);
    /// <summary>Its rest, the fight, or over.</summary>
    public WaveState State { get; internal set; }
    /// <summary>Frames since the rest began, or the wave.</summary>
    public int Time { get; internal set; }
    /// <summary>How many were beaten, in all the waves.</summary>
    public int Beaten { get; internal set; }

    /// <summary>Those there now.</summary>
    public IEnumerable<Sprite> Alive => There.Select(t => t.Sprite);
    /// <summary>How many of the wave are still to be beaten, those that have not come yet too.</summary>
    public int Left => Pending.Count + Coming.Count + There.Count;
    /// <summary>It goes on: neither cleared nor stopped.</summary>
    public bool IsRunning => State is WaveState.Resting or WaveState.Fighting;

    /// <summary>Data of a mod's own for this fight. Saved states do not keep it.</summary>
    public PropertyBag Properties { get; } = new();

    /// <summary>Ends it, those there taken away or left. <see cref="WaveSet.Cleared"/> is not called.</summary>
    public void Stop(bool takeAway = true) => WaveRunner.Stop(this, takeAway);

    /// <summary>Ends the rest: the wave starts at once.</summary>
    public void EndRest()
    {
        if (State == WaveState.Resting)
            Time = int.MaxValue - 1;
    }

    /// <summary>"MyMod.pit wave 2 of 5".</summary>
    public override string ToString() => $"{Waves} wave {Number}{(Total is { } t ? $" of {t}" : "")}";
}

/// <summary>A wave started or was beaten (<see cref="EventHub.WorldEvents.WaveStarted"/>).</summary>
/// <param name="Run">The fight.</param>
public readonly record struct WaveArgs(WaveRun Run);
