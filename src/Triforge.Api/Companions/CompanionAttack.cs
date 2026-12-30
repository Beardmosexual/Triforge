using System;

namespace Triforge.Api;

/// <summary>
/// One thing a <see cref="Companion"/> does to a foe, or for Link: a blow, a shot, a spell that heals. The ready ones (<see cref="Strike"/>,
/// <see cref="Shoot"/>, <see cref="Heal"/>) are a start: every number can be changed, and <see cref="Does"/> takes code of your own.
/// <code>
/// var fairy = ctx.AddCompanion("fairy", "Fairy");
/// fairy.Attacks.Add(CompanionAttack.Heal(hearts: 1));
/// // sleep dust: no blow at all, all within reach fall asleep
/// fairy.Attacks.Add(new CompanionAttack { Range = 40, Rest = 300, Does = (c, foe) => foe?.Statuses.Give(Game.Statuses.Frozen) });
/// </code>
/// </summary>
public sealed record CompanionAttack
{
    /// <summary>A name for the mod's own code, and for others to find it by.</summary>
    public string Name { get; set; }

    // ---- when

    /// <summary>How near the foe has to be, pixels (24).</summary>
    public int Range { get; set; } = 24;
    /// <summary>Nearer than this he steps back first (0: he does not mind).</summary>
    public int KeepsAway { get; set; }
    /// <summary>How long it takes, frames (20).</summary>
    public int Frames { get; set; } = 20;
    /// <summary>The frame of it that hits (8).</summary>
    public int HitsAt { get; set; } = 8;
    /// <summary>Before he does it again, frames (40).</summary>
    public int Rest { get; set; } = 40;
    /// <summary>It needs a foe (true); false: he does it whenever <see cref="When"/> says so.</summary>
    public bool NeedsFoe { get; set; } = true;
    /// <summary>Only while this says so; null: always. Asked often: it only looks.</summary>
    public Func<Companion, bool> When { get; set; }

    // ---- what it does

    /// <summary>Health it takes (2; the Fighter's Sword takes 2, the Master Sword 4).</summary>
    public int Damage { get; set; } = 2;
    /// <summary>
    /// It hurts as this weapon of the game's does: much, little, or not at all, by the enemy, with all it does besides (it burns, it stuns).
    /// <see cref="Damage"/> then does not count. Null (default): it takes <see cref="Damage"/> from anybody.
    /// </summary>
    public Weapon? As { get; set; }
    /// <summary>The same with a sword of Link's, 1 to 4; 0 (default): it is none.</summary>
    public int SwordLevel { get; set; }
    /// <summary>It does nothing to an enemy this weapon of the game's does nothing to; from the others it takes <see cref="Damage"/>. Null (default): it asks nothing.</summary>
    public Weapon? Obeys { get; set; }
    /// <summary>With <see cref="As"/> or <see cref="SwordLevel"/>: this part of what Link's own would take (1: as much). At least 1.</summary>
    public double Power { get; set; } = 1;
    /// <summary>How hard it pushes, 1/16 pixel a frame (32).</summary>
    public int Push { get; set; } = 32;
    /// <summary>It hits all foes within reach before him, not only his (true; a shot: the first it meets).</summary>
    public bool HitsAll { get; set; } = true;
    /// <summary>What it puts on whom it hits: burning, frozen, one of a mod's own; null: nothing.</summary>
    public StatusEffect Gives { get; set; }
    /// <summary>A shot instead of a blow: how fast it flies, 1/16 pixel a frame; 0 (default): a blow.</summary>
    public int ShotSpeed { get; set; }
    /// <summary>He sends so many shots at once (1), spread over <see cref="Cone"/>.</summary>
    public int Shots { get; set; } = 1;
    /// <summary>How wide several shots spread, degrees (40).</summary>
    public double Cone { get; set; } = 40;
    /// <summary>A shot bursts where it meets a foe or a wall, and hits all foes so near, pixels; 0 (default): it does not.</summary>
    public int Blast { get; set; }
    /// <summary>What it does in place of a blow or a shot: he, and his foe (null when there is none).</summary>
    public Action<Companion, Sprite> Does { get; set; }
    /// <summary>
    /// What it does to the world where it hits, as this tool does it: <c>Game.Tools.Fire</c> lights the torches it meets. The enemies are hit by the
    /// attack, not by the tool. With <see cref="Stroke"/>, null: the stroke's or the weapon's own.
    /// </summary>
    public Tool Tool { get; set; }

    // ---- charged

    /// <summary>
    /// He gathers strength for so many frames before it (180: 3 seconds), standing still; a blow against him, a push or an order ends that, and all is
    /// lost. 0 (default): he does it at once.
    /// </summary>
    public int Charge { get; set; }
    /// <summary>He only begins to charge with no foe so near, pixels (56).</summary>
    public int ChargeRoom { get; set; } = 56;
    /// <summary>How long he waits, once the charge was broken, before he tries again, frames (60).</summary>
    public int ChargeRest { get; set; } = 60;
    /// <summary>The light he gathers, 0xAABBGGRR; null: white.</summary>
    public uint? ChargeColor { get; set; }

    // ---- what is seen and heard

    /// <summary>What he strikes with, pointing right, or what flies; null: a plain one.</summary>
    public ModImage Image { get; set; }
    /// <summary>How large what flies is drawn (1).</summary>
    public double ImageScale { get; set; } = 1;
    /// <summary>Link's pose while it lasts, for one who looks like him (<see cref="Companion.LinkLook"/>); null: the stroke's, or none.</summary>
    public BodyPose? Pose { get; set; }
    /// <summary>What is heard as it hits or flies off; null: nothing.</summary>
    public SoundEffect? Sound { get; set; } = SoundEffect.SwordSwing1;

    // ---- code of your own

    /// <summary>He begins it.</summary>
    public Action<Companion> Started { get; set; }
    /// <summary>It hurt somebody.</summary>
    public Action<Companion, Sprite> Hit { get; set; }
    /// <summary>Draws it in place of the ready picture, each frame of it; how much of it is over: <see cref="Companion.AttackPart"/>.</summary>
    public Action<Companion> Draw { get; set; }

    // ---- with a weapon, for a friend

    /// <summary>The weapon of a mod's that he strikes with (<see cref="ModContext.AddWeapon"/>): its picture, and where it goes; null: none.</summary>
    public ModWeapon Weapon { get; set; }
    /// <summary>How he strikes with it: it hits all along its way, as in Link's hands. Its and the weapon's events are for Link alone.</summary>
    public WeaponStroke Stroke { get; set; }
    /// <summary>It is a shot that goes to a hurt friend (Link or another companion) and gives him so much health, eighths of a heart; 0: it is not.</summary>
    public int Heals { get; set; }
    /// <summary>It heals everybody so near to him at once, Link too, pixels, instead of sending a shot to one; 0 (default): it does not.</summary>
    public int HealsAround { get; set; }
    /// <summary>Who has less than this part of his health is a hurt friend (0.6).</summary>
    public double HealsBelow { get; set; } = 0.6;
    /// <summary>His shot has healed: who sent it, and whom it healed (null: Link).</summary>
    public Action<Companion, Companion> Healed { get; set; }

    // ---- ready ones

    /// <summary>A stroke with a weapon of a mod's.</summary>
    /// <param name="weapon">The weapon.</param>
    /// <param name="stroke">How; null: the first of its strokes.</param>
    /// <param name="damage">What it takes from whom it hits.</param>
    /// <param name="range">From how far he strikes, pixels.</param>
    /// <param name="rest">Before he can again, frames.</param>
    public static CompanionAttack With(ModWeapon weapon, WeaponStroke stroke = null, int damage = 3, int range = 32, int rest = 40)
    {
        ArgumentNullException.ThrowIfNull(weapon);
        stroke ??= weapon.Strokes.Count > 0 ? weapon.Strokes[0] : WeaponStroke.Slash();
        return new() { Name = weapon.Id, Weapon = weapon, Stroke = stroke, Damage = damage, Range = range, Rest = rest, Frames = stroke.Frames, HitsAt = Math.Max(0, stroke.HitsFrom), Push = stroke.Push, Sound = stroke.Sound };
    }

    /// <summary>A cut with the sword as Link does it, for a companion who looks like him. It hurts an enemy as that sword of Link's does, or not at all.</summary>
    /// <param name="level">Which sword: 1 the Fighter's, 2 the Master Sword, 3 tempered, 4 golden.</param>
    /// <param name="range">From how far he strikes, pixels.</param>
    /// <param name="rest">Before he can again, frames.</param>
    public static CompanionAttack Sword(int level = 1, int range = 28, int rest = 36) =>
        new() { Name = "sword", Damage = 2, SwordLevel = Math.Clamp(level, 1, 4), Range = range, Rest = rest, Frames = 24, HitsAt = 8, Pose = BodyPose.SwingingSword };

    /// <summary>An arrow from a bow: it hurts whom Link's arrows hurt, half as much (<see cref="Power"/>).</summary>
    public static CompanionAttack Bow(int range = 112, int rest = 60) =>
        new() { Name = "bow", Damage = 4, As = Api.Weapon.Arrow, Power = 0.5, Range = range, KeepsAway = 64, ShotSpeed = 56, Frames = 26, HitsAt = 14, Rest = rest, Image = CompanionPictures.Arrow, Pose = BodyPose.DrawingBow, Sound = SoundEffect.ArrowShoot };

    /// <summary>A flame from the fire rod: it hurts, or sets aflame, whom Link's would, half as much (<see cref="Power"/>).</summary>
    public static CompanionAttack FireRod(int range = 96, int rest = 80) =>
        new() { Name = "fire rod", Damage = 8, As = Api.Weapon.FireRod, Power = 0.5, Range = range, KeepsAway = 64, ShotSpeed = 44, Frames = 26, HitsAt = 12, Rest = rest, Image = CompanionPictures.Flame, Pose = BodyPose.UsingRod, Sound = SoundEffect.FireRod };

    /// <summary>A spell that flies to a hurt friend, Link or another companion, and heals him.</summary>
    /// <param name="hearts">How many hearts.</param>
    /// <param name="below">Who has less than this part of his health.</param>
    /// <param name="range">How far it goes, pixels.</param>
    /// <param name="rest">Before he can again, frames.</param>
    public static CompanionAttack HealingShot(double hearts = 2, double below = 0.6, int range = 160, int rest = 240)
    {
        return new() { Name = "healing shot", NeedsFoe = false, Frames = 32, HitsAt = 18, Rest = rest, Damage = 0, Heals = (int)Math.Round(hearts * 8), HealsBelow = below, Range = range, ShotSpeed = 40, Sound = SoundEffect.ArrowShoot, Pose = BodyPose.UsingRod };
    }


    /// <summary>A blow with what he holds.</summary>
    public static CompanionAttack Strike(int damage = 2, int range = 26, int rest = 36) => new() { Name = "strike", Damage = damage, Range = range, Rest = rest };

    /// <summary>Arrows in a cone, after he drew his bow for a while (1.5 seconds).</summary>
    public static CompanionAttack Volley(int arrows = 3, double cone = 40, int charge = 90, int rest = 200) =>
        Bow() with { Name = "volley", Shots = arrows, Cone = cone, Charge = charge, Rest = rest, ChargeColor = 0xffa0e0ff };

    /// <summary>A small flame of a mage's, quick and weak.</summary>
    public static CompanionAttack Spark(int damage = 2, int range = 96, int rest = 40) =>
        new() { Name = "spark", Damage = damage, Range = range, KeepsAway = 64, ShotSpeed = 48, Rest = rest, Image = CompanionPictures.Flame, Pose = BodyPose.UsingRod, Sound = SoundEffect.FireRod };

    /// <summary>A great ball of fire, after 3 seconds of gathering it: it bursts and burns all around whom the fire rod hurts.</summary>
    public static CompanionAttack Fireball(int damage = 8, int blast = 36, int charge = 180, int rest = 300) =>
        new() { Name = "fireball", Damage = damage, Obeys = Api.Weapon.FireRod, Range = 120, KeepsAway = 64, ShotSpeed = 32, Blast = blast, Charge = charge, Rest = rest, Frames = 30, HitsAt = 10, ImageScale = 2, Image = CompanionPictures.Flame, Gives = StatusRegistry.Instance.Burning, Pose = BodyPose.UsingRod, Sound = SoundEffect.FireRod, ChargeColor = 0xff50a0ff };

    /// <summary>A burst of cold, after 3 seconds of gathering it: it freezes all around where it lands whom the ice rod hurts.</summary>
    public static CompanionAttack IceBlast(int damage = 4, int blast = 44, int charge = 180, int rest = 360) =>
        new() { Name = "ice blast", Damage = damage, Obeys = Api.Weapon.IceRod, Range = 120, KeepsAway = 64, ShotSpeed = 36, Blast = blast, Charge = charge, Rest = rest, Frames = 30, HitsAt = 10, ImageScale = 1.6, Image = CompanionPictures.Ice, Gives = StatusRegistry.Instance.Frozen, Pose = BodyPose.UsingRod, Sound = SoundEffect.IceRod, ChargeColor = 0xffffe0a0 };

    /// <summary>A circle that heals everybody in it, Link too, after 3 seconds of gathering it: once two of them, or one badly, need it.</summary>
    public static CompanionAttack HealingCircle(double hearts = 3, double below = 0.6, int around = 72, int charge = 180, int rest = 600) =>
        new() { Name = "healing circle", NeedsFoe = false, Damage = 0, Heals = (int)Math.Round(hearts * 8), HealsBelow = below, HealsAround = around, Range = around, Charge = charge, Rest = rest, Frames = 30, HitsAt = 6, Pose = BodyPose.UsingRod, Sound = SoundEffect.HeartRefill, ChargeColor = 0xff90ff90,
            When = c => CompanionRunner.InNeed(c, around, below) >= 2 };

    /// <summary>A heavy blow: a long swing back, much harm, a hard push, and long before the next.</summary>
    public static CompanionAttack Heavy(int damage = 6, int range = 30, int rest = 70) => new() { Name = "heavy", Damage = damage, Range = range, Rest = rest, Frames = 40, HitsAt = 24, Push = 64 };

    /// <summary>A shot that flies until it meets a foe or a wall. It never hurts Link.</summary>
    public static CompanionAttack Shoot(int damage = 2, int range = 104, int speed = 48, int rest = 50) =>
        new() { Name = "shoot", Damage = damage, Range = range, KeepsAway = 44, ShotSpeed = speed, Rest = rest, Sound = SoundEffect.ArrowShoot };

    /// <summary>He gives Link hearts back when Link has lost some, now and then.</summary>
    /// <param name="hearts">How many.</param>
    /// <param name="below">Once Link has less than this part of his hearts (0.5: half).</param>
    /// <param name="rest">Before he can again, frames.</param>
    public static CompanionAttack Heal(double hearts = 1, double below = 0.5, int rest = 600) => new()
    {
        Name = "heal", NeedsFoe = false, Frames = 40, HitsAt = 24, Rest = rest, Damage = 0, Sound = SoundEffect.HeartRefill,
        When = c => Game.Link.Health < Game.Link.MaxHealth * below && c.DistanceTo(Game.Link) < 64,
        Does = (_, _) => Game.Link.Heal((int)Math.Round(hearts * 8)),
    };
}
