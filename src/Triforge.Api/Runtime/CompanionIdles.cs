using System;
using System.Linq;
using Triforge.ZeldaGame;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Api;

/// <summary>What companions do while there is nothing to do: when they begin and stop, and the ready <see cref="CompanionIdle"/>s.</summary>
internal static class CompanionIdles
{
    private const int kUnit = 16;   // (as the trail's lengths)

    /// <summary>He is idle in this frame, and it has moved him or had him stand. False: he goes on as always.</summary>
    public static bool Run(Companion c, int way)
    {
        var s = c.S;
        if (c.Idles.Count == 0 && s.Idle < 0 && !s.Strayed)
            return false;
        bool waits = s.Where >= 0;
        // Link goes on: after him again (a step or two of his do not matter to one who is up to something)
        if (c.IsSwimming || !waits && (Math.Abs(way - s.StillAt) > (s.Strayed ? 12 * kUnit : 0) || s.Floor != link_is_on_lower_level))
        {
            Stop(c);
            (s.StillAt, s.StillFor) = (way, 0);
            return false;
        }
        if (s.StillFor < c.IdleAfter)
        {
            // (he has to be where he belongs first)
            s.StillFor = s.Walking ? 0 : s.StillFor + 1;
            return false;
        }
        if (s.Idle < 0 && s.IdleFrame < 0)
        {
            // (on his way out of another's place)
            if (s.IdleFrames-- > 0 && CompanionRunner.WalkTo(c, s.SpotX, s.SpotY, Math.Max(6, c.Speed / 2)) == WalkState.Walking)
                return true;
            (s.HasSpot, s.IdleFrame, s.Walking) = (false, 0, false);
        }
        if (s.Idle < 0 && s.IdleRest > 0)
            s.IdleRest--;
        else if (s.Idle < 0 && IsCrowded(c) && Aside(c) is { } aside)
        {
            (s.HasSpot, s.SpotX, s.SpotY, s.IdleFrame, s.IdleFrames, s.Strayed) = (true, aside.X, aside.Y, -1, 200, true);
            return true;
        }
        else if (s.Idle < 0 && !Choose(c))
            s.IdleRest = 30;
        if (s.Idle < 0)
        {
            if (s.Strayed)
                s.Walking = false;
            return s.Strayed;
        }
        var idle = c.Idling;
        bool goesOn = idle != null && s.IdleFrame < s.IdleFrames;
        s.Strayed = true;
        s.Walking = false;
        s.HopZ = 0;
        if (goesOn && idle.Does is { } does)
        {
            bool more = false;
            CompanionRunner.Call(c, "idle " + idle.Name, () => more = does(c, s.IdleFrame));
            goesOn = more;
        }
        s.IdleFrame++;
        if (!goesOn)
            End(c);
        return true;
    }

    private static bool Choose(Companion c)
    {
        var can = c.Idles.Where(i => i.Chance > 0).Where(i =>
        {
            bool may = true;
            if (i.When is { } when)
                CompanionRunner.Call(c, "idle " + i.Name + " When", () => may = when(c));
            return may;
        }).ToList();
        if (can.Count == 0)
            return false;
        if (c.ChooseIdle is { } own)
        {
            CompanionIdle chosen = null;
            CompanionRunner.Call(c, "ChooseIdle", () => chosen = own(c, can));
            return chosen != null && Begin(c, chosen);
        }
        double at = GameRandom.Instance.Next(10000) / 10000.0 * can.Sum(i => i.Chance);
        foreach (var i in can)
            if ((at -= i.Chance) < 0)
                return Begin(c, i);
        return Begin(c, can[^1]);
    }

    public static bool Begin(Companion c, CompanionIdle idle)
    {
        var s = c.S;
        int number = c.Idles.IndexOf(idle);
        if (number < 0 || !s.With || s.Down || s.Attack >= 0)
            return false;
        Stop(c, stays: true);
        (s.Idle, s.IdleFrame, s.IdleFrames) = (number, 0, Between(idle.Frames));
        (s.HasSpot, s.StillFor, s.Strayed) = (false, Math.Max(s.StillFor, c.IdleAfter), true);
        if (idle.Started is { } started)
            CompanionRunner.Call(c, "idle " + idle.Name + " Started", () => started(c));
        return true;
    }

    private static void End(Companion c)
    {
        var s = c.S;
        var idle = c.Idling;
        (s.Idle, s.HasSpot, s.HopZ, s.Walking, s.IdleRest) = (-1, false, 0, false, Between(c.IdleRest));
        if (idle?.Ended is { } ended)
            CompanionRunner.Call(c, "idle " + idle.Name + " Ended", () => ended(c));
    }

    /// <summary>He is called away: by Link, a fight, an order. <paramref name="stays"/>: only to do another thing.</summary>
    public static void Stop(Companion c, bool stays = false)
    {
        var s = c.S;
        if (s.Idle >= 0)
            End(c);
        else if (s.IdleFrame < 0)
            (s.HasSpot, s.IdleFrame) = (false, 0);
        if (stays)
            return;
        (s.Strayed, s.StillFor, s.IdleRest) = (false, 0, 0);
    }

    private static int Between((int Least, int Most) of) => of.Least + (of.Most > of.Least ? GameRandom.Instance.Next(of.Most - of.Least + 1) : 0);

    // ---- places

    // Where he belongs meanwhile: where he waits, or where Link is.
    private static (int X, int Y) Home(Companion c) => c.S.Where >= 0 ? (c.S.PlaceX, c.S.PlaceY) : (Game.Link.X, Game.Link.Y + 8);

    // Not farther than he strays (and a bit, for a chat), or than he is already: else they would wander off from chat to chat.
    private static bool IsNear(Companion c, int x, int y)
    {
        var (hx, hy) = Home(c);
        double Far(int px, int py) => Math.Sqrt((px - hx) * (px - hx) + (py - hy) * (py - hy));
        return Far(x, y) <= Math.Max(c.Strays + 20, Far(c.S.X, c.S.Y));
    }

    /// <summary>A place he can walk to in a straight line, not on anybody; null: none was found.</summary>
    public static (int X, int Y)? Find(Companion c, int within)
    {
        if (CompanionRunner.SpriteOf(c) is not { } body)
            return null;
        var s = c.S;
        var (hx, hy) = Home(c);
        for (int i = 0; i < 60; i++)
        {
            int x = hx + GameRandom.Instance.Next(within * 2 + 1) - within, y = hy + GameRandom.Instance.Next(within * 2 + 1) - within;
            int far = Math.Max(Math.Abs(x - s.X), Math.Abs(y - s.Y));
            if (far < 14 || (x - hx) * (x - hx) + (y - hy) * (y - hy) > within * within || !IsFree(c, x, y) || !IsClear(body, s, x, y, far))
                continue;
            return (x, y);
        }
        return null;
    }

    // The nearest free place around him; else any.
    private static (int X, int Y)? Aside(Companion c)
    {
        if (CompanionRunner.SpriteOf(c) is not { } body)
            return null;
        var s = c.S;
        for (int far = 18; far <= 66; far += 8)
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, 1), (1, -1), (-1, -1) })
                if (s.X + dx * far is var x && s.Y + dy * far is var y && IsFree(c, x, y) && IsClear(body, s, x, y, far))
                    return (x, y);
        return Find(c, c.Strays);
    }

    private static bool IsFree(Companion c, int x, int y) => !Covers(Game.Link.X - x, Game.Link.Y + 8 - y)
        && CompanionRunner.With.All(o => o == c || !Covers(o.X - x, o.Y - y) && (!o.S.HasSpot || !Covers(o.S.SpotX - x, o.S.SpotY - y)));

    // (a person is 16 wide and some 22 high)
    private static bool Covers(int dx, int dy) => Math.Abs(dx) < 16 && Math.Abs(dy) < 22;

    // He stands in the same place as another, who is not about to leave it.
    private static bool IsCrowded(Companion c) => CompanionRunner.With.Any(o => o != c && !o.S.HasSpot && o.S.Floor == c.S.Floor && Math.Abs(o.X - c.X) < 12 && Math.Abs(o.Y - c.Y) < 12);

    private static bool IsClear(Sprite body, CompanionRunner.State s, int x, int y, int far)
    {
        for (int at = Math.Min(8, far); at <= far; at += 4)   // (where he stands now does not matter: it may be by a wall)
        {
            int px = s.X + (x - s.X) * at / far, py = s.Y + (y - s.Y) * at / far;
            if (!body.CanStandAt(px, py) || !IsGround(s.Floor, px + 3, py + 12) || !IsGround(s.Floor, px + 12, py + 12))
                return false;
        }
        return true;
    }

    // (what one walks on without anything happening)
    private static bool IsGround(int floor, int x, int y) => WalkMap.GroundAt(floor, x, y) is 0x00 or 0x04 or 0x09 or 0x0e or 0x0f or 0x40 or 0x48;

    // ---- the ready ones

    public static bool Stroll(Companion c, int frame)
    {
        var s = c.S;
        if (frame == 0 || !s.HasSpot)
        {
            if (Find(c, c.Strays) is not { } to)
                return false;
            c.IdleSpot = to;
        }
        return CompanionRunner.WalkTo(c, s.SpotX, s.SpotY, Math.Max(6, c.Speed / 2)) == WalkState.Walking;
    }

    public static bool LookAround(Companion c, int frame)
    {
        if (frame % 50 == 0)
            c.Facing = (Facing)(((int)c.Facing + 1 + GameRandom.Instance.Next(3)) % 4);
        return true;
    }

    public static bool LookAtLink(Companion c, int frame)
    {
        if (frame % 20 == 0)
            c.Facing = CompanionRunner.Toward(c.Facing, Game.Link.X - c.X, Game.Link.Y + 8 - c.Y);
        return true;
    }

    public static bool Hop(Companion c, int frame)
    {
        int part = frame % 20;
        c.S.HopZ = (int)Math.Round(part * (20 - part) * 0.08);
        return true;
    }

    // Another who has nothing to do either.
    private static Companion Friend(Companion c) => CompanionRunner.With.Where(o => o != c && !o.IsDown && !o.IsSwimming && !o.IsWalking && o.S.Floor == c.S.Floor && o.Foe == null && c.DistanceTo(o) < 80)
        .OrderBy(o => c.DistanceTo(o)).FirstOrDefault();

    public static bool HasFriend(Companion c) => Friend(c) != null;

    public static bool Chat(Companion c, int frame)
    {
        if (Friend(c) is not { } other)
            return frame < 60 && c.S.HasSpot;
        var s = c.S;
        if (frame == 0)
        {
            // to the side of him that is nearer, if one can stand there
            int side = s.X < other.X ? -1 : 1;
            foreach (int way in new[] { side, -side })
                if (!s.HasSpot && CompanionRunner.SpriteOf(c) is { } body && other.X + way * 20 is var x && Math.Max(Math.Abs(x - s.X), Math.Abs(other.Y - s.Y)) is var far
                    && (far < 2 || IsClear(body, s, x, other.Y, far)) && !Covers(Game.Link.X - x, Game.Link.Y + 8 - other.Y) && IsNear(c, x, other.Y))
                    c.IdleSpot = (x, other.Y);
            if (!s.HasSpot)
                return false;
        }
        if (CompanionRunner.WalkTo(c, s.SpotX, s.SpotY, Math.Max(6, c.Speed / 2)) == WalkState.Walking)
            return true;
        c.Facing = CompanionRunner.Toward(c.Facing, other.X - c.X, other.Y - c.Y);
        if (other.Idling == null)
            other.Facing = CompanionRunner.Toward(other.Facing, c.X - other.X, c.Y - other.Y);
        return true;
    }

    public static bool Nap(Companion c, int frame)
    {
        c.Facing = Facing.Down;
        return true;
    }

    public static void DrawNap(Companion c)
    {
        for (int i = 0; i < 2; i++)
        {
            double part = (c.S.IdleFrame / 90.0 + i * 0.5) % 1;
            if (c.S.IdleFrame < 45 * i)
                continue;
            var z = CompanionPictures.Word("z");
            GraphicsRegistry.Instance.DrawWorld(z, 0, c.X + 11 + Math.Sin(part * 6) * 2, c.Y - 12 - c.Height - part * 14,
                new PictureStyle { Tint = (uint)(255 * Math.Min(1, 3 * (1 - part))) << 24 | 0xffffff, FootY = 28 + part * 14 });
        }
    }
}
