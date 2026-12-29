using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Triforge.Modding;
using Triforge.Presentation.Ui;

namespace Triforge.Api;

/// <summary>
/// The wave of a fight and who is left, at the top of the screen while waves run (<see cref="WaveSet"/>); made with <see cref="ModContext.AddWaveCounter"/>.
/// The player can move it (the options' Move the HUD).
/// <code>
/// var counter = ctx.AddWaveCounter();
/// counter.Title = run =&gt; $"Floor {run.Number}";
/// counter.Announces = true;
/// </code>
/// </summary>
public sealed class WaveCounter
{
    private readonly ModHudPart _part;

    internal WaveCounter(Mod mod, string id, string name)
    {
        (Mod, Id) = (mod, id);
        FightDrawing.Add(this);
        _part = HudDrawings.Instance.Add($"{mod.Id}.{id}", name ?? $"{mod.Name}: wave counter", p => FightDrawing.Counter(p, this));
    }

    /// <summary>The mod it is of.</summary>
    public Mod Mod { get; }
    /// <summary>Its name among the mod's.</summary>
    public string Id { get; }
    /// <summary>It shows, while waves run.</summary>
    public bool Shown { get => _shown; set => _part.Shown = _shown = value; }
    private bool _shown = true;
    /// <summary>Only for these waves; null: for any that run.</summary>
    public WaveSet Waves { get; set; }
    /// <summary>The first line; null: "Wave 2 of 5".</summary>
    public Func<WaveRun, string> Title { get; set; }
    /// <summary>The line under it; null: how many are left, or how long until the next wave. An empty text: no line.</summary>
    public Func<WaveRun, string> Line { get; set; }
    /// <summary>A new wave is also announced in big letters over the game.</summary>
    public bool Announces { get; set; }
    /// <summary>What is announced; null: the wave's name, or its number.</summary>
    public Func<WaveRun, string> Announcement { get; set; }
    /// <summary>The color of the first line and of what is announced.</summary>
    public Color Color { get; set; } = UiTheme.Gold;
    /// <summary>How big: 1 as made.</summary>
    public double Size { get; set; } = 1;

    internal string TitleOf(WaveRun run) => Title != null ? Title(run) : run.Total is { } t ? $"Wave {run.Number} of {t}" : $"Wave {run.Number}";

    internal string LineOf(WaveRun run) => Line != null ? Line(run)
        : run.State == WaveState.Resting ? $"Next in {Math.Max(1, ((run.Wave?.Rest ?? run.Waves.Rest) - run.Time + 59) / 60)}"
        : run.Left == 1 ? "1 enemy left" : $"{run.Left} enemies left";

    internal string AnnouncementOf(WaveRun run) => Announcement != null ? Announcement(run) : run.Wave?.Name is { Length: > 0 } n ? n : $"Wave {run.Number}";

    /// <summary>Takes it away for good.</summary>
    public void Remove()
    {
        FightDrawing.Remove(this);
        _part.Remove();
    }
}
