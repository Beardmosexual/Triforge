using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace Triforge.Presentation.Ui;

/// <summary>
/// The bars of a list of settings under the mouse or a finger: pressed, the cursor comes there, and follows while it is held,
/// wherever the pointer goes. A finger that goes up or down scrolls the list instead.
/// </summary>
internal sealed class BarDrag
{
    private readonly List<(int Line, Rectangle Track, Rectangle Grab, int Last)> _bars = new();
    private int _held = -1;
    private bool _scrolls;

    /// <summary>A bar's cursor is held.</summary>
    public bool Holds => _held >= 0;

    /// <summary>Before the lines are drawn again.</summary>
    public void Clear() => _bars.Clear();

    /// <summary>A line's bar, as just drawn: from its first notch to its last (<paramref name="last"/>, the first being 0), and where it can be pressed.</summary>
    public void Add(int line, Rectangle track, Rectangle grab, int last) => _bars.Add((line, track, grab, last));

    private int Under(Point at) => _bars.FindIndex(b => b.Grab.Contains(at)) is >= 0 and var i ? _bars[i].Line : -1;

    /// <summary>One update: the line whose bar is pressed or held and the notch the pointer is on, null: none.</summary>
    public (int Line, int Notch)? Update(UiInput input)
    {
        if (input.PressedAt is not { } at)
        {
            (_held, _scrolls) = (-1, false);
            return input.Click && input.Touch ? Notch(Under(input.Mouse), input.Mouse.X) : null;   // (a finger's tap)
        }
        if (_held < 0 && input.Finger is not { } && input.Click)
            _held = Under(input.Mouse);
        if (_held < 0 && !_scrolls && input.Finger is { Moved: true } f)
        {
            var way = f.At - f.Start;
            _held = Math.Abs(way.X) > Math.Abs(way.Y) ? Under(f.Start.ToPoint()) : -1;
            _scrolls = _held < 0;
        }
        return Notch(_held, at.X);
    }

    private (int, int)? Notch(int line, int x)
    {
        int i = line < 0 ? -1 : _bars.FindIndex(b => b.Line == line);
        return i < 0 ? null : (line, ValueCell.Notch(_bars[i].Track, x, _bars[i].Last));
    }
}
