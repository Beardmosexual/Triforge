using System;

namespace Triforge.Api;

/// <summary>
/// One thing a <see cref="Scoring"/> gives points for: a ready one (<see cref="Time"/>, <see cref="Hits"/>...) or a mod's own:
/// <code>
/// var brave = new ScoreRule("No potions", 500, tally => tally.Healed == 0 ? 500 : 0);
/// </code>
/// </summary>
public sealed class ScoreRule
{
    /// <summary>A rule of a mod's own.</summary>
    /// <param name="name">Its name on the results.</param>
    /// <param name="most">The most points it gives.</param>
    /// <param name="points">The points for a fight, kept between 0 and <paramref name="most"/>.</param>
    /// <param name="shows">What the results show beside its name ("1:05"); null: nothing.</param>
    public ScoreRule(string name, int most, Func<FightTally, double> points, Func<FightTally, string> shows = null)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Most = most >= 0 ? most : throw new ArgumentOutOfRangeException(nameof(most), "0 or more");
        Points = points ?? throw new ArgumentNullException(nameof(points));
        Shows = shows;
    }

    /// <summary>Its name on the results.</summary>
    public string Name { get; set; }
    /// <summary>The most points it gives.</summary>
    public int Most { get; }
    /// <summary>The points for a fight.</summary>
    public Func<FightTally, double> Points { get; }
    /// <summary>What the results show beside its name; null: nothing.</summary>
    public Func<FightTally, string> Shows { get; }

    /// <summary>All the points up to <paramref name="par"/> seconds, fewer and fewer after it, none from <paramref name="last"/> on (three times the par unless given).</summary>
    public static ScoreRule Time(double par, double? last = null, int points = 2000)
    {
        double end = last ?? par * 3;
        if (par < 0 || end <= par)
            throw new ArgumentOutOfRangeException(nameof(last), "later than the par");
        return new("Time", points, t => points * (end - t.Time / 60.0) / (end - par), t => t.TimeText);
    }

    /// <summary>All the points for not being hurt once; each time takes <paramref name="each"/> away.</summary>
    public static ScoreRule Hits(int points = 2000, int each = 250) => new("Hits taken", points, t => points - (double)each * t.HitsTaken, t => $"{t.HitsTaken}");
    /// <summary>All the points for not losing any health; each heart lost takes <paramref name="eachHeart"/> away.</summary>
    public static ScoreRule Damage(int points = 2000, int eachHeart = 200) => new("Hearts lost", points, t => points - eachHeart * t.DamageTaken / 8.0, t => $"{t.DamageTaken / 8.0:0.#}");
    /// <summary>The share of the attacks that reached an enemy; none without an attack.</summary>
    public static ScoreRule Accuracy(int points = 1500) => new("Accuracy", points, t => t.Attacks == 0 ? 0 : points * t.Accuracy, t => t.Attacks == 0 ? "-" : $"{t.Accuracy * 100:0}%");
    /// <summary>All the points for a combo of <paramref name="blows"/>, a share of them for a shorter one.</summary>
    public static ScoreRule Combo(int blows = 10, int points = 1500) => new("Best combo", points, t => (double)points * t.BestCombo / Math.Max(1, blows), t => $"{t.BestCombo}");
    /// <summary>All the points for <paramref name="count"/> shots stopped by the shield, a share of them for fewer.</summary>
    public static ScoreRule Blocks(int count = 5, int points = 500) => new("Shots blocked", points, t => (double)points * t.Blocked / Math.Max(1, count), t => $"{t.Blocked}");
    /// <summary>All the points for hitting with <paramref name="weapons"/> different weapons, a share of them for fewer.</summary>
    public static ScoreRule Variety(int weapons = 4, int points = 1000) => new("Weapons used", points, t => (double)points * t.Weapons.Count / Math.Max(1, weapons), t => $"{t.Weapons.Count}");
    /// <summary>All the points for beating <paramref name="count"/> enemies, a share of them for fewer.</summary>
    public static ScoreRule Beaten(int count, int points = 1000) => new("Enemies beaten", points, t => (double)points * t.Beaten / Math.Max(1, count), t => $"{t.Beaten}");
    /// <summary>All the points for <paramref name="count"/> of a mod's own count (<see cref="FightTally.Add"/>), a share of them for fewer.</summary>
    public static ScoreRule Count(string name, string counted, int count, int points = 500) => new(name, points, t => (double)points * t.Get(counted) / Math.Max(1, count), t => $"{t.Get(counted)}");

    /// <summary>Its name and its most points.</summary>
    public override string ToString() => $"{Name} ({Most})";
}
