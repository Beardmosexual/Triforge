using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Triforge.Modding;

namespace Triforge.Api;

/// <summary>
/// A number perks can change (<see cref="PerkPart.Times"/>, <see cref="PerkPart.Plus"/>): the harm of Link's blows, his speed, his luck... A mod may add one of its
/// own (<see cref="ModContext.AddPerkNumber"/>), so perks, those of others too, can change something of that mod's.
/// <code>
/// var prices = ctx.AddPerkNumber("prices", 1);
/// int price = (int)(80 * prices.Now);          // a perk may have made it cheaper
/// </code>
/// First all that is added is added to the <see cref="Base"/>, then all that multiplies does, in whatever order the perks came.
/// </summary>
public sealed class PerkNumber
{
    internal PerkNumber(Mod mod, string id, string name, double start) => (Mod, Id, Name, Base) = (mod, id, name, start);

    /// <summary>The mod that added it; null: a ready one.</summary>
    public Mod Mod { get; }
    /// <summary>Its name among the mod's.</summary>
    public string Id { get; }
    /// <summary>Its name among all.</summary>
    public string FullId => Mod == null ? Id : $"{Mod.Id}.{Id}";
    /// <summary>Its name to show.</summary>
    public string Name { get; set; }
    /// <summary>What it is without any perk.</summary>
    public double Base { get; set; }
    /// <summary>What it is now, with all he has.</summary>
    public double Now => PerkRunner.Value(this, null);
    /// <summary>What it is for one blow: also what only counts for that kind of blow (<see cref="NumberPart.Which"/>).</summary>
    public double For(DamageArgs blow) => PerkRunner.Value(this, blow);
    /// <summary>Its full id.</summary>
    public override string ToString() => FullId;
}

/// <summary>The perks of all mods, their sets, and the numbers they change (<c>Game.Perks</c>).</summary>
public sealed class PerkRegistry : IEnumerable<Perk>
{
    internal static PerkRegistry Instance { get; } = new();
    private readonly List<Perk> _all = new();
    private readonly List<PerkSet> _sets = new();
    private readonly List<PerkNumber> _numbers = new();

    private PerkRegistry()
    {
        Damage = Ready("damage", "Damage", 1);
        Luck = Ready("luck", "Luck", 0);
        LuckyDamage = Ready("luckyDamage", "Damage of a lucky blow", 2);
        Push = Ready("push", "Push", 1);
        DamageTaken = Ready("damageTaken", "Damage taken", 1);
        Speed = Ready("speed", "Speed", 1);
        SpinCharge = Ready("spinCharge", "Charging the spin", 1);
        SpinSpeed = Ready("spinSpeed", "Walking while spinning", 0);
        Magic = Ready("magic", "Magic a second", 0);
        Healing = Ready("healing", "Health a second", 0);
        Reach = Ready("reach", "Drawing in", 0);
        ReachSpeed = Ready("reachSpeed", "Drawing in, speed", 2);
    }

    private PerkNumber Ready(string id, string name, double start) => Add(null, id, name, start);

    /// <summary>What Link's blows take, 1 as without perks. What is too little for a whole point is kept for his next blow.</summary>
    public PerkNumber Damage { get; }
    /// <summary>How likely a blow of his is a lucky one: 0 never, 0.1 one in ten.</summary>
    public PerkNumber Luck { get; }
    /// <summary>What a lucky blow takes, by a normal one: 2.</summary>
    public PerkNumber LuckyDamage { get; }
    /// <summary>How long what he strikes flies back, 1 as without perks.</summary>
    public PerkNumber Push { get; }
    /// <summary>What blows against him take, 1 as without perks. Smaller parts than the smallest piece of a heart are kept for the next.</summary>
    public PerkNumber DamageTaken { get; }
    /// <summary>How fast he walks, runs and swims, 1 as without perks.</summary>
    public PerkNumber Speed { get; }
    /// <summary>How fast his spin is ready, 1 as without perks.</summary>
    public PerkNumber SpinCharge { get; }
    /// <summary>How fast he can walk while he spins: 0 not at all, 1 as he walks.</summary>
    public PerkNumber SpinSpeed { get; }
    /// <summary>Magic that comes back each second (128 fills the meter).</summary>
    public PerkNumber Magic { get; }
    /// <summary>Health that comes back each second, eighths of a heart.</summary>
    public PerkNumber Healing { get; }
    /// <summary>From how far off pickups come to him, pixels; 0: they lie where they are.</summary>
    public PerkNumber Reach { get; }
    /// <summary>How fast they come, pixels a frame.</summary>
    public PerkNumber ReachSpeed { get; }

    /// <summary>All the numbers, the ready ones first.</summary>
    public IReadOnlyList<PerkNumber> Numbers => _numbers;
    /// <summary>All the sets.</summary>
    public IReadOnlyList<PerkSet> Sets => _sets;

    /// <summary>A perk by its full id ("MyMod.mood"), capitals or not; null: there is none.</summary>
    public Perk Find(string fullId) => _all.FirstOrDefault(p => Same(p.FullId, fullId));
    /// <summary>A set by its full id; null: there is none.</summary>
    public PerkSet FindSet(string fullId) => _sets.FirstOrDefault(p => Same(p.FullId, fullId));
    /// <summary>A number by its full id ("damage", "MyMod.prices"); null: there is none.</summary>
    public PerkNumber FindNumber(string fullId) => _numbers.FirstOrDefault(p => Same(p.FullId, fullId));

    /// <summary>All he has now, of every set.</summary>
    public IEnumerable<HeldPerk> Owned => _sets.Where(s => s.IsRunning).SelectMany(s => s.Owned).ToArray();

    /// <summary>The set whose cards are up now; null: none.</summary>
    public PerkSet Choosing => _sets.Find(s => s.IsChoosing);

    /// <summary>Cards are about to be offered, of any set: they may be changed, or the whole choice called off.</summary>
    public GameEvent<PerkOfferArgs> Offering { get; } = new("Perks.Offering");
    /// <summary>Link got a perk, chosen or given.</summary>
    public GameEvent<PerkArgs> Taken { get; } = new("Perks.Taken");

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    internal PerkNumber Add(Mod mod, string id, string name, double start)
    {
        var n = new PerkNumber(mod, id, name ?? id, start);
        if (FindNumber(n.FullId) != null)
            throw new ArgumentException($"the number '{n.FullId}' was already added");
        _numbers.Add(n);
        return n;
    }

    internal Perk Add(Mod mod, string id, string name)
    {
        var p = new Perk(mod, id, name);
        if (Find(p.FullId) != null)
            throw new ArgumentException($"the perk '{p.FullId}' was already added");
        _all.Add(p);
        return p;
    }

    internal PerkSet AddSet(ModContext context, string id, string name)
    {
        var s = new PerkSet(context, id, name);
        if (FindSet(s.FullId) != null)
            throw new ArgumentException($"the perk set '{s.FullId}' was already added");
        _sets.Add(s);
        return s;
    }

    /// <summary>Every perk.</summary>
    public IEnumerator<Perk> GetEnumerator() => _all.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>Link got a perk (<see cref="PerkRegistry.Taken"/>).</summary>
/// <param name="Held">The perk, with how often he has it now.</param>
/// <param name="Tag">What the choice was for (<see cref="PerkSet.Offer(string, int?)"/>); null: it was given.</param>
public readonly record struct PerkArgs(HeldPerk Held, string Tag);

/// <summary>Cards about to be offered (<see cref="PerkRegistry.Offering"/>).</summary>
public sealed class PerkOfferArgs
{
    internal PerkOfferArgs(PerkSet set, List<Perk> cards, string tag) => (Set, Cards, Tag) = (set, cards, tag);
    /// <summary>The set that offers.</summary>
    public PerkSet Set { get; }
    /// <summary>The cards from the left: add, take out, put others.</summary>
    public IList<Perk> Cards { get; }
    /// <summary>What the choice is for, as the mod called it; null: nothing said.</summary>
    public string Tag { get; }
    /// <summary>True: no choice comes.</summary>
    public bool Cancel { get; set; }
}
