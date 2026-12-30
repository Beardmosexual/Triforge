using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Modding;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Api;

/// <summary>The fights being scored: what Link does and what is done to him, counted for each of them.</summary>
internal static class ScoreRunner
{
    private const string kBest = "Scores";
    private const string kSword = "Sword", kHammer = "Hammer", kThrown = "Thrown";
    private const int kSameBlow = 12;   // frames: a weapon still in the same enemy

    private static readonly List<ScoreRun> s_runs = new();
    private static bool s_installed;

    // Link's attacks: those not yet landed by weapon, the frame each enemy was last hit, what was there the frame before.
    private static readonly Dictionary<string, int> s_out = new();
    private static readonly HashSet<string> s_landed = new();
    private static readonly Dictionary<int, long> s_hitAt = new();
    private static readonly HashSet<Sprite> s_hitByLink = new();
    private static readonly byte[] s_shots = new byte[10];
    private static int s_swing = -1, s_state;
    private static bool s_hammer;

    public static IReadOnlyList<ScoreRun> All => s_runs;
    public static ScoreRun Of(Scoring scoring) => s_runs.Find(r => r.Scoring == scoring);

    private static void Install()
    {
        if (s_installed)
            return;
        s_installed = true;
        EventHub.Instance.Player.Damaged.Subscribe(e => Each(r =>
        {
            r.Tally.HitsTaken++;
            r.Tally.DamageTaken += e.Amount;
            if (r.Scoring.HurtEndsCombo)
                r.Tally.Combo = 0;
        }));
        EventHub.Instance.Player.Healed.Subscribe(e => Each(r => r.Tally.Healed += e.Amount));
        EventHub.Instance.Player.ShieldStopped.Subscribe(_ => Each(r => r.Tally.Blocked++));
        EventHub.Instance.Sprites.Damaged.Subscribe(e => { if (IsFoe(e.Sprite)) Each(r => r.Tally.DamageDealt += e.Amount); });
        EventHub.Instance.Sprites.Died.Subscribe(e =>
        {
            if (!IsFoe(e.Sprite))
                return;
            bool his = s_hitByLink.Remove(e.Sprite);
            Each(r => { if (his) r.Tally.Beaten++; else r.Tally.BeatenByOthers++; });
        });
    }

    private static bool IsFoe(Sprite s) => s is { Kind: ActorKind.Enemy or ActorKind.Boss };

    private static void Each(Action<ScoreRun> count)
    {
        foreach (var r in s_runs)
            if (!r.Paused)
                count(r);
    }

    public static ScoreRun Start(Scoring scoring, string fight, object goesWith)
    {
        Install();
        if (Of(scoring) is { } before)
            Stop(before);
        if (s_runs.Count == 0)
            LookAgain();
        var run = new ScoreRun(scoring, fight) { For = goesWith };
        s_runs.Add(run);
        return run;
    }

    public static void Stop(ScoreRun run)
    {
        run.IsRunning = false;
        s_runs.Remove(run);
    }

    public static ScoreCard Finish(ScoreRun run)
    {
        if (!run.IsRunning)
            return null;
        Stop(run);
        var card = run.Card;
        card.Title = run.For switch { WaveSet w => w.Name, Room => null, _ => run.Fight };
        var had = Best(run.Scoring, run.Fight);
        card.BestBefore = had;
        if (had == null || card.Share > (had.Value.Most == 0 ? 0 : (double)had.Value.Points / had.Value.Most))
        {
            card.IsBest = true;
            var all = ModLoader.CoreFileData.Get<Dictionary<string, BestScore>>(kBest) ?? new();
            all[Key(run.Scoring, run.Fight)] = new BestScore(card.Points, card.Most, card.Grade, run.Tally.Time);
            ModLoader.CoreFileData.Set(kBest, all);
        }
        if (run.Scoring.Finished is { } finished)
        {
            try { finished(card); }
            catch (Exception ex) { ModLog.Error(run.Scoring.Mod, $"api: scoring {run.Scoring} Finished", ex); }
        }
        EventHub.Instance.World.FightScored.Raise(new ScoreArgs(card));
        if (run.Scoring.ResultsAfter is { } wait)
            s_results = (card, Math.Max(0, wait));
        return card;
    }

    private static string Key(Scoring s, string fight) => fight == null ? s.FullId : $"{s.FullId}/{fight}";

    public static BestScore? Best(Scoring scoring, string fight) =>
        ModLoader.CoreFileData.Get<Dictionary<string, BestScore>>(kBest) is { } all && all.TryGetValue(Key(scoring, fight), out var best) ? best : null;

    // ---- the waves or the room it goes with

    public static void With(Scoring scoring, object fight, string name)
    {
        if (scoring != null)
            Start(scoring, name, fight);
    }

    public static void Over(object fight, bool won)
    {
        foreach (var r in s_runs.ToArray())
            if (ReferenceEquals(r.For, fight))
            {
                if (won) Finish(r);
                else Stop(r);
            }
    }

    // ---- Link's blows

    private static string NameOf(int damageClass, bool hammer, bool thrown) =>
        thrown ? kThrown : hammer ? kHammer : damageClass is >= 1 and <= 5 ? kSword : ((Weapon)damageClass).ToString();

    /// <summary>A weapon of Link's reached sprite <paramref name="k"/> (as the game plays the frame).</summary>
    public static void Hit(int k, int damageClass, bool hammer, bool thrown)
    {
        if (s_runs.Count != 0)
            HitBy(k, NameOf(damageClass, hammer, thrown));
    }

    /// <summary>A stroke of a mod's weapon begins.</summary>
    public static void Attacked(string with)
    {
        if (s_runs.Count != 0)
            Attack(with, true);
    }

    /// <summary>The same by the name it is counted under.</summary>
    public static void HitBy(int k, string with)
    {
        if (s_runs.Count == 0 || !IsFoe(ActorTable.At(k)))
            return;
        s_hitByLink.Add(ActorTable.At(k));
        bool same = s_hitAt.TryGetValue(k, out long at) && ModHooks.Frame - at < kSameBlow;
        s_hitAt[k] = ModHooks.Frame;
        if (same)
            return;
        s_landed.Add(with);
        Each(r =>
        {
            var t = r.Tally;
            t.Blows++;
            t.With[with] = t.With.GetValueOrDefault(with) + 1;
            t.BestCombo = Math.Max(t.BestCombo, ++t.Combo);
            t.ComboLeft = r.Scoring.ComboTime;
        });
    }

    private static void Attack(string with, bool oneAtATime)
    {
        s_out[with] = oneAtATime ? 1 : s_out.GetValueOrDefault(with) + 1;
        Each(r => r.Tally.Attacks++);
    }

    // The ancillae Link attacks with, by their type.
    private static string ShotOf(byte type) => type switch
    {
        0x02 => nameof(Weapon.FireRod),
        0x05 => nameof(Weapon.Boomerang),
        0x07 => nameof(Weapon.Bomb),
        0x09 => nameof(Weapon.Arrow),
        0x0b => nameof(Weapon.IceRod),
        0x18 => nameof(Weapon.Ether),
        0x19 => nameof(Weapon.Bombos),
        0x1a => nameof(Weapon.Powder),
        0x1c => nameof(Weapon.Quake),
        0x1f => nameof(Weapon.Hookshot),
        _ => null,
    };

    private static int SwingNow => (button_mask_b_y & 0x80) != 0 && link_sword_type is not (0 or 0xff) ? button_b_frames : -1;
    private static bool HammerNow => (link_item_in_hand & 2) != 0;

    // What is there now is no new attack.
    private static void LookAgain()
    {
        s_out.Clear();
        s_landed.Clear();
        s_hitAt.Clear();
        s_hitByLink.Clear();
        for (int i = 0; i < s_shots.Length; i++)
            s_shots[i] = ancilla_type[i];
        (s_swing, s_hammer, s_state) = (SwingNow, HammerNow, link_player_handler_state);
    }

    // The results that show soon, and in how many frames.
    private static (ScoreCard Card, int Wait)? s_results;

    // Only while Link can walk about: not over a text or on the way to another room.
    private static void ShowResults()
    {
        if (s_results is not { } r)
            return;
        if (main_module_index is 0 or 1 or 5)
            s_results = null;
        else if (r.Wait > 0)
            s_results = (r.Card, r.Wait - 1);
        else if (WorldRegistry.Instance.IsPlaying)
        {
            s_results = null;
            try
            {
                var screen = new ResultsScreen(r.Card);
                r.Card.Scoring.Results?.Invoke(screen);
                ModScreens.Instance.Open(screen);
            }
            catch (Exception ex) { ModLog.Error(r.Card.Scoring.Mod, $"api: scoring {r.Card.Scoring} Results", ex); }
        }
    }

    public static void AfterFrame()
    {
        ShowResults();
        if (s_runs.Count == 0)
            return;
        if (main_module_index is 0 or 1 or 5)   // (he goes on after his last heart, or leaves: a fairy brings him back into the fight)
        {
            foreach (var r in s_runs.ToArray())
                Stop(r);
            return;
        }
        for (int i = 0; i < s_shots.Length; i++)
        {
            byte type = ancilla_type[i];
            if (type != s_shots[i] && ShotOf(type) is { } shot)
                Attack(shot, false);
            s_shots[i] = type;
        }
        int swing = SwingNow;
        if (swing >= 0 && (s_swing < 0 || swing < s_swing && swing <= 1))
            Attack(kSword, true);
        s_swing = swing;
        int state = link_player_handler_state;
        if (state == ZeldaGame.Player.kPlayerState_SpinAttacking && s_state != state)
            Attack(kSword, true);
        s_state = state;
        bool hammer = HammerNow;
        if (hammer && !s_hammer)
            Attack(kHammer, true);
        s_hammer = hammer;

        // each weapon lands one attack a frame at most: a bomb among three enemies is one
        foreach (var with in s_landed)
        {
            string by = with == nameof(Weapon.SilverArrow) ? nameof(Weapon.Arrow) : with;
            if (s_out.GetValueOrDefault(by) <= 0)
                continue;
            s_out[by]--;
            Each(r => r.Tally.AttacksLanded++);
        }
        s_landed.Clear();

        if (!WaveRunner.Playing)
            return;
        Each(r =>
        {
            var t = r.Tally;
            t.Time++;
            if (t.Combo > 0 && --t.ComboLeft <= 0)
                t.Combo = 0;
        });
    }

    // ---- saved states

    internal sealed record Kept(string Scoring, string Fight, FightTally.Kept Tally, bool Paused, string Waves, bool Room, int[] HitByLink);

    public static List<Kept> Keep() => s_runs.Count == 0 ? null : s_runs.Select(r => new Kept(r.Scoring.FullId, r.Fight, r.Tally.Keep(), r.Paused, (r.For as WaveSet)?.FullId,
        r.For is Room, s_hitByLink.Where(s => s.Exists).Select(s => s.Slot).Order().ToArray())).ToList();

    /// <summary>The sprites and the waves of a saved moment are back: what was being scored with them (null: nothing).</summary>
    public static void PutBack(List<Kept> kept)
    {
        s_results = null;
        foreach (var r in s_runs)
            r.IsRunning = false;
        s_runs.Clear();
        if (kept == null)
            return;
        Install();
        LookAgain();
        foreach (var k in kept)
        {
            if (ScoringRegistry.Instance.Find(k.Scoring) is not { } scoring)
                continue;
            s_runs.Add(new ScoreRun(scoring, k.Fight)
            {
                Tally = FightTally.From(k.Tally), Paused = k.Paused,
                For = k.Waves != null ? WaveRegistry.Instance.Find(k.Waves) : k.Room ? RoomPlayRunner.Current?.Room : null,
            });
            foreach (int slot in k.HitByLink)
                if (ActorTable.At(slot) is { } s)
                    s_hitByLink.Add(s);
        }
    }
}
