using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Triforge.Modding;

namespace Triforge.Api;

/// <summary>
/// Every effect there is (<c>Game.Statuses</c>): the ready ones, which may be changed, and the mods' (<see cref="ModContext.AddStatus"/>); and which
/// weapons give one.
/// </summary>
public sealed class StatusRegistry : IEnumerable<StatusEffect>
{
    internal static StatusRegistry Instance { get; } = new();

    private readonly List<StatusEffect> _all = new();
    // by class of damage, as Trait.Resists
    internal readonly (StatusEffect Effect, int? Frames, int? Damage)?[] ByWeapon = new (StatusEffect, int?, int?)?[19];

    private StatusRegistry()
    {
        var elements = ElementRegistry.Instance;
        Burning = Ready("burning", "Burning", elements.Fire, e =>
        {
            (e.Duration, e.Every, e.Damage, e.DamageOnLink) = (180, 45, 1, 2);
            e.Color = Trait.Tint(0xff2860ff, 0.7);
            e.Updated = (who, _) => Glitter.Around(who, Glitter.Embers, 2);
        });
        Frozen = Ready("frozen", "Frozen", elements.Ice, e =>
        {
            (e.Duration, e.DurationOnLink, e.Rest, e.Holds) = (180, 75, 90, true);
            e.Color = Trait.Tint(0xffffe090, 0.95);
            e.Updated = (who, _) => Glitter.Around(who, Glitter.Frost, 8);
            e.Damaging = (_, s, a) =>
            {
                if (!a.ByHammer) return;
                a.Amount *= 3;   // it shatters
                s.Left = 0;
            };
        });
        Slowed = Ready("slowed", "Slowed", elements.Ice, e =>
        {
            (e.Duration, e.Speed) = (240, 0.5);
            e.Color = Trait.Tint(0xfff0a060, 0.7);
            e.Updated = (who, _) => Glitter.Around(who, Glitter.Frost, 14);
        });
        Shocked = Ready("shocked", "Shocked", elements.Lightning, e =>
        {
            (e.Duration, e.Rest, e.Holds, e.HoldEvery, e.HoldFrames, e.Harm) = (180, 60, true, 60, 24, 1.5);
            e.Color = Trait.Tint(0xff30f0ff, 0.75);
            e.Updated = (who, _) => Glitter.Around(who, Glitter.Sparks, 3);
        });
        Poisoned = Ready("poisoned", "Poisoned", elements.Poison, e =>
        {
            (e.Duration, e.Every, e.Damage, e.DamageOnLink, e.Kills, e.MaxStacks) = (480, 80, 1, 1, false, 4);
            e.Color = Trait.Tint(0xff40d850, 0.75);
            e.Updated = (who, _) => Glitter.Around(who, Glitter.Bubbles, 8);
        });
        Slowed.Icon = FightIcons.Hourglass;
        Burning.PutsOut.Add(Frozen);
        Burning.PutsOut.Add(Slowed);
        Frozen.PutsOut.Add(Burning);
        Frozen.PutsOut.Add(Slowed);
        Slowed.PutsOut.Add(Burning);
    }

    private StatusEffect Ready(string id, string name, Element element, Action<StatusEffect> with)
    {
        var e = new StatusEffect(null, id) { Name = name, Element = element };
        with(e);
        _all.Add(e);
        return e;
    }

    /// <summary>Hurt again and again for three seconds; it ends being frozen or slowed.</summary>
    public StatusEffect Burning { get; }
    /// <summary>Held in ice for three seconds, Link for a little over one; it puts out a fire. The hammer shatters the ice for three times the harm.</summary>
    public StatusEffect Frozen { get; }
    /// <summary>Half as fast for four seconds; it puts out a fire.</summary>
    public StatusEffect Slowed { get; }
    /// <summary>Stiff for a moment every second, and hurt half as much again by everything.</summary>
    public StatusEffect Shocked { get; }
    /// <summary>Hurt slowly for eight seconds, up to four times over; it never kills by itself.</summary>
    public StatusEffect Poisoned { get; }

    /// <summary>
    /// Someone is about to get an effect, a sprite or Link: change how long, or cancel it. A ring against the cold:
    /// <code>Game.Statuses.Giving.Subscribe(e =&gt; e.Cancel |= e.Who == Game.Link &amp;&amp; e.Effect == Game.Statuses.Frozen);</code>
    /// </summary>
    public GameEvent<StatusArgs> Giving { get; } = new("Statuses.Giving");

    /// <summary>
    /// Link's weapon gives this to what it hurts. <paramref name="damage"/>: what the blow itself takes, in place of the game's own for that weapon (which
    /// may freeze, burn up or stun by itself); null: the game's. A null effect: none any more.
    /// <code>Game.Statuses.OnWeapon(Weapon.FireRod, Game.Statuses.Burning, damage: 2);</code>
    /// </summary>
    public void OnWeapon(Weapon weapon, StatusEffect effect, int? frames = null, int? damage = null)
    {
        if ((int)weapon is < 0 or > 15)
            throw new ArgumentOutOfRangeException(nameof(weapon));
        Set((int)weapon, effect, frames, damage);
    }

    /// <summary>The same for the sword (its beam: <see cref="Weapon.Beam"/>).</summary>
    public void OnSword(StatusEffect effect, int? frames = null, int? damage = null) => Set(Trait.kSword, effect, frames, damage);
    /// <summary>The same for the hammer.</summary>
    public void OnHammer(StatusEffect effect, int? frames = null, int? damage = null) => Set(Trait.kHammer, effect, frames, damage);
    /// <summary>The same for what Link throws.</summary>
    public void OnThrown(StatusEffect effect, int? frames = null, int? damage = null) => Set(Trait.kThrown, effect, frames, damage);

    private void Set(int what, StatusEffect effect, int? frames, int? damage)
    {
        ByWeapon[what] = effect == null ? null : (effect, frames, damage is int d ? Math.Clamp(d, 1, 248) : null);
        if (effect != null)
            TraitRunner.Install();
    }

    /// <summary>One by its full id ("MyMod.rooted", "burning"), capitals or not; null: there is none.</summary>
    public StatusEffect Find(string id) => _all.FirstOrDefault(e => string.Equals(e.FullId, id, StringComparison.OrdinalIgnoreCase));

    internal StatusEffect Add(Mod mod, string id)
    {
        var e = new StatusEffect(mod, id);
        if (Find(e.FullId) != null)
            throw new ArgumentException($"the effect '{e.FullId}' was already added", nameof(id));
        _all.Add(e);
        return e;
    }

    /// <summary>All of them, the ready ones first.</summary>
    public IEnumerator<StatusEffect> GetEnumerator() => _all.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
