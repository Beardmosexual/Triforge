using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace Triforge.Api;

/// <summary>
/// A companion's class: all that makes a fighter, a tank, a healer, or one that nobody thought of yet. <see cref="Companion.Class"/> gives it to
/// him; after that each of his own can still be changed. Start from a ready one, or from nothing:
/// <code>
/// var paladin = ctx.AddCompanionClass("paladin", CompanionClass.Tank with
/// {
///     Name = "Paladin", MaxHealth = 64, Defense = 0.4,
///     Attributes = new Dictionary&lt;string, double&gt; { ["faith"] = 100 },            // your own, as many as you like
///     Attacks = new[] { CompanionAttack.Heavy(), CompanionAttack.HealingCircle() with { When = me =&gt; me["faith"] &gt;= 50, Started = me =&gt; me["faith"] -= 50 } },
///     Tactics = new[] { CompanionTactic.Lead, CompanionTactic.Flank },
///     Updating = me =&gt; me["faith"] = Math.Min(100, me["faith"] + 0.1),
/// });
/// ctx.AddCompanion("bram", "Bram").Class = paladin;
/// </code>
/// </summary>
public sealed record CompanionClass
{
    /// <summary>Its name, to show.</summary>
    public string Name { get; init; } = "";
    /// <summary>Its name among all, "MyMod.paladin", once <see cref="ModContext.AddCompanionClass"/> added it; else null.</summary>
    public string FullId { get; internal init; }

    // ---- his body

    /// <summary><see cref="Companion.MaxHealth"/>; null: he keeps his own.</summary>
    public int? MaxHealth { get; init; }
    /// <summary><see cref="Companion.Speed"/>; null: he keeps his own.</summary>
    public int? Speed { get; init; }
    /// <summary><see cref="Companion.Defense"/>.</summary>
    public double Defense { get; init; }

    /// <summary>
    /// Numbers of your own that go with it, by any name: mana, strength, rage. What each companion begins with; his own are in
    /// <see cref="Companion.this[string]"/>, for attacks, tactics and scripts to read and change. They are in game files and save states.
    /// </summary>
    public IReadOnlyDictionary<string, double> Attributes { get; init; } = new Dictionary<string, double>();

    // ---- what he does

    /// <summary>His <see cref="Companion.Attacks"/>, the first that can be done first: he gets a copy of each. Null: he keeps his own.</summary>
    public IReadOnlyList<CompanionAttack> Attacks { get; init; }
    /// <summary><see cref="Companion.Strength"/>.</summary>
    public double Strength { get; init; } = 1;
    /// <summary><see cref="Companion.AttackSpeed"/>.</summary>
    public double AttackSpeed { get; init; } = 1;
    /// <summary><see cref="Companion.Tactics"/>: ready ones and your own.</summary>
    public IReadOnlyList<CompanionTactic> Tactics { get; init; } = Array.Empty<CompanionTactic>();
    /// <summary><see cref="Companion.Script"/>: he fights by your code in place of all that is here.</summary>
    public CompanionScript Script { get; init; }
    /// <summary>His scripts for single kinds of enemies (<see cref="Companion.Scripts"/>).</summary>
    public IReadOnlyDictionary<SpriteId, CompanionScript> Scripts { get; init; } = new Dictionary<SpriteId, CompanionScript>();
    /// <summary>Whom he goes for (<see cref="Companion.ChooseFoe"/>); null: he keeps his own.</summary>
    public Func<Companion, IReadOnlyList<Sprite>, Sprite> ChooseFoe { get; init; }
    /// <summary>Each frame of every companion of this class who is up, in a fight or not: for what goes on by itself (mana coming back, an aura).</summary>
    public Action<Companion> Updating { get; init; }

    /// <summary>What he does while there is nothing to do (<see cref="Companion.Idles"/>); null: he keeps his own.</summary>
    public IReadOnlyList<CompanionIdle> Idles { get; init; }

    // ---- where he stands

    /// <summary>He stands so far from the foe he goes for, pixels between their bodies. Null: as near as his weapon wants it.</summary>
    public int? Stands { get; init; }
    /// <summary><see cref="Companion.KeepsClear"/>.</summary>
    public int KeepsClear { get; init; }
    /// <summary><see cref="Companion.StepsBack"/>.</summary>
    public int StepsBack { get; init; } = 14;
    /// <summary><see cref="Companion.Spreads"/>.</summary>
    public int Spreads { get; init; } = 36;
    /// <summary>He goes only for foes so near to Link, pixels. Null: any within his <see cref="Companion.Sight"/>.</summary>
    public int? Guards { get; init; }

    // ---- how clever he is

    /// <summary><see cref="Companion.Reaction"/>.</summary>
    public int Reaction { get; init; } = 14;
    /// <summary><see cref="Companion.Slips"/>.</summary>
    public double Slips { get; init; } = 0.2;

    // ---- how enemies take him

    /// <summary><see cref="Companion.Pull"/>.</summary>
    public int Pull { get; init; }
    /// <summary><see cref="Companion.Threat"/>.</summary>
    public double Threat { get; init; } = 1;

    // ---- ready ones

    /// <summary>A short weapon: close up, from the side or the back, a blow, a step back.</summary>
    public static CompanionClass Fighter { get; } = new() { Name = "Fighter", Tactics = new[] { CompanionTactic.Flank } };
    /// <summary>A long weapon: from the end of its reach.</summary>
    public static CompanionClass Lancer { get; } = new() { Name = "Lancer", Stands = 22, StepsBack = 26, Tactics = new[] { CompanionTactic.Flank } };
    /// <summary>From afar, and farther when somebody comes: a volley when there is time for it, else single arrows.</summary>
    public static CompanionClass Archer { get; } = new()
    {
        Name = "Archer", Stands = 64, StepsBack = 0, Spreads = 48, Tactics = new[] { CompanionTactic.Kite },
        Attacks = new[] { CompanionAttack.Volley(), CompanionAttack.Bow() },
    };
    /// <summary>From afar too: a great spell when there is time for it, else sparks.</summary>
    public static CompanionClass Mage { get; } = new()
    {
        Name = "Mage", Stands = 64, StepsBack = 0, Spreads = 48, Tactics = new[] { CompanionTactic.Kite },
        Attacks = new[] { CompanionAttack.Fireball(), CompanionAttack.IceBlast(), CompanionAttack.Spark() },
    };
    /// <summary>Keeps clear of every enemy and near his friends: a healing circle when several need it, else a healing shot to one.</summary>
    public static CompanionClass Healer { get; } = new()
    {
        Name = "Healer", KeepsClear = 64, Slips = 0.1, Pull = -48, Attacks = new[] { CompanionAttack.HealingCircle(), CompanionAttack.HealingShot() },
    };
    /// <summary>Stays with Link and goes for whoever comes near him, the nearest to Link first.</summary>
    public static CompanionClass Guardian { get; } = new() { Name = "Guardian", StepsBack = 6, Guards = 72, Pull = 16, Spreads = 28 };
    /// <summary>Draws enemies onto himself, leads them away from Link and takes less from each blow; his own come slowly and hit hard.</summary>
    public static CompanionClass Tank { get; } = new()
    {
        Name = "Tank", StepsBack = 0, Pull = 72, Threat = 3, Defense = 0.5, AttackSpeed = 0.7, Slips = 0.35,
        Tactics = new[] { CompanionTactic.Lead }, Attacks = new[] { CompanionAttack.Heavy() },
    };
}

/// <summary>The companions' classes by name (<see cref="CompanionRegistry.Classes"/>): the ready ones ("Fighter") and those of all mods ("MyMod.paladin").</summary>
public sealed class CompanionClasses : IEnumerable<CompanionClass>
{
    private readonly Dictionary<string, CompanionClass> _all = new(StringComparer.OrdinalIgnoreCase);

    internal CompanionClasses()
    {
        foreach (var c in new[] { CompanionClass.Fighter, CompanionClass.Lancer, CompanionClass.Archer, CompanionClass.Mage, CompanionClass.Healer, CompanionClass.Guardian, CompanionClass.Tank })
            _all[c.Name] = c;
    }

    internal CompanionClass Add(Mod mod, string id, CompanionClass made)
    {
        ArgumentNullException.ThrowIfNull(made);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        string full = $"{mod.Id}.{id}";
        if (_all.ContainsKey(full))
            throw new ArgumentException($"the companion class '{full}' was already added", nameof(id));
        return _all[full] = made with { FullId = full, Name = made.Name.Length == 0 ? id : made.Name };
    }

    /// <summary>One by its name. Null: there is none.</summary>
    public CompanionClass Find(string id) => id == null ? null : _all.GetValueOrDefault(id);

    /// <summary>
    /// One by its name; set: another in its place, a changed one of another mod's too (<c>Classes["MyMod.paladin"] = Classes["MyMod.paladin"] with { Pull = 0 }</c>).
    /// Companions who have it already get the new one.
    /// </summary>
    public CompanionClass this[string id]
    {
        get => Find(id) ?? throw new KeyNotFoundException($"no companion class '{id}'");
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            var old = Find(id) ?? throw new KeyNotFoundException($"no companion class '{id}'");
            _all[id] = value;
            foreach (var c in CompanionRegistry.Instance.Where(c => ReferenceEquals(c.Class, old)).ToList())
                c.Class = value;
        }
    }

    /// <summary>All of them.</summary>
    public IEnumerator<CompanionClass> GetEnumerator() => _all.Values.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
