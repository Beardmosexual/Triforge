using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.ZeldaGame;

namespace Triforge.Api;

/// <summary>How companions fight: they know where every enemy is, how big it is and what it does, and follow a script.</summary>
internal static class CompanionFight
{
    // ---- what the game's own enemies do

    public static void Fill(IDictionary<SpriteId, EnemyGuide> guides)
    {
        // He stands and whirls his ball (1, 2), lets it fly and hauls it back (3).
        guides[SpriteId.BallAndChainTrooper] = new EnemyGuide
        {
            Reach = 40,
            Doing = s => Ram.sprite_ai_state[s.Slot] switch
            {
                1 or 2 => EnemyDoing.WindsUp,
                3 => Ram.sprite_delay_aux2[s.Slot] >= 8 ? EnemyDoing.Strikes : EnemyDoing.Rests,
                _ => EnemyDoing.Goes,
            },
            Blows = s => Ram.sprite_ai_state[s.Slot] < 2 ? Array.Empty<Box>() : new[] { At(s, SpriteMain.ChainBallTrooper_Ball(s.Slot), 14) },
        };
        // His tail: he stands still before it, then it sweeps the floor before him.
        guides[SpriteId.HelmasaurKing] = new EnemyGuide
        {
            Body = (-26, -30, 68, 72),
            Reach = 36,
            Doing = s => Ram.sprite_anim_clock[s.Slot] switch
            {
                2 or 3 => EnemyDoing.Strikes,
                1 => EnemyDoing.WindsUp,
                _ => Ram.sprite_delay_aux1[s.Slot] > 96 ? EnemyDoing.WindsUp : EnemyDoing.Goes,
            },
            Blows = Tail,
        };
    }

    private static Box At(Sprite s, (int X, int Y) off, int size) => new(s.X + off.X, s.Y + off.Y, size, size);

    private static IEnumerable<Box> Tail(Sprite s)
    {
        if (Ram.sprite_anim_clock[s.Slot] is not (2 or 3))
            yield break;
        for (int i = Ram.overlord_gen2[3]; i < 16; i += 2)
            yield return At(s, ((sbyte)Ram.overlord_x_lo[i + 5] + 2, (sbyte)Ram.overlord_y_lo[i + 5] + 2), 12);
    }

    public static EnemyGuide GuideOf(Sprite s) => CompanionRegistry.Instance.Guides.Find(s);

    // ---- this foe, this frame

    /// <summary>Pixels between a companion's body, standing there, and a box.</summary>
    public static int Gap(Box b, int x, int y)
    {
        int dx = Math.Max(Math.Max(b.X - (x + 14), x + 2 - (b.X + b.Width)), 0), dy = Math.Max(Math.Max(b.Y - (y + 16), y + 2 - (b.Y + b.Height)), 0);
        return dx == 0 || dy == 0 ? dx + dy : (int)Math.Sqrt(dx * dx + dy * dy);
    }

    public static FoeNow Watch(Companion c, Sprite foe)
    {
        var s = c.S;
        var guide = GuideOf(foe);
        var doing = EnemyDoing.Goes;
        if (guide?.Doing is { } tell)
            CompanionRunner.Call(c, "EnemyGuide.Doing", () => doing = tell(foe));
        if (s.Seeing != foe.Slot || s.Doing != (int)doing)
        {
            // (one blow, wound up and struck, slips by him as a whole or not at all)
            if (s.Seeing != foe.Slot || doing != EnemyDoing.Strikes || s.Doing != (int)EnemyDoing.WindsUp)
            {
                s.DoingFor = 0;
                s.Slipped = GameRandom.Instance.Next(1000) < c.Slips * 1000;
            }
            (s.Seeing, s.Doing) = (foe.Slot, (int)doing);
        }
        s.DoingFor++;
        var body = Bodies.Of(foe);
        return new FoeNow
        {
            Sprite = foe, Body = body, Doing = doing, For = s.DoingFor, Reach = guide?.Reach ?? 0,
            IsNoticed = s.DoingFor > c.Reaction && !s.Slipped, Far = Gap(body, s.X, s.Y),
        };
    }

    // ---- the ready script

    public static void Ready(Companion c, FoeNow foe)
    {
        var s = c.S;
        if (foe.Reach > 0 && foe.IsNoticed && foe.Doing is EnemyDoing.WindsUp or EnemyDoing.Strikes)
        {
            // out of its reach, and there he waits for it to have struck
            if (foe.Far < foe.Reach)
                StepAway(c, foe.Body, foe.Reach + 4, c.Speed * 5 / 4);
            else
                Stand(c, foe.Body);
            return;
        }
        if (s.Back > 0)
        {
            s.Back--;
            if (foe.Far < c.StepsBack)
            {
                StepAway(c, foe.Body, c.StepsBack, c.Speed);
                return;
            }
        }
        // (from afar he gets away first, when it has come close)
        if (c.Class.Stands is > 32 and var room && foe.Far < room / 2 && StepAway(c, foe.Body, room, c.Speed))
            return;
        foreach (var t in c.Tactics.ToArray())
        {
            bool did = false;
            if (t.Does is { } does)
                CompanionRunner.Call(c, "tactic " + t.Name, () => did = does(c, foe));
            if (did || s.Attack >= 0)
                return;
        }
        if (TryAttack(c, foe))
            return;
        // the nearest blow he will have ready says how near he goes
        CompanionAttack next = null;
        int least = int.MaxValue;
        for (int i = 0; i < c.Attacks.Count; i++)
            if (c.Attacks[i].NeedsFoe && (i < s.Rests.Length ? s.Rests[i] : 0) is var rest && rest < least && CompanionRunner.IsReady(c, i, true))
                (least, next) = (rest, c.Attacks[i]);
        if (next == null)
        {
            Stand(c, foe.Body);
            return;
        }
        int stands = Math.Min(c.Class.Stands ?? Math.Max(0, next.KeepsAway - 16), Within(next) - 2);
        if (stands > 0 && foe.Far < stands - 6 && StepAway(c, foe.Body, stands, c.Speed))
            return;
        // (from afar one side is as good as another)
        if (stands > 32 && SpriteOf(c)?.CanSee(foe.Sprite) == true && foe.Far <= Within(next))
        {
            Stand(c, foe.Body);
            return;
        }
        int gap = stands > 0 ? stands : Math.Min(Within(next) - 3, least > 12 ? Math.Max(c.StepsBack, 6) : 6);
        GoBeside(c, foe, Math.Max(gap, 5), foe.Doing == EnemyDoing.Rests ? c.Speed * 5 / 4 : c.Speed);
    }

    private static Sprite SpriteOf(Companion c) => CompanionRunner.SpriteOf(c);

    // An attack's range is told from middle to middle of two that are 16 wide.
    private static int Within(CompanionAttack a) => Math.Max(4, a.Range - 14);

    public static bool TryAttack(Companion c, FoeNow foe)
    {
        var s = c.S;
        if (s.Attack >= 0 || foe.Sprite.Floor != s.Floor || SpriteOf(c) is not { } body)
            return false;
        for (int i = 0; i < c.Attacks.Count; i++)
        {
            var a = c.Attacks[i];
            if (!a.NeedsFoe || foe.Far > Within(a) || !CompanionRunner.IsReady(c, i, false) || foe.Far > 12 && !body.CanSee(foe.Sprite))
                continue;
            s.Back = a.Frames + a.Charge + c.StepsBack;
            CompanionRunner.Use(c, a, foe.Sprite);
            Face(c, foe.Body);
            return true;
        }
        return false;
    }

    /// <summary>He looks at the nearest part of it.</summary>
    public static void Face(Companion c, Box b)
    {
        var s = c.S;
        int dx = Math.Clamp(s.X + 8, b.X, b.X + b.Width) - s.X - 8, dy = Math.Clamp(s.Y + 8, b.Y, b.Y + b.Height) - s.Y - 8;
        if (dx == 0 && dy == 0)
            (dx, dy) = (b.X + b.Width / 2 - s.X - 8, b.Y + b.Height / 2 - s.Y - 8);
        s.Facing = (int)CompanionRunner.Toward((Facing)s.Facing, dx, dy);
    }

    private static void Stand(Companion c, Box b)
    {
        c.S.Walking = false;
        Face(c, b);
    }

    /// <summary>He goes to the side of it that suits him: near, not before its face, not where another stands.</summary>
    public static bool GoBeside(Companion c, FoeNow foe, int gap, int speed)
    {
        var s = c.S;
        if (SpriteOf(c) is not { } body)
            return false;
        var b = foe.Body;
        int best = int.MaxValue, bx = 0, by = 0;
        for (int d = 0; d < 4; d++)
        {
            int along = d < 2 ? Math.Clamp(s.X, b.X - 2, Math.Max(b.X - 2, b.X + b.Width - 14)) : Math.Clamp(s.Y, b.Y - 2, Math.Max(b.Y - 2, b.Y + b.Height - 14));
            var (x, y) = (Facing)d switch
            {
                Facing.Up => (along, b.Y - gap - 16),
                Facing.Down => (along, b.Y + b.Height + gap - 2),
                Facing.Left => (b.X - gap - 14, along),
                _ => (b.X + b.Width + gap - 2, along),
            };
            if (!body.CanStandAt(x, y))
                continue;
            int cost = Math.Max(Math.Abs(x - s.X), Math.Abs(y - s.Y)) + (foe.Body.Width <= 32 && (Facing)d == foe.Sprite.Facing ? 32 : 0);
            foreach (var t in c.Tactics)
                if (t.Suits is { } suits)
                    CompanionRunner.Call(c, "tactic " + t.Name, () => cost += suits(c, foe, x, y));
            foreach (var o in CompanionRunner.With)
                if (o != c && !o.S.Down)
                    cost += Crowded(c, x, y, o.S.X, o.S.Y);
            cost += Crowded(c, x, y, Game.Link.X, Game.Link.Y + 8);
            if (cost < best)
                (best, bx, by) = (cost, x, y);
        }
        if (best == int.MaxValue)
            return false;
        if (Math.Max(Math.Abs(bx - s.X), Math.Abs(by - s.Y)) <= 1)
        {
            Stand(c, b);
            return true;
        }
        bool goes = CompanionRunner.WalkTo(c, bx, by, speed) != WalkState.NoWay;
        if (foe.Far < kFaces)
            Face(c, b);
        return goes;
    }

    // ---- the ready tactics

    public static int Flank(Companion c, FoeNow foe, int x, int y)
    {
        // whom it is after, and so where its back is
        var after = CompanionAim.Of(foe.Sprite.Slot);
        if (after == c)
            return 0;
        var b = foe.Body;
        int mx = b.X + b.Width / 2, my = b.Y + b.Height / 2;
        double fx = (after?.S.X ?? Game.Link.X) + 8 - mx, fy = (after?.S.Y ?? Game.Link.Y + 8) + 8 - my, ox = x + 8 - mx, oy = y + 8 - my;
        double far = Math.Sqrt((fx * fx + fy * fy) * (ox * ox + oy * oy));
        return far < 1 ? 0 : 32 + (int)((fx * ox + fy * oy) * 32 / far);
    }

    public static bool Kite(Companion c, FoeNow foe)
    {
        int room = Math.Max(40, c.Class.Stands ?? 0);
        return CompanionAim.Of(foe.Sprite.Slot) == c && c.S.Back == 0 && foe.Far < room - 12 && StepAway(c, foe.Body, room, c.Speed);
    }

    // It follows him: a little farther from Link with each step, until there is room enough. (He strikes first, when he can.)
    public static bool Lead(Companion c, FoeNow foe)
    {
        var s = c.S;
        if (CompanionAim.Of(foe.Sprite.Slot) != c || foe.Far >= 40)
            return false;
        if (TryAttack(c, foe))
            return true;
        int dx = s.X - Game.Link.X, dy = s.Y - Game.Link.Y - 8, far = Math.Max(1, Math.Max(Math.Abs(dx), Math.Abs(dy)));
        if (far >= Math.Min(88, c.Sight) || SpriteOf(c) is not { } body)
            return false;
        int vx = dx * 8 / far, vy = dy * 8 / far;
        if (vx == 0 && vy == 0 || !body.CanStandAt(s.X + vx * 2, s.Y + vy * 2) || Gap(foe.Body, s.X + vx, s.Y + vy) < foe.Far)
            return false;
        CompanionRunner.Go(c, vx * c.Speed / 8, vy * c.Speed / 8);
        Face(c, foe.Body);
        return true;
    }

    // How much it speaks against a place that somebody is near it.
    private static int Crowded(Companion c, int x, int y, int ox, int oy) =>
        Math.Max(Math.Abs(ox - x), Math.Abs(oy - y)) is var far && far < 14 ? 48 + c.Spreads : Math.Max(0, c.Spreads - far);

    private const int kFaces = 48;

    private static readonly (int X, int Y)[] s_ways = { (0, -8), (6, -6), (8, 0), (6, 6), (0, 8), (-6, 6), (-8, 0), (-6, -6) };

    /// <summary>He gets away from it, until there are so many pixels between them.</summary>
    /// <returns>False: he is that far, or has no room.</returns>
    public static bool StepAway(Companion c, Box b, int far, int speed)
    {
        var s = c.S;
        int now = Gap(b, s.X, s.Y);
        if (now >= far || SpriteOf(c) is not { } body)
            return false;
        int best = int.MinValue, wx = 0, wy = 0;
        foreach (var (x, y) in s_ways)
        {
            if (!body.CanStandAt(s.X + x, s.Y + y) || !body.CanStandAt(s.X + x * 2, s.Y + y * 2))
                continue;
            int good = Gap(b, s.X + x * 2, s.Y + y * 2) * 4;
            foreach (var other in PerkRunner.Foes(f => f.Floor == s.Floor && f.IsActive))
                if (Bodies.Of(other) is var o && o != b)
                    good -= Math.Max(0, 14 - Gap(o, s.X + x * 2, s.Y + y * 2)) * 4;
            // (rather not towards Link and the others)
            good -= Crowded(c, s.X + x * 2, s.Y + y * 2, Game.Link.X, Game.Link.Y + 8);
            foreach (var o in CompanionRunner.With)
                if (o != c && !o.S.Down)
                    good -= Crowded(c, s.X + x * 2, s.Y + y * 2, o.S.X, o.S.Y) / 2;
            good += x == s.WentX && y == s.WentY ? 6 : 0;
            if (good > best)
                (best, wx, wy) = (good, x, y);
        }
        if (best == int.MinValue)
        {
            Face(c, b);
            return false;
        }
        (s.WentX, s.WentY) = (wx, wy);
        CompanionRunner.Go(c, wx * speed / 8, wy * speed / 8);
        // (he does not turn his back on something that near)
        if (now < kFaces)
            Face(c, b);
        return true;
    }

    // ---- besides the foe he goes for

    /// <summary>A shot would hit him soon: he steps out of its way. Somebody else near whirls a flail: out of its reach.</summary>
    public static bool Careful(Companion c, Sprite foe)
    {
        var s = c.S;
        if (SpriteOf(c) is not { } body)
            return false;
        int slot = -1, side = 0;
        Sprite shot = null;
        foreach (var f in Game.Actors.Sprites)
        {
            if (!f.IsAlive || !f.IsShot || f.Floor != s.Floor || (Ram.sprite_bump_damage[f.Slot] & 0xf) == 0 || f.Maker is { ModType: CompanionBody })
                continue;
            var b = f.HitBox;
            int dx = s.X + 8 - b.X - b.Width / 2, dy = s.Y + 9 - b.Y - b.Height / 2, vx = f.VelocityX, vy = f.VelocityY, v2 = vx * vx + vy * vy;
            if (v2 == 0 || dx * vx + dy * vy <= 0 || dx * dx + dy * dy > 72 * 72)
                continue;
            int off = (dx * vy - dy * vx) / Math.Max(1, (int)Math.Sqrt(v2));   // how far beside him it goes by, and on which side
            if (Math.Abs(off) < 12 + (b.Width + b.Height) / 4)
            {
                (slot, side, shot) = (f.Slot, off, f);
                break;
            }
        }
        if (slot != s.ShotSeen)
        {
            (s.ShotSeen, s.ShotFor) = (slot, 0);
            s.ShotSlipped = slot >= 0 && GameRandom.Instance.Next(1000) < c.Slips * 1000;
        }
        if (shot != null && ++s.ShotFor > c.Reaction && !s.ShotSlipped && c.AvoidsShots)
        {
            int vx = shot.VelocityX, vy = shot.VelocityY, most = Math.Max(1, Math.Max(Math.Abs(vx), Math.Abs(vy))), to = side >= 0 ? 1 : -1;
            for (int i = 0; i < 2; i++, to = -to)
            {
                int x = vy * to * 8 / most, y = -vx * to * 8 / most;
                if (!body.CanStandAt(s.X + x, s.Y + y))
                    continue;
                int looks = s.Facing;   // (a step aside, with his eyes on it)
                CompanionRunner.Go(c, x * c.Speed / 8, y * c.Speed / 8);
                s.Facing = looks;
                return true;
            }
        }
        // (once he makes room he makes a little more than he must, or he would be back at once)
        int more = s.Clears > 0 ? 8 : 0;
        s.Clears = Math.Max(0, s.Clears - 1);
        foreach (var other in PerkRunner.Foes(f => f != foe && f.Floor == s.Floor && f.IsActive))
        {
            var b = Bodies.Of(other);
            int gap = Gap(b, s.X, s.Y);
            if (c.KeepsClear > 0 && c.KeepsClear + more > gap && StepAway(c, b, c.KeepsClear + 8, c.Speed))
            {
                s.Clears = 12;
                return true;
            }
            if (GuideOf(other) is not { Reach: > 0, Doing: { } tell } guide || gap >= guide.Reach || s.Slipped)
                continue;
            var doing = EnemyDoing.Goes;
            CompanionRunner.Call(c, "EnemyGuide.Doing", () => doing = tell(other));
            if (doing is EnemyDoing.WindsUp or EnemyDoing.Strikes && StepAway(c, b, guide.Reach, c.Speed * 5 / 4))
                return true;
        }
        return false;
    }

    /// <summary>What of an enemy, besides its body, hits him now.</summary>
    public static bool IsStruck(Companion c, Sprite foe)
    {
        if (GuideOf(foe)?.Blows is not { } blows)
            return false;
        bool hit = false;
        var s = c.S;
        CompanionRunner.Call(c, "EnemyGuide.Blows", () => hit = blows(foe).Any(b => b.X < s.X + 13 && b.X + b.Width > s.X + 3 && b.Y < s.Y + 15 && b.Y + b.Height > s.Y + 3));
        return hit;
    }
}
