using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Modding;

namespace Triforge.Api;

/// <summary>
/// Something Link takes on his way that makes him better, or just different: a name, a picture, and the <see cref="Parts"/> that do it. A mod adds its own
/// (<see cref="ModContext.AddPerk"/>) and puts it in a set (<see cref="PerkSet"/>), where he gets it by a choice of cards or as a gift.
/// <code>
/// var mood = ctx.AddPerk("mood", "Bad mood");
/// mood.Texts.Add("Few hearts? You hit much harder.");
/// mood.Texts.Add("An even worse mood.");
/// mood.Most = 2;
/// var harder = PerkPart.Times(Game.Perks.Damage, n =&gt; 1 + 0.35 * n);
/// harder.When = _ =&gt; Game.Link.Health &lt;= Game.Link.MaxHealth / 3;
/// mood.Parts.Add(harder);
/// </code>
/// All of it may be changed at any time, by any mod and also while Link has it: his perks do at once what they are now.
/// <code>
/// if (Game.Perks.Find("OtherMod.mood") is { } theirs)
/// {
///     theirs.Most = 5;
///     theirs.Parts.Clear();
///     theirs.Parts.Add(new BlastPart { Radius = n =&gt; 20 + 10 * n });
/// }
/// </code>
/// </summary>
public sealed class Perk
{
    private int _most = 1;

    internal Perk(Mod mod, string id, string name) => (Mod, Id, Name) = (mod, id, name ?? id);

    /// <summary>The mod that added it.</summary>
    public Mod Mod { get; }
    /// <summary>Its name among the mod's.</summary>
    public string Id { get; }
    /// <summary>Its name among all: "MyMod.mood".</summary>
    public string FullId => $"{Mod.Id}.{Id}";

    /// <summary>Its name to show.</summary>
    public string Name { get; set; }
    /// <summary>What its card says: the first for the first time he takes it, the second for the second... After the last, the last again.</summary>
    public IList<string> Texts { get; } = new List<string>();
    /// <summary>The same made up as it is asked for, by the how-manieth time it would be; it goes before <see cref="Texts"/>. Null: those.</summary>
    public Func<int, string> Text { get; set; }
    /// <summary>Its picture on the card, on the HUD and in the item menu; null: a star.</summary>
    public ModImage Icon { get; set; }

    /// <summary>What it does, each part by itself. Add, take out and change them as wanted.</summary>
    public IList<PerkPart> Parts { get; } = new List<PerkPart>();

    /// <summary>How often he can take it: its parts get stronger with each.</summary>
    public int Most { get => _most; set => _most = Math.Max(1, value); }
    /// <summary>How likely it comes among the cards beside the others: 2 is twice as likely as 1; 0: never by chance.</summary>
    public double Weight { get; set; } = 1;
    /// <summary>He must have one of each of these first.</summary>
    public IList<Perk> Needs { get; } = new List<Perk>();
    /// <summary>He does not get it with one of these (and they not with it).</summary>
    public IList<Perk> Excludes { get; } = new List<Perk>();
    /// <summary>The mod's own rule for when it may come; null: always.</summary>
    public Func<PerkSet, bool> CanCome { get; set; }
    /// <summary>What the mod likes to say about it, to sort and find perks by: "rare", "fire"...</summary>
    public ISet<string> Tags { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Draws its moving picture on the card, in place of the big icon: on the area it is given (<see cref="PerkCard.Stage"/>). Null: the icon.
    /// </summary>
    public Action<Presentation.Ui.UiPainter, PerkCard> DrawStage { get; set; }

    /// <summary>The part of that name (<see cref="PerkPart.Id"/>); null: there is none.</summary>
    public PerkPart Part(string id) => Parts.FirstOrDefault(p => p.Id == id);
    /// <summary>Its first part of a kind: <c>perk.Part&lt;BlastPart&gt;()</c>; null: there is none.</summary>
    public T Part<T>() where T : PerkPart => Parts.OfType<T>().FirstOrDefault();

    /// <summary>What is written on the card for the how-manieth time.</summary>
    public string TextFor(int count) => Text != null ? Text(count) ?? "" : Texts.Count == 0 ? "" : Texts[Math.Clamp(count - 1, 0, Texts.Count - 1)];

    /// <summary>
    /// Amounts for the first time, the second, the third... for the parts' numbers; after the last, the last again.
    /// <code>var blast = new BlastPart { Radius = Perk.Steps(24, 32, 48) };</code>
    /// </summary>
    public static Func<int, double> Steps(params double[] amounts)
    {
        if (amounts is not { Length: > 0 })
            throw new ArgumentException("at least one amount", nameof(amounts));
        return n => amounts[Math.Clamp(n - 1, 0, amounts.Length - 1)];
    }

    /// <summary>Its full id.</summary>
    public override string ToString() => FullId;
}

/// <summary>A perk Link has, in one set (<see cref="PerkSet.Owned"/>).</summary>
public sealed class HeldPerk
{
    internal readonly HashSet<PerkPart> Live = new();   // the parts that were started
    internal readonly Dictionary<string, double> Kept = new();

    internal HeldPerk(PerkSet set, Perk perk, int count) => (Set, Perk, Count) = (set, perk, count);

    /// <summary>The set he has it in.</summary>
    public PerkSet Set { get; }
    /// <summary>The perk.</summary>
    public Perk Perk { get; }
    /// <summary>How often he took it.</summary>
    public int Count { get; internal set; }

    /// <summary>
    /// A number a part or a mod keeps for it under a name of its own (0 until it is set). It goes into saved states and with the set into the game file, so a
    /// count to every tenth enemy goes on where it was: <c>held["beaten"]++</c>.
    /// </summary>
    public double this[string name]
    {
        get => Kept.GetValueOrDefault(name);
        set { if (value == 0 || !double.IsFinite(value)) Kept.Remove(name); else Kept[name] = value; }   // (no number: none is kept)
    }

    /// <summary>The perk's full id and how often.</summary>
    public override string ToString() => $"{Perk} x{Count}";
}
