using System;
using System.Collections.Generic;

namespace Triforge.Api;

/// <summary>What an enemy is about, as far as those who fight it care.</summary>
public enum EnemyDoing
{
    /// <summary>It goes about, or nothing special.</summary>
    Goes,
    /// <summary>It readies its blow, and everybody can see it.</summary>
    WindsUp,
    /// <summary>It strikes.</summary>
    Strikes,
    /// <summary>It has struck and is open for a moment.</summary>
    Rests,
}

/// <summary>An enemy as a companion's script has it: where it is, how much room it takes, what it does now. All of it is exact.</summary>
public readonly record struct FoeNow
{
    /// <summary>The enemy.</summary>
    public Sprite Sprite { get; init; }
    /// <summary>The room its whole body takes, world pixels.</summary>
    public Box Body { get; init; }
    /// <summary>What it does.</summary>
    public EnemyDoing Doing { get; init; }
    /// <summary>For how many frames the companion has watched it do that.</summary>
    public int For { get; init; }
    /// <summary>How far that blow of it reaches from its body, pixels.</summary>
    public int Reach { get; init; }
    /// <summary>He has taken in what it does: his <see cref="Companion.Reaction"/> is over, and it did not slip by him (<see cref="Companion.Slips"/>).</summary>
    public bool IsNoticed { get; init; }
    /// <summary>Pixels between the companion's body and its body; 0: they touch.</summary>
    public int Far { get; init; }
}

/// <summary>
/// How a companion fights one enemy: called each frame he goes for it and is free to move. It moves him (<see cref="Companion.GoBeside"/>,
/// <see cref="Companion.StepAway"/>, <see cref="Companion.WalkTo"/>, <see cref="Companion.TryAttack"/>) and says true;
/// false: the ready script goes on from there.
/// </summary>
public delegate bool CompanionScript(Companion me, FoeNow foe);

/// <summary>What companions know of one kind of enemy. The game's tricky ones have theirs; change any of it, or add your own.</summary>
public sealed class EnemyGuide
{
    /// <summary>The room its body takes, from its place: x, y, width, height. Null: its hit box. Companions never step into it.</summary>
    public (int X, int Y, int Width, int Height)? Body { get; set; }
    /// <summary>What it does now. Null: it always just goes about.</summary>
    public Func<Sprite, EnemyDoing> Doing { get; set; }
    /// <summary>How far its blow reaches from its body, pixels: the ready script keeps out of that while it winds up and strikes (0: it does not mind).</summary>
    public int Reach { get; set; }
    /// <summary>What of it hurts companions besides its body, now: a ball on a chain, a tail.</summary>
    public Func<Sprite, IEnumerable<Box>> Blows { get; set; }
    /// <summary>How companions fight it; null: by the ready script. A companion's own (<see cref="Companion.Scripts"/>) goes before it.</summary>
    public CompanionScript Script { get; set; }
}

/// <summary>The <see cref="EnemyGuide"/>s of all kinds of enemies (<see cref="CompanionRegistry.Guides"/>).</summary>
public sealed class EnemyGuides
{
    private readonly Dictionary<SpriteId, EnemyGuide> _game = new();
    private readonly Dictionary<ModSpriteType, EnemyGuide> _mods = new();

    internal EnemyGuides() => CompanionFight.Fill(_game);

    /// <summary>That of one of the game's enemies; one that has none yet gets an empty one.</summary>
    public EnemyGuide this[SpriteId kind]
    {
        get => _game.TryGetValue(kind, out var g) ? g : _game[kind] = new EnemyGuide();
        set => _game[kind] = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>That of a mod's own enemy.</summary>
    public EnemyGuide this[ModSpriteType kind]
    {
        get => _mods.TryGetValue(kind ?? throw new ArgumentNullException(nameof(kind)), out var g) ? g : _mods[kind] = new EnemyGuide();
        set => _mods[kind ?? throw new ArgumentNullException(nameof(kind))] = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>That of this one; null: there is none.</summary>
    public EnemyGuide Find(Sprite enemy)
    {
        ArgumentNullException.ThrowIfNull(enemy);
        return enemy.ModType is { } own ? _mods.GetValueOrDefault(own) : _game.GetValueOrDefault(enemy.GameType);
    }
}
