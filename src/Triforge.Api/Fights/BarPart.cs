using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;

namespace Triforge.Api;

/// <summary>Where a part of a health bar stands (<see cref="BarPart.Side"/>).</summary>
public enum BarSide
{
    /// <summary>Over the bar.</summary>
    Above,
    /// <summary>At its left.</summary>
    Before,
    /// <summary>At its right.</summary>
    After,
    /// <summary>Under the bar.</summary>
    Below,
}

/// <summary>One thing a part shows: a picture, a text, or both.</summary>
public readonly record struct BarMark
{
    /// <summary>A picture.</summary>
    /// <param name="image">The picture, of any size: it is drawn as high as the others (<see cref="FightIcons"/> has some).</param>
    /// <param name="frame">Which of its frames.</param>
    public BarMark(ModImage image, int frame = 0) => (Image, Frame) = (image, frame);
    /// <summary>A text.</summary>
    /// <param name="text">What it says.</param>
    /// <param name="color">Its color; null: white.</param>
    public BarMark(string text, Color? color = null) => (Text, Color) = (text, color);

    /// <summary>The picture; null: none.</summary>
    public ModImage Image { get; init; }
    /// <summary>The picture's frame.</summary>
    public int Frame { get; init; }
    /// <summary>The text; null: none.</summary>
    public string Text { get; init; }
    /// <summary>The text's color; null: white.</summary>
    public Color? Color { get; init; }
    /// <summary>A number at the picture's corner, from 2 up: how many times over.</summary>
    public int Count { get; init; }
    /// <summary>How much of its time is left, 1 to 0: a line under the picture that gets shorter; null: none.</summary>
    public double? Left { get; init; }
    /// <summary>The line is green for something good, red for something bad.</summary>
    public bool IsGood { get; init; }
}

/// <summary>
/// Something shown beside the health in <see cref="HealthBars"/>: the ready ones are made by the methods here, a mod's own by the constructor. A
/// bar shows none until they are added to <see cref="HealthBars.Parts"/>.
/// <code>
/// var bars = ctx.AddHealthBars("bars");
/// bars.Show = BarsFor.All;
/// bars.Parts.Add(BarPart.Name());
/// bars.Parts.Add(BarPart.Effects());
/// bars.Parts.Add(new BarPart("prize", BarSide.After, s =&gt; s.Kind == ActorKind.Boss ? new BarMark(FightIcons.Skull) : null));
/// </code>
/// </summary>
public sealed class BarPart
{
    private readonly Func<Sprite, IEnumerable<BarMark>> _marks;

    /// <summary>A part of a mod's own that shows any number of things.</summary>
    /// <param name="id">A name for it, to find it again (<see cref="HealthBars.Part"/>).</param>
    /// <param name="side">Where it stands.</param>
    /// <param name="marks">What it shows for a sprite, asked at every picture drawn: it only reads.</param>
    public BarPart(string id, BarSide side, Func<Sprite, IEnumerable<BarMark>> marks) =>
        (Id, Side, _marks) = (id ?? throw new ArgumentNullException(nameof(id)), side, marks ?? throw new ArgumentNullException(nameof(marks)));

    /// <summary>A part of a mod's own that shows one thing, or nothing (null).</summary>
    public BarPart(string id, BarSide side, Func<Sprite, BarMark?> mark) : this(id, side, One(mark)) { }

    private static Func<Sprite, IEnumerable<BarMark>> One(Func<Sprite, BarMark?> mark)
    {
        ArgumentNullException.ThrowIfNull(mark);
        return s => mark(s) is { } m ? new[] { m } : Array.Empty<BarMark>();
    }

    /// <summary>Its name.</summary>
    public string Id { get; }
    /// <summary>Where it stands.</summary>
    public BarSide Side { get; set; }
    /// <summary>For which sprites it shows; null: all that have a bar.</summary>
    public Func<Sprite, bool> Which { get; set; }

    internal IEnumerable<BarMark> MarksOf(Sprite s) => Which == null || Which(s) ? _marks(s) ?? Array.Empty<BarMark>() : Array.Empty<BarMark>();

    /// <summary>Its name (<see cref="Sprite.Title"/>: with its traits).</summary>
    /// <param name="color">The text's color; null: white.</param>
    /// <param name="name">Another name for it; null: its title.</param>
    public static BarPart Name(Color? color = null, Func<Sprite, string> name = null) =>
        new("name", BarSide.Above, s => (name == null ? s.Title : name(s)) is { Length: > 0 } t ? new BarMark(t, color) : (BarMark?)null);

    /// <summary>The symbols of its elements: of its traits' <see cref="Trait.Element"/>, each shown as its <see cref="Element.Icon"/>.</summary>
    public static BarPart Elements() =>
        new("elements", BarSide.Before, s => s.Traits.Select(t => t.Element).Where(e => e != null).Distinct().Select(e => Icon(e.Icon, e.Name)));

    /// <summary>The pictures of its traits that have one (<see cref="Trait.Icon"/>), as the crown of the elite; not those shown by their element.</summary>
    public static BarPart TraitIcons() =>
        new("traits", BarSide.Before, s => s.Traits.Where(t => t.Icon != null).Select(t => new BarMark(t.Icon)));

    /// <summary>A crown on the elite.</summary>
    /// <param name="who">Who gets it; null: those with the trait <see cref="TraitRegistry.Elite"/>.</param>
    public static BarPart Crown(Func<Sprite, bool> who = null) =>
        new("crown", BarSide.Before, s => (who == null ? s.Traits.Has(TraitRegistry.Instance.Elite) : who(s)) ? new BarMark(FightIcons.Crown) : (BarMark?)null);

    /// <summary>A banner in the color of its team.</summary>
    /// <param name="team">The color of a sprite's team (0xAABBGGRR); null: it has none.</param>
    public static BarPart Banner(Func<Sprite, uint?> team)
    {
        ArgumentNullException.ThrowIfNull(team);
        return new("banner", BarSide.Before, s => team(s) is { } color ? new BarMark(FightIcons.Banner(color)) : (BarMark?)null);
    }

    /// <summary>The effects on it (<see cref="Creature.Statuses"/>), each with the time it has left: its <see cref="StatusEffect.Icon"/>.</summary>
    /// <param name="good">Those that help it (<see cref="StatusEffect.IsGood"/>).</param>
    /// <param name="bad">Those that don't.</param>
    public static BarPart Effects(bool good = true, bool bad = true) =>
        new("effects", BarSide.Below, s => s.Statuses.Where(st => st.Effect.IsGood ? good : bad).Select(st => Icon(st.Effect.Icon ?? st.Effect.Element?.Icon, st.Effect.Name) with
        {
            Count = st.Stacks, Left = st.Length <= 0 ? null : Math.Clamp((double)st.Left / st.Length, 0, 1), IsGood = st.Effect.IsGood,
        }));

    /// <summary>Its health in numbers: "6", or "6/12" with <paramref name="most"/>.</summary>
    public static BarPart Health(bool most = false) =>
        new("health", BarSide.After, s => new BarMark(most ? $"{s.Health}/{s.MaxHealth}" : $"{s.Health}"));

    // (one without a picture: its first letter)
    private static BarMark Icon(ModImage icon, string name) => icon != null ? new BarMark(icon) : new BarMark(string.IsNullOrEmpty(name) ? "?" : name[..1]);

    /// <summary>Its name.</summary>
    public override string ToString() => Id;
}
