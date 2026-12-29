using System;
using System.Collections.Generic;
using System.Linq;

namespace Triforge.Api;

public sealed partial class TiledTileset
{
    /// <summary>Reads a tileset by itself (.tsx, .tsj or .json), with no map: for a tool, or a mod that uses its tiles its own way.</summary>
    /// <exception cref="FormatException">It cannot be read, or is no tileset.</exception>
    public static TiledTileset Load(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return new TiledReader(path).ReadOneTileset();
    }

    /// <summary>The numbers of its tiles: all of its picture's, or those of a collection of pictures (which may leave some out).</summary>
    public IReadOnlyList<int> Numbers => _numbers ??= Picture == null
        ? Tiles.Where(t => t.Value.Picture != null).Select(t => t.Key).Order().ToArray()
        : Enumerable.Range(0, Rows * Columns).ToArray();
    private int[] _numbers;

    /// <summary>How many tiles are beside each other in its picture (a collection of pictures: 0).</summary>
    public int TilesPerRow => Picture == null ? 0 : Columns;
    private int Rows => Picture == null ? 0 : Math.Max(0, (Picture.Height - 2 * Margin + Spacing) / Math.Max(1, TileHeight + Spacing));

    /// <summary>
    /// All its tiles as one picture, a frame for each: <c>DrawWorld(set.Image, tile, x, y)</c>. No space is left between them, whatever the file has.
    /// Null: a collection of pictures, each of its own size (<see cref="ImageOf"/>).
    /// </summary>
    public ModImage Image
    {
        get
        {
            if (_image != null || Picture == null || Rows == 0)
                return _image;
            int w = Columns * TileWidth, h = Rows * TileHeight;
            var px = new uint[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = Picture.At(Margin + x + x / TileWidth * Spacing, Margin + y + y / TileHeight * Spacing);
            return _image = new ModImage(w, h, px, TileWidth, TileHeight);
        }
    }
    private ModImage _image;
    private readonly Dictionary<int, ModImage> _images = new();

    /// <summary>One tile's picture, of its own size; null: there is no such tile. (An animated one: as it is drawn in Tiled when it stands still.)</summary>
    public ModImage ImageOf(int tile)
    {
        if (_images.TryGetValue(tile, out var known))
            return known;
        Tiles.TryGetValue(tile, out var t);
        ModImage made = null;
        if (t?.Picture is { } own)
            made = Cut(own, t.X, t.Y, t.Width > 0 ? t.Width : own.Width, t.Height > 0 ? t.Height : own.Height);
        else if (Picture != null && tile >= 0 && tile < Rows * Columns)
            made = Cut(Picture, Margin + tile % Columns * (TileWidth + Spacing), Margin + tile / Columns * (TileHeight + Spacing), TileWidth, TileHeight);
        return _images[tile] = made;
    }

    private static ModImage Cut(TiledPicture from, int x0, int y0, int w, int h)
    {
        var px = new uint[w * h];
        for (int i = 0; i < px.Length; i++)
            px[i] = from.At(x0 + i % w, y0 + i / w);
        return new ModImage(w, h, px);
    }

    /// <summary>An animated tile's frames in their order: which tile, and for how many milliseconds. Empty: it stands still.</summary>
    public IReadOnlyList<(int Tile, int Milliseconds)> AnimationOf(int tile) =>
        Tiles.TryGetValue(tile, out var t) && t.Animation != null ? Array.AsReadOnly(t.Animation) : Array.Empty<(int, int)>();

    /// <summary>The tile an animated one shows so long after its start; one that stands still: itself.</summary>
    public int TileAt(int tile, double milliseconds)
    {
        var frames = AnimationOf(tile);
        if (frames.Count == 0)
            return tile;
        double at = milliseconds % frames.Sum(f => f.Milliseconds);
        if (at < 0)
            at += frames.Sum(f => f.Milliseconds);
        foreach (var (of, ms) in frames)
            if ((at -= ms) < 0)
                return of;
        return frames[^1].Tile;
    }

    /// <summary>The shapes drawn for a tile in Tiled's collision editor, pixels from the tile's top left. Empty: none.</summary>
    public IReadOnlyList<TiledObject> ShapesOf(int tile) => Tiles.TryGetValue(tile, out var t) ? t.Shapes : Array.Empty<TiledObject>();

    /// <summary>What a tile does in the game, by its class or its property <c>behavior</c>; null: it says nothing.</summary>
    public TileBehavior? BehaviorOf(int tile) => Tiles.TryGetValue(tile, out var t) ? TiledReader.BehaviorOf(t.Properties.Text("behavior") ?? t.Class) : null;

    /// <summary>
    /// What a part of 8 x 8 pixels of a tile does, as the game takes it from the map: inside a shape of the collision editor (half of it or more) what the
    /// tile does, <see cref="TileBehavior.Solid"/> if it says nothing; outside of them nothing (null). A tile with no shapes does the same everywhere.
    /// </summary>
    /// <param name="tile">The tile's number.</param>
    /// <param name="column">Which part, counted in 8 pixels from its left.</param>
    /// <param name="row">Which part, from its top.</param>
    public TileBehavior? BehaviorOf(int tile, int column, int row)
    {
        var its = BehaviorOf(tile);
        var shapes = ShapesOf(tile);
        if (shapes.Count == 0)
            return its;
        int inside = 0;
        for (int i = 0; i < 64; i++)
            if (shapes.Any(o => o.Contains(column * 8 + (i & 7) + .5, row * 8 + (i >> 3) + .5)))
                inside++;
        return inside >= 32 ? its ?? TileBehavior.Solid : null;
    }

    /// <summary>Its name.</summary>
    public override string ToString() => Name;
}

/// <summary>A tile put into a map (<see cref="TiledLayer.CellAt"/>): which, and how it is turned.</summary>
/// <param name="Tileset">Its tileset.</param>
/// <param name="Tile">Its number there.</param>
/// <param name="FlipX">Mirrored left to right.</param>
/// <param name="FlipY">Mirrored top to bottom.</param>
/// <param name="Turned">Mirrored along the diagonal, before the two others: with them, a quarter turn.</param>
public readonly record struct TiledCell(TiledTileset Tileset, int Tile, bool FlipX, bool FlipY, bool Turned);
