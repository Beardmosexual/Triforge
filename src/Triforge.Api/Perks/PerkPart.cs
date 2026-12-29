using System;
using System.Collections.Generic;
using Triforge.ZeldaGame;

namespace Triforge.Api;

/// <summary>When a part of a perk does its thing (<see cref="BlastPart.At"/> and the others).</summary>
public enum PerkMoment
{
    /// <summary>Link swings his sword, whether he strikes something or not.</summary>
    Swing,
    /// <summary>A blow of his hurts an enemy (not one of a perk's own).</summary>
    Strike,
    /// <summary>An enemy is beaten.</summary>
    Beaten,
    /// <summary>Link loses health to a blow.</summary>
    Hurt,
    /// <summary>He comes into another room or area.</summary>
    Entered,
}

/// <summary>What just happened, for a part of a perk.</summary>
/// <param name="Moment">What.</param>
/// <param name="Who">The enemy it is about; null: none.</param>
/// <param name="X">Where, world pixels: the middle of the enemy, or of Link.</param>
/// <param name="Y">Where.</param>
/// <param name="Blow">The blow, with <see cref="PerkMoment.Strike"/> and <see cref="PerkMoment.Hurt"/>; else null.</param>
public readonly record struct PerkEvent(PerkMoment Moment, Sprite Who, int X, int Y, DamageArgs Blow);

/// <summary>
/// One thing a perk does (<see cref="Perk.Parts"/>). There are ready ones, whose numbers can be set and changed: <see cref="NumberPart"/>, <see cref="BlastPart"/>,
/// <see cref="OrbitPart"/>, <see cref="StatusPart"/>, <see cref="HealPart"/>, <see cref="DecoyPart"/>, <see cref="DashPart"/>, <see cref="BeamPart"/>,
/// <see cref="CatchPart"/>. For all else a mod gives a plain one its code, or makes a class of its own from it.
/// <code>
/// var perk = ctx.AddPerk("gold", "Gold");
/// var gold = new PerkPart("gold");
/// gold.Beaten = (held, foe) =&gt; Game.Link.Rupees += 5 * held.Count;
/// perk.Parts.Add(gold);
/// </code>
/// A part may be in several perks. What it has to remember belongs in the perk Link has (<see cref="HeldPerk"/>), which saved states keep.
/// </summary>
public class PerkPart
{
    /// <summary>One with that name, to find it by (<see cref="Perk.Part(string)"/>).</summary>
    public PerkPart(string id) => Id = id ?? throw new ArgumentNullException(nameof(id));

    /// <summary>Its name within the perk.</summary>
    public string Id { get; set; }
    /// <summary>False: it does nothing, as if it were not there.</summary>
    public bool On { get; set; } = true;
    /// <summary>It only counts while this says so (few hearts, at night, in one dungeon...); null: always. Asked often: it only looks.</summary>
    public Func<HeldPerk, bool> When { get; set; }

    /// <summary>It begins to count: the perk was taken, a state with it was loaded, <see cref="When"/> came true. For a rule of the game it turns.</summary>
    public Action<HeldPerk> Started { get; set; }
    /// <summary>It no longer counts: turn back what <see cref="Started"/> turned.</summary>
    public Action<HeldPerk> Ended { get; set; }
    /// <summary>He took the perk, the first time or once more.</summary>
    public Action<HeldPerk> Taken { get; set; }
    /// <summary>Each frame of the game Link plays, also to draw.</summary>
    public Action<HeldPerk> Updated { get; set; }
    /// <summary>A blow of Link's is about to hurt an enemy: change or cancel it.</summary>
    public Action<HeldPerk, DamageArgs> Striking { get; set; }
    /// <summary>Link is about to be hurt: change or cancel it.</summary>
    public Action<HeldPerk, DamageArgs> Hurting { get; set; }
    /// <summary>An enemy is beaten.</summary>
    public Action<HeldPerk, Sprite> Beaten { get; set; }
    /// <summary>One of the <see cref="PerkMoment"/>s came.</summary>
    public Action<HeldPerk, PerkEvent> Happened { get; set; }

    /// <summary>The same for a class made from this one.</summary>
    protected internal virtual void OnStarted(HeldPerk held) { }
    /// <summary>The same for a class made from this one.</summary>
    protected internal virtual void OnEnded(HeldPerk held) { }
    /// <summary>The same for a class made from this one.</summary>
    protected internal virtual void OnTaken(HeldPerk held) { }
    /// <summary>The same for a class made from this one.</summary>
    protected internal virtual void OnUpdated(HeldPerk held) { }
    /// <summary>The same for a class made from this one.</summary>
    protected internal virtual void OnStriking(HeldPerk held, DamageArgs blow) { }
    /// <summary>The same for a class made from this one.</summary>
    protected internal virtual void OnHurting(HeldPerk held, DamageArgs blow) { }
    /// <summary>The same for a class made from this one.</summary>
    protected internal virtual void OnHappened(HeldPerk held, PerkEvent what) { }

    /// <summary>
    /// Multiplies a number, by how often he has the perk: <c>PerkPart.Times(Game.Perks.Damage, n =&gt; 1 + 0.1 * n)</c>.
    /// </summary>
    /// <param name="number">Which.</param>
    /// <param name="by">By how much.</param>
    /// <param name="which">Only for these blows; null: all.</param>
    public static NumberPart Times(PerkNumber number, Func<int, double> by, Func<DamageArgs, bool> which = null) => new(number) { Multiplies = by, Which = which };
    /// <summary>Adds to a number: <c>PerkPart.Plus(Game.Perks.Luck, n =&gt; 0.05 * n)</c>.</summary>
    /// <param name="number">Which.</param>
    /// <param name="much">How much.</param>
    /// <param name="which">Only for these blows; null: all.</param>
    public static NumberPart Plus(PerkNumber number, Func<int, double> much, Func<DamageArgs, bool> which = null) => new(number) { Adds = much, Which = which };

    /// <summary>Hurts an enemy for a perk: so many times what a cut of Link's sword takes, with all that his perks add to his blows. False: it could not be hurt just now.</summary>
    /// <param name="held">The perk it is of.</param>
    /// <param name="foe">Whom.</param>
    /// <param name="cuts">How much, in cuts of his sword.</param>
    /// <param name="from">It is pushed away from there; null: not pushed.</param>
    protected bool Strike(HeldPerk held, Sprite foe, double cuts, IPlaced from = null) => PerkRunner.Strike(held, this, foe, cuts, from);

    /// <summary>Counts up to a number under a name of its own in <paramref name="held"/>: true once it is full, and it starts again.</summary>
    protected static bool CountsTo(HeldPerk held, string name, double to)
    {
        if (++held[name] < Math.Max(1, Math.Round(to)))
            return false;
        held[name] = 0;
        return true;
    }

    /// <summary>Its name.</summary>
    public override string ToString() => Id;
}

/// <summary>Changes a number (<see cref="PerkPart.Times"/>, <see cref="PerkPart.Plus"/>).</summary>
public sealed class NumberPart : PerkPart
{
    /// <summary>One for that number; its name is the number's.</summary>
    public NumberPart(PerkNumber number) : base(number?.Id ?? throw new ArgumentNullException(nameof(number))) => Number = number;
    /// <summary>Which number.</summary>
    public PerkNumber Number { get; set; }
    /// <summary>Added to it, by how often he has the perk; null: nothing.</summary>
    public Func<int, double> Adds { get; set; }
    /// <summary>It is multiplied by this; null: it is not.</summary>
    public Func<int, double> Multiplies { get; set; }
    /// <summary>Only for these blows (<see cref="PerkRegistry.Damage"/>, <see cref="PerkRegistry.Luck"/> and the others about blows); null: always.</summary>
    public Func<DamageArgs, bool> Which { get; set; }
}

/// <summary>
/// A ring of light that runs outward and hurts whom it reaches: round Link with every third swing, or from each enemy he beats.
/// <code>
/// var perk = ctx.AddPerk("wide", "Wide cut");
/// perk.Parts.Add(new BlastPart { At = PerkMoment.Swing, Every = _ =&gt; 3, Within = 42, Radius = n =&gt; 32 + 12 * n });
/// perk.Parts.Add(new BlastPart { At = PerkMoment.Beaten, Delay = 7, Radius = n =&gt; 18 + 9 * n, Damage = Perk.Steps(1, 1.3, 1.6) });
/// </code>
/// </summary>
public class BlastPart : PerkPart
{
    /// <summary>One that comes from each enemy beaten, until changed.</summary>
    public BlastPart(string id = "blast") : base(id) { }

    /// <summary>When it comes.</summary>
    public PerkMoment At { get; set; } = PerkMoment.Beaten;
    /// <summary>Only every so-manieth time; null: each time.</summary>
    public Func<int, double> Every { get; set; }
    /// <summary>With <see cref="Every"/>: only those count that come within so many frames of the one before; 0: all.</summary>
    public int Within { get; set; }
    /// <summary>How far it reaches, pixels.</summary>
    public Func<int, double> Radius { get; set; } = _ => 32;
    /// <summary>How much it hurts, in cuts of his sword.</summary>
    public Func<int, double> Damage { get; set; } = _ => 1;
    /// <summary>How many frames it runs.</summary>
    public int Frames { get; set; } = 14;
    /// <summary>Frames before it starts.</summary>
    public int Delay { get; set; }
    /// <summary>Its color, 0xAABBGGRR.</summary>
    public uint Color { get; set; } = 0xff58d0ff;
    /// <summary>Its sound; null: none.</summary>
    public SoundEffect? Sound { get; set; } = SoundEffect.Explosion;
    /// <summary>What it gives those it hurts; null: nothing.</summary>
    public StatusEffect Gives { get; set; }
    /// <summary>Whom it hurts; null: every enemy.</summary>
    public Func<Sprite, bool> Which { get; set; }
    /// <summary>One comes from somebody beaten by another: true lets them set each other off.</summary>
    public bool Chains { get; set; }

    /// <inheritdoc/>
    protected internal override void OnHappened(HeldPerk held, PerkEvent what)
    {
        if (what.Moment != At || At == PerkMoment.Beaten && !Chains && PerkRunner.BeatenBy(what.Who) is BlastPart)
            return;
        string count = Id + ".count", last = Id + ".last";
        if (Every != null)
        {
            if (Within > 0 && held[last] != 0 && Triforge.Modding.ModHooks.Frame - held[last] > Within)
                held[count] = 0;
            held[last] = Triforge.Modding.ModHooks.Frame;
            if (!CountsTo(held, count, Every(held.Count)))
                return;
        }
        PerkRunner.Blast(held, this, what.X, what.Y, what.Who);
    }
}

/// <summary>Lights that go round Link and hurt whom they touch.</summary>
public class OrbitPart : PerkPart
{
    /// <summary>One light for each time he has the perk, until changed.</summary>
    public OrbitPart(string id = "orbit") : base(id) { }

    /// <summary>How many.</summary>
    public Func<int, double> Lights { get; set; } = n => n;
    /// <summary>How far from him, pixels.</summary>
    public Func<int, double> Radius { get; set; } = _ => 30;
    /// <summary>How much one hurts, in cuts of his sword.</summary>
    public Func<int, double> Damage { get; set; } = _ => 0.6;
    /// <summary>Frames once round.</summary>
    public int Frames { get; set; } = 96;
    /// <summary>What it looks like; null: a small ball of light.</summary>
    public ModImage Image { get; set; }
    /// <summary>The ball's color, 0xAABBGGRR.</summary>
    public uint Color { get; set; } = 0xff58d0ff;
    /// <summary>It lights the ground around; null: it does not.</summary>
    public LightColor? Glow { get; set; } = LightColor.Lantern;
    /// <summary>What it gives those it touches; null: nothing.</summary>
    public StatusEffect Gives { get; set; }
    /// <summary>Whom it hurts; null: every enemy.</summary>
    public Func<Sprite, bool> Which { get; set; }

    /// <summary>Where a light is now, world pixels, its middle.</summary>
    /// <param name="held">The perk Link has.</param>
    /// <param name="light">Which light, 0 the first.</param>
    public (int X, int Y) PlaceOf(HeldPerk held, int light)
    {
        int n = Math.Max(1, (int)Lights(held.Count));
        double way = (held[Id + ".time"] / Math.Max(1, Frames) + (double)light / n) * Math.Tau, r = Radius(held.Count);
        return (Game.Link.X + 8 + (int)Math.Round(r * Math.Cos(way)), Game.Link.Y + 14 - Game.Link.Z + (int)Math.Round(r * 0.85 * Math.Sin(way)));
    }

    /// <inheritdoc/>
    protected internal override void OnUpdated(HeldPerk held)
    {
        held[Id + ".time"] = (held[Id + ".time"] + 1) % Math.Max(1, Frames);
        int n = (int)Lights(held.Count);
        var image = Image ?? PerkPictures.Ball(4, Color);
        for (int i = 0; i < n; i++)
        {
            var (x, y) = PlaceOf(held, i);
            int frame = image.FrameCount > 1 ? (int)(Triforge.Modding.ModHooks.Frame / 6 % image.FrameCount) : 0;
            Game.Graphics.DrawWorldInFront(image, frame, x - image.FrameWidth / 2, y - image.FrameHeight / 2);
            if (Glow is { } glow)
                Game.World.Lights.Glow(x, y, 30, glow, 0, 0.7f);
            foreach (var foe in PerkRunner.Foes(Which))
            {
                var box = PerkRunner.BodyOf(foe);
                if (x + 4 < box.X || x - 4 > box.X + box.Width || y + 4 < box.Y || y - 4 > box.Y + box.Height || foe.Floor != Game.Link.Floor)
                    continue;
                if (Strike(held, foe, Damage(held.Count), Game.Link) && Gives != null)
                    foe.Statuses.Give(Gives, null, Game.Link);
            }
        }
    }
}

/// <summary>
/// Puts an effect on whom Link strikes, or on himself: every fifth cut freezes.
/// <code>
/// var cold = ctx.AddPerk("cold", "Cold steel");
/// cold.Parts.Add(new StatusPart(Game.Statuses.Frozen) { Every = n =&gt; 6 - n, Frames = n =&gt; 70 + 40 * n });
/// </code>
/// </summary>
public class StatusPart : PerkPart
{
    /// <summary>One that gives this effect with each blow, until changed.</summary>
    public StatusPart(StatusEffect effect, string id = null) : base(id ?? effect?.Id ?? "status") => Effect = effect ?? throw new ArgumentNullException(nameof(effect));

    /// <summary>What it gives.</summary>
    public StatusEffect Effect { get; set; }
    /// <summary>When.</summary>
    public PerkMoment At { get; set; } = PerkMoment.Strike;
    /// <summary>Only every so-manieth time; null: each time.</summary>
    public Func<int, double> Every { get; set; }
    /// <summary>How long, frames; null: as long as the effect lasts by itself.</summary>
    public Func<int, double> Frames { get; set; }
    /// <summary>Link gets it, not the enemy.</summary>
    public bool OnLink { get; set; }
    /// <summary>Only with these blows; null: all.</summary>
    public Func<DamageArgs, bool> Which { get; set; }

    /// <inheritdoc/>
    protected internal override void OnHappened(HeldPerk held, PerkEvent what)
    {
        if (what.Moment != At || Which != null && (what.Blow == null || !Which(what.Blow)) || !OnLink && what.Who == null)
            return;
        if (Every != null && !CountsTo(held, Id + ".count", Every(held.Count)))
            return;
        Creature who = OnLink ? Game.Link : what.Who;
        who.Statuses.Give(Effect, Frames == null ? null : (int)Frames(held.Count), OnLink ? null : Game.Link);
    }
}

/// <summary>Gives health back: a heart for every tenth enemy.</summary>
public class HealPart : PerkPart
{
    /// <summary>One heart for each enemy beaten, until changed.</summary>
    public HealPart(string id = "heal") : base(id) { }

    /// <summary>When.</summary>
    public PerkMoment At { get; set; } = PerkMoment.Beaten;
    /// <summary>Only every so-manieth time; null: each time.</summary>
    public Func<int, double> Every { get; set; }
    /// <summary>How much, eighths of a heart.</summary>
    public Func<int, double> Amount { get; set; } = _ => 8;
    /// <summary>Full of health, it waits until he needs it.</summary>
    public bool Waits { get; set; } = true;

    /// <inheritdoc/>
    protected internal override void OnHappened(HeldPerk held, PerkEvent what)
    {
        if (what.Moment != At || Every != null && !CountsTo(held, Id + ".count", Every(held.Count)))
            return;
        if (Waits)
            held[Id + ".owed"] = 1;
        else
            Give(held);
    }

    /// <inheritdoc/>
    protected internal override void OnUpdated(HeldPerk held)
    {
        if (held[Id + ".owed"] == 0 || Game.Link.Health >= Game.Link.MaxHealth)
            return;
        held[Id + ".owed"] = 0;
        Give(held);
    }

    private void Give(HeldPerk held)
    {
        Game.Link.Health = Math.Min(Game.Link.MaxHealth, Game.Link.Health + (int)Amount(held.Count));
        Game.Sound.PlayEffect(SoundEffect.HeartRefill);
    }
}

/// <summary>A copy of Link stays where he was hurt, and the enemies go for that one.</summary>
public class DecoyPart : PerkPart
{
    /// <summary>One where he is hurt, until changed.</summary>
    public DecoyPart(string id = "decoy") : base(id) { }

    /// <summary>When.</summary>
    public PerkMoment At { get; set; } = PerkMoment.Hurt;
    /// <summary>Only every so-manieth time; null: each time.</summary>
    public Func<int, double> Every { get; set; }
    /// <summary>How long it stays, frames.</summary>
    public Func<int, double> Frames { get; set; } = n => 110 + 60 * n;
    /// <summary>From how far off they come for it, pixels.</summary>
    public int Lures { get; set; } = 140;
    /// <summary>What it looks like, its foot in the middle below; null: Link.</summary>
    public ModImage Image { get; set; }
    /// <summary>The color a copy of Link is tinted in, 0xAABBGGRR.</summary>
    public uint Color { get; set; } = 0xffe8a060;

    /// <inheritdoc/>
    protected internal override void OnHappened(HeldPerk held, PerkEvent what)
    {
        if (what.Moment != At || PerkRunner.HasDecoy(this) || Every != null && !CountsTo(held, Id + ".count", Every(held.Count)))
            return;
        PerkRunner.LeaveDecoy(held, this);
    }
}

/// <summary>Link's dash goes through enemies: it hurts those in his way, and none of them touches him.</summary>
public class DashPart : PerkPart
{
    /// <summary>One that also lets him dash without the boots, until changed.</summary>
    public DashPart(string id = "dash") : base(id) { }

    /// <summary>How much it hurts, in cuts of his sword.</summary>
    public Func<int, double> Damage { get; set; } = _ => 1.5;
    /// <summary>How far to his sides it reaches, pixels.</summary>
    public Func<int, double> Reach { get; set; } = n => 12 + 5 * n;
    /// <summary>He can dash without the Pegasus Boots.</summary>
    public bool NoBoots { get; set; } = true;
    /// <summary>The color of the pictures he leaves behind him, 0xAABBGGRR; 0: none.</summary>
    public uint Trail { get; set; } = 0xff58d0ff;

    private static bool Runs => Game.Link.IsDashing && (Game.Link.DashCharge == 0 || Game.Link.VelocityX != 0 || Game.Link.VelocityY != 0);

    /// <inheritdoc/>
    protected internal override void OnHurting(HeldPerk held, DamageArgs blow) => blow.Cancel |= Runs && blow.Attacker != null;

    /// <inheritdoc/>
    protected internal override void OnUpdated(HeldPerk held)
    {
        if (!Runs)
            return;
        var link = Game.Link;
        PerkRunner.Unhurt();
        var (wx, wy) = link.Facing switch { Facing.Up => (0, -1), Facing.Down => (0, 1), Facing.Left => (-1, 0), _ => (1, 0) };
        double reach = Reach(held.Count);
        foreach (var foe in PerkRunner.Foes(null))
        {
            var box = PerkRunner.BodyOf(foe);
            int dx = box.X + box.Width / 2 - link.X - 8 - wx * 6, dy = box.Y + box.Height / 2 - link.Y - 14 - wy * 6;
            if (foe.Floor == link.Floor && Math.Abs(dx) < reach + box.Width / 2 && Math.Abs(dy) < reach + box.Height / 2)
                Strike(held, foe, Damage(held.Count), link);
        }
        if (Trail != 0 && Triforge.Modding.ModHooks.Frame % 3 == 0)
            PerkRunner.LeaveTrail(Trail);
    }
}

/// <summary>His sword throws its beam at any health.</summary>
public class BeamPart : PerkPart
{
    /// <summary>One that is there from the first sword on.</summary>
    public BeamPart(string id = "beam") : base(id) { }

    /// <summary>The weakest sword that throws it: 1 the Fighter's Sword.</summary>
    public int FromSword { get; set; } = 1;
    /// <summary>What the beam takes, by what it would.</summary>
    public Func<int, double> Damage { get; set; } = _ => 1;

    /// <inheritdoc/>
    protected internal override void OnStriking(HeldPerk held, DamageArgs blow)
    {
        if (blow.Sword == SwordBlow.Beam)
            PerkRunner.Scale(blow, Damage(held.Count));
    }
}

/// <summary>A fall into a pit that does not count: he flies back to where he last stood.</summary>
public class CatchPart : PerkPart
{
    /// <summary>One fall in each room for each time he has the perk, until changed.</summary>
    public CatchPart(string id = "catch") : base(id) { }

    /// <summary>How many falls until he comes into another room.</summary>
    public Func<int, double> Falls { get; set; } = n => n;
    /// <summary>He was caught.</summary>
    public Action<HeldPerk> Caught { get; set; }

    /// <inheritdoc/>
    protected internal override void OnHappened(HeldPerk held, PerkEvent what)
    {
        if (what.Moment == PerkMoment.Entered)
            held[Id + ".used"] = 0;
    }

    /// <inheritdoc/>
    protected internal override void OnUpdated(HeldPerk held)
    {
        if (held[Id + ".used"] >= Falls(held.Count) || !PerkRunner.CatchFall())
            return;
        held[Id + ".used"]++;
        Caught?.Invoke(held);
    }
}
