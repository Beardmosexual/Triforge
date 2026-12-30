using System;
using System.Collections.Generic;
using System.Linq;

namespace Triforge.Api;

/// <summary>
/// Somebody who swims: his own head on Link's body in the water, with its strokes and its foam, the arms and what shows of the clothes in his colors.
/// Made from the player's own game while it runs, each picture once.
/// </summary>
internal static class SwimPictures
{
    /// <summary>How many rows of one of the game's people are his head.</summary>
    public const int kHead = 13;
    private const int kWide = 48, kHigh = 40, kLeft = 16;   // (the picture, and where the place he swims at is in it)
    private const uint kCap = 0xff109452, kCapLight = 0xff21bd7b, kHair = 0xffb563ef, kSkin = 0xff6ba5f7, kSkinDark = 0xff216bbd;   // Link's own colors

    private static readonly Dictionary<(object, Facing, BodyPose, int), ActorPicture> s_made = new();
    private static LinkLook s_link;

    /// <summary>One of the game's people.</summary>
    public static ActorPicture Of(PersonId who, Facing facing, bool strokes, int age)
    {
        var (pose, step) = Step(strokes, age);
        var key = ((object)who, facing, pose, step);
        if (s_made.TryGetValue(key, out var made))
            return made;
        var picture = GamePeople.Instance.Picture(who, facing);
        return s_made[key] = Make(SwimHeads.Turned(who, facing, picture.Image.GetPixels(), picture.Image.Width, picture.Image.Height), picture.Image.Width, picture.Image.Height, picture.OffsetX, kHead, facing, pose, step);
    }

    /// <summary>A look of a mod's that says what of it is the head.</summary>
    public static ActorPicture Of(PersonLook look, Facing facing, bool strokes, int age)
    {
        var (pose, step) = Step(strokes, age);
        var key = ((object)look, facing, pose, step);
        if (s_made.TryGetValue(key, out var made))
            return made;
        int w = look.FrameWidth, h = look.FrameHeight;
        look.Image.FrameOrigin(look.HasDirections ? look.Row(facing) * look.FramesPerRow : 0, out int sx, out int sy);
        var all = look.Image.GetPixels();
        var px = new uint[w * h];
        for (int y = 0; y < h && sy + y < look.Image.Height; y++)
            Array.Copy(all, (sy + y) * look.Image.Width + sx, px, y * w, w);
        return s_made[key] = Make(px, w, h, (16 - w) / 2, look.HeadRows, facing, pose, step);
    }

    /// <summary>What Link does in the water at that moment: a stroke, or he stays where he is.</summary>
    public static (BodyPose Pose, int Step) Step(bool strokes, int age) => strokes ? (BodyPose.SwimmingFast, age / 8 % 4) : (BodyPose.TreadingWater, age / 16 % 2);

    private static ActorPicture Make(uint[] person, int w, int h, int offsetX, int headRows, Facing facing, BodyPose pose, int step)
    {
        s_link ??= new LinkLook { Sprite = LinkGraphics.Instance.Original, ShowsSword = false, ShowsShield = false };
        var link = s_link.Picture(pose, step, facing);
        if (link == null)
            return null;
        var body = new uint[kWide * kHigh];
        var from = link.Image.GetPixels();
        for (int y = 0; y < link.Image.Height; y++)
            for (int x = 0; x < link.Image.Width; x++)
                if (x + link.OffsetX + kLeft is >= 0 and < kWide and var tx && y + link.OffsetY is >= 0 and < kHigh and var ty)
                    body[ty * kWide + tx] = from[y * link.Image.Width + x];

        // where Link's head begins: at his cap, or (his face up, as he draws breath) at his hair
        int cap = kHigh, hair = kHigh;
        for (int i = 0; i < body.Length; i++)
            if (body[i] is kCap or kCapLight)
                cap = Math.Min(cap, i / kWide);
            else if (body[i] == kHair)
                hair = Math.Min(hair, i / kWide);
        int top = cap < kHigh ? cap - 1 : hair < kHigh ? hair - 5 : 3;
        int chin = top + facing switch { Facing.Up => 11, Facing.Down => 8, _ => 9 };
        int headAt = top - (facing is Facing.Left or Facing.Right ? 1 : facing == Facing.Down && pose != BodyPose.TreadingWater ? 3 : 0);

        int first = 0;
        while (first < h - 1 && !Enumerable.Range(0, w).Any(x => Seen(person[first * w + x])))
            first++;
        var (skin, skinDark) = SkinOf(person, w, first, Math.Min(h, first + headRows));
        uint cloth = ClothOf(person, w, Math.Min(h, first + headRows), h);

        // the foam as it is, and of him what is under the chin: his arms, a bit of what he wears
        var made = new uint[body.Length];
        for (int i = 0; i < body.Length; i++)
        {
            uint c = body[i];
            int y = i / kWide;
            if (!Seen(c))
                continue;
            if (IsFoam(c))
                made[i] = c;
            else if (y >= top + 9 && IsGreen(c))
                made[i] = Shade(cloth, Light(c) / 200.0);
            else if (y >= top + 10 && c == kSkin)
                made[i] = skin;
            else if (y >= top + 10 && c == kSkinDark)
                made[i] = skinDark;
            else if (y >= top + 10 && Light(c) < 60)
                made[i] = c;
        }
        // his head: over the foam behind it, in the foam before it
        for (int y = 0; y < headRows && first + y < h; y++)
            for (int x = 0; x < w; x++)
            {
                uint c = person[(first + y) * w + x];
                int tx = x + offsetX + kLeft, ty = y + headAt;
                if (!Seen(c) || tx is < 0 or >= kWide || ty is < 0 or >= kHigh)
                    continue;
                uint there = body[ty * kWide + tx];
                if (ty >= chin && (!Seen(there) || IsFoam(there)))
                    continue;
                made[ty * kWide + tx] = c;
            }
        // no water is seen through his neck
        var whole = (uint[])made.Clone();
        for (int i = 0; i < made.Length; i++)
            if (!Seen(made[i]) && i / kWide > headAt && Around(made, i % kWide, i / kWide))
                whole[i] = cloth;
        return new ActorPicture(new ModImage(kWide, kHigh, whole), -kLeft, 0);
    }

    private static bool Around(uint[] px, int x, int y)
    {
        bool Any(int dx, int dy)
        {
            for (int i = 1; i <= 8 && x + dx * i is >= 0 and < kWide && y + dy * i is >= 0 and < kHigh; i++)
                if (Seen(px[(y + dy * i) * kWide + x + dx * i]) && !IsFoam(px[(y + dy * i) * kWide + x + dx * i]))
                    return true;
            return false;
        }
        return Any(-1, 0) && Any(1, 0) && Any(0, -1) && Any(0, 1);
    }

    private static bool Seen(uint c) => c >> 24 != 0;
    private static (int R, int G, int B) Parts(uint c) => ((int)(c & 0xff), (int)(c >> 8 & 0xff), (int)(c >> 16 & 0xff));
    private static int Light(uint c) { var (r, g, b) = Parts(c); return Math.Max(r, Math.Max(g, b)); }
    private static bool IsFoam(uint c) { var (r, _, b) = Parts(c); return b > 200 && r > 150 && b >= r; }
    private static bool IsGreen(uint c) { var (r, g, b) = Parts(c); return g > r + 12 && g > b + 12; }
    private static bool IsSkin(uint c) { var (r, g, b) = Parts(c); return r > 150 && b < 150 && g is > 60 and < 200 && r > g + 30 && g > b + 20; }

    private static uint Shade(uint c, double by)
    {
        var (r, g, b) = Parts(c);
        uint Part(int v) => (uint)Math.Clamp(v * by, 0, 255);
        return 0xff000000 | Part(b) << 16 | Part(g) << 8 | Part(r);
    }

    private static (uint Skin, uint Dark) SkinOf(uint[] px, int w, int from, int to)
    {
        var all = px[(from * w)..(to * w)].Where(c => Seen(c) && IsSkin(c)).Distinct().OrderByDescending(Light).ToArray();
        return all.Length == 0 ? (kSkin, kSkinDark) : (all[0], all.Length > 1 ? all[1] : Shade(all[0], 0.75));
    }

    // (the color he wears most: no outline, no skin, no white)
    private static uint ClothOf(uint[] px, int w, int from, int to) => px[(from * w)..(to * w)]
        .Where(c => Seen(c) && Light(c) >= 60 && !IsSkin(c) && Parts(c) is var (r, g, b) && Math.Min(r, Math.Min(g, b)) <= 200)
        .GroupBy(c => c).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => (uint?)g.Key).FirstOrDefault() ?? 0xffc8c8c8;
}
