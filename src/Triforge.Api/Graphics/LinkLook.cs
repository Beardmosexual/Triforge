using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.ZeldaGame;

namespace Triforge.Api;

/// <summary>
/// A second Link's look, for a companion (<see cref="Companion.LinkLook"/>) or anything else a mod draws: Link's pictures in every pose, in colors of its own.
/// <code>
/// var red = ctx.AddCompanion("red", "Red");
/// red.LinkLook = new LinkLook { Tunic = 0xff3830d0 };
/// red.Attacks.Add(CompanionAttack.Sword());
/// </code>
/// </summary>
public sealed class LinkLook
{
    /// <summary>His sheet and mails; null: Link's own, as he looks now.</summary>
    public LinkSprite Sprite { get; init; }
    /// <summary>The mail whose colors he has.</summary>
    public MailColor Mail { get; init; } = MailColor.Green;
    /// <summary>The color of his tunic and cap, 0xAABBGGRR: the greens of the mail take it, as light and dark as they were; null: they stay.</summary>
    public uint? Tunic { get; init; }
    /// <summary>Any color of his made another one, after <see cref="Tunic"/>; null: none.</summary>
    public Func<uint, uint> Recolor { get; init; }
    /// <summary>His sword is drawn in the poses that show it (Link's sword of now).</summary>
    public bool ShowsSword { get; init; } = true;
    /// <summary>His shield is drawn (Link's shield of now).</summary>
    public bool ShowsShield { get; init; } = true;

    private readonly Dictionary<(BodyPose, int, Facing, int, int, LinkSprite), ActorPicture> _made = new();

    /// <summary>His picture in a pose; its place is from Link's own (16 x 24, his feet at the bottom).</summary>
    /// <param name="pose">The pose.</param>
    /// <param name="step">Its step, from 0 (<see cref="PlayerCharacter.StepsOf"/>).</param>
    /// <param name="facing">Which way he looks.</param>
    /// <returns>Null: nothing is drawn in it.</returns>
    public ActorPicture Picture(BodyPose pose, int step = 0, Facing facing = Facing.Down)
    {
        step = Math.Clamp(step, 0, PlayerCharacter.StepsOf(pose) - 1);
        var graphics = LinkGraphics.Instance;
        var look = Sprite ?? graphics.Applied ?? graphics.Original;
        int sword = ShowsSword ? Ram.link_sword_type : 0, shield = ShowsShield ? Ram.link_shield_type : 0;
        var key = (pose, step, facing, sword, shield, look);
        if (_made.TryGetValue(key, out var picture))
            return picture;
        return _made[key] = Make(look, pose, step, facing, sword, shield);
    }

    // His body alone (LinkBody.SaveTemplate).
    internal ActorPicture Body(BodyPose pose, int step, Facing facing) =>
        Make(Sprite ?? LinkGraphics.Instance.Applied ?? LinkGraphics.Instance.Original, pose, step, facing, 0, 0, bodyOnly: true);

    private ActorPicture Make(LinkSprite look, BodyPose pose, int step, Facing facing, int sword, int shield, bool bodyOnly = false)
    {
        var pieces = new List<(int X, int Y, ModImage Image, bool FlipX, bool FlipY)>();
        foreach (var p in PlayerOam.PiecesOf((int)pose, step, (int)facing * 2, (byte)sword, (byte)shield))
        {
            if (bodyOnly && !p.IsBody)
                continue;
            var px = new uint[p.Size * p.Size];
            bool any = false;
            for (int y = 0; y < p.Size; y++)
                for (int x = 0; x < p.Size; x++)
                {
                    int source = p.Tiles[y / 8 * 2 + x / 8];
                    if (source < 0)
                        continue;
                    int i = p.IsBody ? look.PixelIndex(source, x & 7, y & 7) : Pixel(source, x & 7, y & 7);
                    if (i == 0)
                        continue;
                    uint c = p.IsBody ? look.Color(Mail, i) : Shown(Ram.Get_aux_palette_buffer(0x80 + p.Palette * 16 + i));
                    px[y * p.Size + x] = p.IsBody ? Own(c) : c;
                    any = true;
                }
            if (any)
                pieces.Add((p.X, p.Y, new ModImage(p.Size, p.Size, px), p.FlipX, p.FlipY));
        }
        if (pieces.Count == 0)
            return null;
        int x0 = pieces.Min(p => p.X), y0 = pieces.Min(p => p.Y);
        int w = pieces.Max(p => p.X + p.Image.Width) - x0, h = pieces.Max(p => p.Y + p.Image.Height) - y0;
        return new ActorPicture(ModImage.Compose(w, h, pieces.Select(p => (p.Image, 0, 0, p.Image.Width, p.Image.Height, p.X - x0, p.Y - y0, p.FlipX, p.FlipY)).ToArray()), x0, y0);
    }

    private static int Pixel(int at, int x, int y)
    {
        int bit = 7 - x;
        var g = Ram.g_ram;
        return g[at + y * 2] >> bit & 1 | (g[at + y * 2 + 1] >> bit & 1) << 1 | (g[at + 16 + y * 2] >> bit & 1) << 2 | (g[at + 16 + y * 2 + 1] >> bit & 1) << 3;
    }

    private static uint Shown(ushort c) => 0xff000000 | (uint)(c >> 10 & 0x1f) * 255 / 31 << 16 | (uint)(c >> 5 & 0x1f) * 255 / 31 << 8 | (uint)(c & 0x1f) * 255 / 31;

    private uint Own(uint c)
    {
        if (Tunic is { } t)
        {
            int r = (int)(c & 0xff), g = (int)(c >> 8 & 0xff), b = (int)(c >> 16 & 0xff);
            if (g > r + 12 && g > b + 12)
            {
                // (a light green, as the sleeves': the color with white in it)
                double light = Math.Min(1, g / 160.0), white = Math.Clamp((g - 160) / 190.0, 0, 0.5);
                uint Part(int shift) => (uint)Math.Clamp((t >> shift & 0xff) * light * (1 - white) + 255 * white, 0, 255) << shift;
                c = 0xff000000 | Part(0) | Part(8) | Part(16);
            }
        }
        return Recolor?.Invoke(c) ?? c;
    }
}
