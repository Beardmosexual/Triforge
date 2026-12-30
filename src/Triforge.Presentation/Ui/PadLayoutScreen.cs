using System;
using Microsoft.Xna.Framework;
using Triforge.Engine.Settings;
using Triforge.Presentation.Input;

namespace Triforge.Presentation.Ui;

/// <summary>
/// Where the controller's A, B, X and Y are: the player presses the button on the right, then the one at the bottom, and
/// <see cref="ControlSettings.SwapButtons"/> is set for it. By their places and never by their letters: an A at the bottom (an
/// Xbox's) and an A on the right (a Nintendo's) say the same "A" to the game. Asked once, at the first press of a controller whose
/// name does not tell it, and again from the options (Controls).
/// </summary>
internal sealed class PadLayoutScreen : UiScreen
{
    private enum Step { Right, Bottom, Done }

    // What came with the opening answers nothing; how long the answer is shown.
    private const double ReadFor = 0.5, ShownFor = 2.2;

    private Step _step;
    private bool _swap, _again;
    private double _doneAt;
    private Rectangle _later;

    private PadLayoutScreen() => InputBindings.ResetDetection();

    public static void Show() => UiScreens.Open(new PadLayoutScreen());

    /// <summary>The host, at each update while no screen is open: the question, at the first press of a controller that needs it.</summary>
    public static void AskOnce()
    {
        var c = SettingsStore.General.Controls;
        if (c.LayoutAsked || c.SwapButtons || UiScreens.IsOpen || UiScreens.Host.OtherScreenOpen || !InputBindings.ControllersActive
            || !InputBindings.FaceButtonsAsTheyCame)
            return;
        if (InputDevice.Pressed() is { } name && !InputDevice.PlacesKnown(name))
            Show();
    }

    internal override bool TouchSized => true;

    public override void Update(UiInput input)
    {
        var got = InputBindings.DetectPress();
        if (_step == Step.Done)
        {
            if (Age - _doneAt > ShownFor)
                Close();
            return;
        }
        if (Age < ReadFor)
            return;
        // (a controller the system does not know has no A, B, X, Y of its own: its buttons are chosen one by one, under Change buttons)
        if (input.Click && _later.Contains(input.Mouse) || !got.IsNone && got.Kind != BindingKind.Pad || got == InputBinding.Pad(PadInput.Start))
        {
            Told();   // (as it was)
            Close();
            return;
        }
        if (got.Kind != BindingKind.Pad)
            return;
        // the controller's own button, whether the two pairs change places now or not
        var pressed = InputBindings.OnPad((PadInput)got.Code);
        if (pressed is not (PadInput.A or PadInput.B or PadInput.X or PadInput.Y))
            return;
        if (_step == Step.Right && pressed is PadInput.A or PadInput.B)
        {
            _swap = pressed == PadInput.A;
            (_step, _again) = (Step.Bottom, false);
        }
        else if (_step == Step.Bottom && pressed == (_swap ? PadInput.B : PadInput.A))
        {
            InputBindings.SetLayout(_swap);
            Told();
            (_step, _doneAt) = (Step.Done, Age);
        }
        else
            (_step, _again) = (Step.Right, true);   // another one: from the beginning
    }

    private static void Told()
    {
        SettingsStore.General.Controls.LayoutAsked = true;
        SettingsStore.Save();
        InputBindings.Told();
    }

    // The four buttons, by their places round the middle.
    private static readonly (SnesButton Button, Vector2 At, Color Color)[] s_buttons =
    {
        (SnesButton.X, new(0, -1), new Color(60, 100, 214)), (SnesButton.A, new(1, 0), new Color(214, 52, 60)),
        (SnesButton.B, new(0, 1), new Color(222, 178, 36)), (SnesButton.Y, new(-1, 0), new Color(44, 150, 80)),
    };

    public override void Draw(UiPainter p)
    {
        float S = p.S, pad = 30 * S, w = Math.Min(p.Width - 40 * S, 600 * S), inner = w - 2 * pad;
        string ask = _step switch
        {
            Step.Done => EngineTexts.PadLayoutDone, Step.Bottom => EngineTexts.PadLayoutBottom,
            _ => _again ? EngineTexts.PadLayoutRightAgain : EngineTexts.PadLayoutRight,
        };
        float small = p.LineHeight(UiTextSize.Small), normal = p.LineHeight(UiTextSize.Normal), title = p.LineHeight(UiTextSize.Large), button = Math.Max(44 * S, normal + 18 * S);
        // the texts' heights with room for the longest, so that nothing moves from one step to the next
        float askH = normal, whyH = p.Wrap(EngineTexts.PadLayoutWhy, inner, UiTextSize.Small).Count * small, whereH = p.Wrap(EngineTexts.PadLayoutWhere, inner, UiTextSize.Small).Count * small;
        foreach (string t in new string[] { EngineTexts.PadLayoutDone, EngineTexts.PadLayoutBottom, EngineTexts.PadLayoutRightAgain, EngineTexts.PadLayoutRight })
            askH = Math.Max(askH, p.Wrap(t, inner, UiTextSize.Normal).Count * normal);
        float rest = pad + title + 10 * S + whyH + 18 * S + askH + 16 * S + 18 * S + button + 12 * S + whereH + pad;
        // the picture: as big as the window lets it be
        float r = Math.Clamp((p.Height - 20 * S - rest) / 5.2f, 14 * S, 34 * S), apart = 1.55f * r, picture = 2 * (apart + r);
        float h = rest + picture;
        var box = new Rectangle((int)((p.Width - w) / 2), (int)((p.Height - h) / 2), (int)w, (int)h);
        p.Fill(new Rectangle(0, 0, p.Width, p.Height), Color.Black * 0.55f);
        p.Panel(box);
        float x = box.X + pad, y = box.Y + pad;
        p.Text(p.Ellipsis(EngineTexts.PadLayoutTitle, inner, UiTextSize.Large), x, y, UiTheme.Section, UiTextSize.Large);
        y += title + 10 * S;
        p.Paragraph(EngineTexts.PadLayoutWhy, x, y, inner, UiTheme.Dim, UiTextSize.Small);
        y += whyH + 18 * S;
        var lines = p.Wrap(ask, inner, UiTextSize.Normal);
        for (int i = 0; i < lines.Count; i++)
            p.TextCentered(lines[i], box.Center.X, y + (askH - lines.Count * normal) / 2 + i * normal, _step == Step.Done ? UiTheme.Ok : _again ? UiTheme.Bad : UiTheme.Text);
        y += askH + 16 * S;

        var middle = new Vector2(box.Center.X, y + picture / 2);
        foreach (var (b, at, color) in s_buttons)
        {
            var c = middle + at * apart;
            bool asked = _step == Step.Right && b == SnesButton.A || _step == Step.Bottom && b == SnesButton.B;
            if (asked)
                p.Circle(c, r + (4 + 3 * MathF.Sin((float)Age * 5)) * S, UiTheme.Gold * 0.45f);
            p.Circle(c, r, UiTheme.KeyCapLine);
            p.Circle(c, r - 2 * S, _step == Step.Done ? color : asked ? UiTheme.Gold : UiTheme.KeyCap);
            if (_step == Step.Done)   // (no letter before: the player's own may be elsewhere)
                p.TextCentered(b.ToString(), c.X, c.Y - normal / 2, Color.White);
        }
        y += picture + 18 * S;

        _later = _step == Step.Done ? Rectangle.Empty : new Rectangle((int)(box.Center.X - 110 * S), (int)y, (int)(220 * S), (int)button);
        if (_step == Step.Done)
            return;
        p.Fill(_later, UiTheme.Row);
        string later = p.Touching ? EngineTexts.PadLayoutLater : $"{EngineTexts.PadLayoutLater} (Start)";
        p.TextCentered(p.Ellipsis(later, _later.Width - 16 * S, UiTextSize.Normal), _later.Center.X, _later.Y + (button - normal) / 2, UiTheme.Text);
        y += button + 12 * S;
        p.Paragraph(EngineTexts.PadLayoutWhere, x, y, inner, UiTheme.Dim, UiTextSize.Small);
    }
}
