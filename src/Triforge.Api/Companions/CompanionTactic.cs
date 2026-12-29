using System;

namespace Triforge.Api;

/// <summary>
/// Something a companion tries in a fight beside plain blows. The ready ones are made of the same two parts as one of your own:
/// <code>
/// var bram = ctx.AddCompanion("bram", "Bram");
/// var tank = ctx.AddCompanion("rook", "Rook");
/// var circle = new CompanionTactic("circle") { Does = (me, foe) =&gt; me.Foe != null &amp;&amp; foe.Far &lt; 30 &amp;&amp; me.GoBeside(foe, gap: 20) };
/// var behindTank = new CompanionTactic("behind tank") { Suits = (me, foe, x, y) =&gt; Math.Abs(tank.X - x) + Math.Abs(tank.Y - y) &lt; 32 ? 0 : 40 };
/// bram.Tactics.Add(circle);
/// bram.Tactics.Add(behindTank);
/// </code>
/// </summary>
public sealed record CompanionTactic(string Name)
{
    /// <summary>Asked each frame he is free, before he strikes or goes to his place, in the order of his tactics. True: it moved him, or had him wait.</summary>
    public Func<Companion, FoeNow, bool> Does { get; init; }
    /// <summary>How little a place beside a foe (world pixels) suits him: so many pixels farther he takes it to be. 0: well.</summary>
    public Func<Companion, FoeNow, int, int, int> Suits { get; init; }

    /// <summary>He goes for the back or the side of a foe that is busy with somebody else.</summary>
    public static CompanionTactic Flank { get; } = new("Flank") { Suits = CompanionFight.Flank };
    /// <summary>A foe that comes after him he keeps at a distance, going back as it comes, and hits it from there.</summary>
    public static CompanionTactic Kite { get; } = new("Kite") { Does = CompanionFight.Kite };
    /// <summary>A foe that is after him he leads away from Link.</summary>
    public static CompanionTactic Lead { get; } = new("Lead") { Does = CompanionFight.Lead };
}
