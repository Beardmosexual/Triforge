using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Triforge.Modding;

namespace Triforge.Api;

/// <summary>A grade of a <see cref="Scoring"/>.</summary>
/// <param name="Name">What it is called: "S", "Gold", "Hero of Hyrule".</param>
/// <param name="From">The share of the most points it takes, 0 to 1.</param>
public readonly record struct ScoreGrade(string Name, double From);

/// <summary>
/// How a fight is scored (<see cref="ModContext.AddScoring"/>): what gives points, and which share of them earns which grade. Give it to waves
/// (<see cref="WaveSet.Scoring"/>) or a room (<see cref="Room.Scoring"/>), or start it by hand for any other fight.
/// <code>
/// var arena = ctx.AddScoring("arena");
/// arena.Rules.Add(ScoreRule.Time(par: 60));
/// arena.Rules.Add(ScoreRule.Hits());
/// arena.Rules.Add(new ScoreRule("No potions", 500, tally => tally.Healed == 0 ? 500 : 0));
/// arena.Finished = card => Game.Link.Rupees += card.Points / 100;
/// </code>
/// </summary>
public sealed class Scoring
{
    internal Scoring(Mod mod, string id) => (Mod, Id, Name) = (mod, id, id);

    /// <summary>The mod that added it.</summary>
    public Mod Mod { get; }
    /// <summary>Its name among the mod's.</summary>
    public string Id { get; }
    /// <summary>Its name among all: "MyMod.arena".</summary>
    public string FullId => $"{Mod.Id}.{Id}";
    /// <summary>A name to show; its id until one is given.</summary>
    public string Name { get; set; }

    /// <summary>What gives points, in the order the results show it. Empty: the usual ones (<see cref="Usual"/>).</summary>
    public IList<ScoreRule> Rules { get; } = new List<ScoreRule>();
    /// <summary>Time (a par of a minute), hits taken, accuracy, combo, weapons used.</summary>
    public static IReadOnlyList<ScoreRule> Usual { get; } = new[] { ScoreRule.Time(60), ScoreRule.Hits(), ScoreRule.Accuracy(), ScoreRule.Combo(), ScoreRule.Variety() };

    /// <summary>The grades, in any order: S from 90%, A from 75%, B from 60%, C from 40%, D, unless changed.</summary>
    public IList<ScoreGrade> Grades { get; } = new List<ScoreGrade> { new("S", 0.9), new("A", 0.75), new("B", 0.6), new("C", 0.4), new("D", 0) };

    /// <summary>Frames a combo waits for its next blow.</summary>
    public int ComboTime { get; set; } = 150;
    /// <summary>A combo ends when Link is hurt.</summary>
    public bool HurtEndsCombo { get; set; } = true;

    /// <summary>A fight scored with it is over: its results.</summary>
    public Action<ScoreCard> Finished { get; set; }

    /// <summary>Its results show by themselves (<see cref="ResultsScreen"/>), this many frames after the fight; null: they do not.</summary>
    public int? ResultsAfter { get; set; }
    /// <summary>Changes the results page before it shows (<see cref="ResultsAfter"/>): its title, more lines, other buttons.</summary>
    public Action<ResultsScreen> Results { get; set; }

    /// <summary>
    /// Starts counting, from nothing. It goes on until <see cref="ScoreRun.Finish"/> or <see cref="ScoreRun.Stop"/>, from room to room too, and stops when Link dies.
    /// </summary>
    /// <param name="fight">Which fight, for the best score of each: "floor 3"; null: they share one.</param>
    public ScoreRun Start(string fight = null) => ScoreRunner.Start(this, fight, null);

    /// <summary>The one going on; null: none.</summary>
    public ScoreRun Running => ScoreRunner.Of(this);

    /// <summary>The best of a fight in the game file played; null: it was never finished.</summary>
    public BestScore? Best(string fight = null) => ScoreRunner.Best(this, fight);

    /// <summary>What a tally is worth, with nothing kept.</summary>
    public ScoreCard Score(FightTally tally, string fight = null)
    {
        ArgumentNullException.ThrowIfNull(tally);
        var lines = new List<ScoreLine>();
        foreach (var r in Rules.Count > 0 ? Rules : (IEnumerable<ScoreRule>)Usual)
        {
            double points = 0;
            string shows = null;
            try { (points, shows) = (r.Points(tally), r.Shows?.Invoke(tally)); }
            catch (Exception ex) { ModLog.Error(Mod, $"api: scoring {FullId}, {r.Name}", ex); }
            lines.Add(new ScoreLine(r.Name, shows, double.IsNaN(points) ? 0 : (int)Math.Round(Math.Clamp(points, 0, r.Most)), r.Most));
        }
        return new ScoreCard(this, fight, tally, lines);
    }

    internal string GradeOf(double share) => Grades.OrderByDescending(g => g.From).FirstOrDefault(g => share >= g.From - 1e-9).Name ?? "";

    /// <summary>Its full id.</summary>
    public override string ToString() => FullId;
}

/// <summary>A fight being scored (<see cref="Scoring.Start"/>). Saved states keep it.</summary>
public sealed class ScoreRun
{
    internal object For;   // the waves or the room it goes with
    internal ScoreRun(Scoring scoring, string fight) => (Scoring, Fight) = (scoring, fight);

    /// <summary>How it is scored.</summary>
    public Scoring Scoring { get; }
    /// <summary>Which fight it was started for; null: none was named.</summary>
    public string Fight { get; }
    /// <summary>What was counted so far.</summary>
    public FightTally Tally { get; internal set; } = new();
    /// <summary>It goes on.</summary>
    public bool IsRunning { get; internal set; } = true;
    /// <summary>Nothing is counted while it is true: a rest, a scene.</summary>
    public bool Paused { get; set; }

    /// <summary>What it would be worth if it were over now.</summary>
    public ScoreCard Card => Scoring.Score(Tally, Fight);

    /// <summary>It is over: its results, kept if they are the best of this fight. Null: it was over already.</summary>
    public ScoreCard Finish() => ScoreRunner.Finish(this);
    /// <summary>Gives it up, with no results.</summary>
    public void Stop() => ScoreRunner.Stop(this);

    /// <summary>Its scoring and what was counted.</summary>
    public override string ToString() => $"{Scoring} {Fight}: {Tally}";
}

/// <summary>One line of the results.</summary>
/// <param name="Name">The rule's name.</param>
/// <param name="Shows">What was reached ("1:05", "85%"); null: nothing to show.</param>
/// <param name="Points">Its points.</param>
/// <param name="Most">The most it gives.</param>
public readonly record struct ScoreLine(string Name, string Shows, int Points, int Most);

/// <summary>The best of a fight in a game file (<see cref="Scoring.Best"/>).</summary>
/// <param name="Points">Its points.</param>
/// <param name="Most">The most there were to get then.</param>
/// <param name="Grade">Its grade.</param>
/// <param name="Time">Frames it lasted.</param>
public readonly record struct BestScore(int Points, int Most, string Grade, int Time);

/// <summary>What a fight is worth.</summary>
public sealed class ScoreCard
{
    internal ScoreCard(Scoring scoring, string fight, FightTally tally, IReadOnlyList<ScoreLine> lines)
    {
        (Scoring, Fight, Tally, Lines) = (scoring, fight, tally, lines);
        (Points, Most) = (lines.Sum(l => l.Points), lines.Sum(l => l.Most));
        Grade = scoring.GradeOf(Share);
        Title = fight;
    }

    /// <summary>How it was scored.</summary>
    public Scoring Scoring { get; }
    /// <summary>Which fight; null: none was named.</summary>
    public string Fight { get; }
    internal string Title { get; set; }   // the fight as it is written on the page of the results
    /// <summary>What was counted.</summary>
    public FightTally Tally { get; }
    /// <summary>The points, rule by rule.</summary>
    public IReadOnlyList<ScoreLine> Lines { get; }
    /// <summary>All the points.</summary>
    public int Points { get; }
    /// <summary>The most there were to get.</summary>
    public int Most { get; }
    /// <summary>The share of them reached, 0 to 1.</summary>
    public double Share => Most == 0 ? 0 : (double)Points / Most;
    /// <summary>The grade.</summary>
    public string Grade { get; }
    /// <summary>It is finished and better than any before in this game file.</summary>
    public bool IsBest { get; internal set; }
    /// <summary>It is finished: the best there was before it; null: it was the first, or is not finished.</summary>
    public BestScore? BestBefore { get; internal set; }

    /// <summary>"A, 6540 of 8000".</summary>
    public override string ToString() => $"{Grade}, {Points} of {Most}";
}

/// <summary>A fight that was scored is over (<see cref="EventHub.WorldEvents.FightScored"/>).</summary>
/// <param name="Card">Its results.</param>
public readonly record struct ScoreArgs(ScoreCard Card);

/// <summary>Every scoring the mods made (<c>Game.Scorings</c>).</summary>
public sealed class ScoringRegistry : IEnumerable<Scoring>
{
    internal static ScoringRegistry Instance { get; } = new();
    private readonly List<Scoring> _all = new();
    private ScoringRegistry() { }

    /// <summary>One by its full id ("MyMod.arena"), capitals or not; null: there is none.</summary>
    public Scoring Find(string fullId) => _all.FirstOrDefault(s => string.Equals(s.FullId, fullId, StringComparison.OrdinalIgnoreCase));

    /// <summary>The fights being scored now.</summary>
    public IReadOnlyList<ScoreRun> Running => ScoreRunner.All;

    internal Scoring Add(Mod mod, string id)
    {
        var s = new Scoring(mod, id);
        if (Find(s.FullId) != null)
            throw new ArgumentException($"the scoring '{s.FullId}' was already added");
        _all.Add(s);
        return s;
    }

    /// <summary>All of them.</summary>
    public IEnumerator<Scoring> GetEnumerator() => _all.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
