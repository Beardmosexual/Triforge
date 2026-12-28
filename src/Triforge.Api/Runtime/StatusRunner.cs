using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Modding;
using Triforge.ZeldaGame;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Api;

/// <summary>The effects there are on the sprites (kept with their traits, <see cref="TraitRunner.Held"/>) and on Link: their time, their hurts, what they hold and slow.</summary>
internal static class StatusRunner
{
    internal sealed class Had
    {
        public readonly List<Status> List = new();
        public readonly Dictionary<StatusEffect, int> Rest = new();   // frames until each may come back
        public double Owed;                                           // hurt still to be told the sprite (it blinks from another blow)
        public StatusEffect Hurting;                                  // whose hurt is on its way

        public double Speed => List.Aggregate(1.0, (t, s) => t * s.Effect.Speed);
    }

    private static Had s_link = new();
    private static Func<ushort, ushort> s_linkTint;
    private static Func<uint, uint>[] s_linkColors = Array.Empty<Func<uint, uint>>();

    private static Had OfSlot(int k) => TraitRunner.At(k)?.Statuses;

    public static Had Of(Creature who) => who switch
    {
        PlayerCharacter => s_link,
        Sprite s when TraitRunner.Any && s.Exists => OfSlot(s.Slot),
        _ => null,
    };

    public static void Install()
    {
        ModHost.Enemies.SpriteHeld = k => OfSlot(k) is { List.Count: > 0 } h && Holding(k, h);
        ModHost.Player.LinkHeld = HoldsLink;
    }

    // ---- given and taken

    public static Status Give(Creature who, StatusEffect effect, int? frames, Creature from)
    {
        if (who == null || !who.Exists || !who.IsAlive || who is Sprite { IsShot: true } or Sprite { IsScout: true })
            return null;
        var link = who as PlayerCharacter;
        int time = frames ?? (link != null ? effect.DurationOnLink : null) ?? effect.Duration;
        TraitRunner.Install();
        if (who is Sprite sprite)
            time = (int)Math.Round(time * TraitRunner.TimesAgainst(sprite.Slot, effect));
        if (time <= 0)
            return null;
        if (Of(who) is { } before && before.Rest.ContainsKey(effect))
            return null;
        if (StatusRegistry.Instance.Giving.HasHandlers)
        {
            var e = new StatusArgs(who, effect, time, from);
            StatusRegistry.Instance.Giving.Raise(e);
            if (e.Cancel || e.Frames <= 0 || !who.Exists)
                return null;
            time = e.Frames;
        }
        foreach (var other in effect.PutsOut.ToArray())
            if (other != effect)
                Remove(who, other);
        if (who is Sprite s)
            TraitRunner.Hold(s);
        var h = Of(who);
        if (h == null)
            return null;
        if (h.List.Find(x => x.Effect == effect) is { } had)
        {
            had.Stacks = Math.Min(had.Stacks + 1, effect.MaxStacks);
            if (time >= had.Left)
                had.Length = had.Left = time;
            had.From = from ?? had.From;
            return had;
        }
        var made = new Status(effect) { Left = time, Length = time, From = from };
        h.List.Add(made);
        Changed(who);
        Call(effect, who, "Started", effect.Started == null ? null : () => effect.Started(who, made));
        return made;
    }

    public static bool Remove(Creature who, StatusEffect effect)
    {
        if (Of(who) is not { } h || h.List.Find(x => x.Effect == effect) is not { } had)
            return false;
        End(who, h, had);
        return true;
    }

    private static void End(Creature who, Had h, Status s)
    {
        if (!h.List.Remove(s))
            return;
        s.Left = 0;
        if (s.Effect.Rest > 0)
            h.Rest[s.Effect] = s.Effect.Rest;
        Changed(who);
        Call(s.Effect, who, "Ended", s.Effect.Ended == null ? null : () => s.Effect.Ended(who, s));
    }

    // Its speed and its colors, as they are now.
    private static void Changed(Creature who)
    {
        if (who is Sprite { Exists: true } sprite)
            TraitRunner.Renumber(sprite.Slot);
        else if (who is PlayerCharacter)
            ShowLink();
    }

    /// <summary>How fast Link is and his colors, by what is on him and his perks.</summary>
    public static void ShowLink()
    {
        double pace = s_link.Speed * PerkRunner.Pace;
        ModHost.Player.LinkPace = pace == 1 ? 100 : (int)Math.Clamp(Math.Round(pace * 100), 1, 400);
        var colors = s_link.List.Where(s => s.Effect.Color != null).Select(s => s.Effect.Color).ToArray();
        if (colors.AsSpan().SequenceEqual(s_linkColors))
            return;
        s_linkColors = colors;
        s_linkTint = colors.Length == 0 ? null : c =>
        {
            static uint Wide(int five) => (uint)(five << 3 | five >> 2);
            uint rgb = 0xff000000u | Wide(c >> 10 & 31) << 16 | Wide(c >> 5 & 31) << 8 | Wide(c & 31);
            foreach (var color in colors)
                rgb = color(rgb);
            return (ushort)(rgb >> 3 & 31 | (rgb >> 11 & 31) << 5 | (rgb >> 19 & 31) << 10);
        };
        ModHost.Player.LinkTint = s_linkTint;
    }

    /// <summary>The sprite of a slot is gone with all it had.</summary>
    public static void Gone(Sprite before, Had h)
    {
        foreach (var s in h.List.ToArray())
            if (before != null)
                Call(s.Effect, before, "Ended", s.Effect.Ended == null ? null : () => s.Effect.Ended(before, s));
        h.List.Clear();
    }

    // ---- held

    private static bool Holding(int k, Had h)
    {
        if (sprite_state[k] < 9 || sprite_health[k] == 0 && sprite_state[k] == 9 && sprite_hit_timer[k] != 0)
            return false;   // (beaten: it falls)
        bool holds = false, boss = false;
        foreach (var s in h.List)
            if (s.Holding)
                (holds, boss) = (true, boss || s.Effect.HoldsBosses);
        return holds && (boss || ActorTable.At(k)?.Kind != ActorKind.Boss);
    }

    // Only on his feet: what carries him (a fall, a hop, water, a blow, a mod's move) ends first.
    private static bool HoldsLink()
    {
        if (!PerkRunner.IsHolding && !s_link.List.Exists(s => s.Holding) || LinkMoves.Running != null ||
            link_player_handler_state is not (ZeldaGame.Player.kPlayerState_Ground or ZeldaGame.Player.kPlayerState_StartDash) || LinkMoving.IsUp)
            return false;
        if (link_player_handler_state != ZeldaGame.Player.kPlayerState_Ground || button_b_frames != 0 || link_item_in_hand != 0 || link_is_running != 0)
            LinkMoving.Begin();
        link_actual_vel_x = link_actual_vel_y = 0;
        return true;
    }

    public static bool IsHeld(Creature who) => who switch
    {
        PlayerCharacter => s_link.List.Exists(s => s.Holding),
        Sprite s => Of(s) is { List.Count: > 0 } h && Holding(s.Slot, h),
        _ => false,
    };

    // ---- each frame

    public static void AfterFrame()
    {
        if (PerkRunner.IsChoosing)
            return;   // (everything stands still)
        // (the game may have put Link elsewhere, or he fell: what is on him goes with his last heart)
        if (s_link.List.Count > 0 && Game.Link.Health <= 0)
            ClearLink();
        if (s_link.List.Count > 0 || s_link.Rest.Count > 0)
            Run(Game.Link, s_link);
        for (int k = 0; k < ActorTable.SlotCount; k++)
            if (OfSlot(k) is { } h && (h.List.Count > 0 || h.Rest.Count > 0) && sprite_pause[k] == 0 && ActorTable.At(k) is { } s && OfSlot(k) == h)
                Run(s, h);
    }

    private static void Run(Creature who, Had h)
    {
        foreach (var effect in h.Rest.Keys.ToArray())
            if (--h.Rest[effect] <= 0)
                h.Rest.Remove(effect);
        if (!who.IsAlive)
            return;
        foreach (var s in h.List.ToArray())
        {
            if (!h.List.Contains(s))
                continue;   // (ended by another's code)
            var e = s.Effect;
            s.Time++;
            if (e.Every > 0 && s.Time % e.Every == 0)
                Hurt(who, h, s);
            Call(e, who, "Updated", e.Updated == null ? null : () => e.Updated(who, s));
            if (!who.Exists || Of(who) != h)
                return;
            if (--s.Left <= 0)
                End(who, h, s);
        }
        if (who is Sprite sprite)
        {
            Pay(sprite, h);
            TraitRunner.Renumber(sprite.Slot);   // (its effects' numbers may have changed)
        }
        else
            ShowLink();
    }

    private static void Hurt(Creature who, Had h, Status s)
    {
        var e = s.Effect;
        if (who is Sprite sprite)
        {
            double much = e.Damage * s.Stacks * TraitRunner.TimesAgainst(sprite.Slot, e);
            if (much <= 0)
                return;
            // (one that never kills owes no more than leaves a point)
            h.Owed = e.Kills ? h.Owed + much : Math.Max(h.Owed, Math.Min(h.Owed + much, sprite.Health - 1));
            h.Hurting = e;
            return;
        }
        int amount = e.DamageOnLink * s.Stacks, health = Game.Link.Health;
        if (amount <= 0 || health <= 0)
            return;
        var a = new DamageArgs { Amount = amount, Status = e };
        Damaging(who, a);
        EventHub.Instance.Player.Damaging.Raise(a);
        if (a.Cancel || a.Amount <= 0)
            return;
        if (a.Amount < health)
            Game.Link.Health = health - a.Amount;   // (without the blink that would keep him from all other harm)
        else if (e.Kills)
            Game.Link.Kill();
        else
            Game.Link.Health = 1;
    }

    // As a blow without a push, once the last one is over.
    private static void Pay(Sprite s, Had h)
    {
        if (h.Owed < 1)
            return;
        if (s.HurtBy((int)h.Owed))
            h.Owed -= (int)h.Owed;
    }

    /// <summary>What hurts a sprite now: an effect's own hurt (once), or null.</summary>
    public static StatusEffect HurtingNow(int k)
    {
        if (OfSlot(k) is not { Hurting: { } e } h)
            return null;
        h.Hurting = null;
        return e;
    }

    /// <summary>Someone with effects is about to lose health.</summary>
    public static void Damaging(Creature who, DamageArgs a)
    {
        if (Of(who) is not { List.Count: > 0 } h)
            return;
        foreach (var s in h.List.ToArray())
        {
            var e = s.Effect;
            if (e == a.Status)
                continue;
            if (e.Harm != 1 && a.Amount > 0)
                a.Amount = e.Harm == 0 ? 0 : Math.Max(1, (int)Math.Round(a.Amount * e.Harm));
            Call(e, who, "Damaging", e.Damaging == null ? null : () => e.Damaging(who, s, a));
        }
    }

    // ---- saved moments

    internal sealed record Kept(string Effect, int Left, int Length, int Time, int Stacks);
    internal sealed record KeptAll(Kept[] List, Dictionary<string, int> Rest, double Owed);

    public static KeptAll Keep(Had h) => h.List.Count == 0 && h.Rest.Count == 0 && h.Owed == 0 ? null :
        new KeptAll(h.List.Select(s => new Kept(s.Effect.FullId, s.Left, s.Length, s.Time, s.Stacks)).ToArray(),
                    h.Rest.ToDictionary(r => r.Key.FullId, r => r.Value), h.Owed);

    public static KeptAll KeepLink() => Keep(s_link);

    public static void PutBack(Creature who, Had h, KeptAll kept)
    {
        if (kept == null)
            return;
        h.Owed = kept.Owed;
        foreach (var (id, left) in kept.Rest)
            if (StatusRegistry.Instance.Find(id) is { } e)
                h.Rest[e] = left;
        foreach (var k in kept.List)
        {
            if (StatusRegistry.Instance.Find(k.Effect) is not { } e)
            {
                ModLog.Write("states", $"the effect {k.Effect} is gone: {who} is without it");
                continue;
            }
            var s = new Status(e) { Left = k.Left, Length = k.Length, Time = k.Time, Stacks = k.Stacks };
            h.List.Add(s);
            Call(e, who, "Started", e.Started == null ? null : () => e.Started(who, s));
        }
        Changed(who);
    }

    /// <summary>Another moment, or another game file: Link as he was then (null: nothing on him).</summary>
    public static void PutBackLink(KeptAll kept)
    {
        ClearLink();
        if (kept == null)
            return;
        TraitRunner.Install();
        PutBack(Game.Link, s_link, kept);
    }

    private static void ClearLink()
    {
        var before = s_link;
        s_link = new Had();
        foreach (var s in before.List)
            Call(s.Effect, Game.Link, "Ended", s.Effect.Ended == null ? null : () => s.Effect.Ended(Game.Link, s));
        ShowLink();
    }

    private static readonly HashSet<(StatusEffect, string)> s_told = new();

    // The mod's code; an error is told once, the effect goes on.
    private static void Call(StatusEffect e, Creature who, string what, Action code)
    {
        if (code == null)
            return;
        try { code(); }
        catch (Exception ex)
        {
            if (s_told.Add((e, what)))
                ModLog.Error(e.Mod, $"api: effect {e.FullId} {what} on {who} (told once)", ex);
        }
    }
}
