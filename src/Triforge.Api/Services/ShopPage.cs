using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;
using Triforge.Modding;
using Triforge.Presentation.Ui;

namespace Triforge.Api;

/// <summary>
/// A shop's page: as many goods as wanted, with their pictures, prices and what they are (<see cref="GameShops.OpenPage"/>). Link buys as much as he
/// can pay; when it closes he holds up what he bought, one after the other.
/// <code>
/// var page = new ShopPage("Between the floors", new ShopOffer[]
/// {
///     new(ReceiptId.TenBombs, 30, "Ten bombs") { Description = "Ten bombs." },
///     new("Full hearts", 50, () =&gt; Game.Link.Heal(160)) { Picture = FightIcons.Up, Stock = 1 },
/// });
/// page.Greeting = "Rest while you can.";
/// Game.Shops.OpenPage(page);
/// </code>
/// </summary>
public sealed class ShopPage
{
    /// <summary>A page with that title and those goods.</summary>
    public ShopPage(string title, IEnumerable<ShopOffer> offers)
    {
        ArgumentNullException.ThrowIfNull(offers);
        (Title, Offers) = (title ?? "", offers.ToList());
    }

    /// <summary>The title at the top.</summary>
    public string Title { get; set; }
    /// <summary>What the shopkeeper says, under the title; null: nothing.</summary>
    public string Greeting { get; set; }
    /// <summary>The goods, from the top.</summary>
    public IList<ShopOffer> Offers { get; }
    /// <summary>What is said once something is bought; null: "Thank you!".</summary>
    public Func<ShopOffer, string> Thanks { get; set; }
    /// <summary>Written at goods that are sold out, or that he has.</summary>
    public string SoldOut { get; set; } = "Sold out";
    /// <summary>The color of the title and of what is chosen.</summary>
    public Color Color { get; set; } = UiTheme.Gold;
    /// <summary>What the money is drawn as; null: a green gem.</summary>
    public ModImage Money { get; set; }
    /// <summary>Something was bought and paid.</summary>
    public Action<ShopOffer> Bought { get; set; }
    /// <summary>The page is closed: what was bought, in that order.</summary>
    public Action<IReadOnlyList<ShopOffer>> Closed { get; set; }
}

public sealed partial class GameShops
{
    /// <summary>
    /// Opens a page of goods (<see cref="ShopPage"/>), the game paused behind it. What is bought is paid at once: a game's item or a mod's is held up
    /// once the page is closed, anything else is done right away (<see cref="ShopOffer.Bought"/>). Only while Link walks around: false otherwise.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public bool OpenPage(ShopPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page.Offers.Count == 0) throw new ArgumentException("a shop needs goods", nameof(page));
        if (!WorldRegistry.Instance.IsPlaying || Triforge.ZeldaGame.Ram.link_player_handler_state != 0)   // (nor swimming, nor as a rabbit: he could not hold up what he buys)
            return false;
        ModScreens.Instance.Open(new ShopScreen(page, ModLoader.OwnerOf(Assembly.GetCallingAssembly())));
        return true;
    }
}

/// <summary>Draws a <see cref="ShopPage"/> and sells.</summary>
internal sealed class ShopScreen : ModHdScreen
{
    private readonly ShopPage _page;
    private readonly ShopOffer[] _offers;   // as the page opened
    private readonly int[] _sold;
    private readonly List<ShopOffer> _bought = new();
    private readonly Mod _mod;
    private int _at, _top, _shown = 1;
    private string _says;
    private bool _bad;
    private double _saidAt;
    private Rectangle _list;
    private float _row;

    public ShopScreen(ShopPage page, Mod mod) => (_page, _mod, _offers, _sold, _says) = (page, mod, page.Offers.ToArray(), new int[page.Offers.Count], page.Greeting);

    public override bool ShowsGame => true;
    public override bool KeepsSound => true;

    private bool IsSoldOut(int i)
    {
        var o = _offers[i];
        return o.Stock is { } n && _sold[i] >= n || o.ModItem != null && (ModItemRegistry.Instance.Has(o.ModItem) || ShopRunner.Waits(o.ModItem)) || !Can(o);
    }

    private bool Can(ShopOffer o)
    {
        try { return o.CanBuy?.Invoke() ?? true; }
        catch (Exception ex) { ModLog.Error(_mod, $"api: shop, {o.Name} CanBuy", ex); return false; }
    }

    public override void Update(UiInput input)
    {
        int n = _offers.Length, was = _at;
        if (input.Up) _at = (_at + n - 1) % n;
        if (input.Down) _at = (_at + 1) % n;
        if (input.PageUp) _at = Math.Max(0, _at - _shown);
        if (input.PageDown) _at = Math.Min(n - 1, _at + _shown);
        if (input.Wheel != 0) _at = Math.Clamp(_at - Math.Sign(input.Wheel), 0, n - 1);
        bool on = _row > 0 && _list.Contains(input.Mouse);
        if (on && (input.MouseMoved || input.Click))
            _at = Math.Clamp(_top + (int)((input.Mouse.Y - _list.Y) / _row), 0, n - 1);
        if (_at != was) GameSound.Instance.PlayEffect(SoundEffect.MenuCursor);
        if (input.Confirm || on && input.Click) Buy(_at);
        if (input.Back) Close();
    }

    private void Buy(int i)
    {
        var o = _offers[i];
        var link = PlayerCharacter.Instance;
        if (IsSoldOut(i)) { Say(GameShops.Instance.SoldOutText, true); return; }
        if (link.Rupees < o.Price) { Say(GameShops.Instance.NotEnoughText, true); return; }
        link.Rupees -= o.Price;
        _sold[i]++;
        _bought.Add(o);
        ShopRunner.Bought(o);
        Do(() => o.Bought?.Invoke(), $"{o.Name} Bought");
        Do(() => _page.Bought?.Invoke(o), "Bought");
        string thanks = "Thank you!";
        Do(() => thanks = _page.Thanks?.Invoke(o) ?? thanks, "Thanks");
        Say(thanks, false);
    }

    private void Do(Action what, string where)
    {
        try { what(); }
        catch (Exception ex) { ModLog.Error(_mod, $"api: shop, {where}", ex); }
    }

    private void Say(string text, bool bad)
    {
        (_says, _bad, _saidAt) = (text, bad, Age);
        GameSound.Instance.PlayEffect(bad ? SoundEffect.Error : SoundEffect.RupeePickup);
    }

    public override void OnClose() => Do(() => _page.Closed?.Invoke(_bought), "Closed");

    private static ModImage PictureOf(ShopOffer o) => o.Picture ?? (o.ModItem != null ? o.ModItem.Icon : o.Item is { } item ? ItemRegistry.Instance.ReceiptIcon(item) : null);

    public override void Draw(UiPainter p)
    {
        float S = p.S, line = p.LineHeight(UiTextSize.Normal);
        int w = (int)Math.Min(p.Width - 48 * S, 960 * S), h = (int)Math.Min(p.Height - 48 * S, 620 * S);
        var box = new Rectangle((p.Width - w) / 2, (p.Height - h) / 2, w, h);
        p.Fill(box, UiTheme.Panel * 0.96f);
        p.Frame(box, UiTheme.GoldDark, Math.Max(1, (int)(2 * S)));
        float x = box.X + 28 * S, y = box.Y + 20 * S, right = box.Right - 28 * S;

        p.Text(_page.Title, x, y, _page.Color, UiTextSize.Title);
        Price(p, PlayerCharacter.Instance.Rupees, right, y + (p.LineHeight(UiTextSize.Title) - p.LineHeight(UiTextSize.Large)) / 2, UiTheme.Text, UiTextSize.Large);
        y += p.LineHeight(UiTextSize.Title) + 2 * S;
        if (!string.IsNullOrEmpty(_says))
            p.Text(p.Ellipsis(_says, right - x, UiTextSize.Normal), x, y, _bad ? UiTheme.Bad : _saidAt > 0 ? UiTheme.Ok : UiTheme.Dim);
        y += line + 14 * S;

        float foot = p.Touching ? 0 : 40 * S, side = (right - x) * 0.4f;
        _row = Math.Max(52 * S, line * 1.5f);
        int room = Math.Max(1, (int)((box.Bottom - 16 * S - foot - y) / _row));
        _shown = Math.Min(room, _offers.Length);
        _top = Math.Clamp(_top, Math.Max(0, _at - _shown + 1), Math.Min(_at, _offers.Length - _shown));
        _list = new Rectangle((int)x, (int)y, (int)(right - x - side - 20 * S), (int)(_shown * _row));
        for (int i = 0; i < _shown; i++)
            Row(p, _top + i, new Rectangle(_list.X, (int)(y + i * _row), _list.Width, (int)(_row - 5 * S)), S);
        if (_shown < _offers.Length)
        {
            var track = new Rectangle(_list.Right + (int)(6 * S), _list.Y, Math.Max(2, (int)(4 * S)), _list.Height);
            p.Fill(track, UiTheme.ScrollTrack);
            p.Fill(new Rectangle(track.X, track.Y + track.Height * _top / _offers.Length, track.Width, track.Height * _shown / _offers.Length), UiTheme.Scroll);
        }
        Chosen(p, new Rectangle((int)(right - side), (int)y, (int)side, (int)(box.Bottom - 16 * S - foot - y)), S);
        p.Hints(x, box.Bottom - 34 * S, (EngineTexts.KeysUpDown, EngineTexts.HintChoose), (EngineTexts.KeysConfirm, EngineTexts.HintSelect), (EngineTexts.KeysBack, EngineTexts.HintBack));
    }

    private void Row(UiPainter p, int i, Rectangle r, float S)
    {
        var o = _offers[i];
        bool sold = IsSoldOut(i), poor = PlayerCharacter.Instance.Rupees < o.Price;
        p.Fill(r, i == _at ? UiTheme.RowSel : UiTheme.Row);
        if (i == _at)
            p.Fill(new Rectangle(r.X, r.Y, Math.Max(2, (int)(4 * S)), r.Height), _page.Color);
        float ty = r.Y + (r.Height - p.LineHeight(UiTextSize.Normal)) / 2, end = r.Right - 14 * S;
        if (sold)
        {
            p.TextRight(_page.SoldOut, end, ty, UiTheme.Faint);
            end -= p.Measure(_page.SoldOut, UiTextSize.Normal).X;
        }
        else
            end = Price(p, o.Price, end, ty, poor ? UiTheme.Bad : UiTheme.Text, UiTextSize.Normal);
        int side = (int)(r.Height - 8 * S);
        Picture(p, PictureOf(o), new Rectangle(r.X + (int)(12 * S), r.Y + (int)(4 * S), side, side), sold);
        float tx = r.X + 24 * S + side;
        p.Text(p.Ellipsis(o.Name, end - tx - 12 * S, UiTextSize.Normal), tx, ty, sold ? UiTheme.Faint : UiTheme.Text);
    }

    private void Chosen(UiPainter p, Rectangle r, float S)
    {
        var o = _offers[_at];
        p.Fill(r, UiTheme.Value);
        float x = r.X + 18 * S, w = r.Width - 36 * S, y = r.Y + 16 * S;
        int big = (int)Math.Min(w, r.Height * 0.36f);
        if (PictureOf(o) is { } image)
        {
            Picture(p, image, new Rectangle(r.Center.X - big / 2, (int)y, big, big), IsSoldOut(_at));
            y += big + 14 * S;
        }
        y += p.Paragraph(o.Name, x, y, w, _page.Color, UiTextSize.Large, 2) + 6 * S;
        if (o.Description is { Length: > 0 } what)
            p.Paragraph(what, x, y, w, UiTheme.HelpText, UiTextSize.Normal, Math.Max(1, (int)((r.Bottom - 40 * S - y) / p.LineHeight(UiTextSize.Normal))));
        if (o.Stock is > 1 and { } n && !IsSoldOut(_at))
            p.Text($"{n - _sold[_at]} left", x, r.Bottom - 34 * S, UiTheme.Dim, UiTextSize.Small);
    }

    // As big as whole pixels let it be, in the middle.
    private static void Picture(UiPainter p, ModImage image, Rectangle r, bool dim)
    {
        if (image == null)
            return;
        float fit = Math.Min((float)r.Width / image.FrameWidth, (float)r.Height / image.FrameHeight), k = fit >= 1 ? (int)fit : fit;
        int w = (int)(image.FrameWidth * k), h = (int)(image.FrameHeight * k);
        float was = p.Alpha;
        if (dim) p.Alpha *= 0.35f;
        p.Image(image, 0, new Rectangle(r.Center.X - w / 2, r.Center.Y - h / 2, w, h));
        p.Alpha = was;
    }

    // The gem and the number, its right end there; returns its left.
    private float Price(UiPainter p, int price, float right, float y, Color color, UiTextSize size)
    {
        string text = price.ToString();
        float h = p.LineHeight(size) * 0.8f;
        p.TextRight(text, right, y, color, size);
        right -= p.Measure(text, size).X + 4 * p.S + h;
        p.Image(_page.Money ?? FightIcons.Gem, 0, new Rectangle((int)right, (int)(y + h * 0.1f), (int)h, (int)h));
        return right;
    }
}
