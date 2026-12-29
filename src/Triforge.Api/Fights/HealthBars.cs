using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Triforge.Modding;
using Triforge.Presentation.Ui;

namespace Triforge.Api;

/// <summary>Which sprites are shown (<see cref="HealthBars.Show"/>, <see cref="DamageNumbers.Show"/>).</summary>
public enum BarsFor
{
    /// <summary>None: nothing is shown.</summary>
    None,
    /// <summary>Every enemy and boss.</summary>
    All,
    /// <summary>Only the bosses.</summary>
    Bosses,
    /// <summary>Only the enemy or boss Link attacked last, for a while.</summary>
    Attacked,
    /// <summary>Any sprite the mod's own rule says (<see cref="HealthBars.Which"/>), friends too.</summary>
    Custom,
}

/// <summary>Where health bars are (<see cref="HealthBars.Place"/>).</summary>
public enum BarsPlace
{
    /// <summary>Over each enemy, going with it.</summary>
    OverEnemy,
    /// <summary>In a list at the left of the screen; as at the other sides, the player can move it (the options' Move the HUD).</summary>
    Left,
    /// <summary>In a list at the right.</summary>
    Right,
    /// <summary>At the top, in the middle.</summary>
    Top,
    /// <summary>At the bottom, in the middle.</summary>
    Bottom,
}

/// <summary>What a bar shows, for a mod that draws it itself (<see cref="HealthBars.Draw"/>).</summary>
/// <param name="Sprite">Whose it is; with <see cref="HealthBars.Together"/>, the first of them.</param>
/// <param name="Box">Where the bar goes, window pixels.</param>
/// <param name="Share">The health left, 0 to 1.</param>
/// <param name="Before">The same a moment ago: more than <paramref name="Share"/> while what was just lost still shows.</param>
/// <param name="Unit">A game pixel in window pixels, at the bars' size.</param>
public readonly record struct BarView(Sprite Sprite, Rectangle Box, double Share, double Before, float Unit);

/// <summary>
/// Health bars, made with <see cref="ModContext.AddHealthBars"/>: for which enemies, where, and what is shown with them. Nothing shows until
/// <see cref="Show"/> says so. A mod can have several, such as small ones over the enemies and a big one for bosses.
/// They only draw: the game goes on the same with them or without.
/// <code>
/// var small = ctx.AddHealthBars("enemies");
/// small.Show = BarsFor.Attacked;
/// small.Parts.Add(BarPart.Elements());
///
/// var boss = ctx.AddHealthBars("boss");
/// boss.Show = BarsFor.Bosses;
/// boss.Place = BarsPlace.Bottom;
/// boss.Together = true;
/// boss.Parts.Add(BarPart.Name());
/// </code>
/// </summary>
public sealed class HealthBars
{
    private readonly ModContext _context;
    private readonly ModHudPart _list;
    private string _rule = "The mod's own";

    internal HealthBars(ModContext context, string id, string name)
    {
        (_context, Id, Name) = (context, id, name ?? $"{context.Mod.Name}: health bars");
        FightDrawing.Add(this);
        _list = HudDrawings.Instance.Add(FullId, Name, p => FightDrawing.List(p, this));
    }

    /// <summary>The mod they are of.</summary>
    public Mod Mod => _context.Mod;
    /// <summary>Their name among the mod's.</summary>
    public string Id { get; }
    /// <summary>Their name among all: "MyMod.enemies".</summary>
    public string FullId => $"{Mod.Id}.{Id}";
    /// <summary>Their name as the player reads it where the HUD is moved.</summary>
    public string Name { get; }

    /// <summary>For whom: nobody until it is set. The player's own choice where there is one (<see cref="AddOptions"/>).</summary>
    public BarsFor Show { get; set; }
    /// <summary>The mod's own rule, for <see cref="BarsFor.Custom"/>. With the others it leaves out those it says no to. Null: none. It only reads.</summary>
    public Func<Sprite, bool> Which { get; set; }
    /// <summary>With <see cref="BarsFor.Attacked"/>: how long after the last blow, frames.</summary>
    public int AttackedFor { get; set; } = 240;
    /// <summary>None for those who have not lost anything yet.</summary>
    public bool OnlyHurt { get; set; }

    /// <summary>Where they are. All places but over the enemy are a part of the HUD that the player can move.</summary>
    public BarsPlace Place { get; set; }
    /// <summary>In a list: the most at once.</summary>
    public int Most { get; set; } = 6;
    /// <summary>In a list: one bar for all sprites of a kind, with their health together (a boss of several bodies).</summary>
    public bool Together { get; set; }

    /// <summary>What is shown with the health, in this order; empty: only the bar.</summary>
    public IList<BarPart> Parts { get; } = new List<BarPart>();
    /// <summary>The part of that name (<see cref="BarPart.Id"/>); null: there is none.</summary>
    public BarPart Part(string id) => Parts.FirstOrDefault(p => p.Id == id);

    /// <summary>How long a bar is, in the game's pixels; null: 24 over an enemy, 64 at the sides, 128 at the top and the bottom.</summary>
    public int? Width { get; set; }
    /// <summary>How high, in the game's pixels, its edge apart; null: 2 over an enemy, 4 elsewhere.</summary>
    public int? Height { get; set; }
    /// <summary>How big all of it is, the pictures and the texts too: 1 as made.</summary>
    public double Size { get; set; } = 1;
    /// <summary>Over an enemy: how much higher than right over it, the game's pixels.</summary>
    public int Lift { get; set; }

    /// <summary>The color of the health left, by whose it is and how much (0 to 1); null: green, then yellow, then red.</summary>
    public Func<Sprite, double, Color> Color { get; set; }
    /// <summary>The color of what is gone.</summary>
    public Color Empty { get; set; } = new(0x38, 0x18, 0x20);
    /// <summary>The color of what was just lost, before it goes.</summary>
    public Color Lost { get; set; } = new(0xf8, 0xf0, 0xd0);
    /// <summary>The color of the edge.</summary>
    public Color Edge { get; set; } = new(0x10, 0x08, 0x10);
    /// <summary>Draws the bar itself the mod's way; its parts are still drawn round it. Null: the ready one.</summary>
    public Action<UiPainter, BarView> Draw { get; set; }

    /// <summary>
    /// Gives the choice to the player: two lines in the options' Video page, under the mod's name, for whom the bars show and where they are. What the
    /// mod set by then is what they start with; the player's choice is kept in the mod's settings.
    /// </summary>
    /// <param name="label">What the bars are called there.</param>
    /// <param name="rule">The name of the mod's own rule (<see cref="Which"/>) as a choice; null: it is not one.</param>
    public void AddOptions(string label = "Health bars", string rule = null)
    {
        _rule = rule ?? _rule;
        var show = new List<BarsFor> { BarsFor.All, BarsFor.Bosses, BarsFor.Attacked, BarsFor.None };
        if (rule != null || Show == BarsFor.Custom)
            show.Insert(3, BarsFor.Custom);
        var places = Enum.GetValues<BarsPlace>();
        string showKey = $"bars.{Id}.show", placeKey = $"bars.{Id}.place";
        if (Enum.TryParse(_context.Settings.Get<string>(showKey), out BarsFor s) && show.Contains(s)) Show = s;
        if (Enum.TryParse(_context.Settings.Get<string>(placeKey), out BarsPlace at) && Enum.IsDefined(at)) Place = at;
        _context.AddOption(OptionsPage.Video, label, "Which enemies have a health bar.", show.Select(b => b switch
        {
            BarsFor.All => "All enemies", BarsFor.Bosses => "Only bosses", BarsFor.Attacked => "The one you attack", BarsFor.Custom => _rule, _ => "None",
        }).ToArray(), () => Math.Max(0, show.IndexOf(Show)), v => _context.Settings.Set(showKey, (Show = show[v]).ToString()));
        _context.AddOption(OptionsPage.Video, $"{label}: place", "Where the health bars are. All but those over the enemy can be moved with Move the HUD.",
            new[] { "Over the enemy", "Left", "Right", "Top", "Bottom" }, () => Array.IndexOf(places, Place), v => _context.Settings.Set(placeKey, (Place = places[v]).ToString()));
    }

    /// <summary>Takes them away for good.</summary>
    public void Remove()
    {
        FightDrawing.Remove(this);
        _list.Remove();
    }

    internal bool Has(Sprite s)
    {
        if (Show == BarsFor.None || !FightDrawing.IsThere(s) || OnlyHurt && s.Health >= s.MaxHealth)
            return false;
        return FightDrawing.Shows(Show, Which, s, AttackedFor);
    }

    internal Color ColorOf(Sprite s, double share) => Color?.Invoke(s, share) ?? (share > 0.5 ? new Color(0x50, 0xc8, 0x38) : share > 0.25 ? new Color(0xf0, 0xb8, 0x28) : new Color(0xe0, 0x38, 0x30));

    /// <summary>Their full id.</summary>
    public override string ToString() => FullId;
}
