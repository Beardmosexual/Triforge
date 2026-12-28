using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Triforge.Modding;

namespace Triforge.Api;

/// <summary>
/// A kind of creature made of another and of traits: the Huge Flying Fire Octorok (<see cref="ModContext.AddBreed"/>). It keeps its type's code and
/// pictures, and may have a behavior and a look of its own; the others of its type stay as they are.
/// <code>
/// var terror = ctx.AddBreed("terror", Game.Enemies[EnemyId.Octorok], Game.Traits.Huge, Game.Traits.Flying, Game.Traits.Fire);
/// terror.Name = "Terror of the Lake";
/// terror.Behavior = Behaviors.Hunt(14);
/// terror.Spawn(Game.Link.X, Game.Link.Y - 64);
/// </code>
/// </summary>
public sealed class Breed : ICreatureKind
{
    private string _name;
    private readonly List<Trait> _traits;

    internal Breed(Mod mod, string id, CreatureType type, IEnumerable<Trait> traits)
    {
        (Mod, Id, Type) = (mod, id, type);
        _traits = traits.ToList();
    }

    /// <summary>The mod that added it.</summary>
    public Mod Mod { get; }
    /// <summary>Its name among the mod's breeds.</summary>
    public string Id { get; }
    /// <summary>Its name among all: "MyMod.terror".</summary>
    public string FullId => $"{Mod.Id}.{Id}";

    /// <summary>A name to show; until one is given, its traits' names and its type's: "Huge Flying Fire Octorok".</summary>
    public string Name { get => _name ?? TraitSet.TitleOf(_traits, Type); set => _name = value; }

    /// <summary>What it is made of.</summary>
    public CreatureType Type { get; internal set; }

    /// <summary>Its traits, for those that come from then on.</summary>
    public IList<Trait> Traits => _traits;

    /// <summary>What it does instead of its type's behavior, a <see cref="Squad"/> for one; null: as its type.</summary>
    public IBehavior Behavior { get; set; }
    /// <summary>How it looks instead of its type's look; null: as its type.</summary>
    public ILook Look { get; set; }

    /// <summary>One came into the world, set up and with its traits.</summary>
    public Action<Sprite> Spawned { get; set; }

    /// <summary>Those there now.</summary>
    public IEnumerable<Sprite> Instances => Game.Actors.OfType<Sprite>().Where(s => s.Breed == this);

    /// <inheritdoc/>
    public Sprite Spawn(int x, int y, Action<Sprite> onReady = null) => Type.Spawn(x, y, s =>
    {
        MakeOf(s);
        onReady?.Invoke(s);
    });

    /// <summary>Makes a sprite that is already there one of this breed: its traits, its behavior and its look. It must be of the breed's <see cref="Type"/>.</summary>
    public void MakeOf(Sprite sprite)
    {
        ArgumentNullException.ThrowIfNull(sprite);
        if (sprite.Type != Type)
            throw new ArgumentException($"{sprite} is no {Type.Name}", nameof(sprite));
        TraitRunner.SetBreed(sprite, this);
        sprite.Traits.Add(_traits.ToArray());
        if (Spawned != null)
            BehaviorRunner.Safe(sprite, $"breed {FullId} Spawned", () => Spawned(sprite));
    }

    /// <summary>Its full id.</summary>
    public override string ToString() => FullId;
}

/// <summary>Every breed the mods made (<c>Game.Breeds</c>).</summary>
public sealed class BreedRegistry : IEnumerable<Breed>
{
    internal static BreedRegistry Instance { get; } = new();
    private readonly List<Breed> _all = new();
    private BreedRegistry() { }

    /// <summary>A breed by its full id ("MyMod.terror"), capitals or not; null: there is none.</summary>
    public Breed Find(string fullId) => _all.FirstOrDefault(b => string.Equals(b.FullId, fullId, StringComparison.OrdinalIgnoreCase));

    internal Breed Add(Breed breed)
    {
        if (Find(breed.FullId) != null)
            throw new ArgumentException($"the breed '{breed.FullId}' was already added");
        _all.Add(breed);
        return breed;
    }

    /// <summary>All of them.</summary>
    public IEnumerator<Breed> GetEnumerator() => _all.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
