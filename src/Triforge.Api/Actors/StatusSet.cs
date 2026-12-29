using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace Triforge.Api;

/// <summary>
/// The effects on one creature, or on Link (<see cref="Creature.Statuses"/>): to give, take away and ask for at any time. They are kept in save states.
/// <code>
/// var sprite = Game.Actors.Enemies.First();
/// sprite.Statuses.Give(Game.Statuses.Burning, 120, Game.Link);
/// if (Game.Link.Statuses.Has(Game.Statuses.Poisoned))
///     Game.Link.Statuses.Remove(Game.Statuses.Poisoned);
/// </code>
/// </summary>
public sealed class StatusSet : IReadOnlyCollection<Status>
{
    private readonly Creature _who;
    internal StatusSet(Creature who) => _who = who;

    private IReadOnlyList<Status> Own => StatusRunner.Of(_who)?.List ?? (IReadOnlyList<Status>)Array.Empty<Status>();

    /// <summary>How many it has.</summary>
    public int Count => Own.Count;

    /// <summary>
    /// Gives it <paramref name="effect"/> for so many frames (null: as long as the effect lasts by itself). When it has it already, its time starts anew
    /// unless more is left, and it counts once more (<see cref="StatusEffect.MaxStacks"/>).
    /// </summary>
    /// <param name="effect">Which.</param>
    /// <param name="frames">How long, 60 a second.</param>
    /// <param name="from">Who gives it (<see cref="Status.From"/>).</param>
    /// <returns>The effect on it; null: it did not get it (gone, dying, immune by a trait, resting from it, or a mod said no).</returns>
    public Status Give(StatusEffect effect, int? frames = null, Creature from = null)
    {
        ArgumentNullException.ThrowIfNull(effect);
        return StatusRunner.Give(_who, effect, frames, from);
    }

    /// <summary>Ends it; false: it had none such.</summary>
    public bool Remove(StatusEffect effect) => StatusRunner.Remove(_who, effect);

    /// <summary>Ends them all.</summary>
    public void Clear()
    {
        foreach (var s in Own.ToArray())
            StatusRunner.Remove(_who, s.Effect);
    }

    /// <summary>This effect on it; null: it has none such.</summary>
    public Status this[StatusEffect effect] => Own.FirstOrDefault(s => s.Effect == effect);

    /// <summary>It has it.</summary>
    public bool Has(StatusEffect effect) => this[effect] != null;

    /// <summary>One of them holds it in place now.</summary>
    public bool IsHeld => StatusRunner.IsHeld(_who);

    /// <summary>Each of them, in the order they came.</summary>
    public IEnumerator<Status> GetEnumerator() => Own.ToList().GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
