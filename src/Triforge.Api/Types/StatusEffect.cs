using System;
using System.Collections.Generic;
using Triforge.Modding;

namespace Triforge.Api;

/// <summary>
/// Something that is on a creature or on Link for a while: burning, frozen, slowed, shocked, poisoned. It hurts now and then, slows, holds in
/// place, makes one easier to hurt, colors, and runs code of the mod's. The ready ones are in <c>Game.Statuses</c>; a mod makes its own
/// (<see cref="ModContext.AddStatus"/>), or writes them in its data file. Nothing gives one by itself: a mod does, at once
/// (<see cref="StatusSet.Give"/>), by a weapon (<see cref="StatusRegistry.OnWeapon"/>) or by a trait (<see cref="Trait.Inflict(StatusEffect, int?, double)"/>).
/// <code>
/// var rooted = ctx.AddStatus("rooted");
/// (rooted.Name, rooted.Duration, rooted.Holds) = ("Rooted", 90, true);
/// rooted.Color = Trait.Tint(0xff40a060, 0.6);              // 0xAABBGGRR
/// rooted.Started = (who, status) =&gt; ctx.Log($"{who.Name} is rooted");
///
/// Game.Actors.Enemies.First().Statuses.Give(rooted);
/// </code>
/// What is changed on it holds at once for those that have it.
/// </summary>
public sealed class StatusEffect
{
    private int _duration = 180, _every, _maxStacks = 1, _rest;
    private double _speed = 1, _harm = 1;
    private readonly List<StatusEffect> _puts = new();

    internal StatusEffect(Mod mod, string id) => (Mod, Id, Name) = (mod, id, id);

    /// <summary>The mod that added it; null for a ready one.</summary>
    public Mod Mod { get; }
    /// <summary>Its name among the mod's.</summary>
    public string Id { get; }
    /// <summary>Its name among all: "MyMod.rooted"; a ready one's is its <see cref="Id"/>.</summary>
    public string FullId => Mod == null ? Id : $"{Mod.Id}.{Id}";
    /// <summary>A word to show for it: "Burning". Its id until one is given.</summary>
    public string Name { get; set; }
    /// <summary>What it is made of: what is strong or weak against that (<see cref="Trait.Against(Element, double)"/>) is so against it too; null: nothing.</summary>
    public Element Element { get; set; }

    // ---- how long

    /// <summary>Frames it lasts (60 a second) when no other time is given.</summary>
    public int Duration { get => _duration; set => _duration = Math.Max(1, value); }
    /// <summary>The same for Link; null: as for the others.</summary>
    public int? DurationOnLink { get; set; }
    /// <summary>Frames after it ended in which it cannot come back, so that nobody is held for good.</summary>
    public int Rest { get => _rest; set => _rest = Math.Max(0, value); }
    /// <summary>How many times over it can be had: each time it is given again it counts one more, and hurts that many times as much. 1: given again, only its time starts anew.</summary>
    public int MaxStacks { get => _maxStacks; set => _maxStacks = Math.Max(1, value); }

    // ---- what it does

    /// <summary>Frames between two hurts; 0: it does not hurt.</summary>
    public int Every { get => _every; set => _every = Math.Max(0, value); }
    /// <summary>Health a creature loses each time.</summary>
    public int Damage { get; set; }
    /// <summary>What Link loses each time, in eighths of a heart.</summary>
    public int DamageOnLink { get; set; }
    /// <summary>It can kill; false: it leaves the last bit of health.</summary>
    public bool Kills { get; set; } = true;

    /// <summary>How many times as fast one goes: 0.5 half.</summary>
    public double Speed { get => _speed; set => _speed = Factor(value); }
    /// <summary>How many times as much one loses by every other hurt: 2 twice, 0 nothing.</summary>
    public double Harm { get => _harm; set => _harm = Factor(value); }

    /// <summary>One can do nothing: a creature stands where it is and hurts nobody, but is hurt as ever; Link neither walks nor uses anything, once he stands on the ground.</summary>
    public bool Holds { get; set; }
    /// <summary>With <see cref="Holds"/>: held only for the first <see cref="HoldFrames"/> of every so many frames, free in between; 0: all the time.</summary>
    public int HoldEvery { get; set; }
    /// <summary>See <see cref="HoldEvery"/>.</summary>
    public int HoldFrames { get; set; }
    /// <summary>Bosses are held too. Not by default: many of their fights count on them moving.</summary>
    public bool HoldsBosses { get; set; }

    /// <summary>Others it puts an end to when it comes: fire thaws what is frozen.</summary>
    public IList<StatusEffect> PutsOut => _puts;

    /// <summary>It helps who has it: a buff. Only for what shows it (<see cref="BarPart.Effects"/>).</summary>
    public bool IsGood { get; set; }
    /// <summary>A picture for it, for what shows it; null: its element's (<see cref="Element.Icon"/>), or its name's first letter.</summary>
    public ModImage Icon { get; set; }

    /// <summary>Changes each color of who has it (0xAABBGGRR in and out), after its traits' (<see cref="Trait.Color"/>, <see cref="Trait.Tint"/>); null: none. The same answer each time.</summary>
    public Func<uint, uint> Color { get; set; }

    // ---- the mod's own code

    /// <summary>Someone got it (not when it is given again). Also when a saved moment comes back with it, so it is for what is not kept there.</summary>
    public Action<Creature, Status> Started { get; set; }
    /// <summary>Each frame it is on someone, held or not.</summary>
    public Action<Creature, Status> Updated { get; set; }
    /// <summary>It is over, taken away, or the one who had it is gone.</summary>
    public Action<Creature, Status> Ended { get; set; }
    /// <summary>Who has it is about to lose health, by anything but this: change how much, or cancel it.</summary>
    public Action<Creature, Status, DamageArgs> Damaging { get; set; }

    private static double Factor(double v) => double.IsFinite(v) && v >= 0 ? v : throw new ArgumentOutOfRangeException(nameof(v), "how many times: 0 or more");

    /// <summary>Its full id.</summary>
    public override string ToString() => FullId;
}

/// <summary>One effect on one creature: how long still, how many times over.</summary>
public sealed class Status
{
    internal Status(StatusEffect effect) => Effect = effect;

    /// <summary>Which it is.</summary>
    public StatusEffect Effect { get; }
    /// <summary>Frames it still lasts; change it as you like, 0 ends it.</summary>
    public int Left { get; set; }
    /// <summary>Frames it was given for, the last time: with <see cref="Left"/>, how much of it is over.</summary>
    public int Length { get; internal set; }
    /// <summary>Frames since it began.</summary>
    public int Time { get; internal set; }
    /// <summary>How many times over (<see cref="StatusEffect.MaxStacks"/>).</summary>
    public int Stacks { get; internal set; } = 1;
    /// <summary>Who gave it, when that is known and still there; null after a save state is loaded.</summary>
    public Creature From { get; internal set; }

    internal bool Holding => Effect.Holds && (Effect.HoldEvery <= 0 || Time % Effect.HoldEvery < Effect.HoldFrames);

    /// <summary>Its effect's id, how often and how long still.</summary>
    public override string ToString() => $"{Effect} x{Stacks} ({Left})";
}

/// <summary>An effect about to come over someone (<see cref="StatusRegistry.Giving"/>).</summary>
public sealed class StatusArgs
{
    internal StatusArgs(Creature who, StatusEffect effect, int frames, Creature from) => (Who, Effect, Frames, From) = (who, effect, frames, from);

    /// <summary>Who gets it: a sprite, or Link.</summary>
    public Creature Who { get; }
    /// <summary>Which effect.</summary>
    public StatusEffect Effect { get; }
    /// <summary>How long; change it.</summary>
    public int Frames { get; set; }
    /// <summary>Who gives it, or null.</summary>
    public Creature From { get; }
    /// <summary>True: it does not come.</summary>
    public bool Cancel { get; set; }
}
