using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Triforge.Modding;

namespace Triforge.Api;

/// <summary>How a quest stands (<see cref="Quest.State"/>).</summary>
public enum QuestState
{
    /// <summary>Not taken on yet.</summary>
    New,
    /// <summary>It goes on.</summary>
    Active,
    /// <summary>Done.</summary>
    Done,
    /// <summary>Failed, or given up.</summary>
    Failed,
}

/// <summary>
/// One step of a quest: what is asked for now. It is over when all its goals are reached (<see cref="Any"/>: one of them); then the next comes.
/// </summary>
public sealed class QuestStep
{
    internal QuestStep(Quest quest, string text) => (Quest, Text) = (quest, text);

    /// <summary>Its quest.</summary>
    public Quest Quest { get; }
    /// <summary>A name for <see cref="Quest.GoTo(string)"/> and other mods; null: none.</summary>
    public string Id { get; set; }
    /// <summary>What the player reads.</summary>
    public string Text { get; set; }
    /// <summary>More of it, for the log; null: nothing.</summary>
    public string Details { get; set; }
    /// <summary>What it asks for. None: the mod's code ends it (<see cref="Finish"/>).</summary>
    public IList<QuestGoal> Goals { get; } = new List<QuestGoal>();
    /// <summary>One goal is enough.</summary>
    public bool Any { get; set; }
    /// <summary>Where the player is shown to; null: nowhere, or where the goals say.</summary>
    public QuestPlace Place { get; set; }
    /// <summary>How long there is for it, frames; null: as long as he likes. Then the quest fails, or <see cref="TimeOver"/> is called.</summary>
    public int? Time { get; set; }
    /// <summary>How long is left, frames; null: no limit.</summary>
    public int? TimeLeft => Time is { } t ? Math.Max(0, t - Quest.StepTime) : null;

    /// <summary>It is asked for from now on: open a door, put someone there.</summary>
    public Action<QuestStep> Started { get; set; }
    /// <summary>Each frame of it, while Link can act.</summary>
    public Action<QuestStep> Updated { get; set; }
    /// <summary>It is over.</summary>
    public Action<QuestStep> Finished { get; set; }
    /// <summary>The time is over; null: the quest fails.</summary>
    public Action<QuestStep> TimeOver { get; set; }
    /// <summary>Which step comes after it, by its <see cref="Id"/>: for a quest that branches. Null, or null back: the next in the list.</summary>
    public Func<QuestStep, string> Next { get; set; }

    /// <summary>It is the one asked for now.</summary>
    public bool IsActive => Quest.State == QuestState.Active && Quest.Current == this;
    /// <summary>It was done.</summary>
    public bool IsDone { get; internal set; }

    /// <summary>One more goal. The step itself, for more.</summary>
    public QuestStep Goal(QuestGoal goal)
    {
        ArgumentNullException.ThrowIfNull(goal);
        goal.Step = this;
        Goals.Add(goal);
        return this;
    }

    /// <summary>Ends it, whatever its goals say.</summary>
    public void Finish()
    {
        if (IsActive)
            QuestRunner.StepOver(this);
    }

    internal bool IsReached => Goals.Count != 0 && (Any ? Goals.Any(g => g.IsDone) : Goals.All(g => g.IsDone || g.Optional) && Goals.Any(g => !g.Optional));
    /// <summary>Its text.</summary>
    public override string ToString() => Text;
}

/// <summary>
/// A quest of a mod's (<see cref="ModContext.AddQuest"/>): steps with goals, and what Link gets for it. The player sees what to do on the HUD, where to
/// go on the map, and all of them in the log (<see cref="QuestLog"/>). It is kept in the game file, and every part of it can be changed, also by other
/// mods and while it goes on.
/// <code>
/// var quest = ctx.AddQuest("shells", "Shells for the fisherman");
/// quest.About = "The fisherman by the lake wants three shells.";
/// var shells = QuestGoal.Own("Shells found", 3);   // shells.Add() where one is picked up
/// quest.Step("Look for shells on the shore", shells);
/// quest.Step("Bring them back", QuestGoal.Reach(QuestPlace.Outdoors(3300, 3400, name: "the fisherman")));
/// quest.Reward(LootThing.Item(ReceiptId.OneHundredRupees));
/// quest.Start();
/// </code>
/// </summary>
public sealed class Quest
{
    internal Quest(Mod mod, string id, string name) => (Mod, Id, Name) = (mod, id, name ?? id);

    internal LootTable Table;

    /// <summary>The mod that added it.</summary>
    public Mod Mod { get; }
    /// <summary>Its name among the mod's.</summary>
    public string Id { get; }
    /// <summary>Its name among all: "MyMod.shells".</summary>
    public string FullId => $"{Mod.Id}.{Id}";
    /// <summary>Its title.</summary>
    public string Name { get; set; }
    /// <summary>What it is about, for the log.</summary>
    public string About { get; set; }
    /// <summary>The heading it stands under in the log ("Main story", "Hunts"); null: the mod's name.</summary>
    public string Group { get; set; }
    /// <summary>Its picture in the log and on the messages; null: none.</summary>
    public ModImage Icon { get; set; }
    /// <summary>The color of its title and its marks.</summary>
    public Color Color { get; set; } = new(0xF2, 0xA5, 0x2B);

    /// <summary>Its steps, in their order. Add, change and take away as you like.</summary>
    public IList<QuestStep> Steps { get; } = new List<QuestStep>();

    /// <summary>One more step.</summary>
    /// <param name="text">What the player reads.</param>
    /// <param name="goals">What it asks for; none: the mod's code ends it.</param>
    public QuestStep Step(string text, params QuestGoal[] goals)
    {
        var step = new QuestStep(this, text);
        foreach (var g in goals)
            step.Goal(g);
        Steps.Add(step);
        return step;
    }

    /// <summary>What Link gets for it, as a loot table: all of it, some of it by chance, or a table of your own.</summary>
    public LootTable Rewards => Table ??= LootRegistry.Instance.Add(Mod, "quest_" + Id, Name);
    /// <summary>Something Link gets for it, for sure. The quest itself, for more.</summary>
    public Quest Reward(LootThing what, int count = 1)
    {
        var e = Rewards.Add(what);
        (e.Always, e.Min, e.Max) = (true, count, count);
        return this;
    }

    // ---- when

    /// <summary>May it be taken on (another one done, an item owned)? Null: always. The log shows it only then.</summary>
    public Func<bool> CanStart { get; set; }
    /// <summary>It begins by itself, as soon as <see cref="CanStart"/> says so.</summary>
    public bool StartsItself { get; set; }
    /// <summary>It can be done again and again.</summary>
    public bool Repeats { get; set; }
    /// <summary>The log lists it while it is still new, for the player to take on there. Else it is not seen before it starts.</summary>
    public bool Offered { get; set; }
    /// <summary>The player can give it up in the log (true).</summary>
    public bool CanGiveUp { get; set; } = true;
    /// <summary>Messages tell of its start, its steps and its end (true).</summary>
    public bool Tells { get; set; } = true;
    /// <summary>What is heard when it is done; null: nothing.</summary>
    public SoundEffect? DoneSound { get; set; } = SoundEffect.Secret;

    /// <summary>It starts.</summary>
    public Action<Quest> Started { get; set; }
    /// <summary>A step is over.</summary>
    public Action<QuestStep> StepDone { get; set; }
    /// <summary>It is done, its rewards given.</summary>
    public Action<Quest> Finished { get; set; }
    /// <summary>It failed.</summary>
    public Action<Quest> FailedTo { get; set; }
    /// <summary>Its rewards are about to be given; false back: the mod gives something itself.</summary>
    public Func<Quest, bool> Rewarding { get; set; }

    // ---- how it stands

    /// <summary>How it stands.</summary>
    public QuestState State { get; internal set; }
    /// <summary>The step asked for now; null: none.</summary>
    public QuestStep Current { get; internal set; }
    /// <summary>How often it was done.</summary>
    public int TimesDone { get; internal set; }
    /// <summary>How long it has gone on, frames of play.</summary>
    public int Time { get; internal set; }
    internal int StepTime;
    /// <summary>The one the HUD shows: the player chooses it in the log. True puts it there.</summary>
    public bool IsTracked { get => QuestRunner.Tracked == this; set { if (value) QuestRunner.Tracked = this; else if (IsTracked) QuestRunner.Tracked = null; } }
    /// <summary>It can start now.</summary>
    public bool IsOpen => QuestRunner.IsOpen(this);

    /// <summary>
    /// Starts it. False: it goes on already, was done and does not repeat, or <see cref="CanStart"/> refuses. Called while the mod loads: every
    /// game file begins with it, once, as soon as <see cref="CanStart"/> lets it.
    /// </summary>
    public bool Start() => QuestRunner.Start(this);
    /// <summary>Goes on with a step, by its <see cref="QuestStep.Id"/>.</summary>
    public void GoTo(string step) => GoTo(Steps.FirstOrDefault(s => s.Id == step) ?? throw new ArgumentException($"{FullId} has no step '{step}'", nameof(step)));
    /// <summary>Goes on with a step.</summary>
    public void GoTo(QuestStep step) => QuestRunner.GoTo(this, step);
    /// <summary>It is done now, with its rewards.</summary>
    public void Finish() => QuestRunner.Finish(this);
    /// <summary>It failed.</summary>
    public void Fail() => QuestRunner.Fail(this);
    /// <summary>As if it had never been: new, nothing counted.</summary>
    public void Reset() => QuestRunner.Reset(this);

    /// <summary>Its full id.</summary>
    public override string ToString() => FullId;
}

/// <summary>The quests of all mods (<c>Game.Quests</c>).</summary>
public sealed class QuestRegistry : IEnumerable<Quest>
{
    internal static QuestRegistry Instance { get; } = new();
    private readonly List<Quest> _all = new();

    private QuestRegistry() { }

    internal Quest Add(Mod mod, string id, string name)
    {
        var q = new Quest(mod, id, name);
        if (Find(q.FullId) != null)
            throw new ArgumentException($"the quest '{q.FullId}' was already added", nameof(id));
        QuestRunner.Install();
        _all.Add(q);
        return q;
    }

    /// <summary>One by its full id ("MyMod.shells"), capitals or not: another mod's too. Null: there is none.</summary>
    public Quest Find(string id) => _all.FirstOrDefault(q => string.Equals(q.FullId, id, StringComparison.OrdinalIgnoreCase));
    /// <summary>The one the HUD shows; null: none.</summary>
    public Quest Tracked { get => QuestRunner.Tracked; set => QuestRunner.Tracked = value; }

    /// <summary>A quest started.</summary>
    public GameEvent<Quest> Started { get; } = new("Quests.Started");
    /// <summary>A step is over.</summary>
    public GameEvent<QuestStep> StepDone { get; } = new("Quests.StepDone");
    /// <summary>A quest is done.</summary>
    public GameEvent<Quest> Finished { get; } = new("Quests.Finished");
    /// <summary>A quest failed.</summary>
    public GameEvent<Quest> Failed { get; } = new("Quests.Failed");

    // ---- how they are shown

    /// <summary>The one tracked is on the HUD (true).</summary>
    public bool ShowsOnHud { get; set; } = true;
    /// <summary>A mark over the place, and an arrow at the picture's edge (true).</summary>
    public bool ShowsWay { get; set; } = true;
    /// <summary>Marks on the world's map (true).</summary>
    public bool ShowsOnMap { get; set; } = true;
    /// <summary>Draws the HUD's part of it in place of the ready one: the painter, the quest, and where it stands (its top right corner).</summary>
    public Action<Presentation.Ui.UiPainter, Quest, Vector2> DrawHud { get; set; }

    /// <summary>Opens the log.</summary>
    public void OpenLog() => ModScreens.Instance.Open(new QuestLog());

    /// <summary>All of them.</summary>
    public IEnumerator<Quest> GetEnumerator() => _all.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
