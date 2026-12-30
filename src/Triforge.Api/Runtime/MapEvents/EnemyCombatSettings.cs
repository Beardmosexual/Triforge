using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Triforge.Api;

/// <summary>An enemy's default or an encounter override. Null at the owner means inherit.</summary>
public sealed class EnemyCombatSettings
{
    public string PatternId { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public EnemyAttackPlan Plan { get; set; }
    public int Tactic { get; set; }
    public int Speed { get; set; } = 16;
    public int Distance { get; set; } = 96;
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public int Sight { get; set; } = 256;

    public EnemyCombatSettings Copy() => new() { PatternId = PatternId, Plan = Plan?.Copy(), Tactic = Tactic, Speed = Speed, Distance = Distance, Sight = Sight };
    public EnemyAttackPlan Resolve(IReadOnlyDictionary<string, EnemyAttackPlan> patterns) => Plan ??
        (!string.IsNullOrEmpty(PatternId) && patterns.TryGetValue(PatternId, out var shared) ? shared : null);
    public string Problem(IReadOnlyDictionary<string, EnemyAttackPlan> patterns)
    {
        if (Tactic < 0 || Tactic >= EventCombat.Tactics.Length || Speed is < 1 or > 127 || Distance is < 16 or > 2048 || Sight is < 0 or > 4096) return "AI settings are outside their supported range.";
        if (Plan != null && !string.IsNullOrEmpty(PatternId)) return "Choose a shared pattern or a local pattern.";
        if (!string.IsNullOrEmpty(PatternId) && (!patterns.TryGetValue(PatternId, out var shared) || shared == null)) return "The assigned reusable pattern is missing. Choose another pattern or make a local one.";
        return Resolve(patterns)?.Problem();
    }
}
