using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Triforge.Modding;

namespace Triforge.Api;

/// <summary>
/// A map made in Tiled (.tmx, .tmj or .json, with its tilesets, templates and pictures) as it was saved, with nothing to export. Put into a
/// room (<see cref="PutInRoom"/>), into an overworld (<see cref="PutOutdoors"/>) or made a world of its own (<see cref="MakeWorld"/>), it is
/// part of the place: its layers are the game's ground and what is over Link, its tiles are walls or water, its creatures are there
/// when he comes in. Saved again while the game runs, it is read again and what was put is put anew.
/// <para>What the game asks of a tile is said in Tiled, by the tile's class or its property <c>behavior</c>: a name of
/// <see cref="TileBehavior"/> (<c>Solid</c>, <c>DeepWater</c>...). Shapes drawn in the tile collision editor are walls.</para>
/// <para>Which of the game's layers a layer goes on: its class or its property <c>layer</c>, a name of <see cref="TileLayer"/> (<c>Ground</c> when it
/// says nothing; <c>Top</c> for what is over Link).</para>
/// <code>
/// var cellar = context.LoadTiledMap("Maps/cellar.tmx");
/// cellar.PutInRoom(RoomId.LinksHouse);
/// </code>
/// </summary>
public sealed class TiledMap
{
    private readonly List<TiledPlace> _places = new();

    private readonly string _mod;   // whose it is: its creatures may be named without the mod's name

    private TiledMap(string path, string mod)
    {
        _mod = mod;
        Path = path;
        Read();
        LiveFiles.Watch(this, () => Files, () =>
        {
            Read();
            foreach (var p in _places.ToArray())
                p.PutAgain();
            Changed.Raise(this);
        });
    }

    /// <summary>Reads a map. In a mod: <see cref="ModContext.LoadTiledMap"/>, which takes a path in the mod's folder.</summary>
    /// <exception cref="FormatException">It cannot be read, or it is one the game has no use for (isometric, hexagonal, tiles not a multiple of 8 pixels).</exception>
    public static TiledMap Load(string path) => new(path, null);
    internal static TiledMap Load(string path, string mod) => new(path, mod);

    /// <summary>The type of creature an object is, by its class; null: it is something else.</summary>
    internal CreatureType CreatureOf(TiledObject o)
    {
        if (o.Class.Length == 0 || TiledReader.BehaviorOf(o.Class) != null)
            return null;
        return Game.Sprites.Find(o.Class) as CreatureType
            ?? (_mod == null ? null : Game.ModTypes.Find($"{_mod}.{o.Class}") as CreatureType)
            ?? Game.ModTypes.Find(o.Class) as CreatureType;
    }

    private void Read()
    {
        var r = new TiledReader(Path);
        r.Read();
        (Class, Properties, Layers, Tilesets, Problems) = (r.Class, r.Properties, r.Layers, r.Tilesets, r.Problems);
        (TileWidth, TileHeight, Left, Top, Width, Height) = (r.TileWidth, r.TileHeight, r.Left, r.Top, r.Width, r.Height);
        Files = r.Files.ToArray();
        Cells = new TiledCells(this);
        foreach (string problem in Problems)
            ModLog.Write("Tiled", ModLogLevel.Warning, $"{this}: {problem}");
    }

    internal TiledCells Cells { get; private set; }

    /// <summary>The file.</summary>
    public string Path { get; }

    /// <summary>All the files it is made of: the map, its tilesets, their pictures, its templates.</summary>
    public IReadOnlyList<string> Files { get; private set; }

    /// <summary>What of it is not shown as in Tiled, and why (in the mods' log too). Empty: nothing.</summary>
    public IReadOnlyList<string> Problems { get; private set; }

    /// <summary>A tile's width, pixels.</summary>
    public int TileWidth { get; private set; }
    /// <summary>A tile's height, pixels.</summary>
    public int TileHeight { get; private set; }
    /// <summary>Its width in tiles (an infinite map's: from its first tile to its last one).</summary>
    public int Width { get; private set; }
    /// <summary>Its height in tiles.</summary>
    public int Height { get; private set; }
    /// <summary>Its width in pixels.</summary>
    public int PixelWidth => Width * TileWidth;
    /// <summary>Its height in pixels.</summary>
    public int PixelHeight => Height * TileHeight;
    /// <summary>The column in Tiled of its first tile: 0, but for an infinite map. The objects' places count from there too.</summary>
    public int Left { get; private set; }
    /// <summary>The row in Tiled of its first tile: 0, but for an infinite map.</summary>
    public int Top { get; private set; }

    /// <summary>Its class in Tiled ("": none).</summary>
    public string Class { get; private set; }
    /// <summary>Its custom properties.</summary>
    public TiledProperties Properties { get; private set; }
    /// <summary>Its layers from the back to the front, those of the groups in their place.</summary>
    public IReadOnlyList<TiledLayer> Layers { get; private set; }
    /// <summary>Its tilesets.</summary>
    public IReadOnlyList<TiledTileset> Tilesets { get; private set; }
    /// <summary>The objects of all its layers.</summary>
    public IEnumerable<TiledObject> Objects => Layers.SelectMany(l => l.Objects);

    /// <summary>The layer of a name (null: none).</summary>
    public TiledLayer Layer(string name) => Layers.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The first object of a name, or of a class (null: none).</summary>
    public TiledObject Object(string nameOrClass) =>
        Objects.FirstOrDefault(o => string.Equals(o.Name, nameOrClass, StringComparison.OrdinalIgnoreCase))
        ?? Objects.FirstOrDefault(o => string.Equals(o.Class, nameOrClass, StringComparison.OrdinalIgnoreCase));

    /// <summary>The map was saved again, and read; the places it is put in show it.</summary>
    public GameEvent<TiledMap> Changed { get; } = new("TiledMap.Changed");

    /// <summary>
    /// Puts the map into a room, its top left at room pixel (x, y) (multiples of 8; a room is 512 x 512, what sticks out is left out). The
    /// room's own floor and walls are replaced where the map has tiles. Its walls hold from the next time Link comes in.
    /// </summary>
    public TiledPlace PutInRoom(RoomId room, int x = 0, int y = 0) => Put(new TiledPlace(this, room, x, y));

    /// <summary>
    /// Puts the map into an overworld, its top left at world pixel (x, y) (multiples of 8, as Game.Link.X / Y) of a world (null: the game's;
    /// <paramref name="darkWorld"/>: its Dark World side).
    /// </summary>
    public TiledPlace PutOutdoors(ModWorld world, int x, int y, bool darkWorld = false) => Put(new TiledPlace(this, world, x, y, darkWorld));

    /// <summary>
    /// Makes a world of the map: one area of its size (up to 4096 x 4096 pixels), closed at its edges. Link gets there as into any other
    /// world of a mod (<see cref="ModWorld.AddWarp"/>...).
    /// </summary>
    /// <param name="context">The mod's.</param>
    /// <param name="id">The world's name inside the mod.</param>
    /// <param name="look">The game's area it takes its sprites' graphics, its music and the ground where the map has no tile from.</param>
    public ModWorld MakeWorld(ModContext context, string id, AreaId look = AreaId.LinksHouse)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (PixelWidth > 4096 || PixelHeight > 4096)
            throw new InvalidOperationException($"{this} is {PixelWidth} x {PixelHeight} pixels: a world is 4096 x 4096 at most");
        var world = context.CreateWorld(id);
        int wide = (PixelWidth + 511) / 512, high = (PixelHeight + 511) / 512, ground = BookMap.GroundOf((int)look), solid = WorldBook.SolidTile();
        world.IsOutdoors = true;
        world.SetSize(wide, high);
        if (wide > 1 || high > 1)
            world.SetArea(0, wide, high);
        world.SetLookFrom(0, look);
        world.SetTileSize(0, (PixelWidth + 15) / 16, (PixelHeight + 15) / 16);
        for (int ty = 0; ty < high * 32; ty++)
            for (int tx = 0; tx < wide * 32; tx++)
                world.SetTile(0, tx, ty, tx * 16 < PixelWidth && ty * 16 < PixelHeight ? ground : solid);
        PutOutdoors(world, 0, 0);
        return world;
    }

    private TiledPlace Put(TiledPlace place)
    {
        place.Put();
        _places.Add(place);
        return place;
    }

    // Types of creatures were added since the map was read (a mod may read its maps first): those drawn as tiles are creatures after all.
    internal void KnowCreatures()
    {
        if (!Objects.Any(o => o.Gid != 0 && o.IsVisible && o.Layer.IsVisible && CreatureOf(o) != null && !Cells.Creatures.Contains(o.Id)))
            return;
        Cells = new TiledCells(this);
        foreach (var p in _places)
            p.PutAgain();
    }

    internal void Forget(TiledPlace place) => _places.Remove(place);

    /// <summary>The file's name.</summary>
    public override string ToString() => System.IO.Path.GetFileName(Path);
}

/// <summary>What a layer of a Tiled map holds.</summary>
public enum TiledLayerKind
{
    /// <summary>Tiles on the map's grid.</summary>
    Tiles,
    /// <summary>Objects: points, shapes, pictures.</summary>
    Objects,
    /// <summary>One picture.</summary>
    Image,
}

/// <summary>A layer of a Tiled map (a group's layers are in the map's list themselves, with what the group gives them).</summary>
public sealed class TiledLayer
{
    internal TiledLayer() { }

    internal uint[] Gids = Array.Empty<uint>();   // the map's, row by row
    internal int GidLeft, GidTop, GidWidth, GidHeight;
    internal int Mode;
    internal TiledPicture Picture;
    private ModImage _image;
    internal bool RepeatX, RepeatY;

    /// <summary>What it holds.</summary>
    public TiledLayerKind Kind { get; internal init; }
    /// <summary>Its name.</summary>
    public string Name { get; internal init; }
    /// <summary>Its class ("": none).</summary>
    public string Class { get; internal init; }
    /// <summary>It is shown in Tiled (it and the groups it is in). One that is not is not put into the game: neither its tiles nor its creatures.</summary>
    public bool IsVisible { get; internal set; }
    /// <summary>Its custom properties, and those of the groups it is in.</summary>
    public TiledProperties Properties { get; internal init; }
    /// <summary>The layer of the game it goes on.</summary>
    public TileLayer GameLayer { get; internal set; }
    /// <summary>What it does where it has tiles that say nothing themselves; null: as <see cref="GameLayer"/> has it (a floor on the ground, the game's own elsewhere).</summary>
    public TileBehavior? Behavior { get; internal set; }
    /// <summary>Its objects.</summary>
    public IReadOnlyList<TiledObject> Objects { get; internal set; } = Array.Empty<TiledObject>();

    /// <summary>How much of it is seen, 0 to 1 (with the groups it is in).</summary>
    public double Opacity { get; internal set; } = 1;
    /// <summary>The color its pictures are multiplied by, 0xAABBGGRR (with those of the groups it is in); white: none.</summary>
    public uint Tint { get; internal set; } = 0xffffffff;
    /// <summary>How far it is moved to the right, pixels.</summary>
    public int OffsetX { get; internal set; }
    /// <summary>How far it is moved down, pixels.</summary>
    public int OffsetY { get; internal set; }
    /// <summary>The picture of a layer that is one (<see cref="TiledLayerKind.Image"/>); null: it is not.</summary>
    public ModImage Image => _image ??= Picture is { Width: > 0, Height: > 0 } p ? new ModImage(p.Width, p.Height, p.Pixels) : null;

    /// <summary>The tile at a column and a row of Tiled with how it is turned; null: none.</summary>
    public TiledCell? CellAt(int column, int row)
    {
        if (TileAt(column, row) is not var (set, tile))
            return null;
        uint gid = Gids[(row - GidTop) * GidWidth + column - GidLeft];
        return new TiledCell(set, tile, (gid & TiledTileset.kFlipX) != 0, (gid & TiledTileset.kFlipY) != 0, (gid & TiledTileset.kDiagonal) != 0);
    }

    /// <summary>The tile at a column and a row of Tiled: its tileset and its number there; null: none.</summary>
    public (TiledTileset Tileset, int Tile)? TileAt(int column, int row) =>
        Kind == TiledLayerKind.Tiles && (uint)(column - GidLeft) < GidWidth && (uint)(row - GidTop) < GidHeight
        && TiledTileset.Find(Tilesets, Gids[(row - GidTop) * GidWidth + column - GidLeft], out int tile) is { } set ? (set, tile) : null;

    internal IReadOnlyList<TiledTileset> Tilesets;
}

/// <summary>An object of a Tiled map: a point, a rectangle, another shape, or a tile put anywhere.</summary>
public sealed class TiledObject
{
    internal TiledObject() { }

    internal uint Gid;

    /// <summary>It is an ellipse, as large as its width and height.</summary>
    public bool IsEllipse { get; internal init; }
    /// <summary>It is a tile put anywhere: which; null: it is not.</summary>
    public TiledCell? Tile => Layer?.Tilesets is { } sets && TiledTileset.Find(sets, Gid, out int tile) is { } set
        ? new TiledCell(set, tile, (Gid & TiledTileset.kFlipX) != 0, (Gid & TiledTileset.kFlipY) != 0, (Gid & TiledTileset.kDiagonal) != 0) : null;
    /// <summary>A point is inside its shape (a rectangle, an ellipse or a polygon; in a line or a point: never), counted as <see cref="X"/> and <see cref="Y"/> are.</summary>
    public bool Contains(double x, double y) => TiledCells.IsIn(this, IsEllipse, x, y);

    /// <summary>Its number in the map.</summary>
    public int Id { get; internal init; }
    /// <summary>Its name.</summary>
    public string Name { get; internal init; }
    /// <summary>Its class ("": none). The name of a type of creature puts one there.</summary>
    public string Class { get; internal init; }
    /// <summary>Its left, pixels of the map.</summary>
    public double X { get; internal init; }
    /// <summary>Its top, pixels of the map.</summary>
    public double Y { get; internal init; }
    /// <summary>Its width (a point's: 0).</summary>
    public double Width { get; internal init; }
    /// <summary>Its height (a point's: 0).</summary>
    public double Height { get; internal init; }
    /// <summary>It is shown in Tiled.</summary>
    public bool IsVisible { get; internal init; }
    /// <summary>The corners of a polygon or the points of a line, pixels of the map; empty for the others.</summary>
    public IReadOnlyList<(double X, double Y)> Points { get; internal init; } = Array.Empty<(double, double)>();
    /// <summary>Its custom properties (its template's and its tile's too).</summary>
    public TiledProperties Properties { get; internal init; }
    /// <summary>The layer it is on.</summary>
    public TiledLayer Layer { get; internal set; }

    /// <summary>Its name, class and place.</summary>
    public override string ToString() => $"object {Id}{(Name.Length > 0 ? $" \"{Name}\"" : "")}{(Class.Length > 0 ? $" ({Class})" : "")} at {X:0.##}, {Y:0.##}";
}

/// <summary>A tileset of a Tiled map.</summary>
public sealed partial class TiledTileset
{
    internal TiledTileset() { }

    internal uint FirstGid;
    internal readonly Dictionary<int, TiledTile> Tiles = new();
    internal TiledPicture Picture;
    internal int Columns, Spacing, Margin, OffsetX, OffsetY;

    /// <summary>Its name.</summary>
    public string Name { get; internal init; }
    /// <summary>Its class ("": none).</summary>
    public string Class { get; internal init; }
    /// <summary>A tile's width, pixels.</summary>
    public int TileWidth { get; internal init; }
    /// <summary>A tile's height, pixels.</summary>
    public int TileHeight { get; internal init; }
    /// <summary>Its custom properties.</summary>
    public TiledProperties Properties { get; internal init; }

    /// <summary>A tile's class ("": none).</summary>
    public string ClassOf(int tile) => Tiles.TryGetValue(tile, out var t) ? t.Class : "";
    /// <summary>A tile's custom properties.</summary>
    public TiledProperties PropertiesOf(int tile) => Tiles.TryGetValue(tile, out var t) ? t.Properties : TiledProperties.None;

    internal const uint kFlipX = 0x80000000, kFlipY = 0x40000000, kDiagonal = 0x20000000, kNumber = 0x0fffffff;

    // The tileset a global number is of, and the tile's own number there.
    internal static TiledTileset Find(IReadOnlyList<TiledTileset> sets, uint gid, out int tile)
    {
        gid &= kNumber;
        tile = 0;
        if (gid == 0)
            return null;
        for (int i = sets.Count - 1; i >= 0; i--)
            if (sets[i].FirstGid <= gid)
            {
                tile = (int)(gid - sets[i].FirstGid);
                return sets[i];
            }
        return null;
    }
}

/// <summary>What a tileset says of one of its tiles.</summary>
internal sealed class TiledTile
{
    public string Class = "";
    public TiledProperties Properties = TiledProperties.None;
    public TiledPicture Picture;   // its own, in a collection of pictures
    public int X, Y, Width, Height;   // its part of it (0 wide: all)
    public (int Tile, int Ms)[] Animation;
    public readonly List<TiledObject> Shapes = new();   // the collision editor's
}

/// <summary>A picture that tiles are cut from: its pixels, 0xAABBGGRR.</summary>
internal sealed class TiledPicture
{
    public int Width, Height;
    public uint[] Pixels;

    public uint At(int x, int y) => (uint)x < Width && (uint)y < Height ? Pixels[y * Width + x] : 0;
}

/// <summary>
/// The custom properties of a thing in Tiled, by name (capitals or not). Those of a class are under both names: <c>door.room</c>. A color is
/// written as Tiled does (#AARRGGBB), an object as its number.
/// </summary>
public sealed class TiledProperties
{
    internal static readonly TiledProperties None = new(null, null);

    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);

    internal TiledProperties(Dictionary<string, string> own, TiledProperties behind)
    {
        foreach (var (k, v) in behind?._values ?? new())
            _values[k] = v;
        foreach (var (k, v) in own ?? new())
            _values[k] = v;
    }

    /// <summary>Their names.</summary>
    public IReadOnlyCollection<string> Names => _values.Keys;
    /// <summary>There is one of this name.</summary>
    public bool Has(string name) => _values.ContainsKey(name);
    /// <summary>A property as text; <paramref name="otherwise"/> without it.</summary>
    public string Text(string name, string otherwise = null) => _values.TryGetValue(name, out var v) ? v : otherwise;
    /// <summary>A property as a number; <paramref name="otherwise"/> without it, or when it is not one.</summary>
    public double Number(string name, double otherwise = 0) =>
        _values.TryGetValue(name, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : otherwise;
    /// <summary>A property as yes or no; <paramref name="otherwise"/> without it.</summary>
    public bool Flag(string name, bool otherwise = false) => _values.TryGetValue(name, out var v) ? v.Equals("true", StringComparison.OrdinalIgnoreCase) || v == "1" : otherwise;
}
