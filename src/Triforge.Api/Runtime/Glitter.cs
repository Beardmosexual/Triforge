using System;
using Triforge.Modding;

namespace Triforge.Api;

/// <summary>The specks around the creatures with a ready trait: embers, frost, stars, gold. Drawn here, nothing of the game's.</summary>
internal static class Glitter
{
    private static ParticleSystem s_embers, s_frost, s_stars, s_gold, s_sparks, s_bubbles;

    public static ParticleSystem Embers => s_embers ??= Make(0xff50a0ff, 0xff2020e0, -40, 0.7);
    public static ParticleSystem Frost => s_frost ??= Make(0xfffff8e8, 0xfff0c890, 14, 1);
    public static ParticleSystem Stars => s_stars ??= Make(0xffffc0f8, 0xfff040a0, -10, 0.8);
    public static ParticleSystem Gold => s_gold ??= Make(0xffc0f8ff, 0xff30c0f8, -14, 0.8);

    public static ParticleSystem Sparks => s_sparks ??= Make(0xffc0ffff, 0xff20d8ff, 0, 0.3);
    public static ParticleSystem Bubbles => s_bubbles ??= Make(0xff80f0a0, 0xff30a040, -24, 0.9);

    public static ParticleSystem Dust => s_dust ??= Make(0xffa0b0c0, 0xff607080, 30, 0.5);
    private static ParticleSystem s_dust;

    private static ParticleSystem Make(uint from, uint to, double pull, double life)
    {
        const uint w = 0xffffffff;
        var p = GraphicsRegistry.Instance.AddParticles(new ModImage(3, 3, new uint[] { 0, w, 0, w, w, w, 0, w, 0 }));
        (p.StartTint, p.EndTint, p.PullY, p.Life) = (from, to, pull, life);
        (p.Speed, p.EndScale, p.EndOpacity, p.Adds) = (8, 0.3, 0.2, true);
        return p;
    }

    /// <summary>A few on the 16 x 16 pixels at a place of the world.</summary>
    public static void At(ParticleSystem p, int x, int y, int count)
    {
        (p.Width, p.Height) = (16, 16);
        p.Emit(count, x + 8, y + 8);
    }

    /// <summary>One now and then, somewhere on it.</summary>
    public static void Around(Creature s, ParticleSystem p, int every)
    {
        if ((ModHooks.Frame + (s is Sprite k ? k.Slot * 5 : 0)) % every != 0)
            return;
        Emit(s, p, 1);
    }

    public static void Burst(Sprite s, ParticleSystem p) => Emit(s, p, 14);

    private static void Emit(Creature s, ParticleSystem p, int count)
    {
        double size = 16 * s.ActiveScale;
        (p.Width, p.Height) = (size, size);
        // (its feet stay where they are at any size)
        p.Emit(count, s.X + 8, s.Y + 16 - size / 2 - Math.Max(0, s.Z) * s.ActiveScale);
    }
}
