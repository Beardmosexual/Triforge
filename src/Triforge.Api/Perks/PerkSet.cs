using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Triforge.Modding;
using Triforge.Presentation.Ui;

namespace Triforge.Api;

/// <summary>
/// The perks of one run (<see cref="ModContext.AddPerkSet"/>): which there are, which Link has, and how he comes by them. A climb, an arena, a whole
/// adventure: <see cref="Start"/> begins it, <see cref="End"/> takes all of them away. While it does not run, nothing of it touches the game.
/// <code>
/// var gifts = ctx.AddPerkSet("gifts");
/// gifts.Perks.Add(ctx.AddPerk("mood", "Bad mood"));
/// gifts.Perks.Add(ctx.AddPerk("bang", "Loud exit"));
/// gifts.Start();
/// gifts.Offer();                               // three cards, everything stands still until he takes one
/// </code>
/// What he has goes into saved states, recordings of bug reports, and the game file (<see cref="KeepInFile"/>).
/// </summary>
public sealed class PerkSet
{
    internal sealed class Offered { public List<Perk> Cards; public int Count; public ulong? Seed; public string Tag; }
    internal sealed class Choice { public List<Perk> Cards; public string Tag; public int At, Age, Taken = -1; }

    internal readonly List<HeldPerk> Mine = new();
    internal readonly List<Offered> Waiting = new();
    internal Choice Now;
    private readonly ModContext _context;
    private ModHudPart _hud;

    internal PerkSet(ModContext context, string id, string name) => (_context, Id, Name) = (context, id, name ?? id);

    /// <summary>The mod that added it.</summary>
    public Mod Mod => _context.Mod;
    /// <summary>Its name among the mod's.</summary>
    public string Id { get; }
    /// <summary>Its name among all: "MyMod.gifts".</summary>
    public string FullId => $"{Mod.Id}.{Id}";
    /// <summary>Its name to show: the item menu's page.</summary>
    public string Name { get; set; }

    /// <summary>The perks that may come. Any mod may add its own, or take some out: those he has stay his.</summary>
    public IList<Perk> Perks { get; } = new List<Perk>();
    /// <summary>What he has, in the order he got it.</summary>
    public IReadOnlyList<HeldPerk> Owned => Mine;
    /// <summary>It runs: what he has counts.</summary>
    public bool IsRunning { get; internal set; }
    /// <summary>It goes into the game file, and is there again when it is played on; false: only into saved states and recordings, for a mod that saves its runs itself.</summary>
    public bool KeepInFile { get; set; } = true;

    /// <summary>Begins a run with none of them. One going on ends first.</summary>
    public void Start()
    {
        End();
        PerkRunner.Start(this);
    }

    /// <summary>Ends the run: he has none of them any more, and nothing is offered.</summary>
    public void End()
    {
        PerkRunner.End(this);
    }

    /// <summary>He has it, as the set knows it; null: he has not.</summary>
    public HeldPerk Held(Perk perk) => Mine.Find(h => h.Perk == perk);
    /// <summary>How often he has it; 0: he has not.</summary>
    public int Count(Perk perk) => Held(perk)?.Count ?? 0;
    /// <summary>He has it.</summary>
    public bool Has(Perk perk) => Held(perk) != null;

    /// <summary>Gives it to him, once or more often, past its <see cref="Perk.Most"/> too. It starts the run if none is on.</summary>
    /// <returns>The perk he has now.</returns>
    public HeldPerk Give(Perk perk, int times = 1)
    {
        ArgumentNullException.ThrowIfNull(perk);
        if (times < 1)
            throw new ArgumentOutOfRangeException(nameof(times), "1 or more");
        if (!IsRunning)
            Start();
        return PerkRunner.Give(this, perk, times, null);
    }

    /// <summary>Takes it from him, once or more often; null: all of it.</summary>
    /// <returns>False: he had none.</returns>
    public bool Take(Perk perk, int? times = null) => Held(perk) is { } held && PerkRunner.Take(held, times ?? held.Count);

    // ---- which may come

    /// <summary>It may come now: he can take it once more, has what it needs and nothing it excludes, and its own rule agrees.</summary>
    public bool CanCome(Perk perk) => Count(perk) < perk.Most && perk.Needs.All(Has) && !perk.Excludes.Any(Has) && !Mine.Any(h => h.Perk.Excludes.Contains(perk)) &&
        (perk.CanCome?.Invoke(this) ?? true);

    /// <summary>Those of its perks that may come now, the new ones and those that would get stronger.</summary>
    public IReadOnlyList<Perk> Available => Perks.Where(CanCome).ToArray();

    /// <summary>How many cards come.</summary>
    public int Cards { get; set; } = 3;
    /// <summary>So many of the cards, the last ones, make something he has stronger, as long as there is such; null: as chance has it.</summary>
    public int? Stronger { get; set; }
    /// <summary>The mod's own way to pick the cards: how many, and the dice to use. Null: by chance and <see cref="Perk.Weight"/>, never two the same.</summary>
    public Func<PerkSet, int, GameRandom, IEnumerable<Perk>> Pick { get; set; }

    // ---- choosing

    /// <summary>
    /// Offers cards picked by chance. They come as soon as Link stands quietly; then everything stands still until he takes one (left, right, A). Called again
    /// before that, the choices come one after the other.
    /// </summary>
    /// <param name="tag">What it is for, told again as he chooses (<see cref="Chosen"/>): "boss", "shop"...</param>
    /// <param name="seed">The same number brings the same cards, if he has the same perks; null: the game's own chance (<see cref="Game.Random"/>).</param>
    public void Offer(string tag = null, int? seed = null) => Offer(new Offered { Count = Math.Max(1, Cards), Seed = (ulong?)seed, Tag = tag });

    /// <summary>Offers just these cards.</summary>
    /// <param name="cards">The cards from the left.</param>
    /// <param name="tag">What it is for, told again as he chooses.</param>
    public void Offer(IEnumerable<Perk> cards, string tag = null)
    {
        ArgumentNullException.ThrowIfNull(cards);
        var list = cards.ToList();
        if (list.Count == 0 || list.Contains(null))
            throw new ArgumentException("at least one card, and none null", nameof(cards));
        Offer(new Offered { Cards = list, Tag = tag });
    }

    private void Offer(Offered o)
    {
        if (!IsRunning)
            Start();
        Waiting.Add(o);
    }

    /// <summary>The cards are up now.</summary>
    public bool IsChoosing => Now != null;
    /// <summary>How many choices still wait for their turn.</summary>
    public int Offers => Waiting.Count;
    /// <summary>Calls off the choice that is up and those that wait.</summary>
    public void CallOff()
    {
        Waiting.Clear();
        PerkRunner.EndChoice(this);
    }

    /// <summary>He took a card: the perk he has now, and what the choice was for.</summary>
    public Action<HeldPerk, string> Chosen { get; set; }
    /// <summary>He took none (<see cref="CanSkip"/>).</summary>
    public Action<string> Skipped { get; set; }
    /// <summary>A choice was to come, but there is no card left for it: give him something else.</summary>
    public Action<string> NothingLeft { get; set; }
    /// <summary>B takes none of them.</summary>
    public bool CanSkip { get; set; }

    // ---- what is seen

    /// <summary>What the cards look like.</summary>
    public PerkLook Look { get; } = new();

    /// <summary>His perks' pictures stand on the HUD, where the player can move them; false until set.</summary>
    public bool ShowsOnHud
    {
        get => _hud?.Shown ?? false;
        set
        {
            if (value)
                _hud ??= HudDrawings.Instance.Add(FullId, $"{Mod.Name}: {Name}", p => PerkDrawing.Row(p, this));
            if (_hud != null)
                _hud.Shown = value;
        }
    }

    /// <summary>Which of his perks stand on the HUD; null: all.</summary>
    public Func<HeldPerk, bool> OnHud { get; set; }

    private PerkPage _page;

    /// <summary>A page of the item menu lists what he has, while it runs and he has something; false until set.</summary>
    public bool ShowsInMenu
    {
        get => _page is { Shown: true };
        set
        {
            if (value && _page == null)
                Inventory.Instance.AddPage(_page = new PerkPage(this));
            if (_page != null)
                _page.Shown = value;
        }
    }

    /// <summary>Its full id.</summary>
    public override string ToString() => FullId;
}

/// <summary>What a choice of cards looks like (<see cref="PerkSet.Look"/>). Sizes are the game's pixels.</summary>
public sealed class PerkLook
{
    /// <summary>The words under the cards; null: none.</summary>
    public string Title { get; set; } = Language.Say("Choose one");
    /// <summary>How wide a card is.</summary>
    public int Width { get; set; } = 92;
    /// <summary>How high.</summary>
    public int Height { get; set; } = 124;
    /// <summary>How far apart they are.</summary>
    public int Gap { get; set; } = 10;
    /// <summary>The color of the chosen one's edge and of the names.</summary>
    public Color Color { get; set; } = UiTheme.Gold;
    /// <summary>The cards' own color.</summary>
    public Color Card { get; set; } = new(0x1c, 0x24, 0x48);
    /// <summary>What lies over the game meanwhile.</summary>
    public Color Behind { get; set; } = Color.Black * 0.5f;
    /// <summary>The sound of a step to another card; null: none.</summary>
    public SoundEffect? StepSound { get; set; } = SoundEffect.MenuCursor;
    /// <summary>The sound as he takes one; null: none.</summary>
    public SoundEffect? TakeSound { get; set; } = SoundEffect.Fairy;
    /// <summary>Draws a whole card the mod's way; null: the ready one (its picture alone: <see cref="Perk.DrawStage"/>).</summary>
    public Action<UiPainter, PerkCard> DrawCard { get; set; }
    /// <summary>Draws what is behind the cards, in place of <see cref="Behind"/> and <see cref="Title"/>; given how many frames they are up.</summary>
    public Action<UiPainter, int> DrawBehind { get; set; }
}

/// <summary>A card of a choice, to draw it (<see cref="PerkLook.DrawCard"/>, <see cref="Perk.DrawStage"/>).</summary>
/// <param name="Perk">The perk on it.</param>
/// <param name="Count">The how-manieth it would be: 1 a new one.</param>
/// <param name="Area">Where the card is, window pixels.</param>
/// <param name="Stage">Where its picture goes.</param>
/// <param name="Unit">Window pixels to one of the game's.</param>
/// <param name="IsAt">The one he would take now.</param>
/// <param name="Age">Frames since the cards came up.</param>
/// <param name="Taken">Frames since it was taken; -1: not yet.</param>
public readonly record struct PerkCard(Perk Perk, int Count, Rectangle Area, Rectangle Stage, float Unit, bool IsAt, int Age, int Taken);
