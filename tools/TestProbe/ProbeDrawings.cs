using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Triforge.Api;
using Triforge.ZeldaGame;

namespace Probe;

/// <summary>
/// PDRAWINGS=what[,what]: what the API draws apart from the screen, checked against the same made by hand. 'drawings' lines.
/// - rooms: every room of the game drawn (Game.Graphics.RoomDrawing) and compared, tile by tile and pixel by pixel, with what a mod got
///   from the engine by reflection before (Draw, Look, Char of GraphicsRegistry); a definition changed; the drawing read on another thread.
/// - parts: the graphics a boss's picture was made from (SpriteFrame.SpriteChars), compared with a mod's own way of reading them.
/// - pieces:HOW: the sprites' looks changed piece by piece (GamePiece): same (as the game's picture), away (their shadows left out),
///   apart (each 16 pixels further to the right, turned).
/// PSONG="FRAME:TRACK;...": the game's tracks started by a mod at these frames of play (hexa): 'song' lines tell the set of songs loaded,
/// where the song is in the sound chip's memory and the voices that play half a second later.
/// </summary>
internal static class ProbeDrawings
{
    private const BindingFlags kAny = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;

    public static void Start(ModContext ctx)
    {
        string[] what = (Game.Launch.Get("PDRAWINGS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
        int frame = 0;
        if (what.FirstOrDefault(w => w.StartsWith("pieces:")) is { } how)
        {
            ILook look = how[7..] switch
            {
                "same" => new Recolor(c => c) { Piece = p => p },
                "away" => new Recolor(c => c) { Piece = p => p.Tile == 0x6c ? null : p },
                "none" => new Recolor(c => c) { Piece = _ => null },
                _ => new Apart(),
            };
            Game.Events.Frame.Starting.Subscribe(_ =>
            {
                foreach (var s in Game.Actors.Sprites.Where(s => s.IsActive && s.Look == null))
                    s.Look = look;
            });
        }
        if (what.Contains("rooms") || what.Contains("parts"))
            Game.Events.Frame.Ended.Subscribe(_ =>
            {
                if (!Game.World.IsPlaying || ++frame != 20)
                    return;
                if (what.Contains("rooms")) Rooms(ctx);
                if (what.Contains("parts")) Parts(ctx);
            });
        if (Game.Launch.Get("PSONG") is { Length: > 0 } songs)
            Songs(ctx, songs);
    }

    private sealed class Apart : ILook
    {
        public void Draw(Actor actor, int priority)
        {
            int at = 0;
            Game.Graphics.DrawGamePicture(p => p with { X = p.X + 16 * at++, FlipX = !p.FlipX });
            if (at != Game.Graphics.GamePieces.Count)
                throw new InvalidOperationException($"{at} pieces of {Game.Graphics.GamePieces.Count}");
        }
    }

    private static void Rooms(ModContext ctx)
    {
        var g = Game.Graphics;
        var draw = typeof(GraphicsRegistry).GetMethod("Draw", kAny, new[] { typeof(RoomDefinition) });
        var look = typeof(GraphicsRegistry).GetMethod("Look", kAny, new[] { typeof(RoomDefinition) });
        var tile = typeof(GraphicsRegistry).GetMethod("Char", kAny, new[] { typeof(ushort[]), typeof(ushort[]), typeof(ushort), typeof(uint[]) });
        int rooms = 0, wrongTiles = 0, wrongPixels = 0, wrongParts = 0;
        for (int r = 0; r < 0x128; r++)
        {
            var d = Game.World.Rooms[(RoomId)r].Original;
            var (main, upper, kinds) = ((ushort[], ushort[], byte[]))draw.Invoke(g, new object[] { d });
            var (vram, colors) = ((ushort[], ushort[]))look.Invoke(g, new object[] { d });
            var now = g.RoomDrawing(d);
            rooms++;
            for (int t = 0; t < 4096; t++)
                if (now.TileAt(t & 63, t >> 6) != main[t] || now.TileAt(t & 63, t >> 6, true) != upper[t] || now.BehaviorAt(t & 63, t >> 6) != (TileBehavior)kinds[t])
                    wrongTiles++;
            if (r % 8 != 0)
                continue;
            var px = Task.Run(() => now.Pixels(0, 0, 64, 64, true, true)).Result;
            var one = new uint[64];
            for (int t = 0; t < 4096; t++)
            {
                Array.Fill(one, 0xff000000u);
                tile.Invoke(g, new object[] { vram, colors, main[t], one });
                tile.Invoke(g, new object[] { vram, colors, upper[t], one });
                for (int i = 0; i < 64; i++)
                    if (px[((t >> 6) * 8 + (i >> 3)) * 512 + (t & 63) * 8 + (i & 7)] != one[i])
                        wrongPixels++;
            }
            var part = g.RoomPicture((RoomId)r, 9, 20, 11, 7).GetPixels();
            var whole = now.Picture().GetPixels();
            for (int y = 0; y < 56; y++)
                for (int x = 0; x < 88; x++)
                    if (part[y * 88 + x] != whole[(y + 160) * 512 + x + 72])
                        wrongParts++;
        }
        ctx.Log($"drawings: {rooms} rooms, {wrongTiles} tiles, {wrongPixels} pixels, {wrongParts} of a part not as a mod had them by itself");
        var changed = Game.World.Rooms[RoomId.EasternPalace1FEntrance].Original;
        int before = Drawn(g.RoomDrawing(changed), true);
        changed.Objects[1].Clear();
        changed.Objects[0].Clear();
        ctx.Log($"drawings: a room emptied: {before} pixels of its second layer before, {Drawn(g.RoomDrawing(changed), true)} after; lamps {Lit(g.RoomDrawing(changed).Lamp(true))} lit, {Lit(g.RoomDrawing(changed).Lamp(false))} not");
    }

    private static int Drawn(RoomDrawing d, bool upper) => d.Pixels(0, 0, 64, 64, !upper, upper).Count(p => p != 0);
    private static int Lit(ModImage i) => i.GetPixels().Count(p => (p & 0xff) > 200);

    private static void Parts(ModContext ctx)
    {
        foreach (var id in new[] { SpriteId.Agahnim, SpriteId.Ganon, SpriteId.HelmasaurKing, SpriteId.ArmosKnight, SpriteId.Octorok })
        {
            if (Game.Sprites[id].Pictures.Frame(0) is not { } frame)
            {
                ctx.Log($"drawings: no picture of {id}");
                continue;
            }
            var tiles = (ushort[])typeof(SpriteFrame).GetProperty("SpriteVram", kAny).GetValue(frame);
            var colors = (ushort[])typeof(SpriteFrame).GetProperty("Colours", kAny).GetValue(frame);
            int wrong = 0, drawn = 0;
            for (int ch = 0; ch < 512; ch++)
                for (int size = 8; size <= ((ch & 0xf0) == 0xf0 ? 8 : 16); size += 8)   // (the last row's lower half: as the game's own drawing, not the mod's)
                {
                    int pal = ch % 8;
                    var ours = frame.SpriteChars(ch, size, pal, ch % 3 == 0).GetPixels();
                    var theirs = ByHand(tiles, colors, ch | pal << 9 | (ch % 3 == 0 ? 0x4000 : 0), size);
                    for (int i = 0; i < ours.Length; i++)
                    {
                        if (ours[i] != theirs[i]) wrong++;
                        if (ours[i] != 0) drawn++;
                    }
                }
            ctx.Log($"drawings: {id}: {wrong} pixels of its graphics not as read by hand, of {drawn} drawn");
        }
    }

    // (as the mod Hyrule Below puts its bosses together)
    private static uint[] ByHand(ushort[] tiles, ushort[] colors, int word, int size)
    {
        var px = new uint[size * size];
        int palette = word >> 9 & 7;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int sx = (word & 0x4000) != 0 ? size - 1 - x : x;
                int tile = word & 0x100 | (word & 0xf0) + (y >> 3 << 4) & 0xf0 | (word & 15) + (sx >> 3) & 15;
                int at = tile * 16 - 0x400 + (y & 7), bit = 7 - (sx & 7);
                if (at < 0 || at + 8 >= tiles.Length)
                    continue;
                int low = tiles[at], high = tiles[at + 8];
                int index = low >> bit & 1 | (low >> bit + 8 & 1) << 1 | (high >> bit & 1) << 2 | (high >> bit + 8 & 1) << 3;
                if (index > 0)
                {
                    int c = colors[palette * 16 + index], r = c & 31, g = c >> 5 & 31, b = c >> 10 & 31;
                    px[y * size + x] = 0xff000000 | (uint)(b << 3 | b >> 2) << 16 | (uint)(g << 3 | g >> 2) << 8 | (uint)(r << 3 | r >> 2);
                }
            }
        return px;
    }

    private static void Songs(ModContext ctx, string steps)
    {
        var at = steps.Split(';').Select(s => s.Split(':')).ToDictionary(s => int.Parse(s[0]), s => Convert.ToInt32(s[1], 16));
        int frame = 0, tell = -1;
        var samples = new short[2048];
        Game.Events.Frame.Ended.Subscribe(_ =>
        {
            if (!Game.World.IsPlaying)
                return;
            frame++;
            if (at.TryGetValue(frame, out int track))
            {
                if (track < 0x100)
                    Game.Sound.PlayMusic((MusicTrack)track);
                else
                    Game.Memory.music_control = (byte)track;   // (1TT: the game's own way, no mod's)
                tell = frame + 30;
            }
            Audio.ZeldaRenderAudio(samples, 1067, 1);   // (the hidden runs hear nothing: the chip is made to play here)
            if (frame == tell)
            {
                var p = ZeldaRtl.Env.player;
                int Word(int n) => p.Ram[n] | p.Ram[n + 1] << 8;
                ctx.Log($"song {frame}: track {Game.Sound.LastMusic}, the {(Word(0xd000) != 0 ? "overworld's" : Word(0xd01e) != 0 ? "rooms'" : "ending's")} songs, "
                    + $"flag {Game.Memory.flag_which_music_type}, at {p.MusicPtrToplevel:x4}, loudest {samples.Max(s => Math.Abs((int)s))}");
            }
        });
    }
}
