using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.ZeldaGame;

namespace Triforge.Api;

/// <summary>
/// How much room an enemy really takes. The game's own box for hits and touch (<see cref="Actor.HitBox"/>) is often only a part of it: that of
/// Helmasaur King is 8 by 12 pixels, his jewel. Who walks around him, or strikes at his side, goes by this one.
/// </summary>
internal static class Bodies
{
    public static Box Of(Sprite s)
    {
        var box = PerkRunner.BodyOf(s);
        if (CompanionFight.GuideOf(s)?.Body is not { } b)
            return box;
        int x = Math.Min(box.X, s.X + b.X), y = Math.Min(box.Y, s.Y + b.Y);
        return new Box(x, y, Math.Max(box.X + box.Width, s.X + b.X + b.Width) - x, Math.Max(box.Y + box.Height, s.Y + b.Y + b.Height) - y);
    }

    private const int kGap = 3, kTurnsBack = 12;
    // A companion's own feet and body, from his place.
    private const int kLeft = 2, kTop = 2, kRight = 14, kBottom = 16;

    private static bool In(Box b, int x, int y, int gap) =>
        x + kLeft < b.X + b.Width + gap && x + kRight > b.X - gap && y + kTop < b.Y + b.Height + gap && y + kBottom > b.Y - gap;

    /// <summary>
    /// One step of a companion, never into somebody's body: around it, or he stops before it. Is somebody on him, he goes out the shortest way.
    /// </summary>
    public static void Step(Companion c, Sprite body)
    {
        int vx = body.VelocityX, vy = body.VelocityY, x = body.X, y = body.Y;
        bool must = false;
        foreach (var foe in Game.Actors.Sprites)
        {
            if (!foe.IsAlive || foe.IsShot || foe.IsScout || foe.Floor != body.Floor || !PerkRunner.IsFoe(foe) || foe.Z > 24)
                continue;
            var b = Of(foe);
            if (In(b, x, y, 0))
            {
                // out of him: the nearest side where he can stand
                int least = int.MaxValue, speed = Math.Max(c.Speed * 3 / 2, 40);
                (vx, vy) = (0, 0);
                must = true;
                foreach (var (dx, dy, far) in new[] { (-1, 0, x + kRight - b.X), (1, 0, b.X + b.Width - x - kLeft), (0, -1, y + kBottom - b.Y), (0, 1, b.Y + b.Height - y - kTop) })
                {
                    // (a side where somebody else stands only when there is no other)
                    int cost = far + (Taken(foe, x + dx * (far + kGap), y + dy * (far + kGap), body.Floor) ? 64 : 0);
                    if (cost < least && body.CanStandAt(x + dx * 8, y + dy * 8))
                        (least, vx, vy) = (cost, dx * speed, dy * speed);
                }
                break;
            }
            int Next(int at, int v) => at + (v > 0 ? (v + 15) / 16 : v < 0 ? (v - 15) / 16 : 0);
            if (!In(b, Next(x, vx), Next(y, vy), kGap) || In(b, x, y, kGap) && Away(b, x, y, vx, vy))
                continue;
            if (vx != 0 && vy != 0 && !In(b, Next(x, vx), y, kGap))
                vy = 0;
            else if (vx != 0 && vy != 0 && !In(b, x, Next(y, vy), kGap))
                vx = 0;
            else
            {
                // straight at him: along his side, to the nearer corner
                int speed = Math.Max(Math.Abs(vx), Math.Abs(vy)), mx = x + 8 - b.X - b.Width / 2, my = y + 8 - b.Y - b.Height / 2;
                bool beside = Math.Abs(mx) * b.Height > Math.Abs(my) * b.Width;
                (vx, vy) = beside ? (0, my < 0 ? -speed : speed) : (mx < 0 ? -speed : speed, 0);
                if (!body.CanStandAt(x + Math.Sign(vx) * 4, y + Math.Sign(vy) * 4))
                    (vx, vy) = (0, 0);
            }
        }
        // (nobody goes to and fro on the spot: before he goes back where he came from he stands a moment)
        var s = c.S;
        if (!must && vx * s.MovedX + vy * s.MovedY < 0 && s.Age - s.MovedAt is >= 0 and < kTurnsBack)
            (vx, vy) = (0, 0);
        if (vx != 0 || vy != 0)
            (s.MovedX, s.MovedY, s.MovedAt) = (vx, vy, s.Age);
        (body.VelocityX, body.VelocityY) = (vx, vy);
        body.Step();
    }

    private static bool Taken(Sprite but, int x, int y, int floor) =>
        Game.Actors.Sprites.Any(f => f.Slot != but.Slot && f.IsAlive && !f.IsShot && !f.IsScout && f.Floor == floor && f.Z <= 24 && PerkRunner.IsFoe(f) && In(Of(f), x, y, 0));

    /// <summary>Somebody walked onto him: he gets out from there, whatever he is doing.</summary>
    public static bool Out(Companion c, Sprite body)
    {
        if (!Game.Actors.Sprites.Any(f => f.IsAlive && !f.IsShot && !f.IsScout && f.Floor == body.Floor && PerkRunner.IsFoe(f) && f.Z <= 24 && In(Of(f), body.X, body.Y, 0)))
            return false;
        (body.VelocityX, body.VelocityY) = (0, 0);
        Step(c, body);
        return true;
    }

    // He is close to it and goes away from it, or along it.
    private static bool Away(Box b, int x, int y, int vx, int vy)
    {
        int mx = x + 8 - b.X - b.Width / 2, my = y + 8 - b.Y - b.Height / 2;
        return Math.Abs(mx) * b.Height > Math.Abs(my) * b.Width ? vx == 0 || Math.Sign(vx) == Math.Sign(mx) : vy == 0 || Math.Sign(vy) == Math.Sign(my);
    }
}
