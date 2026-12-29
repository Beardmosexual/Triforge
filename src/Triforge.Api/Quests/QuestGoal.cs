using System;
using System.Linq;

namespace Triforge.Api;

/// <summary>
/// What a step of a quest asks for (<see cref="QuestStep.Goals"/>), counted up to <see cref="Needed"/>. There are ready ones for what the game
/// tells; <see cref="On{T}"/> counts any event, <see cref="When"/> looks each frame, <see cref="Own"/> is counted by the mod's code. Or derive from it.
/// <code>
/// var quest = ctx.AddQuest("bats");
/// quest.Step("Clear the cave", QuestGoal.Beat(Game.Enemies[EnemyId.Keese], 5));
/// quest.Step("Be back with 100 rupees", QuestGoal.When("Carry 100 rupees", () => Game.Link.Rupees, 100));
/// </code>
/// </summary>
public class QuestGoal
{
    /// <summary>A goal the mod counts itself.</summary>
    /// <param name="text">What the player reads; null: the step's own text says it all.</param>
    /// <param name="needed">How many.</param>
    public QuestGoal(string text, int needed = 1) => (Text, Needed) = (text, Math.Max(1, needed));

    private int _has;
    private Func<int> _now;

    /// <summary>The step it is of; null: of none yet.</summary>
    public QuestStep Step { get; internal set; }
    /// <summary>What the player reads.</summary>
    public string Text { get; set; }
    /// <summary>How many are needed.</summary>
    public int Needed { get; set; }
    /// <summary>How many there are. Set, it can finish the step.</summary>
    public int Has
    {
        get => _has;
        set
        {
            value = Math.Clamp(value, 0, Math.Max(1, Needed));
            if (value == _has)
                return;
            _has = value;
            QuestRunner.Changed(this);
        }
    }
    internal void Put(int has) => _has = has;
    /// <summary>It is reached.</summary>
    public bool IsDone => Has >= Needed;
    /// <summary>It is asked for now: its quest goes on, and this is its step.</summary>
    public bool IsActive => Step is { IsActive: true };
    /// <summary>It is no must: the step ends without it.</summary>
    public bool Optional { get; set; }
    /// <summary>It is not shown until it is reached.</summary>
    public bool Hidden { get; set; }
    /// <summary>Where to go for it; null: the step's (<see cref="QuestStep.Place"/>).</summary>
    public QuestPlace Place { get; set; }
    /// <summary>What it says of how far it is; null: "3 / 5", nothing for a single one.</summary>
    public Func<QuestGoal, string> Shows { get; set; }

    /// <summary>So many more, while it is asked for. Any other time it does nothing, so call it whenever the thing happens.</summary>
    public void Add(int count = 1)
    {
        if (IsActive)
            Has += count;
    }

    /// <summary>Each frame it is asked for, while Link can act.</summary>
    protected internal virtual void OnFrame()
    {
        if (_now != null)
            Has = _now();
    }
    /// <summary>It is asked for from now on.</summary>
    protected internal virtual void OnStarted() { }

    // ---- ready ones

    /// <summary>Counted by the mod's code: <see cref="Add"/> or <see cref="Has"/>.</summary>
    public static QuestGoal Own(string text, int needed = 1) => new(text, needed);

    /// <summary>How many there are is asked each frame: it goes down again too.</summary>
    /// <param name="text">What the player reads.</param>
    /// <param name="now">How many there are now.</param>
    /// <param name="needed">How many are needed.</param>
    public static QuestGoal When(string text, Func<int> now, int needed = 1) => new(text, needed) { _now = now ?? throw new ArgumentNullException(nameof(now)) };
    /// <summary>Reached once this is so.</summary>
    public static QuestGoal When(string text, Func<bool> now)
    {
        ArgumentNullException.ThrowIfNull(now);
        return When(text, () => now() ? 1 : 0);
    }

    /// <summary>Counts an event of the game's or of any mod's.</summary>
    /// <param name="text">What the player reads.</param>
    /// <param name="what">The event.</param>
    /// <param name="which">Does this one count? Null: each.</param>
    /// <param name="needed">How many.</param>
    public static QuestGoal On<T>(string text, GameEvent<T> what, Func<T, bool> which = null, int needed = 1)
    {
        ArgumentNullException.ThrowIfNull(what);
        var goal = new QuestGoal(text, needed);
        what.Subscribe(a =>
        {
            if (goal.IsActive && (which == null || which(a)))
                goal.Add();
        });
        return goal;
    }

    /// <summary>So many of an enemy beaten; null: of any.</summary>
    /// <param name="who">Which.</param>
    /// <param name="count">How many.</param>
    /// <param name="text">What the player reads; null: "Beat" and its name.</param>
    /// <param name="which">Does this one count (where, with what)? Null: each.</param>
    public static QuestGoal Beat(ICreatureKind who, int count = 1, string text = null, Func<Sprite, bool> which = null) =>
        On(text ?? $"Beat {(who == null ? "enemies" : who.Name)}", EventHub.Instance.Sprites.Died,
            a => a.Sprite != null && PerkRunner.IsFoe(a.Sprite) && (who == null || QuestRunner.Is(a.Sprite, who)) && (which == null || which(a.Sprite)), count);

    /// <summary>A boss beaten.</summary>
    public static QuestGoal BeatBoss(BossId boss, string text = null) => On(text ?? $"Beat {boss}", EventHub.Instance.Bosses.Defeated, a => a.Id == boss);

    /// <summary>Link gets an item, wherever from.</summary>
    public static QuestGoal Get(ReceiptId item, int count = 1, string text = null) =>
        On(text ?? $"Find {LootThing.Item(item).Name}", EventHub.Instance.Player.ItemReceived, a => a.Item == item, count);

    /// <summary>Link has an item of a mod's, now or later.</summary>
    public static QuestGoal Have(ModItemType item, string text = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        return When(text ?? $"Find {item.Name.Trim()}", () => ModItemRegistry.Instance.Owned.Contains(item));
    }

    /// <summary>Link comes to a place, which is also where the player is shown to.</summary>
    /// <param name="place">Where.</param>
    /// <param name="text">What the player reads; null: "Go to" and its name.</param>
    /// <param name="near">How near, pixels.</param>
    public static QuestGoal Reach(QuestPlace place, string text = null, int near = 24)
    {
        ArgumentNullException.ThrowIfNull(place);
        var goal = When(text ?? $"Go to {place.Name ?? "the place"}", () => place.IsNear(near));
        goal.Place = place;
        return goal;
    }

    /// <summary>Waves beaten to the last (<see cref="WaveSet"/>).</summary>
    public static QuestGoal Win(WaveSet waves, string text = null, int count = 1) =>
        On(text ?? "Win the fight", EventHub.Instance.World.WavesCleared, a => a.Run.Waves == waves, count);

    /// <summary>A fight scored with this share of the points at least, 0 to 1 (<see cref="Scoring"/>).</summary>
    public static QuestGoal Score(Scoring scoring, double share, string text) =>
        On(text, EventHub.Instance.World.FightScored, a => a.Card.Scoring == scoring && a.Card.Share >= share);

    /// <summary>Another quest is done, now or before.</summary>
    public static QuestGoal Finish(Quest quest, string text = null)
    {
        ArgumentNullException.ThrowIfNull(quest);
        return When(text ?? quest.Name, () => quest.TimesDone > 0);
    }

    /// <summary>What it says, with how far it is.</summary>
    public override string ToString() =>
        Shows != null ? Shows(this) : Needed > 1 ? $"{Text}  {Has} / {Needed}".Trim() : Text ?? "";
}

/// <summary>Where the player is shown to: a mark over the place, an arrow at the edge of the picture, a mark on the world's map.</summary>
public sealed class QuestPlace
{
    private QuestPlace() { }
    private int _x, _y;
    private Func<IPlaced> _who;

    /// <summary>What the place is called; null: nothing.</summary>
    public string Name { get; set; }
    /// <summary>The room it is in; null: outdoors.</summary>
    public RoomId? Room { get; private set; }
    /// <summary>The world it is in: true the dark one, false the light one, null either.</summary>
    public bool? DarkWorld { get; private set; }
    /// <summary>For a place indoors, or in a world of a mod's: where the map shows it, and where the arrow leads while Link is outdoors. Null: nowhere.</summary>
    public QuestPlace Outside { get; set; }

    /// <summary>A place outdoors, world pixels.</summary>
    public static QuestPlace Outdoors(int x, int y, bool darkWorld = false, string name = null) => new() { _x = x, _y = y, DarkWorld = darkWorld, Name = name };
    /// <summary>A place in a room, pixels from the room's top left (0 to 511).</summary>
    /// <param name="room">Which room.</param>
    /// <param name="x">From its left.</param>
    /// <param name="y">From its top.</param>
    /// <param name="outside">The door that leads there, outdoors; null: none is shown.</param>
    /// <param name="name">What it is called.</param>
    public static QuestPlace InRoom(RoomId room, int x, int y, QuestPlace outside = null, string name = null) => new() { _x = x, _y = y, Room = room, Outside = outside, Name = name };
    /// <summary>Someone or something, wherever it is now; null: nothing is shown.</summary>
    public static QuestPlace Of(Func<IPlaced> who, string name = null) => new() { _who = who ?? throw new ArgumentNullException(nameof(who)), Name = name };

    /// <summary>Where it is, in the world's pixels, if it is where Link is now (the same room, or the same world outdoors); null: elsewhere.</summary>
    public (int X, int Y)? Here
    {
        get
        {
            if (_who != null)
                return _who() is { } w ? (w.X + 8, w.Y + 8) : null;
            var world = WorldRegistry.Instance;
            if (Room is { } room)
                return world.IsIndoors && world.Room == room ? ((Game.Link.X & ~511) + _x, (Game.Link.Y & ~511) + _y) : null;
            return !world.IsIndoors && (DarkWorld is not { } dark || dark == GameMap.Instance.IsDarkWorld) ? (_x, _y) : null;
        }
    }

    /// <summary>Where the world's map shows it; null: not on this one.</summary>
    public (int X, int Y)? OnMap(bool darkWorld) =>
        _who != null || Room != null ? Outside?.OnMap(darkWorld) : DarkWorld is { } dark && dark != darkWorld ? null : (_x, _y);

    /// <summary>Link is there, so near (pixels).</summary>
    public bool IsNear(int near) => Here is { } at && Math.Abs(at.X - Game.Link.X - 8) <= near && Math.Abs(at.Y - Game.Link.Y - 14) <= near;
}
