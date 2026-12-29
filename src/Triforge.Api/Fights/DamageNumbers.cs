using System;
using Microsoft.Xna.Framework;
using Triforge.Modding;

namespace Triforge.Api;

/// <summary>
/// Numbers that jump up where someone is hurt, made with <see cref="ModContext.AddDamageNumbers"/>. Nothing shows until <see cref="Show"/>,
/// <see cref="OnLink"/> or <see cref="Healing"/> says so. They only draw.
/// <code>
/// var numbers = ctx.AddDamageNumbers();
/// numbers.Show = BarsFor.All;
/// numbers.Color = (s, amount) =&gt; amount &gt;= 8 ? Microsoft.Xna.Framework.Color.Orange : Microsoft.Xna.Framework.Color.White;
/// </code>
/// </summary>
public sealed class DamageNumbers
{
    internal DamageNumbers(Mod mod)
    {
        Mod = mod;
        FightDrawing.Add(this);
    }

    /// <summary>The mod they are of.</summary>
    public Mod Mod { get; }
    /// <summary>On whom; <see cref="BarsFor.Attacked"/>: only for Link's own blows.</summary>
    public BarsFor Show { get; set; }
    /// <summary>The mod's own rule, for <see cref="BarsFor.Custom"/>; with the others it leaves out those it says no to. It only reads.</summary>
    public Func<Sprite, bool> Which { get; set; }
    /// <summary>What Link loses too, in hearts.</summary>
    public bool OnLink { get; set; }
    /// <summary>What Link gets back too, in hearts.</summary>
    public bool Healing { get; set; }
    /// <summary>What is written for a sprite and what it lost; null: the number. An empty text: nothing.</summary>
    public Func<Sprite, int, string> Text { get; set; }
    /// <summary>The color for a sprite and what it lost; null: white.</summary>
    public Func<Sprite, int, Color> Color { get; set; }
    /// <summary>The color of what Link loses.</summary>
    public Color LinkColor { get; set; } = new(0xff, 0x58, 0x48);
    /// <summary>The color of what Link gets back.</summary>
    public Color HealingColor { get; set; } = new(0x70, 0xe8, 0x70);
    /// <summary>How long one is seen, frames.</summary>
    public int Time { get; set; } = 45;
    /// <summary>How big: 1 as made.</summary>
    public double Size { get; set; } = 1;

    /// <summary>Takes them away for good.</summary>
    public void Remove() => FightDrawing.Remove(this);
}
