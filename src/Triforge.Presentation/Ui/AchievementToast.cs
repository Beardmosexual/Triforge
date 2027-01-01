using System;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.Xna.Framework;
using Triforge.Engine.Achievements;
using Triforge.ZeldaGame;

namespace Triforge.Presentation.Ui;

/// <summary>
/// The card of an achievement unlocked: a small one at the right of the game's picture, under its HUD, with its icon, "Achievement
/// unlocked" and its name. It slides in from the screen's side, stays three seconds and leaves by the same side. One at a time; while
/// a text box or the game's menu is open they wait, and the one shown makes room. With or without mods (the game's own set). A
/// game file opened with achievements already done shows one card with their count.
/// </summary>
internal static class AchievementToast
{
    private const double Stay = 3.2, Slide = 0.4;   // seconds
    private const double Seen = 1.5;                 // shown that long, it does not come back after a text box

    private sealed record Card(Achievement A, int Count);
    private static readonly Queue<Card> s_queue = new();
    private static Card s_card;
    private static double s_shown, s_in;   // how long it has been at its place; how far in it is, 0 to 1
    private static double s_room;          // the room made for it, the same way: it stays from a card to the next one
    private static readonly Stopwatch s_clock = new();
    private static bool s_installed;
    private static UnlockSound s_sound;   // the card's sound, until it could play (its channel free)
    private static int s_soundTries;

    /// <summary>Where the card stands in this picture (its place once in), empty when none is shown: the mods' cards make room for it.</summary>
    internal static Rectangle Place { get; private set; }

    /// <summary>How much room is made for the card, 0 to 1: as it comes, then goes. Several in a row: once, for all of them.</summary>
    internal static float Presence { get; private set; }

    /// <summary>At start: the cards follow the achievements unlocked.</summary>
    public static void Install()
    {
        if (s_installed)
            return;
        s_installed = true;
        if (Triforge.LaunchArgs.Has("TF_NOTOASTS"))
            return;   // (a trailer's recording: the picture without the cards)
        AchievementBook.Unlocked += (a, quiet) => { if (!quiet) lock (s_queue) s_queue.Enqueue(new Card(a, 0)); };
        AchievementBook.FoundDone += n => { lock (s_queue) s_queue.Enqueue(new Card(null, n)); };
        UiScreens.AddHud(Draw);
    }

    // fast at first, then slower as it stops
    private static float Eased(double t) => 1 - MathF.Pow(1 - (float)t, 3);

    private static void Draw(UiPainter p)
    {
        double dt = Math.Min(s_clock.Elapsed.TotalSeconds, 0.1);   // (no time passes while the picture is not drawn: a screen open)
        s_clock.Restart();
        bool more;
        lock (s_queue)
        {
            if (s_card == null && s_queue.TryDequeue(out s_card))
            {
                s_shown = s_in = 0;
                s_sound = AchievementBook.SoundOf(s_card.A);
                s_soundTries = 0;
            }
            more = s_queue.Count > 0;
        }
        if (s_card == null)
            return;
        // its sound as it shows (not while it waits behind a text box or the menu); a game's effect waits for its
        // channel to be free, a few frames at most
        bool waits = Ram.main_module_index == 0x0e;
        if (s_sound != null && !waits && (s_sound.Play() || ++s_soundTries > 30))
            s_sound = null;
        if (waits && s_shown > Seen)
            s_shown = Stay;
        bool comes = !waits && s_shown < Stay;
        s_in = Math.Clamp(s_in + (comes ? dt : -dt) / Slide, 0, 1);
        s_room = Math.Clamp(s_room + (comes || more && !waits ? dt : -dt) / Slide, 0, 1);
        Presence = Eased(s_room);
        if (comes && s_in >= 1)
            s_shown += dt;
        if (s_in <= 0)
        {
            if (s_shown >= Stay)
                s_card = null;
            if (s_room <= 0)
                Place = Rectangle.Empty;
            return;
        }

        float S = p.S;
        var view = p.GameView.Width > 0 ? p.GameView : new Rectangle(0, 0, p.Width, p.Height);
        string head = s_card.A != null ? EngineTexts.AchUnlocked : EngineTexts.AchFoundTitle;
        string name = s_card.A != null ? Language.Say(s_card.A.Name) : EngineTexts.AchFoundText.Format(s_card.Count);
        const float kHead = 0.86f;   // the first line, smaller than the name
        float iconS = 32 * S, pad = 8 * S, bar = Math.Max(2, MathF.Round(3 * S)), line = p.LineHeight(UiTextSize.Small);
        float textW = Math.Max(p.Measure(head, UiTextSize.Small).X * kHead, p.Measure(name, UiTextSize.Small).X);
        float w = Math.Min(bar + pad * 3 + iconS + textW + 4 * S, view.Width - 20 * S), h = iconS + pad * 2;
        // from the screen's side to its place, and back the same way
        float k = Eased(s_in), at = view.Right - 10 * S - w;
        var box = new Rectangle((int)MathHelper.Lerp(p.Width + 2, at, k), (int)p.GamePoint(0, HudPlaces.Under(46)).Y, (int)w, (int)h);
        Place = box with { X = (int)at };
        float keep = p.Alpha;
        p.Alpha = keep * 0.92f;
        if (UiStyle.Classic)
        {
            p.Fill(box, UiTheme.Panel);
            p.Fill(box with { Width = (int)bar }, UiTheme.Gold);
        }
        else
            p.Panel(box, UiMetal.Gold);
        p.Alpha = keep;
        var icon = new Rectangle((int)(box.X + bar + pad), (int)(box.Y + pad), (int)iconS, (int)iconS);
        if (s_card.A != null)
            AchievementArt.Icon(p, icon, s_card.A);
        else
            AchievementArt.Triforce(p, icon, UiTheme.Gold);
        float tx = icon.Right + pad, ty = box.Y + (h - line * (1 + kHead)) / 2;
        p.Text(head, tx, ty, UiTheme.Dim, UiTextSize.Small, kHead);
        p.Text(p.Ellipsis(name, box.Right - pad - tx, UiTextSize.Small), tx, ty + line * kHead, UiTheme.Text, UiTextSize.Small);
    }
}
