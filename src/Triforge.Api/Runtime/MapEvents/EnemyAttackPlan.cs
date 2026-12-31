using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Triforge.Api;

public enum AttackPhaseKind { Projectiles, Melee, Rest }
public enum AttackFormation { Stream, Fan, Ring, Spiral }
public enum AttackAim { LockAtWindup, TrackPlayer, Facing, Fixed, LeadPlayer }
public enum MeleePattern { Sweep, Thrust, Lunge, Slam }

/// <summary>An authored attack sequence, reusable from the database or embedded in an event page or command.</summary>
public sealed class EnemyAttackPlan
{
    public int Version { get; set; } = 1;
    public string Name { get; set; } = "Enemy attack plan";
    public int Loops { get; set; } = 0;
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public bool ControlsActor { get; set; } = true;
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public int Range { get; set; } = 320;
    public List<EnemyAttackPhase> Phases { get; set; } = new();
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };
    public string ToJson() => JsonSerializer.Serialize(this, Json);
    public EnemyAttackPlan Copy() => JsonSerializer.Deserialize<EnemyAttackPlan>(ToJson(), Json);

    public static bool Read(string text, out EnemyAttackPlan plan, out string problem)
    {
        plan = null; problem = null;
        try
        {
            if ((text?.Length ?? 0) > 131072) { problem = "Attack plan is too large"; return false; }
            plan = string.IsNullOrWhiteSpace(text) ? Preset(0) : JsonSerializer.Deserialize<EnemyAttackPlan>(text, Json);
            problem = plan?.Problem() ?? (plan == null ? "Attack plan is missing" : null);
        }
        catch (JsonException) { problem = "Attack plan data could not be read"; }
        return problem == null;
    }

    public string Problem()
    {
        if (Version != 1) return "This attack plan version is not supported";
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 100) return "Give the plan a name of 1–100 characters";
        if (Loops < 0 || Loops > 99 || Range < 0 || Range > 4096) return "Plan repeats or activation range is outside its supported range";
        if (Phases == null || Phases.Count is < 1 or > 32) return "An attack plan needs 1–32 phases";
        for (int i = 0; i < Phases.Count; i++) if (Phases[i]?.Problem() is { } why) return $"Phase {i + 1}: {why}"; else if (Phases[i] == null) return $"Phase {i + 1} is missing";
        if (!ControlsActor && Phases.Any(p => p.Kind == AttackPhaseKind.Melee && p.Melee == MeleePattern.Lunge)) return "Lunges need Plan controls enemy movement";
        return null;
    }

    public static readonly string[] PresetNames = { "Spiral barrage", "Aimed fan & ring", "Melee combo", "Mixed boss sequence" };
    public static EnemyAttackPlan Preset(int preset)
    {
        var spiral = new EnemyAttackPhase { Name = "Spiral barrage", Formation = AttackFormation.Spiral, Count = 4, Interval = 6, Rotation = 17, Duration = 150, Speed = 26, Life = 180 };
        var fan = new EnemyAttackPhase { Name = "Aimed fan", Formation = AttackFormation.Fan, Count = 5, Arc = 70, Interval = 24, Duration = 73, Aim = AttackAim.LockAtWindup, Speed = 40 };
        var ring = new EnemyAttackPhase { Name = "Expanding ring", Formation = AttackFormation.Ring, Count = 20, Duration = 1, Speed = 24, Acceleration = 1, Color = 1, Recovery = 60 };
        var sweep = new EnemyAttackPhase { Kind = AttackPhaseKind.Melee, Name = "Sword sweep", Melee = MeleePattern.Sweep, Windup = 40, Duration = 18, Recovery = 30, Reach = 56, Arc = 130, Width = 10, Damage = 4 };
        var lunge = new EnemyAttackPhase { Kind = AttackPhaseKind.Melee, Name = "Lunge", Melee = MeleePattern.Lunge, Windup = 36, Duration = 20, Recovery = 42, Reach = 24, Travel = 72, Width = 14, Damage = 8 };
        var slam = new EnemyAttackPhase { Kind = AttackPhaseKind.Melee, Name = "Ground slam", Melee = MeleePattern.Slam, Windup = 48, Duration = 8, Recovery = 54, Reach = 52, Damage = 8 };
        var rest = new EnemyAttackPhase { Kind = AttackPhaseKind.Rest, Name = "Recovery", Windup = 0, Duration = 48, Recovery = 0 };
        preset = Math.Clamp(preset, 0, 3);
        return new EnemyAttackPlan { Name = PresetNames[preset], ControlsActor = preset >= 2, Phases = preset switch
        {
            1 => new() { fan, ring, rest }, 2 => new() { sweep, lunge, slam, rest }, 3 => new() { fan, sweep, spiral, lunge, rest }, _ => new() { spiral, rest },
        } };
    }
}

public sealed class EnemyAttackPhase
{
    public string Name { get; set; } = "Projectile phase";
    public AttackPhaseKind Kind { get; set; }
    // Event books omit CLR defaults; explicit zero values must survive their round-trip too.
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public int Windup { get; set; } = 30;
    public int Duration { get; set; } = 90;
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public int Recovery { get; set; } = 30;
    public AttackAim Aim { get; set; }
    public int Angle { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public AttackFormation Formation { get; set; } = AttackFormation.Ring;
    public int Count { get; set; } = 12;
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public int Arc { get; set; } = 90;
    public int Rotation { get; set; }
    public int Interval { get; set; } = 30;
    public int Speed { get; set; } = 32;
    public int Acceleration { get; set; }
    public int Curve { get; set; }
    public int Life { get; set; } = 180;
    public int Radius { get; set; } = 3;
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public int Damage { get; set; } = 4;
    public int Color { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public int Shot { get; set; } = -3; // -3: planned bullets, otherwise EventCombat's native projectile ids
    public MeleePattern Melee { get; set; }
    public int Reach { get; set; } = 48;
    public int Width { get; set; } = 12;
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public int Travel { get; set; } = 64;
    [JsonIgnore] public int Frames => Kind == AttackPhaseKind.Rest ? Duration : Windup + Duration + Recovery;
    public EnemyAttackPhase Copy() => (EnemyAttackPhase)MemberwiseClone();
    public string Problem()
    {
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 80) return "give the phase a name of 1–80 characters";
        if (!Enum.IsDefined(Kind) || !Enum.IsDefined(Aim) || !Enum.IsDefined(Formation) || !Enum.IsDefined(Melee)) return "unknown phase type, aim or formation";
        if (Windup is < 0 or > 600 || Duration is < 1 or > 1800 || Recovery is < 0 or > 600) return "timing is outside its supported range";
        if (Angle is < -360 or > 360 || Count is < 1 or > 64 || Arc is < 0 or > 360 || Rotation is < -360 or > 360 || Interval is < 1 or > 600) return "formation settings are outside their supported range";
        if (Speed is < 1 or > 127 || Acceleration is < -8 or > 8 || Curve is < -12 or > 12 || Life is < 1 or > 900 || Radius is < 1 or > 12 || Damage is < 0 or > 64 || Color is < 0 or > 4) return "bullet settings are outside their supported range";
        if (Reach is < 8 or > 160 || Width is < 2 or > 64 || Travel is < 0 or > 192) return "melee reach, width or travel is outside its supported range";
        if (Kind == AttackPhaseKind.Projectiles && Shot != -3 && !EventCombat.Shots.Any(s => s.Id == Shot)) return "choose an available projectile";
        if (Kind == AttackPhaseKind.Projectiles && Shot != -3 && Count > 16) return "native projectiles support at most 16 shots per volley; use planned bullets for dense patterns";
        return null;
    }
}

public static partial class EventCombat
{
    private static CommandKind[] PlanCommands() => new[]
    {
        new CommandKind("enemyplan", "Design enemy attack plan", Group, "Arrange projectile, melee and recovery phases. Replay and scrub their timing and hit areas. Planned bullets support dense patterns without native sprite slots. A plan can control the enemy or run beside its normal AI.", new[] { Target(), new CommandParam("Wait for finite plan to finish", ParamKind.YesNo) }),
        new CommandKind("enemyplanstop", "Stop enemy attack plan", Group, "Stops this enemy's attack plan, clears its planned bullets and native shots, and restores the movement and appearance it had before the plan.", new[] { Target() }),
    };
}
