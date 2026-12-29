using System;

namespace Triforge.Api;

/// <summary>
/// What can be put in the world as a creature: a type (<see cref="CreatureType"/>: the game's Octorok, a mod's Slime) or one made of a type
/// and traits (<see cref="Breed"/>). For what takes either.
/// </summary>
public interface ICreatureKind
{
    /// <summary>A name to show.</summary>
    string Name { get; }

    /// <summary>Puts one in the world at a place (world pixels); null when no sprite slot is left. <paramref name="onReady"/> runs once it is set up.</summary>
    Sprite Spawn(int x, int y, Action<Sprite> onReady = null);
}
