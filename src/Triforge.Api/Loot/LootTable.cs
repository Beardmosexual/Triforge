using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Modding;

namespace Triforge.Api;

/// <summary>One line of a loot table: what it gives, how likely, and how many.</summary>
public sealed class LootEntry
{
    internal LootEntry(LootTable table, string id, LootThing what, LootTable from, double weight) => (Table, Id, What, From, Weight) = (table, id, what, from, weight);

    /// <summary>The table it is in.</summary>
    public LootTable Table { get; }
    /// <summary>Its name in the table, kept in save states: never changed once the mod is out.</summary>
    public string Id { get; }
    /// <summary>What it gives; null: nothing, or <see cref="From"/>.</summary>
    public LootThing What { get; set; }
    /// <summary>Another table to draw from instead; null: none.</summary>
    public LootTable From { get; set; }
    /// <summary>How likely it is among the others: with 3 it comes three times as often as with 1.</summary>
    public double Weight { get; set; }
    /// <summary>How likely it is, worked out each time; null: <see cref="Weight"/>.</summary>
    public Func<LootRoll, double> WeightFor { get; set; }
    /// <summary>What is added to its weight each time the table was drawn from and this did not come, until it comes: so that nobody waits forever.</summary>
    public double Grows { get; set; }
    /// <summary>True: it comes every time, on top of what is drawn. <see cref="Chance"/> still counts.</summary>
    public bool Always { get; set; }
    /// <summary>Of 1: how often it really comes once it is its turn.</summary>
    public double Chance { get; set; } = 1;
    /// <summary>How many, at least.</summary>
    public int Min { get; set; } = 1;
    /// <summary>How many, at most.</summary>
    public int Max { get; set; } = 1;
    /// <summary>How many, worked out each time; null: from <see cref="Min"/> to <see cref="Max"/>.</summary>
    public Func<LootRoll, int> CountFor { get; set; }
    /// <summary>How rare it is, for how it shows and for luck.</summary>
    public LootRarity Rarity { get; set; } = LootRarity.Common;
    /// <summary>Only then can it come; null: always.</summary>
    public Func<LootRoll, bool> When { get; set; }
    /// <summary>How often it can come at most in a game file, or until <see cref="LootTable.Reset"/>; null: without end.</summary>
    public int? Most { get; set; }
    /// <summary>How often it came so far.</summary>
    public int Given => LootRunner.Count(this).Given;
    /// <summary>How often it was passed over since it last came.</summary>
    public int Missed => LootRunner.Count(this).Missed;

    /// <summary>Its table and its name.</summary>
    public override string ToString() => $"{Table}/{Id}";
}

/// <summary>
/// What may come out of something, by chance (<see cref="ModContext.AddLootTable"/>): fill it with <see cref="Add(LootThing, double, string)"/>, then say where it counts with
/// <see cref="On"/>, or draw from it yourself with <see cref="Drop(int, int, int?)"/> and <see cref="Give"/>. Any mod may change any table (<c>Game.Loot.Find</c>).
/// <code>
/// var loot = ctx.AddLootTable("soldiers");
/// loot.Nothing = 5;
/// loot.Add(SpriteId.Heart, 3);
/// loot.Add(LootThing.Item(ReceiptId.Boomerang), 0.2).Rarity = LootRarity.Rare;
/// loot.On(LootSource.Enemy, r =&gt; r.Sprite.Name.Contains("Soldier"));
/// </code>
/// </summary>
public sealed class LootTable
{
    internal readonly List<LootRule> RuleList = new();

    internal LootTable(Mod mod, string id, string name) => (Mod, Id, Name) = (mod, id, name ?? id);

    /// <summary>The mod that added it.</summary>
    public Mod Mod { get; }
    /// <summary>Its name among the mod's.</summary>
    public string Id { get; }
    /// <summary>Its name among all: "MyMod.soldiers".</summary>
    public string FullId => $"{Mod.Id}.{Id}";
    /// <summary>Its name to show.</summary>
    public string Name { get; set; }
    /// <summary>What it may give. Add, take out and change as you like.</summary>
    public IList<LootEntry> Entries { get; } = new List<LootEntry>();
    /// <summary>How many times it is drawn from.</summary>
    public int Rolls { get; set; } = 1;
    /// <summary>How many times, worked out each time; null: <see cref="Rolls"/>.</summary>
    public Func<LootRoll, int> RollsFor { get; set; }
    /// <summary>How likely it is that a draw gives nothing, as an entry's weight.</summary>
    public double Nothing { get; set; }
    /// <summary>True: nothing comes twice of the same draws.</summary>
    public bool Distinct { get; set; }
    /// <summary>
    /// How lucky Link is: the weight of an entry of rank 1 is multiplied by this, of rank 2 by it twice, and so on. Null: 1, plus what his perks add
    /// (<see cref="LootRegistry.Luck"/>).
    /// </summary>
    public Func<LootRoll, double> Luck { get; set; }
    /// <summary>How long it lies there, frames; null: as long as Link is around.</summary>
    public int? Lasts { get; set; }
    /// <summary>True: it still lies there when Link comes back, until he picks it up or the game ends.</summary>
    public bool Stays { get; set; }
    /// <summary>True: its name is written over it as Link comes near.</summary>
    public bool ShowsName { get; set; } = true;
    /// <summary>Its drawing on the ground, in place of the ready one; null: the ready one.</summary>
    public Action<LootOnGround> Draw { get; set; }
    /// <summary>Whether Link may pick it up now; null: always.</summary>
    public Func<LootOnGround, bool> CanTake { get; set; }
    /// <summary>It was drawn from: change <see cref="LootRoll.Got"/> before it falls out. After it <see cref="LootRegistry.Rolled"/> is raised.</summary>
    public Action<LootRoll> Rolled { get; set; }
    /// <summary>Link got something of it.</summary>
    public Action<LootGot> Taken { get; set; }
    /// <summary>Where it counts by itself.</summary>
    public IReadOnlyList<LootRule> Rules => RuleList;

    /// <summary>Adds something.</summary>
    /// <param name="what">What (<see cref="LootThing"/>).</param>
    /// <param name="weight">How likely among the others.</param>
    /// <param name="id">Its name in the table; null: its number. Give one if you may put others before it later.</param>
    public LootEntry Add(LootThing what, double weight = 1, string id = null)
    {
        ArgumentNullException.ThrowIfNull(what);
        return Add(what, null, weight, id);
    }
    /// <summary>Adds one of the game's pickups.</summary>
    /// <param name="pickup">Which: a heart, a rupee, a fairy...</param>
    /// <param name="weight">How likely among the others.</param>
    /// <param name="id">Its name in the table; null: its number.</param>
    public LootEntry Add(SpriteId pickup, double weight = 1, string id = null) => Add(LootThing.Pickup(pickup), weight, id);
    /// <summary>Adds another table, drawn from when its turn comes.</summary>
    /// <param name="table">Which.</param>
    /// <param name="weight">How likely among the others.</param>
    /// <param name="id">Its name in the table; null: its number.</param>
    public LootEntry Add(LootTable table, double weight = 1, string id = null)
    {
        ArgumentNullException.ThrowIfNull(table);
        return Add(null, table, weight, id);
    }

    private LootEntry Add(LootThing what, LootTable from, double weight, string id)
    {
        for (int n = Entries.Count; id == null; n++)   // (its number, or the next one free after some were taken out)
            if (Entry(n.ToString()) == null)
                id = n.ToString();
        if (Entry(id) != null)
            throw new ArgumentException($"{FullId} has an entry '{id}' already");
        var e = new LootEntry(this, id, what, from, weight);
        Entries.Add(e);
        return e;
    }

    /// <summary>An entry by its name; null: there is none.</summary>
    public LootEntry Entry(string id) => Entries.FirstOrDefault(e => e.Id == id);

    /// <summary>From now on it is drawn from by itself whenever that happens.</summary>
    /// <param name="source">What it comes out of. Several may be joined: <c>LootSource.Pot | LootSource.Bush</c>.</param>
    /// <param name="when">Only then: which enemy, which room...; null: each time.</param>
    /// <param name="replaces">True: in place of what the game would give there; false: on top of it. Keys always stay.</param>
    /// <returns>The rule; <see cref="LootRule.Remove"/> ends it.</returns>
    public LootRule On(LootSource source, Func<LootRoll, bool> when = null, bool replaces = false)
    {
        LootRunner.Install();
        var rule = new LootRule(this, source) { When = when, Replaces = replaces };
        RuleList.Add(rule);
        LootRunner.Changed();
        return rule;
    }

    /// <summary>Draws from it, and nothing more: do with it what you like.</summary>
    /// <param name="random">The dice; null: <c>Game.Random</c>.</param>
    public LootRoll Roll(GameRandom random = null) => LootRunner.Roll(this, LootRunner.At(LootSource.None), random);
    /// <summary>Draws from it, and what comes falls out there.</summary>
    /// <param name="x">Where, x (world pixels).</param>
    /// <param name="y">Where, y.</param>
    /// <param name="floor">The floor; null: Link's.</param>
    public LootRoll Drop(int x, int y, int? floor = null) => LootRunner.Drop(LootRunner.Roll(this, LootRunner.At(LootSource.None) with { X = x, Y = y, Floor = floor ?? Game.Link.Floor }, null));
    /// <summary>Draws from it, and Link gets it straight away.</summary>
    public LootRoll Give() => LootRunner.Give(LootRunner.Roll(this, LootRunner.At(LootSource.None), null));

    /// <summary>Forgets how often each entry came and was passed over: for a new run.</summary>
    public void Reset() => LootRunner.Reset(this);

    /// <summary>Its full id.</summary>
    public override string ToString() => FullId;
}

/// <summary>What loot comes out of.</summary>
[Flags]
public enum LootSource
{
    /// <summary>Nothing: a mod drew from the table itself.</summary>
    None = 0,
    /// <summary>An enemy beaten.</summary>
    Enemy = 1,
    /// <summary>A boss beaten.</summary>
    Boss = 2,
    /// <summary>A pot.</summary>
    Pot = 4,
    /// <summary>A bush, of either world.</summary>
    Bush = 8,
    /// <summary>Tall grass cut.</summary>
    Grass = 16,
    /// <summary>A rock, small or big.</summary>
    Rock = 32,
    /// <summary>A chest. In its place comes only what a chest can hold, and only for rupees, hearts, bombs and arrows, unless <see cref="LootRule.AnyChest"/>.</summary>
    Chest = 64,
    /// <summary>The ground dug with the shovel.</summary>
    Digging = 128,
    /// <summary>A wave won (<see cref="WaveSet"/>).</summary>
    Wave = 256,
    /// <summary>All waves won.</summary>
    Waves = 512,
    /// <summary>A room of a type of its own won (<see cref="RoomType"/>).</summary>
    Room = 1024,
}

/// <summary>Where a loot table counts by itself (<see cref="LootTable.On"/>).</summary>
public sealed class LootRule
{
    internal LootRule(LootTable table, LootSource source) => (Table, Source) = (table, source);
    /// <summary>Its table.</summary>
    public LootTable Table { get; }
    /// <summary>What it comes out of.</summary>
    public LootSource Source { get; }
    /// <summary>Only then; null: each time. It only looks: it may be asked more than once.</summary>
    public Func<LootRoll, bool> When { get; set; }
    /// <summary>In place of what the game would give; keys always stay.</summary>
    public bool Replaces { get; set; }
    /// <summary>For chests with <see cref="Replaces"/>: also in place of the items one needs, so the game may no longer be won. Off as made.</summary>
    public bool AnyChest { get; set; }
    /// <summary>Off for now.</summary>
    public bool Paused { get; set; }
    /// <summary>Ends it.</summary>
    public void Remove()
    {
        Table.RuleList.Remove(this);
        LootRunner.Changed();
    }
}

/// <summary>One thing that came out of a table.</summary>
public sealed class LootGot
{
    /// <summary>One thing, to be added to <see cref="LootRoll.Got"/>.</summary>
    /// <param name="entry">Of which entry.</param>
    /// <param name="count">How many.</param>
    public LootGot(LootEntry entry, int count = 1)
    {
        ArgumentNullException.ThrowIfNull(entry);
        (Entry, Count, Rarity) = (entry, count, entry.Rarity ?? LootRarity.Common);
    }
    /// <summary>Its entry.</summary>
    public LootEntry Entry { get; }
    /// <summary>What it is.</summary>
    public LootThing What => Entry.What;
    /// <summary>How many.</summary>
    public int Count { get; set; }
    /// <summary>How rare.</summary>
    public LootRarity Rarity { get; set; }
    /// <summary>What it came out of.</summary>
    public LootSource Source { get; internal set; }
    /// <summary>Its name, with how many if there are more.</summary>
    public string Name => Count > 1 ? $"{What?.Name} x{Count}" : What?.Name;
    /// <summary>Its name.</summary>
    public override string ToString() => Name;
}

/// <summary>A draw from a loot table: what it came out of, and what came.</summary>
public sealed record LootRoll
{
    internal LootRoll() { }
    /// <summary>The table.</summary>
    public LootTable Table { get; internal init; }
    /// <summary>What it came out of.</summary>
    public LootSource Source { get; internal init; }
    /// <summary>The enemy beaten; null: something else.</summary>
    public Sprite Sprite { get; internal init; }
    /// <summary>The wave won; null: something else.</summary>
    public WaveRun Wave { get; internal init; }
    /// <summary>What the game would have given, from a chest; null: something else.</summary>
    public ReceiptId? Item { get; internal init; }
    /// <summary>The room; null outdoors.</summary>
    public Room Room { get; internal init; }
    /// <summary>The overworld area; null indoors.</summary>
    public Area Area { get; internal init; }
    /// <summary>The dungeon; null outside of one.</summary>
    public Dungeon Dungeon { get; internal init; }
    /// <summary>Where, x (world pixels).</summary>
    public int X { get; internal init; }
    /// <summary>Where, y.</summary>
    public int Y { get; internal init; }
    /// <summary>The floor.</summary>
    public int Floor { get; internal init; }
    /// <summary>The dice, for what is worked out: the same in a recording.</summary>
    public GameRandom Random { get; internal init; }
    /// <summary>What came. Change it in <see cref="LootTable.Rolled"/> or <see cref="LootRegistry.Rolled"/>.</summary>
    public IList<LootGot> Got { get; internal init; } = new List<LootGot>();
}

/// <summary>Something that came out of a table and lies on the ground.</summary>
public sealed class LootOnGround
{
    internal double Xd, Yd, StepX, StepY, Rise;
    internal int Bounces;
    internal int Place;

    internal LootOnGround(LootTable table, LootGot got) => (Table, Got) = (table, got);
    /// <summary>The table it came out of.</summary>
    public LootTable Table { get; }
    /// <summary>What it is.</summary>
    public LootGot Got { get; }
    /// <summary>Where, x of its middle (world pixels).</summary>
    public int X { get => (int)Math.Round(Xd); set => Xd = value; }
    /// <summary>Where, y of its foot.</summary>
    public int Y { get => (int)Math.Round(Yd); set => Yd = value; }
    /// <summary>How high it is over the ground.</summary>
    public double Z { get; set; }
    /// <summary>The floor.</summary>
    public int Floor { get; set; }
    /// <summary>For how long it has been there, frames.</summary>
    public int Age { get; internal set; }
    /// <summary>For how much longer it is there, frames; null: without end.</summary>
    public int? Left { get; set; }
    /// <summary>It is still there.</summary>
    public bool Exists { get; internal set; } = true;
    /// <summary>Its picture as it lies there.</summary>
    public ModImage Picture => Got.What?.Picture ?? LootPictures.Bag;

    /// <summary>Link gets it now.</summary>
    public void Take() => LootRunner.Take(this);
    /// <summary>It is gone.</summary>
    public void Remove() => LootRunner.Remove(this);
    /// <summary>Draws it as the ready drawing does: for a <see cref="LootTable.Draw"/> that adds something.</summary>
    public void DrawReady() => LootRunner.DrawReady(this);
}

/// <summary>The loot tables of all mods (<c>Game.Loot</c>).</summary>
public sealed class LootRegistry : IEnumerable<LootTable>
{
    internal static LootRegistry Instance { get; } = new();
    private readonly List<LootTable> _all = new();
    private LootRegistry() { }

    /// <summary>What perks add to luck in all tables: 0 as without any (<see cref="LootTable.Luck"/>).</summary>
    public PerkNumber Luck { get; } = PerkRegistry.Instance.Add(null, "lootLuck", "Luck with loot", 0);
    /// <summary>What lies on the ground now.</summary>
    public IReadOnlyList<LootOnGround> OnGround => LootRunner.OnGround;
    /// <summary>A table by its full id ("MyMod.soldiers"), capitals or not; null: there is none.</summary>
    public LootTable Find(string fullId) => _all.FirstOrDefault(t => string.Equals(t.FullId, fullId, StringComparison.OrdinalIgnoreCase));
    /// <summary>A table was drawn from, of any mod: what came may still be changed.</summary>
    public GameEvent<LootRoll> Rolled { get; } = new("Loot.Rolled");
    /// <summary>Link got something of a table.</summary>
    public GameEvent<LootGot> Taken { get; } = new("Loot.Taken");

    internal LootTable Add(Mod mod, string id, string name)
    {
        var t = new LootTable(mod, id, name);
        if (Find(t.FullId) != null)
            throw new ArgumentException($"the loot table '{t.FullId}' was already added");
        _all.Add(t);
        return t;
    }

    /// <summary>Every table.</summary>
    public IEnumerator<LootTable> GetEnumerator() => _all.GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
