using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Api;

namespace Probe;

/// <summary>
/// What a mod's attack breaks (Game.World.Break, Actor.BreakTerrain).
/// <list type="bullet">
/// <item>PBREAK="FRAME:WHAT;..." (frames counted as PSCRIPT's), or a step "F:break:WHAT" of POWSTEPS. WHAT: "DX,DY,W,H[,rocks]" a box
/// from Link's place, "wave[,rocks]" a shot that flies ahead of him breaking what it touches, "view[,rocks]" all the picture, called
/// again until nothing is left, "list" what can be broken in the picture, "areas" how much of each every area of the world has</item>
/// <item>PBREAKLOG=1: each thing broken, whoever breaks it, and what came out of it</item>
/// </list>
/// </summary>
internal static class ProbeBreak
{
    /// <summary>The wiki's shot (New-Enemies-and-Bosses): it flies straight on, cuts its way and strikes the enemies.</summary>
    private sealed class Wave : ModSpriteType
    {
        public override string Id => "Wave";
        public override ActorKind Kind => ActorKind.Projectile;
        public override int ContactDamage => 0;
        public override bool Untouchable => true;
        public static bool Rocks;
        public override void Update(Sprite wave)
        {
            wave.Move();
            s_waveBroke += wave.BreakTerrain(Rocks);
            foreach (var enemy in Game.Actors.Enemies.Alive.Touching(wave.HitBox))
            {
                int health = enemy.Health;
                enemy.Hurt(Weapon.Beam);
                s_ctx.Log($"break: the wave on {enemy.Name}, {enemy.State}, health {health}, hit timer {Game.Memory.sprite_hit_timer[enemy.Slot]:x}");
            }
            if (wave.TouchesWall() || !Game.World.IsOnScreen(wave.X, wave.Y, 16, 16))
                wave.Remove();
        }
        public override void Draw(Sprite wave) => Game.Graphics.DrawWorld(s_look, 0, wave.X, wave.Y);
    }

    private static readonly Wave s_wave = new();
    private static ModImage s_look;
    private static int s_waveBroke, s_viewLeft;
    private static bool s_viewRocks;
    private static ModContext s_ctx;

    public static void Start(ModContext ctx)
    {
        string asked = Game.Launch.Get("PBREAK") ?? "", steps = Game.Launch.Get("POWSTEPS") ?? "";
        bool log = Game.Launch.Get("PBREAKLOG") == "1";
        if (asked.Length == 0 && !steps.Contains(":break:") && !log)
            return;
        s_ctx = ctx;
        s_look = new ModImage(16, 16, Enumerable.Range(0, 256).Select(i => (i % 16 - 8) * (i % 16 - 8) + (i / 16 - 8) * (i / 16 - 8) < 50 ? 0xff40e0ffu : 0u).ToArray());
        ctx.RegisterSprite(s_wave);
        var at = asked.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(s => s.Split(':', 2)).ToLookup(s => int.Parse(s[0]), s => s[1]);
        int t = -1;
        var seen = new HashSet<Sprite>();
        if (log)
            Game.Events.World.TerrainBroken.Subscribe(e => ctx.Log($"broken t{t}: {e.Kind} at {e.X:x},{e.Y:x} (Link {Game.Link.X:x},{Game.Link.Y:x}) indoors {Game.World.IsIndoors}"));
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            if (t < 0 && !Game.World.IsPlaying) return;
            t++;
            foreach (var what in at[t]) Do(what);
            if (s_viewLeft > 0)
            {
                var v = Game.World.View;
                int n = Game.World.Break(new Box(v.X, v.Y, v.Width, v.Height), null, s_viewRocks);
                s_viewLeft = n == 0 ? 0 : s_viewLeft - 1;
                ctx.Log($"break t{t}: {n} in the picture");
            }
            if (!log) return;
            foreach (var s in Game.Actors.Sprites.Where(s => s.Kind == ActorKind.Pickup || s.Kind == ActorKind.Enemy || s.Kind == ActorKind.Npc))
                if (seen.Add(s)) ctx.Log($"there t{t}: {s.Name} at {s.X:x},{s.Y:x}");
        });
    }

    public static void Do(string what)
    {
        var p = what.Split(',');
        bool rocks = p[^1] == "rocks";
        var link = Game.Link;
        switch (p[0])
        {
            case "wave":
                s_waveBroke = 0;
                Wave.Rocks = rocks;
                var w = s_wave.Spawn(link.X, link.Y + 4, s => (s.VelocityX, s.VelocityY) = link.Facing switch
                {
                    Facing.Left => (-48, 0), Facing.Right => (48, 0), Facing.Up => (0, -48), _ => (0, 48),
                });
                s_ctx.Log($"break: a wave {link.Facing} from {link.X:x},{link.Y:x} floor {w?.Floor}");
                if (w != null) w.Removed.Subscribe(_ => s_ctx.Log($"break: the wave gone, {s_waveBroke} broken"));
                break;
            case "view":
                (s_viewLeft, s_viewRocks) = (100, rocks);
                break;
            case "list":
                var v = Game.World.View;
                var all = new List<string>();
                int step = Game.World.IsIndoors ? 8 : 16;
                for (int y = v.Y & -step; y < v.Y + v.Height; y += step)
                    for (int x = v.X & -step; x < v.X + v.Width; x += step)
                        if (Game.World.BreakableAt(x, y) is { } k) all.Add($"{k}@{x - link.X},{y - link.Y}");
                s_ctx.Log($"break: {all.Count} in the picture ({v.X:x},{v.Y:x} {v.Width}x{v.Height}, camera {Game.Camera.X:x},{Game.Camera.Y:x}), from Link: {string.Join(" ", all)}");
                break;
            case "areas":
                foreach (var a in Game.World.Areas.Where(a => (int)a.Id < 0x80 && Triforge.ZeldaGame.Overworld.GameAreaHead((int)a.Id & 0x3f) == ((int)a.Id & 0x3f)))
                {
                    int side = a.IsLarge ? 64 : 32;
                    var tiles = from y in Enumerable.Range(0, side) from x in Enumerable.Range(0, side) let tile = a.Tile(x, y)
                                let kind = tile switch { 0x37e => "grass", 0x36 => "bush", 0x72a => "dark", 0x20f => "rock", 0x239 => "darkrock", _ => null }
                                where kind != null group (x, y) by kind;
                    s_ctx.Log($"area {(int)a.Id:x2}: " + string.Join(" ", tiles.Select(g => $"{g.Key} {g.Count()} {string.Join("|", g.Take(3).Select(c => $"{c.x}:{c.y}"))}")));
                }
                break;
            default:
                var n = p.Take(4).Select(int.Parse).ToArray();
                s_ctx.Log($"break: {Game.World.Break(new Box(link.X + n[0], link.Y + n[1], n[2], n[3]), null, rocks)} in {what} from {link.X:x},{link.Y:x}");
                break;
        }
    }
}
