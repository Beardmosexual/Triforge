using System;
using System.Collections.Generic;

namespace Triforge.Api;

/// <summary>
/// One stroke of a <see cref="ModWeapon"/>: how the weapon goes through the air, how long it takes, how hard it hits and what Link does
/// meanwhile. The ready ones (<see cref="Slash"/>, <see cref="Thrust"/>, <see cref="Slam"/>, <see cref="Spin"/>, <see cref="Lash"/>) are
/// a start: every number can be changed, and <see cref="Angle"/>, <see cref="Reach"/> and <see cref="Shape"/> take a path of your own.
/// <code>
/// var weapon = ctx.AddWeapon("axe");
/// // a wide cut, then a heavy one from above
/// weapon.Strokes.Add(WeaponStroke.Slash(reach: 28, degrees: 200));
/// weapon.Strokes.Add(new WeaponStroke(WeaponStroke.Slam(reach: 30)) { Cuts = 3, Push = 90 });
/// </code>
/// </summary>
public sealed record WeaponStroke
{
    /// <summary>A stroke straight ahead that does not move: give it a path.</summary>
    public WeaponStroke() { }

    /// <summary>Another one's copy.</summary>
    public WeaponStroke(WeaponStroke other)
    {
        ArgumentNullException.ThrowIfNull(other);
        (Name, Frames, HitsFrom, HitsTo, NextFrom) = (other.Name, other.Frames, other.HitsFrom, other.HitsTo, other.NextFrom);
        (Angle, Reach, Shape, Width) = (other.Angle, other.Reach, other.Shape, other.Width);
        (Cuts, Push, Gives, Every, Most, Breaks, Deflects) = (other.Cuts, other.Push, other.Gives, other.Every, other.Most, other.Breaks, other.Deflects);
        Tool = other.Tool;
        (Step, Walk, Untouchable, Pose, PoseStep, Sound, Trail) = (other.Step, other.Walk, other.Untouchable, other.Pose, other.PoseStep, other.Sound, other.Trail);
        (Started, Moving, Hit, Ended, Draw) = (other.Started, other.Moving, other.Hit, other.Ended, other.Draw);
    }

    // ---- when

    /// <summary>A name for the mod's own code, and for others to find it by.</summary>
    public string Name { get; set; }
    /// <summary>How long it has Link, frames (16).</summary>
    public int Frames { get; set; } = 16;
    /// <summary>The first frame it hits (0).</summary>
    public int HitsFrom { get; set; }
    /// <summary>The last frame it hits; null: to its end.</summary>
    public int? HitsTo { get; set; }
    /// <summary>From this frame on, the button pressed again goes over to the next stroke at once; null: only at its end. A press before is remembered.</summary>
    public int? NextFrom { get; set; }

    // ---- where: all from Link's hand, by the part of the stroke that is over (0 to 1)

    /// <summary>Where the weapon points, degrees clockwise from the way Link faces: -90 is to his left. Null: straight ahead.</summary>
    public Func<double, double> Angle { get; set; }
    /// <summary>How far it reaches, pixels. Null: as long as its picture.</summary>
    public Func<double, double> Reach { get; set; }
    /// <summary>
    /// A path of your own, for a weapon that bends (a whip, a chain, two blades): the points it goes through, pixels from Link's hand,
    /// x the way he faces and y to his right. Null: a straight line by <see cref="Angle"/> and <see cref="Reach"/>.
    /// </summary>
    public Func<double, IReadOnlyList<(double X, double Y)>> Shape { get; set; }
    /// <summary>How thick what hits is, pixels (8).</summary>
    public double Width { get; set; } = 8;

    // ---- what it does

    /// <summary>How hard it hits, in cuts of the sword Link has (1), so that it grows with him. <see cref="ModWeapon.Power"/> multiplies it.</summary>
    public double Cuts { get; set; } = 1;
    /// <summary>How hard it pushes, 1/16 pixel a frame (48; 0 to 127).</summary>
    public int Push { get; set; } = 48;
    /// <summary>What it puts on whom it hits: frozen, burning, one of a mod's own; null: the weapon's (<see cref="ModWeapon.Gives"/>).</summary>
    public StatusEffect Gives { get; set; }
    /// <summary>It hits the same enemy again after so many frames (9 at least); null: once.</summary>
    public int? Every { get; set; }
    /// <summary>How many enemies it hits at most; null: all it touches.</summary>
    public int? Most { get; set; }
    /// <summary>It cuts bushes and grass and breaks pots; null: as the weapon (<see cref="ModWeapon.Breaks"/>).</summary>
    public bool? Breaks { get; set; }
    /// <summary>What it does to the world where it goes; null: the weapon's (<see cref="ModWeapon.Tool"/>).</summary>
    public Tool Tool { get; set; }
    /// <summary>It strikes enemies' shots out of the air.</summary>
    public bool Deflects { get; set; }

    // ---- Link meanwhile

    /// <summary>How fast he goes the way he faces, by the part that is over: a lunge, a step back (less than 0). Null: he stands.</summary>
    public Func<double, double> Step { get; set; }
    /// <summary>How fast the player can walk him about, without turning him (his walk: 1.5; 0: not at all).</summary>
    public double Walk { get; set; }
    /// <summary>Nothing hurts him during it.</summary>
    public bool Untouchable { get; set; }
    /// <summary>His pose; null: he stands as he is.</summary>
    public BodyPose? Pose { get; set; } = BodyPose.UsingRod;
    /// <summary>Which step of the pose, by the part that is over; null: through all of them once.</summary>
    public Func<double, int> PoseStep { get; set; }

    // ---- what is heard and seen

    /// <summary>What is heard as it starts; null: nothing.</summary>
    public SoundEffect? Sound { get; set; } = SoundEffect.SwordSwing1;
    /// <summary>How many fading pictures of it follow it (3; 0: none).</summary>
    public int Trail { get; set; } = 3;

    // ---- code of your own

    /// <summary>It starts: a shot sent off, magic taken...</summary>
    public Action<WeaponSwing> Started { get; set; }
    /// <summary>Each frame of it, before it hits.</summary>
    public Action<WeaponSwing> Moving { get; set; }
    /// <summary>It hit an enemy.</summary>
    public Action<WeaponSwing, Sprite> Hit { get; set; }
    /// <summary>It is over; true: to its end, false: something stopped it.</summary>
    public Action<WeaponSwing, bool> Ended { get; set; }
    /// <summary>Draws it in place of the weapon's own picture (<see cref="WeaponSwing.DrawReady"/> draws that).</summary>
    public Action<WeaponSwing> Draw { get; set; }

    // ---- ready ones

    private static double Ease(double t) => t * t * (3 - 2 * t);
    private static double Part(double t, double from, double to) => Math.Clamp((t - from) / (to - from), 0, 1);

    /// <summary>A cut from one side to the other; less than 0 degrees: from the other side.</summary>
    public static WeaponStroke Slash(double reach = 24, double degrees = 150, int frames = 14) => new()
    {
        Name = "slash", Frames = frames, NextFrom = frames * 3 / 4, Reach = _ => reach,
        Angle = t => degrees * (Ease(Part(t, 0, 0.75)) - 0.5),
    };

    /// <summary>A stab straight ahead and back.</summary>
    public static WeaponStroke Thrust(double reach = 36, int frames = 16) => new()
    {
        Name = "thrust", Frames = frames, HitsTo = frames * 3 / 4, NextFrom = frames * 3 / 4, Width = 10, Trail = 1,
        Reach = t => reach * (0.35 + 0.65 * Math.Sin(Math.PI * Math.Pow(t, 0.6))), Pose = BodyPose.SwordPoking,
    };

    /// <summary>Lifted, then down hard before him: slow and heavy.</summary>
    public static WeaponStroke Slam(double reach = 26, int frames = 30) => new()
    {
        Name = "slam", Frames = frames, HitsFrom = frames * 2 / 5, HitsTo = frames * 3 / 5, NextFrom = frames - 4, Width = 18, Cuts = 2, Push = 80,
        Reach = _ => reach, Angle = t => -110 * (1 - Part(t, 0.3, 0.45)), Sound = SoundEffect.SwordSwing3,
    };

    /// <summary>All the way round, once or more.</summary>
    public static WeaponStroke Spin(double reach = 26, double turns = 1, int frames = 26) => new()
    {
        Name = "spin", Frames = frames, Reach = _ => reach, Angle = t => 360 * turns * t, Cuts = 2, Trail = 5, Pose = BodyPose.SpinAttacking,
        Sound = SoundEffect.SwordSwing4,
    };

    /// <summary>A whip's crack: it curls back, then shoots out ahead.</summary>
    public static WeaponStroke Lash(double reach = 56, int frames = 24) => new()
    {
        Name = "lash", Frames = frames, HitsFrom = frames / 4, HitsTo = frames * 3 / 4, NextFrom = frames * 3 / 4, Width = 8, Trail = 0, Cuts = 0.5, Push = 24,
        Shape = t =>
        {
            const int kPoints = 12;
            var points = new (double, double)[kPoints + 1];
            double x = 0, y = 0, step = reach / kPoints * Math.Clamp(1.6 * Math.Sin(Math.PI * Math.Clamp(t * 0.95 + 0.05, 0, 1)), 0, 1);
            for (int i = 0; i <= kPoints; i++)
            {
                points[i] = (x, y);
                // (its far end does what the hand did a moment before)
                double turn = -150 * (1 - Ease(Part(t - 0.02 * i, 0, 0.3))) * Math.PI / 180;
                (x, y) = (x + Math.Cos(turn) * step, y + Math.Sin(turn) * step);
            }
            return points;
        },
    };
}
