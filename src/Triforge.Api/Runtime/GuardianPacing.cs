using System;

namespace Triforge.Modding;

// Snapshot the route on entry, just as for the room's patrols. Default means
// an authored, non-campaign encounter. A short route takes the opening steps.
internal readonly record struct GuardianPacing(CampaignDifficulty Route)
{
    internal bool Active => Route.Total > 0;
    internal int Step => !Active ? 5 : Route.Cleared == 0 ? 0 :
        Math.Min(5, 1 + (Route.Cleared - 1) * 4 / Math.Max(4, Route.Total - 2));

    // Even on a long route where two bosses share a move set, ease the
    // tempo forward with each win. Keep the last fight at the authored speed.
    internal int ExtraTell => !Active ? 0 :
        Math.Max(0, 25 - 25 * Route.Cleared / Math.Max(5, Route.Total - 1));
    internal int PatternPhase(int hpPhase) => Step switch
    {
        0 or 1 => 0,
        2 or 3 => Math.Min(1, hpPhase),
        _ => hpPhase
    };

    internal int Choices(int power, int phase) => Math.Min(
        FieldEncounters.ChoiceCount(power, phase), Math.Max(1, Step));
    internal bool AllowEcho(int phase) => Step == 5 || Step == 4 && phase == 2;
    internal int Rays(Spell spell, int power, int phase)
    {
        if (Step <= 1) return 1;
        int count = spell switch
        {
            Spell.Minefield => 1 + power,
            Spell.Crossfire => 4,
            Spell.Nova => 6 + 2 * phase,
            Spell.Spiral => 6,
            Spell.Prism or Spell.Rebound => 3,
            _ => 3 + 2 * (power / 2)
        };
        return Math.Min(count, Step * 2);
    }
    internal int Train(Spell spell) => spell == Spell.Prism ? Math.Clamp(Step - 1, 1, 3) : 1;
}
