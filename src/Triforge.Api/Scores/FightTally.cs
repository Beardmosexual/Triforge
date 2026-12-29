using System;
using System.Collections.Generic;
using System.Linq;

namespace Triforge.Api;

/// <summary>What is counted of a fight as it goes on (<see cref="ScoreRun.Tally"/>). Saved states keep it.</summary>
public sealed class FightTally
{
    internal readonly Dictionary<string, int> With = new(), Own = new();
    internal int ComboLeft;

    internal FightTally() { }

    /// <summary>Frames it lasted; menus, texts and the ways through doors don't count (60 are a second).</summary>
    public int Time { get; internal set; }
    /// <summary>How many times Link lost health.</summary>
    public int HitsTaken { get; internal set; }
    /// <summary>How much he lost, in eighths of a heart.</summary>
    public int DamageTaken { get; internal set; }
    /// <summary>How much he got back, in eighths of a heart.</summary>
    public int Healed { get; internal set; }
    /// <summary>How many shots his shield stopped.</summary>
    public int Blocked { get; internal set; }

    /// <summary>His attacks: each swing of the sword or the hammer, each arrow, bomb, rod's shot, boomerang, hookshot, spell or pinch of powder. Not what he throws.</summary>
    public int Attacks { get; internal set; }
    /// <summary>How many of them reached an enemy.</summary>
    public int AttacksLanded { get; internal set; }
    /// <summary>The share of his attacks that reached an enemy, 0 to 1; 1 before the first.</summary>
    public double Accuracy => Attacks == 0 ? 1 : Math.Min(1, (double)AttacksLanded / Attacks);

    /// <summary>Blows that reached an enemy: a spin among three of them is three.</summary>
    public int Blows { get; internal set; }
    /// <summary>The health enemies lost, whoever hurt them.</summary>
    public int DamageDealt { get; internal set; }
    /// <summary>The blows of the combo going on: it ends when Link is hurt, or too long after the last (<see cref="Scoring.ComboTime"/>).</summary>
    public int Combo { get; internal set; }
    /// <summary>The longest combo.</summary>
    public int BestCombo { get; internal set; }

    /// <summary>Enemies beaten that Link had hit.</summary>
    public int Beaten { get; internal set; }
    /// <summary>Enemies beaten that he never hit: by one another, by a trap.</summary>
    public int BeatenByOthers { get; internal set; }

    /// <summary>What he hit enemies with, and how many times: "Sword", "Hammer", "Thrown", or a <see cref="Weapon"/>'s name.</summary>
    public IReadOnlyDictionary<string, int> Weapons => With;

    /// <summary>A mod's own count, 0 until it adds to it.</summary>
    public int Get(string name) => Own.GetValueOrDefault(name);
    /// <summary>Adds to a mod's own count: chests opened, secrets, style.</summary>
    public void Add(string name, int count = 1) => Own[name ?? throw new ArgumentNullException(nameof(name))] = Get(name) + count;
    /// <summary>The names of the mods' own counts.</summary>
    public IEnumerable<string> Names => Own.Keys;

    /// <summary>The time as "1:05".</summary>
    public string TimeText => $"{Time / 3600}:{Time / 60 % 60:00}";

    // ---- saved states

    internal sealed record Kept(int[] N, Dictionary<string, int> With, Dictionary<string, int> Own);
    internal Kept Keep() => new(new[] { Time, HitsTaken, DamageTaken, Healed, Blocked, Attacks, AttacksLanded, Blows, DamageDealt, Combo, BestCombo, ComboLeft, Beaten, BeatenByOthers },
                                new(With), new(Own));

    internal static FightTally From(Kept k)
    {
        var n = k.N;
        var t = new FightTally
        {
            Time = n[0], HitsTaken = n[1], DamageTaken = n[2], Healed = n[3], Blocked = n[4], Attacks = n[5], AttacksLanded = n[6], Blows = n[7],
            DamageDealt = n[8], Combo = n[9], BestCombo = n[10], ComboLeft = n[11], Beaten = n[12], BeatenByOthers = n[13],
        };
        foreach (var (name, v) in k.With) t.With[name] = v;
        foreach (var (name, v) in k.Own) t.Own[name] = v;
        return t;
    }

    /// <summary>The main numbers, for a log.</summary>
    public override string ToString() => $"{TimeText}, hit {HitsTaken} times, {AttacksLanded} of {Attacks} attacks landed, best combo {BestCombo}, {Beaten} beaten with {string.Join(", ", With.Select(w => $"{w.Key} {w.Value}"))}";
}
