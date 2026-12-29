using System;
using System.IO;

namespace Triforge.Api;

/// <summary>
/// A copy of a picture shown: the game's (<see cref="GraphicsRegistry.ReadGamePicture"/>) or the window's
/// (<see cref="GraphicsRegistry.ReadWindow"/>).
/// <code>
/// var seen = Game.Graphics.ReadGamePicture();
/// uint ground = seen.Average(seen.Width / 2 - 8, seen.Height - 16, 16, 16);
/// </code>
/// </summary>
public sealed class ScreenCopy
{
    private readonly uint[] _pixels;

    /// <summary>Set by the game: writes a PNG.</summary>
    internal static Action<Stream, Microsoft.Xna.Framework.Color[], int, int> Encoder;

    internal ScreenCopy(int width, int height, int scale, uint[] pixels) => (Width, Height, Scale, _pixels) = (width, height, scale, pixels);

    /// <summary>Its width, pixels.</summary>
    public int Width { get; }
    /// <summary>Its height, pixels.</summary>
    public int Height { get; }
    /// <summary>How many of its pixels one of the game's is, across and down (the game's picture: 1, on its tilted maps up to 4).</summary>
    public int Scale { get; }

    /// <summary>A pixel's color, 0xAABBGGRR; 0 outside of it.</summary>
    public uint this[int x, int y] => (uint)x < (uint)Width && (uint)y < (uint)Height ? _pixels[y * Width + x] : 0;

    /// <summary>All of its pixels, 0xAABBGGRR, row by row: a copy.</summary>
    public uint[] GetPixels() => (uint[])_pixels.Clone();

    /// <summary>The mean color of a rectangle, 0xAABBGGRR, its parts outside of the picture left out; 0 when all of it is.</summary>
    public uint Average(int x, int y, int width, int height)
    {
        long r = 0, g = 0, b = 0, n = 0;
        for (int py = Math.Max(0, y); py < Math.Min(Height, y + height); py++)
            for (int px = Math.Max(0, x); px < Math.Min(Width, x + width); px++, n++)
            {
                uint c = _pixels[py * Width + px];
                (r, g, b) = (r + (c & 0xff), g + (c >> 8 & 0xff), b + (c >> 16 & 0xff));
            }
        return n == 0 ? 0 : 0xff000000u | (uint)(b / n) << 16 | (uint)(g / n) << 8 | (uint)(r / n);
    }

    /// <summary>A part of it as a picture to draw, in the game's 32768 colors.</summary>
    /// <param name="x">Its left.</param>
    /// <param name="y">Its top.</param>
    /// <param name="width">Its width.</param>
    /// <param name="height">Its height.</param>
    public ModImage Image(int x, int y, int width, int height)
    {
        if (x < 0 || y < 0 || width < 1 || height < 1 || x + width > Width || y + height > Height)
            throw new ArgumentOutOfRangeException(nameof(width), "the part is not inside of the picture");
        var part = new uint[width * height];
        for (int row = 0; row < height; row++)
            Array.Copy(_pixels, (y + row) * Width + x, part, row * width, width);
        return new ModImage(width, height, part);
    }

    /// <summary>All of it as a picture to draw.</summary>
    public ModImage Image() => Image(0, 0, Width, Height);

    /// <summary>Writes it as a PNG.</summary>
    public void SavePng(Stream to)
    {
        ArgumentNullException.ThrowIfNull(to);
        if (Encoder == null)
            throw new InvalidOperationException("no window to write pictures for");
        Encoder(to, Array.ConvertAll(_pixels, c => new Microsoft.Xna.Framework.Color(c)), Width, Height);
    }
}
