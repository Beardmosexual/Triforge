using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.ZeldaGame;

namespace Triforge.Api;

/// <summary>
/// Where the creatures of a wave appear. All but <see cref="At"/> and <see cref="By"/> only pick places a walker can stand on and get to Link from.
/// <code>ctx.AddWaves("pit").Where = WavePlaces.Around(96);</code>
/// </summary>
public sealed class WavePlaces
{
    private readonly Func<WaveRun, (int X, int Y)?> _pick;
    private WavePlaces(Func<WaveRun, (int X, int Y)?> pick) => _pick = pick;

    // null: none now, it is asked again a little later
    internal (int X, int Y)? Pick(WaveRun run) => _pick(run);

    /// <summary>Anywhere in sight, at least so many pixels from Link.</summary>
    public static WavePlaces Anywhere(int fromLink = 64) => new(run =>
    {
        var v = Game.World.View;
        // (where the picture is wider than the game's, it does not come from farther than the game's edge)
        int left = Math.Max(v.X, Game.Link.X - 160), right = Math.Min(v.X + v.Width, Game.Link.X + 176);
        return Free(run, () => (left + 8 + Game.Random.Next(Math.Max(1, right - left - 32)), v.Y + 24 + Game.Random.Next(Math.Max(1, v.Height - 56))), fromLink);
    });

    /// <summary>On a ring around Link, so many pixels from him.</summary>
    public static WavePlaces Around(int radius = 88) => new(run => Free(run, () =>
    {
        double at = Game.Random.NextDouble() * Math.Tau, far = radius * (0.85 + 0.3 * Game.Random.NextDouble());
        return (Game.Link.X + (int)Math.Round(Math.Cos(at) * far), Game.Link.Y + (int)Math.Round(Math.Sin(at) * far));
    }, radius / 2));

    /// <summary>
    /// At these places, one after the other: pixels from the top left of the room (or of the area, outdoors), as in the data files' spawns.
    /// They are taken as they are, a wall or not.
    /// </summary>
    public static WavePlaces At(params (int X, int Y)[] points)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Length == 0)
            throw new ArgumentException("one place or more", nameof(points));
        return new(run =>
        {
            var (x, y) = points[run.Came % points.Length];
            return Game.World.LoadedRoom is { } room ? (Game.World.Rooms[room].WorldX(x), Game.World.Rooms[room].WorldY(y))
                 : Game.World.Area is { } area ? Definitions.AreaOrigin(Game.World.Areas[area], x, y) : null;
        });
    }

    /// <summary>By a rule of one's own: it gives a world pixel (the top left of the creature's 16 x 16), or null: not now, it is asked again a little later.</summary>
    public static WavePlaces By(Func<WaveRun, (int X, int Y)?> pick)
    {
        ArgumentNullException.ThrowIfNull(pick);
        return new(pick);
    }

    private static readonly List<int> s_way = new();

    private static (int, int)? Free(WaveRun run, Func<(int X, int Y)> one, int fromLink)
    {
        var walker = new WalkMap.Walker { Floor = Ram.link_is_on_lower_level };
        for (int i = 0; i < 24; i++)
        {
            var (x, y) = one();
            int dx = x - Game.Link.X, dy = y - Game.Link.Y;
            if (dx * dx + dy * dy < fromLink * fromLink || run.Coming.Any(c => Math.Abs(c.X - x) < 16 && Math.Abs(c.Y - y) < 16) || !WalkMap.CanStand(walker, x, y))
                continue;
            if (run.Alive.Any(s => Math.Abs(s.X - x) < 16 && Math.Abs(s.Y - y) < 16))
                continue;
            s_way.Clear();
            // (Link's body starts 8 pixels under his place: against a wall over him, his place is in the wall)
            if (WalkMap.Find(walker, x, y, Game.Link.X, Game.Link.Y + 8, 384, s_way))
                return (x, y);
        }
        return null;
    }
}
