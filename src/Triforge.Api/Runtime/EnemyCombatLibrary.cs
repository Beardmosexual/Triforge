using System.Collections.Generic;
using System.Linq;
using Triforge.Api;

namespace Triforge.Modding;

internal static class EnemyCombatLibrary
{
    internal static readonly Dictionary<string, EnemyAttackPlan> Patterns = new();
    private static readonly Dictionary<int, EnemyCombatSettings> Defaults = new();
    internal static bool Any { get; private set; }

    internal static void Use(GameDatabase data)
    {
        Patterns.Clear(); Defaults.Clear();
        foreach (var (id, plan) in data.AttackPatterns ?? new())
            if (!string.IsNullOrWhiteSpace(id) && plan?.Problem() == null && plan != null) Patterns[id] = plan.Copy();
        foreach (var (key, sprite) in data.Sprites)
            if (GameDatabase.Number(key) is int id && sprite.Combat != null) Defaults[id] = sprite.Combat.Copy();
        Any = Defaults.Count > 0 || (data.Variants?.Values.Any(v => v.Combat != null) ?? false);
    }

    internal static EnemyCombatSettings For(Api.Sprite actor) => SpriteVariants.Of(actor)?.Combat ??
        (Defaults.TryGetValue((int)actor.GameType, out var settings) ? settings : null);
}
