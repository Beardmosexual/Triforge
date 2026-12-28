using System;

namespace Triforge.Modding;

// The default value preserves an encounter exactly as authored. Short routes
// take the first steps of the curve, so a single win never skips to endgame.
internal readonly record struct CampaignDifficulty(int Cleared, int Total)
{
    private int Steps => Math.Max(6, Total);
    internal int Stage => Total == 0 ? 6 : Math.Min(6, Cleared * 6 / Steps);

    // Damage is measured in eighths of a heart. For six dungeons a two-heart
    // strike goes 4, 6, 8, 10, 12, 14, 16. Weaker hits never get stronger.
    // Let the excess on particularly heavy attacks return more slowly at first.
    internal byte Hit(byte amount)
    {
        if (amount <= 4 || Stage == 6) return amount;
        double fraction = (double)Cleared / Steps;
        double extra = Math.Max(0, amount - 16) * fraction * fraction;
        return (byte)Math.Min(amount, 4 + 12 * Cleared / Steps + (int)extra);
    }

    // Round to the nearest whole enemy or health point. This keeps the
    // original order and number of rounds, including the fourth warped round.
    private int Between(int start, int target) => Stage == 6 || target <= start
        ? target : start + ((target - start) * Cleared + Steps / 2) / Steps;
    internal int Group(int authored) => Between(1, authored);
    internal int Health(int original, int boosted) => Between(original, boosted);
    internal int BossTier(int authored) => Total == 0 ? authored :
        Math.Min(authored, Math.Min(3, Cleared * 3 / (Steps - 1)));

    // Teach a move on one guard before giving it to a whole group. No new
    // abilities on ordinary enemies, and no change to guardian seals or loot.
    private int PatrolLevel(int index, bool finalRound) => Stage == 6 ? 6 :
        Stage - (finalRound ? 0 : 1) - (index == 0 ? 0 : 2);
    internal bool CanPatrol(int index) => PatrolLevel(index, true) >= 2;

    internal EncounterTraits Patrol(EncounterTraits rolled, int index, bool finalRound)
    {
        if (rolled == null || Stage == 6) return rolled;
        int level = PatrolLevel(index, finalRound);
        if (level < 2) return null;
        // Tough only changes HP. Ease it in with Health instead of suddenly
        // doubling an established guard when its full moveset returns.
        var build = rolled.Build == Build.Tough ? Build.Tough : Build.Native;
        if (level == 2) return new(Hunt.Follow, Build: build, Hue: rolled.Tint);
        if (level == 3)
        {
            // Fire and ice apply a status even with Curse.None.
            var arm = rolled.Arm is Arm.FireRod or Arm.IceRod or Arm.Hookshot ? Arm.Native : rolled.Arm;
            return new(Hunt.Follow, arm, Build: build, Hue: rolled.Tint);
        }
        return level == 4 ? rolled with { Build = build, Curse = Curse.None } : rolled;
    }
}
