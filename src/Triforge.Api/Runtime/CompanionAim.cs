using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.ZeldaGame;

namespace Triforge.Api;

/// <summary>Whom each enemy is after: Link or one of his companions. The nearest, but those who pull more or hit it count as nearer.</summary>
internal static class CompanionAim
{
    /// <summary>One enemy's mind: whom it is after (null: Link) and whom it is angry with.</summary>
    internal sealed record Aim(int Slot, int Kind)
    {
        public string Whom { get; set; }
        public int Think { get; set; }
        public int Health { get; set; }
        public Dictionary<string, int> Anger { get; set; } = new();
    }

    private const string kLink = "";
    private const int kEvery = 24, kMostAnger = 72;
    private static readonly Dictionary<int, Aim> s_aims = new();

    public static void Clear() => s_aims.Clear();
    public static List<Aim> Keep() => s_aims.Values.OrderBy(a => a.Slot).Select(a => a with { Anger = new(a.Anger) }).ToList();
    public static void PutBack(List<Aim> kept)
    {
        s_aims.Clear();
        foreach (var a in kept ?? new())
            s_aims[a.Slot] = a with { Anger = new(a.Anger) };
    }

    /// <summary>The companion this enemy is after; null: Link.</summary>
    public static Companion Of(int slot) => s_aims.TryGetValue(slot, out var a) && a.Whom != null && CompanionRunner.With.FirstOrDefault(c => c.FullId == a.Whom) is { } c && Can(c) ? c : null;

    private static bool Can(Companion c) => c.DrawsFoes && c.MaxHealth > 0 && !c.S.Down && c.Sprite != null;

    /// <summary>A companion hit it.</summary>
    public static void Angers(Companion c, Sprite foe, int damage)
    {
        if (s_aims.TryGetValue(foe.Slot, out var a))
            Anger(a, c.FullId, damage * c.Threat);
    }

    private static void Anger(Aim a, string who, double much) => a.Anger[who] = Math.Min(kMostAnger, a.Anger.GetValueOrDefault(who) + (int)Math.Round(8 * much));

    // Asked by the game as an enemy's turn begins.
    public static (int X, int Y)? Place(int k)
    {
        if (CompanionRunner.With.Count == 0 || Of(k) is not { } c)
            return null;
        return (c.S.X, c.S.Y - 8);
    }

    /// <summary>Each frame of play.</summary>
    public static void AfterFrame()
    {
        if (CompanionRunner.With.Count == 0)
        {
            s_aims.Clear();
            return;
        }
        var there = Game.Actors.Sprites.Where(f => f.IsAlive && !f.IsShot && !f.IsScout && PerkRunner.IsFoe(f)).ToList();
        foreach (int gone in s_aims.Keys.Where(k => !there.Exists(f => f.Slot == k && (int)f.GameType == s_aims[k].Kind)).ToList())
            s_aims.Remove(gone);
        foreach (var foe in there)
        {
            if (!s_aims.TryGetValue(foe.Slot, out var a))
                s_aims[foe.Slot] = a = new Aim(foe.Slot, (int)foe.GameType) { Think = foe.Slot % 8, Health = foe.Health };
            // (what it lost without a companion's doing was Link's)
            if (foe.Health < a.Health && !s_hit.Contains(foe.Slot))
                Anger(a, kLink, a.Health - foe.Health);
            a.Health = foe.Health;
            if (--a.Think > 0)
                continue;
            a.Think = kEvery;
            foreach (string who in a.Anger.Keys.ToList())
                if ((a.Anger[who] -= 3) <= 0)
                    a.Anger.Remove(who);
            Choose(a, foe, there);
        }
        s_hit.Clear();
    }

    private static readonly HashSet<int> s_hit = new();
    public static void ByCompanion(int slot) => s_hit.Add(slot);

    private static void Choose(Aim a, Sprite foe, List<Sprite> all)
    {
        if (CompanionRegistry.Instance.ChooseTarget is { } own)
        {
            IPlaced chosen = Game.Link;
            var may = CompanionRunner.With.Where(c => Can(c) && c.S.Floor == foe.Floor).ToList();
            if (may.Count > 0)
                CompanionRunner.Call(may[0], "Companions.ChooseTarget", () => chosen = own(foe, may));
            a.Whom = chosen is Companion one && Can(one) ? one.FullId : null;
            return;
        }
        string best = null;
        int least = Cost(kLink, foe.DistanceTo(Game.Link), 0);
        foreach (var c in CompanionRunner.With)
            if (Can(c) && c.S.Floor == foe.Floor && foe.DistanceTo(c.S.X, c.S.Y) is var far && Cost(c.FullId, far, c.Pull) is var cost && cost < least)
                (best, least) = (c.FullId, cost);
        a.Whom = best;

        // Others after the same one: it rather takes another, so that they do not all stand in one heap.
        int Cost(string who, int far, int pull) =>
            far - pull - a.Anger.GetValueOrDefault(who) - ((a.Whom ?? kLink) == who ? 20 : 0)
            + 16 * all.Count(f => f.Slot != a.Slot && s_aims.TryGetValue(f.Slot, out var o) && (o.Whom ?? kLink) == who);
    }
}
