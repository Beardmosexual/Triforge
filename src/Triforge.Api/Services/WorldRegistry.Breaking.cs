using System;
using Triforge.ZeldaGame;

namespace Triforge.Api;

public sealed partial class WorldRegistry
{
    /// <summary>
    /// What an attack can break at world pixel (x, y) of the area or the room Link is in: tall grass, a bush, a small rock, a
    /// pot. Null: none of these there. <paramref name="floor"/>: in a room, 0 the upper floor, 1 the lower (left out: Link's).
    /// </summary>
    public Terrain? BreakableAt(int x, int y, int? floor = null) =>
        Breakables.At(x, y, floor ?? Ram.link_is_on_lower_level) is var kind and not 0 ? (Terrain)kind : null;

    /// <summary>
    /// Breaks the tall grass, the bush or the pot at world pixel (x, y), as Link's sword does: its pieces, its sound, what is
    /// hidden there (rupees, hearts, a hole, a switch...) and <see cref="EventHub.WorldEvents.TerrainBroken"/>. Returns what was broken, null
    /// when there was nothing. <paramref name="floor"/>: in a room, 0 the upper floor, 1 the lower (left out: Link's).
    /// <paramref name="rocks"/>: the small rocks too, which the game leaves to the gloves.
    /// </summary>
    public Terrain? Break(int x, int y, int? floor = null, bool rocks = false) =>
        Breakables.Break(x, y, floor ?? Ram.link_is_on_lower_level, rocks) is var kind and not 0 ? (Terrain)kind : null;

    /// <summary>
    /// Breaks everything a box touches (world pixels: a blast, a wave, an attack's hit box) as
    /// <see cref="Break(int, int, int?, bool)"/> does, and returns how many. A frame breaks ten bushes or seven pots at most: called each
    /// frame the attack lasts, it breaks the rest on the next ones. An actor's own box: <see cref="Actor.BreakTerrain"/>.
    /// The pieces take the game's 16 sprite places: when none is left a bush breaks without them, as under the sword, and a pot waits.
    /// </summary>
    public int Break(Box area, int? floor = null, bool rocks = false)
    {
        int step = IsIndoors ? 8 : 16, broken = 0;   // the ground is made of 16-pixel tiles outdoors; a pot stands on any 8-pixel one
        int right = Math.Min(area.Right, 0x10000), bottom = Math.Min(area.Bottom, 0x10000);
        for (int y = Math.Max(area.Y, 0) & -step; y < bottom; y += step)
            for (int x = Math.Max(area.X, 0) & -step; x < right; x += step)
                if (Break(x, y, floor, rocks) != null)
                    broken++;
        return broken;
    }
}
