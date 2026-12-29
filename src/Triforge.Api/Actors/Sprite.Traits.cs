using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace Triforge.Api;

public abstract partial class Sprite
{
    private TraitSet _traits;

    /// <summary>
    /// Its traits (<see cref="Trait"/>): to add, take away and ask for at any time, also right after it was spawned. They last as long as it
    /// does, and are kept in save states.
    /// <code>
    /// var sprite = Game.Actors.Enemies.First();
    /// sprite.Traits.Add(Game.Traits.Flying, Game.Traits.Ice);
    /// if (sprite.Traits.Has(Game.Traits.Elite))
    ///     sprite.PrizePack = 7;
    /// </code>
    /// </summary>
    public TraitSet Traits => _traits ??= new TraitSet(this);

    /// <summary>The breed it is of (<see cref="Api.Breed"/>); null: only its type.</summary>
    public Breed Breed => TraitRunner.Any && Exists ? TraitRunner.At(Slot)?.Breed : null;

    /// <summary>Its name to show: its breed's, else its traits' and its type's ("Huge Fire Octorok").</summary>
    public string Title => Breed?.Name ?? TraitSet.TitleOf(Traits, Type);

    /// <summary>What it can do: what its type can (<see cref="CreatureType.Abilities"/>), with what its traits give and take.</summary>
    public Abilities Abilities => TraitRunner.Any && Exists ? TraitRunner.AbilitiesOf(Slot, CreatureType.Abilities) : CreatureType.Abilities;

    internal override double TraitScale => TraitRunner.Any && Exists ? TraitRunner.At(Slot)?.Scale ?? 1 : 1;
}

/// <summary>The traits of one sprite (<see cref="Sprite.Traits"/>), in the order they were given.</summary>
public sealed class TraitSet : IReadOnlyCollection<Trait>
{
    private readonly Sprite _sprite;
    internal TraitSet(Sprite sprite) => _sprite = sprite;

    private IReadOnlyList<Trait> Own => TraitRunner.Any && _sprite.Exists ? TraitRunner.At(_sprite.Slot)?.Own ?? (IReadOnlyList<Trait>)Array.Empty<Trait>() : Array.Empty<Trait>();

    /// <summary>How many it has.</summary>
    public int Count => Own.Count;

    /// <summary>Gives it these; one it has already is left out. Nothing for a sprite that is gone.</summary>
    public void Add(params Trait[] traits)
    {
        ArgumentNullException.ThrowIfNull(traits);
        if (traits.Any(t => t == null))
            throw new ArgumentException("no trait may be null", nameof(traits));
        if (_sprite.Exists)
            TraitRunner.Change(_sprite, own => own.AddRange(traits.Distinct().Where(t => !own.Contains(t))));
    }

    /// <summary>Takes one away; false: it had none such (one that only comes with another goes with that one).</summary>
    public bool Remove(Trait trait)
    {
        if (!Own.Contains(trait))
            return false;
        TraitRunner.Change(_sprite, own => own.Remove(trait));
        return true;
    }

    /// <summary>Takes all away.</summary>
    public void Clear()
    {
        if (Count > 0)
            TraitRunner.Change(_sprite, own => own.Clear());
    }

    /// <summary>It has it, by itself or with another that includes it.</summary>
    public bool Has(Trait trait)
    {
        var all = new List<Trait>();
        foreach (var t in Own)
            t.Collect(all);
        return all.Contains(trait);
    }

    /// <summary>The same by its full id: "fire", "MyMod.ghostly".</summary>
    public bool Has(string fullId) => TraitRegistry.Instance.Find(fullId) is { } t && Has(t);

    internal static string TitleOf(IEnumerable<Trait> traits, ActorType type)
    {
        string name = type.Name;
        if (type is ModActorType)
            name = name[(name.IndexOf('.') + 1)..];   // (its id without the mod's)
        return string.Join(' ', traits.Select(t => t.Name).Where(n => !string.IsNullOrEmpty(n)).Append(name));
    }

    /// <summary>Each of them.</summary>
    public IEnumerator<Trait> GetEnumerator() => Own.ToList().GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
