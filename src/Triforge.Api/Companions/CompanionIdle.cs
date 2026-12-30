using System;

namespace Triforge.Api;

/// <summary>
/// Something a companion does while there is nothing to do: Link stands still, or he was told to wait, and no enemy is about. A companion does what is
/// in his <see cref="Companion.Idles"/>, one thing after the other with a rest between; with none there he just stands. The ready ones are made of the
/// same parts as one of your own:
/// <code>
/// var bram = ctx.AddCompanion("bram", "Bram");
/// bram.Idles.Add(CompanionIdle.Stroll with { Chance = 3 });          // three times as often as the others
/// bram.Idles.Add(CompanionIdle.LookAround);
/// bram.Idles.Add(new CompanionIdle("sing")                            // one of your own
/// {
///     When = me =&gt; me.Health == me.MaxHealth,
///     Frames = (120, 240),
///     Started = me =&gt; Game.Sound.PlayEffect(SoundEffect.Fairy),
///     Does = (me, frame) =&gt; { me.Facing = frame / 16 % 2 == 0 ? Facing.Left : Facing.Right; return true; },
/// });
/// </code>
/// </summary>
public sealed record CompanionIdle(string Name)
{
    /// <summary>He may do it now; null: always.</summary>
    public Func<Companion, bool> When { get; init; }
    /// <summary>How often he picks it, against the others' (1): 3 is three times as often, 0 never by himself.</summary>
    public double Chance { get; init; } = 1;
    /// <summary>It lasts so many frames, by chance between the two (60 to 180).</summary>
    public (int Least, int Most) Frames { get; init; } = (60, 180);
    /// <summary>What he does in each frame of it, counted from 0. False: he is done with it. Null: he stands there.</summary>
    public Func<Companion, int, bool> Does { get; init; }
    /// <summary>He begins with it.</summary>
    public Action<Companion> Started { get; init; }
    /// <summary>He is done with it, or was called away.</summary>
    public Action<Companion> Ended { get; init; }
    /// <summary>Drawn over him meanwhile, each frame.</summary>
    public Action<Companion> Draw { get; init; }

    // ---- ready ones

    /// <summary>He walks slowly to a place nearby, no farther than <see cref="Companion.Strays"/>: never into water, down a ledge or into a pit.</summary>
    public static CompanionIdle Stroll { get; } = new("Stroll") { Frames = (240, 240), Does = CompanionIdles.Stroll };
    /// <summary>He looks one way, then another.</summary>
    public static CompanionIdle LookAround { get; } = new("LookAround") { Frames = (120, 200), Does = CompanionIdles.LookAround };
    /// <summary>He looks at Link.</summary>
    public static CompanionIdle LookAtLink { get; } = new("LookAtLink") { Frames = (90, 180), Does = CompanionIdles.LookAtLink };
    /// <summary>He hops on the spot, twice.</summary>
    public static CompanionIdle Hop { get; } = new("Hop") { Frames = (40, 40), Does = CompanionIdles.Hop };
    /// <summary>He goes to another companion nearby and the two look at each other.</summary>
    public static CompanionIdle Chat { get; } = new("Chat") { Frames = (240, 360), When = CompanionIdles.HasFriend, Does = CompanionIdles.Chat };
    /// <summary>He nods off where he stands.</summary>
    public static CompanionIdle Nap { get; } = new("Nap") { Frames = (360, 600), Chance = 0.5, Does = CompanionIdles.Nap, Draw = CompanionIdles.DrawNap };
}
