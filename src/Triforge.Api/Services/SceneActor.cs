using System;
using Triforge.ZeldaGame;

namespace Triforge.Api;

/// <summary>A sign that pops up over somebody's head in a scene (<see cref="Cutscene.Emote(SceneActor, SceneEmote, int)"/>).</summary>
public enum SceneEmote
{
    /// <summary>An exclamation mark.</summary>
    Surprise,
    /// <summary>A question mark.</summary>
    Question,
    /// <summary>A note.</summary>
    Music,
    /// <summary>A heart.</summary>
    Heart,
    /// <summary>Anger.</summary>
    Anger,
    /// <summary>A drop of sweat.</summary>
    Sweat,
    /// <summary>Three dots.</summary>
    Silence,
    /// <summary>Asleep.</summary>
    Sleep,
}

/// <summary>
/// Somebody who plays in a <see cref="Cutscene"/>: Link (<see cref="Link"/>), one of the game's people, a companion, any sprite, or a thing
/// of the mod's own (<see cref="Own"/>). A <see cref="Person"/>, a <see cref="Companion"/> and a <see cref="Sprite"/> can be given as they are;
/// one who only comes in the scene is given by a function (<see cref="Of(Func{Person})"/>), asked when his step begins.
/// </summary>
public sealed class SceneActor
{
    private readonly Func<Part> _part;
    private Part _last;

    // What can be done to him, whoever he is.
    private sealed class Part
    {
        public object Who;
        public Func<(int X, int Y)> At;
        public Action<int, int> Put;
        public Action<Facing> Face;
        public Action<bool, int> Lead;   // (this frame he is the scene's: walking, so high)
        public Action Hold;              // (this frame he waits for the scene)
        public int Head = 12;            // his head's top, above his place
    }

    private SceneActor(Func<Part> part) => _part = part;

    // He may go in the middle of a scene (an enemy beaten, one of the people of a room Link left): nothing is done to him then, and he is
    // where he was last.
    private Part Now => _part() is not { } p ? null : _last?.Who == p.Who ? _last : _last = p;
    private (int X, int Y) _place;

    /// <summary>Link himself. He walks as the player walks him: with walls, on his own legs.</summary>
    public static SceneActor Link { get; } = new(() => new Part
    {
        Who = PlayerCharacter.Instance, At = () => (PlayerCharacter.Instance.X, PlayerCharacter.Instance.Y), Head = 6,
        Put = (x, y) => (PlayerCharacter.Instance.X, PlayerCharacter.Instance.Y) = (x, y),
        Face = f => PlayerCharacter.Instance.Facing = f,
    });

    internal bool IsLink => this == Link;

    /// <summary>One of the game's people, or one with a look of the mod's own.</summary>
    public static SceneActor Of(Func<Person> who)
    {
        ArgumentNullException.ThrowIfNull(who);
        return new(() => who() is { Exists: true } p ? new Part
        {
            Who = p, At = () => (p.X, p.Y), Put = (x, y) => (p.X, p.Y) = (x, y), Face = p.Face,
            Lead = (walking, high) =>
            {
                p.Stay();
                (p.S.Led, p.S.LedZ) = (walking ? 2 : 1, high);
            },
        } : null);
    }

    /// <summary>A companion of Link's. Once a scene has moved him he waits where it put him, until it is over (<see cref="Cutscene.Release"/>: sooner).</summary>
    public static SceneActor Of(Func<Companion> who)
    {
        ArgumentNullException.ThrowIfNull(who);
        return new(() => who() is { } c ? new Part
        {
            Who = c, At = () => (c.X, c.Y), Put = (x, y) => (c.X, c.Y) = (x, y), Face = f => c.Facing = f,
            Lead = (walking, high) => (c.S.Led, c.S.Seen, c.S.Walking, c.Z) = (2, true, walking, high),
            Hold = () => (c.S.Led, c.S.Walking, c.Z) = (2, false, 0),
        } : null);
    }

    /// <summary>Any sprite: it is put where the scene has it, and goes on with its own ways besides (hold it, or give it a behavior that does nothing).</summary>
    public static SceneActor Of(Func<Sprite> who)
    {
        ArgumentNullException.ThrowIfNull(who);
        return new(() => who() is { Exists: true } s ? new Part
        {
            Who = s, At = () => (s.X, s.Y), Put = (x, y) => (s.X, s.Y) = (x, y), Face = f => s.Facing = f, Lead = (_, high) => s.Z = high,
        } : null);
    }

    /// <summary>A thing the mod draws itself: a boat, a cloud, a falling star.</summary>
    /// <param name="at">Where it is, world pixels.</param>
    /// <param name="put">Puts it there.</param>
    /// <param name="face">Turns it; null: it cannot turn.</param>
    /// <param name="lead">Told each frame the scene moves it: it is walking, and how high it is. Null: nothing.</param>
    public static SceneActor Own(Func<(int X, int Y)> at, Action<int, int> put, Action<Facing> face = null, Action<bool, int> lead = null)
    {
        ArgumentNullException.ThrowIfNull(at);
        ArgumentNullException.ThrowIfNull(put);
        var part = new Part { Who = at, At = at, Put = put, Face = face, Lead = lead };
        return new(() => part);
    }

    /// <summary>One of the game's people as he is.</summary>
    public static implicit operator SceneActor(Person who) => Of(() => who);
    /// <summary>A companion as he is.</summary>
    public static implicit operator SceneActor(Companion who) => Of(() => who);
    /// <summary>A sprite as it is.</summary>
    public static implicit operator SceneActor(Sprite who) => Of(() => who);
    /// <summary>Link.</summary>
    public static implicit operator SceneActor(PlayerCharacter who) => Link;

    /// <summary>He is there now.</summary>
    public bool IsThere => _part() != null;
    /// <summary>Where he is, world pixels (his top left); once he is gone: where he was.</summary>
    public (int X, int Y) Place => Now is { } p ? _place = p.At() : _place;
    /// <summary>The middle of his body.</summary>
    internal (int X, int Y) Middle => Place is var (x, y) ? (x + 8, y + (IsLink ? 12 : 8)) : default;
    internal (int X, int Y) Top => Place is var (x, y) ? (x + 8, y - (_last?.Head ?? 12)) : default;
    internal void Put(int x, int y)
    {
        if (Now is not { } p)
            return;
        p.Put(x, y);
        _place = (x, y);
    }
    internal void Face(Facing facing) => Now?.Face?.Invoke(facing);
    internal bool Is(SceneActor other) => this == other || _part()?.Who is { } who && Equals(who, other._part()?.Who);
    internal void Hold() => _part()?.Hold?.Invoke();
    internal void Lead(bool walking, int high = 0) => Now?.Lead?.Invoke(walking, high);
}
