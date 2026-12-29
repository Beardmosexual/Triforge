using System;
using System.Collections.Generic;
using System.Linq;

namespace Triforge.Api;

/// <summary>So many of one kind of a <see cref="Wave"/>.</summary>
/// <param name="Kind">Which: a type (<c>Game.Enemies[EnemyId.Octorok]</c>, a mod's) or a <see cref="Breed"/>.</param>
/// <param name="Count">How many.</param>
/// <param name="Traits">What each is given besides its own.</param>
public sealed record WaveGroup(ICreatureKind Kind, int Count, IReadOnlyList<Trait> Traits);

/// <summary>
/// One wave of a <see cref="WaveSet"/>: who comes, and what is different from the set's other waves (what is null is as the set has it).
/// <code>ctx.AddWaves("pit").Add().With(Game.Enemies[EnemyId.Octorok], 4).With(Game.Enemies[EnemyId.Octorok], 1, Game.Traits.Huge);</code>
/// </summary>
public sealed class Wave
{
    /// <summary>A name to show ("The Pig Lord"); null: none.</summary>
    public string Name { get; set; }
    /// <summary>Who comes.</summary>
    public IList<WaveGroup> Groups { get; } = new List<WaveGroup>();

    /// <summary>Frames of rest before it, instead of <see cref="WaveSet.Rest"/>.</summary>
    public int? Rest { get; set; }
    /// <summary>Most of them there at once, instead of <see cref="WaveSet.MaxAtOnce"/>.</summary>
    public int? MaxAtOnce { get; set; }
    /// <summary>Frames between two that come, instead of <see cref="WaveSet.Every"/>.</summary>
    public int? Every { get; set; }
    /// <summary>Frames after which the next wave starts though some are left, instead of <see cref="WaveSet.TimeLimit"/>.</summary>
    public int? TimeLimit { get; set; }
    /// <summary>Where they appear, instead of <see cref="WaveSet.Where"/>.</summary>
    public WavePlaces Where { get; set; }
    /// <summary>What they do, instead of <see cref="WaveSet.Behavior"/>.</summary>
    public IBehavior Behavior { get; set; }

    /// <summary>It starts: a text, a song, the floor shaking.</summary>
    public Action<WaveRun> Started { get; set; }
    /// <summary>All of it is beaten: a prize.</summary>
    public Action<WaveRun> Cleared { get; set; }

    /// <summary>Adds so many of a kind, each with these traits. Gives the wave back, for the next.</summary>
    public Wave With(ICreatureKind kind, int count = 1, params Trait[] traits)
    {
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(traits);
        if (count < 1)
            throw new ArgumentOutOfRangeException(nameof(count), "1 or more");
        Groups.Add(new WaveGroup(kind, count, traits));
        return this;
    }

    /// <summary>How many come in all.</summary>
    public int Count => Groups.Sum(g => g.Count);
}

/// <summary>What a <see cref="WaveBudget"/> may buy.</summary>
/// <param name="Kind">Which: a type or a <see cref="Breed"/>.</param>
/// <param name="Cost">What one costs.</param>
/// <param name="FromWave">The first wave it may be in.</param>
/// <param name="Weight">How often it is picked beside the others.</param>
/// <param name="Traits">What each is given besides its own.</param>
public sealed record WaveChoice(ICreatureKind Kind, int Cost, int FromWave, int Weight, IReadOnlyList<Trait> Traits);

/// <summary>
/// The waves after those a mod listed, picked by the game: each has so many points to spend on the choices, more with every wave.
/// <code>
/// var budget = new WaveBudget(points: 6, grow: 3)
///     .Choice(Game.Enemies[EnemyId.Octorok], 1)
///     .Choice(Game.Enemies[EnemyId.Octorok], 4, 3, 1, Game.Traits.Elite);
/// </code>
/// </summary>
public sealed class WaveBudget
{
    /// <summary>A budget of so many points for the first wave it picks, and so many more for each after it.</summary>
    public WaveBudget(int points = 6, int grow = 3) => (Points, Grow) = (points, grow);

    /// <summary>The first wave's points.</summary>
    public int Points { get; set; }
    /// <summary>What each wave has more than the one before it.</summary>
    public int Grow { get; set; }
    /// <summary>A rule of one's own for the points: told which wave the budget picks (1 the first of them), gives its points. Null: <see cref="Points"/> and <see cref="Grow"/>.</summary>
    public Func<int, int> PointsOf { get; set; }
    /// <summary>Most in one wave, however many points there are.</summary>
    public int MaxCount { get; set; } = 40;
    /// <summary>What may be picked.</summary>
    public IList<WaveChoice> Choices { get; } = new List<WaveChoice>();

    /// <summary>Adds a choice. Gives the budget back, for the next.</summary>
    /// <param name="kind">Which: a type or a <see cref="Breed"/>.</param>
    /// <param name="cost">What one costs, 1 or more.</param>
    /// <param name="fromWave">The first wave of the set it may be in.</param>
    /// <param name="weight">How often it is picked beside the others.</param>
    /// <param name="traits">What each is given besides its own.</param>
    public WaveBudget Choice(ICreatureKind kind, int cost, int fromWave = 1, int weight = 1, params Trait[] traits)
    {
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(traits);
        if (cost < 1)
            throw new ArgumentOutOfRangeException(nameof(cost), "1 or more");
        Choices.Add(new WaveChoice(kind, cost, fromWave, Math.Max(1, weight), traits));
        return this;
    }

    // Which choices wave number `wave` of the set buys, the budget's `mine`th.
    internal List<int> Buy(int wave, int mine)
    {
        int left = PointsOf?.Invoke(mine) ?? Points + Grow * (mine - 1);
        var bought = new List<int>();
        while (bought.Count < MaxCount)
        {
            var can = Enumerable.Range(0, Choices.Count).Where(i => Choices[i].Cost <= left && Choices[i].FromWave <= wave).ToList();
            if (can.Count == 0)
                break;
            int at = Game.Random.Next(can.Sum(i => Choices[i].Weight)), pick = 0;
            while (at >= Choices[can[pick]].Weight)
                at -= Choices[can[pick++]].Weight;
            bought.Add(can[pick]);
            left -= Choices[can[pick]].Cost;
        }
        return bought;
    }
}
