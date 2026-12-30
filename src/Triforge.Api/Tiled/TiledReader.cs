using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;
using Triforge.Modding;

namespace Triforge.Api;

/// <summary>
/// Reads Tiled's files (doc.mapeditor.org: the TMX and JSON map formats): the map, its tilesets and templates. A JSON file is turned into
/// the elements the XML one has, so that both are read the same way.
/// </summary>
internal sealed class TiledReader
{
    private const int kMostCells = 1 << 22;

    private readonly string _path, _home;   // (its home: the folder of the mod it is in, null elsewhere)
    private readonly Dictionary<string, TiledPicture> _pictures = new();
    private readonly List<TiledTileset> _sets = new();
    private readonly List<TiledLayer> _layers = new();
    private readonly List<string> _problems = new();
    private bool _infinite;

    public readonly HashSet<string> Files = new();
    public string Class;
    public TiledProperties Properties;
    public int TileWidth, TileHeight, Left, Top, Width, Height;
    public IReadOnlyList<TiledLayer> Layers => _layers;
    public IReadOnlyList<TiledTileset> Tilesets => _sets;
    public IReadOnlyList<string> Problems => _problems.Distinct().ToArray();

    public TiledReader(string path)
    {
        _path = Path.GetFullPath(path);
        for (string dir = Path.GetDirectoryName(_path); dir != null && _home == null; dir = Path.GetDirectoryName(dir))
            if (File.Exists(Path.Combine(dir, "mod.json")))
                _home = dir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
    }

    public void Read()
    {
        var map = Open(_path);
        if (map.Name != "map")
            throw new FormatException($"it is a {map.Name} of Tiled, not a map");
        string orientation = Text(map, "orientation", "orthogonal");
        if (orientation != "orthogonal")
            throw new FormatException($"an {orientation} map: the game's places are orthogonal (Tiled: Map, Map Properties, Orientation)");
        (TileWidth, TileHeight, Width, Height) = (Int(map, "tilewidth"), Int(map, "tileheight"), Int(map, "width"), Int(map, "height"));
        if (TileWidth <= 0 || TileHeight <= 0 || TileWidth % 8 != 0 || TileHeight % 8 != 0)
            throw new FormatException($"tiles of {TileWidth} x {TileHeight} pixels: the game's grid is of 8 pixels, so 8, 16, 24, 32...");
        _infinite = Int(map, "infinite") != 0;
        Class = Text(map, "class");
        Properties = PropertiesOf(map, null);
        foreach (var e in map.Elements("tileset"))
            _sets.Add(ReadTileset(e, _path));
        _sets.Sort((a, b) => a.FirstGid.CompareTo(b.FirstGid));
        ReadLayers(map, new Group(true, 1, 0xffffffff, 0, 0, TiledProperties.None, ""));
        if (_infinite)
            Fit();
        if ((long)Width * TileWidth / 8 * Height * TileHeight / 8 > kMostCells)
            throw new FormatException($"{Width} x {Height} tiles: too large");
        foreach (var l in _layers)
            l.Tilesets = _sets;
    }

    /// <summary>A tileset's own file.</summary>
    public TiledTileset ReadOneTileset()
    {
        var e = Open(_path);
        if (e.Name != "tileset")
            throw new FormatException($"it is a {e.Name} of Tiled, not a tileset");
        var set = ReadTileset(e, _path);
        foreach (string problem in Problems)
            ModLog.Write("Tiled", ModLogLevel.Warning, $"{Path.GetFileName(_path)}: {problem}");
        return set;
    }

    // An infinite map: from its first tile to its last one.
    private void Fit()
    {
        int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
        foreach (var l in _layers)
            for (int i = 0; i < l.Gids.Length; i++)
                if (l.Gids[i] != 0)
                {
                    int x = l.GidLeft + i % l.GidWidth, y = l.GidTop + i / l.GidWidth;
                    (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x + 1), Math.Max(bottom, y + 1));
                }
        if (left <= right)
            (Left, Top, Width, Height) = (left, top, right - left, bottom - top);
    }

    // ---- files ----

    private XElement Open(string path)
    {
        Files.Add(path);
        if (!File.Exists(path))
            throw new FileNotFoundException($"{Path.GetFileName(_path)} uses {Path.GetFileName(path)}, which is not there ({path})", path);
        try
        {
            string text = File.ReadAllText(path);
            if (text.AsSpan().TrimStart() is { Length: > 0 } t && t[0] == '{')
                return FromJson(JsonNode.Parse(text).AsObject());
            using var r = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
            return XElement.Load(r);
        }
        catch (Exception ex) when (ex is XmlException or JsonException or InvalidOperationException)
        {
            throw new FormatException($"{Path.GetFileName(path)} is not a file of Tiled, or it is damaged: {ex.Message}", ex);
        }
    }

    // The file another one names: a mod's map uses the files of its mod only, the others would not be in its package.
    private string Beside(string file, string relative)
    {
        string path = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file), relative.Replace('\\', '/')));
        if (_home != null && !path.StartsWith(_home, StringComparison.OrdinalIgnoreCase))
            throw new FormatException($"{Path.GetFileName(file)} uses {relative}, outside the mod's folder: the players would not have it");
        return path;
    }

    private TiledPicture PictureOf(XElement image, string file)
    {
        if (image?.Attribute("source") is not { } source)
        {
            if (image != null)
                _problems.Add("a picture is kept inside the file: save it as a file of its own");
            return null;
        }
        string path = Beside(file, source.Value), trans = Text(image, "trans");
        if (_pictures.TryGetValue(path + trans, out var known))
            return known;
        Files.Add(path);
        if (!File.Exists(path))
            throw new FileNotFoundException($"{Path.GetFileName(file)} uses {Path.GetFileName(path)}, which is not there ({path})", path);
        var loaded = ModImage.Load(path);
        var p = new TiledPicture { Width = loaded.Width, Height = loaded.Height, Pixels = loaded.SoftPixels() };
        if (trans.Length > 0)
        {
            uint clear = Color(trans) & 0xf8f8f8;   // (a picture keeps 5 bits a color)
            for (int i = 0; i < p.Pixels.Length; i++)
                if ((p.Pixels[i] & 0xf8f8f8) == clear)
                    p.Pixels[i] = 0;
        }
        return _pictures[path + trans] = p;
    }

    // ---- tilesets ----

    private TiledTileset ReadTileset(XElement e, string file)
    {
        uint first = (uint)Int(e, "firstgid", 1);
        if (e.Attribute("source") is { } source)
        {
            file = Beside(file, source.Value);
            e = Open(file);
        }
        var image = e.Element("image");
        var picture = PictureOf(image, file);
        var s = new TiledTileset
        {
            FirstGid = first, Name = Text(e, "name"), Class = Text(e, "class"), TileWidth = Int(e, "tilewidth"), TileHeight = Int(e, "tileheight"),
            Properties = PropertiesOf(e, null), Picture = picture, Spacing = Int(e, "spacing"), Margin = Int(e, "margin"),
            OffsetX = Int(e.Element("tileoffset"), "x"), OffsetY = Int(e.Element("tileoffset"), "y"),
        };
        int width = image == null ? 0 : Int(image, "width", picture?.Width ?? 0);
        s.Columns = Int(e, "columns");
        if (s.Columns <= 0)
            s.Columns = Math.Max(1, (width - s.Margin * 2 + s.Spacing) / Math.Max(1, s.TileWidth + s.Spacing));
        if (Text(e, "tilerendersize") == "grid" && TileWidth > 0 && (s.TileWidth != TileWidth || s.TileHeight != TileHeight))
            _problems.Add($"tileset {s.Name}: its tiles are resized to the grid in Tiled; here they keep their size");
        foreach (var t in e.Elements("tile"))
        {
            var tile = new TiledTile
            {
                Class = ClassOf(t), Properties = PropertiesOf(t, null), Picture = t.Element("image") is { } own ? PictureOf(own, file) : null,
                X = Int(t, "x"), Y = Int(t, "y"), Width = Int(t, "width"), Height = Int(t, "height"),
            };
            if (t.Element("animation") is { } a)
            {
                tile.Animation = a.Elements("frame").Select(f => (Int(f, "tileid"), Math.Max(1, Int(f, "duration", 100)))).ToArray();
                if (tile.Animation.Length == 0)
                    tile.Animation = null;
            }
            foreach (var o in t.Element("objectgroup")?.Elements("object") ?? Array.Empty<XElement>())
                tile.Shapes.Add(ReadObject(o, file, false));
            s.Tiles[Int(t, "id")] = tile;
        }
        return s;
    }

    // ---- layers ----

    private readonly record struct Group(bool Visible, double Opacity, uint Tint, double X, double Y, TiledProperties Properties, string Class);

    private static readonly string[] kModes = { "normal", "multiply", "screen", "overlay", "darken", "lighten", "color-dodge", "color-burn", "hard-light", "soft-light", "difference", "exclusion" };

    private void ReadLayers(XElement parent, Group g)
    {
        foreach (var e in parent.Elements())
        {
            string kind = e.Name.LocalName;
            if (kind is not ("layer" or "objectgroup" or "imagelayer" or "group"))
                continue;
            string name = Text(e, "name");
            var tint = Text(e, "tintcolor") is { Length: > 0 } c ? Color(c) : 0xffffffff;
            var inner = new Group(g.Visible && Int(e, "visible", 1) != 0, g.Opacity * Number(e, "opacity", 1), Times(g.Tint, tint),
                g.X + Number(e, "offsetx"), g.Y + Number(e, "offsety"), PropertiesOf(e, g.Properties), Text(e, "class") is { Length: > 0 } own ? own : g.Class);
            if (kind == "group")
            {
                ReadLayers(e, inner);
                continue;
            }
            var l = new TiledLayer
            {
                Kind = kind switch { "layer" => TiledLayerKind.Tiles, "objectgroup" => TiledLayerKind.Objects, _ => TiledLayerKind.Image },
                Name = name, Class = inner.Class, Properties = inner.Properties, IsVisible = inner.Visible,
            };
            (l.Opacity, l.Tint) = (inner.Opacity, inner.Tint);
            double x = inner.X, y = inner.Y;
            string asked = l.Properties.Text("layer") ?? l.Class;
            if (Enum.TryParse<TileLayer>(asked, true, out var on) && Enum.IsDefined(on))
                l.GameLayer = on;
            else if (l.Properties.Has("layer"))
                _problems.Add($"layer {name}: no layer \"{asked}\" in the game ({string.Join(", ", Enum.GetNames<TileLayer>())})");
            if (l.Properties.Text("behavior") is { } b && !b.Equals("game", StringComparison.OrdinalIgnoreCase))
                l.Behavior = BehaviorOf(b) ?? Problem($"layer {name}: no behavior \"{b}\"");
            if (Number(e, "parallaxx", 1) != 1 || Number(e, "parallaxy", 1) != 1)
                _problems.Add($"layer {name}: its parallax is not kept, it stays with the ground");
            string mode = Text(e, "mode", "normal");
            l.Mode = mode == "add" ? 16 : Math.Max(0, Array.IndexOf(kModes, mode));
            if (l.Kind == TiledLayerKind.Tiles)
                ReadTiles(l, e);
            else if (l.Kind == TiledLayerKind.Objects)
            {
                l.Objects = e.Elements("object").Select(o => ReadObject(o, _path, true)).ToArray();
                foreach (var o in l.Objects)
                    o.Layer = l;
            }
            else
            {
                l.Picture = PictureOf(e.Element("image"), _path);
                (l.RepeatX, l.RepeatY) = (Int(e, "repeatx") != 0, Int(e, "repeaty") != 0);
                (x, y) = (x + Number(e, "x"), y + Number(e, "y"));
            }
            (l.OffsetX, l.OffsetY) = ((int)Math.Round(x), (int)Math.Round(y));
            _layers.Add(l);
        }
    }

    private TileBehavior? Problem(string what)
    {
        _problems.Add(what);
        return null;
    }

    /// <summary>A behavior by its name in <see cref="TileBehavior"/>, or the game's number for one that has none; null: neither.</summary>
    public static TileBehavior? BehaviorOf(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;
        name = name.Trim();
        if (char.IsDigit(name[0]))
            return (name.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? byte.TryParse(name[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte n)
                : byte.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out n)) ? (TileBehavior)n : null;
        return Enum.TryParse<TileBehavior>(name, true, out var b) && Enum.IsDefined(b) ? b : null;
    }

    private void ReadTiles(TiledLayer l, XElement e)
    {
        var data = e.Element("data");
        if (data == null)
            return;
        string encoding = Text(data, "encoding"), compression = Text(data, "compression");
        var chunks = data.Elements("chunk").Select(c => (X: Int(c, "x"), Y: Int(c, "y"), W: Int(c, "width"), H: Int(c, "height"), Data: c)).ToArray();
        if (chunks.Length == 0)
        {
            if (_infinite)
                return;
            (l.GidWidth, l.GidHeight) = (Int(e, "width", Width), Int(e, "height", Height));
            Check(l);
            l.Gids = Gids(data, encoding, compression, l.GidWidth * l.GidHeight);
            return;
        }
        (l.GidLeft, l.GidTop) = (chunks.Min(c => c.X), chunks.Min(c => c.Y));
        (l.GidWidth, l.GidHeight) = (chunks.Max(c => c.X + c.W) - l.GidLeft, chunks.Max(c => c.Y + c.H) - l.GidTop);
        Check(l);
        l.Gids = new uint[l.GidWidth * l.GidHeight];
        foreach (var c in chunks)
        {
            var part = Gids(c.Data, encoding, compression, c.W * c.H);
            for (int y = 0; y < c.H; y++)
                Array.Copy(part, y * c.W, l.Gids, (c.Y - l.GidTop + y) * l.GidWidth + c.X - l.GidLeft, c.W);
        }
    }

    private static void Check(TiledLayer l)
    {
        if (l.GidWidth < 0 || l.GidHeight < 0 || (long)l.GidWidth * l.GidHeight > kMostCells)
            throw new FormatException($"layer {l.Name}: {l.GidWidth} x {l.GidHeight} tiles: too large");
    }

    private static uint[] Gids(XElement data, string encoding, string compression, int count)
    {
        var r = new uint[count];
        if (encoding == "csv")
        {
            int i = 0;
            foreach (var part in data.Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                if (i < count)
                    r[i++] = uint.Parse(part, CultureInfo.InvariantCulture);
            return r;
        }
        if (encoding == "")
        {
            int i = 0;
            foreach (var t in data.Elements("tile"))
                if (i < count)
                    r[i++] = Text(t, "gid") is { Length: > 0 } g ? uint.Parse(g, CultureInfo.InvariantCulture) : 0;
            return r;
        }
        if (encoding != "base64")
            throw new FormatException($"its tiles are written in {encoding}, which is not known");
        var packed = Convert.FromBase64String(data.Value.Trim());
        byte[] raw = new byte[count * 4];
        if (compression == "")
            packed.AsSpan(0, Math.Min(packed.Length, raw.Length)).CopyTo(raw);
        else
        {
            using Stream z = compression switch
            {
                "zlib" => new ZLibStream(new MemoryStream(packed), CompressionMode.Decompress),
                "gzip" => new GZipStream(new MemoryStream(packed), CompressionMode.Decompress),
                _ => throw new FormatException($"its tiles are packed with {compression}: choose CSV or Base64 (zlib) in Tiled (Map, Map Properties, Tile Layer Format)"),
            };
            z.ReadExactly(raw);
        }
        for (int i = 0; i < count; i++)
            r[i] = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(i * 4));
        return r;
    }

    // ---- objects ----

    private TiledObject ReadObject(XElement o, string file, bool onMap)
    {
        XElement t = null;
        uint gid = (uint)LongInt(o, "gid");
        if (o.Attribute("template") is { } template)
        {
            string path = Beside(file, template.Value);
            var doc = Open(path);
            t = doc.Element("object");
            if (gid == 0 && t != null && LongInt(t, "gid") is > 0 and var g && doc.Element("tileset") is { } its)
                gid = InMap((uint)g, its, path);   // (the template's own numbers)
        }
        string Of(string name) => o.Attribute(name)?.Value ?? t?.Attribute(name)?.Value;
        double Num(string name) => Of(name) is { } v && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : 0;
        double x = Num("x"), y = Num("y"), w = Num("width"), h = Num("height");
        var tile = onMap && TiledTileset.Find(_sets, gid, out int n) is { } set && set.Tiles.TryGetValue(n, out var its2) ? its2 : null;
        if (gid != 0)
            y -= h;   // (a tile's place in Tiled is its bottom left)
        var line = o.Element("polygon") ?? o.Element("polyline") ?? t?.Element("polygon") ?? t?.Element("polyline");
        var points = line == null ? Array.Empty<(double, double)>() : Text(line, "points").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split(',')).Select(p => (x + Parse(p[0]), y + Parse(p[1]))).ToArray();
        if (points.Length > 0 && w == 0 && h == 0)
            (x, y, w, h) = (points.Min(p => p.Item1), points.Min(p => p.Item2), points.Max(p => p.Item1) - points.Min(p => p.Item1), points.Max(p => p.Item2) - points.Min(p => p.Item2));
        if (Num("rotation") != 0)
            _problems.Add($"object {Int(o, "id")}: turned by {Num("rotation"):0.##} degrees; here it is not");
        var behind = PropertiesOf(t, tile?.Properties);
        string kind = ClassOf(o);
        if (kind == "" && t != null)
            kind = ClassOf(t);
        return new TiledObject
        {
            Gid = gid, IsEllipse = (o.Element("ellipse") ?? t?.Element("ellipse")) != null, Id = Int(o, "id"), Name = Of("name") ?? "", Class = kind != "" ? kind : tile?.Class ?? "",
            X = x, Y = y, Width = w, Height = h, IsVisible = (Of("visible") ?? "1") is not ("0" or "false"), Points = points, Properties = PropertiesOf(o, behind),
        };
    }

    // A template's tile in the map's numbers: by the file of its tileset.
    private uint InMap(uint gid, XElement set, string file)
    {
        if (set.Attribute("source") is not { } source)
            return 0;
        string path = Beside(file, source.Value);
        foreach (var e in Open(_path).Elements("tileset"))
            if (e.Attribute("source") is { } s && Beside(_path, s.Value) == path)
                return (gid & ~TiledTileset.kNumber) | ((gid & TiledTileset.kNumber) - (uint)Int(set, "firstgid", 1) + (uint)Int(e, "firstgid", 1));
        return 0;
    }

    // ---- values ----

    private static double Parse(string s) => double.Parse(s, CultureInfo.InvariantCulture);
    private static string Text(XElement e, string name, string otherwise = "") => e?.Attribute(name)?.Value ?? otherwise;
    private static int Int(XElement e, string name, int otherwise = 0) => e?.Attribute(name) == null ? otherwise : (int)LongInt(e, name);
    private static long LongInt(XElement e, string name) => (long)Number(e, name);
    private static double Number(XElement e, string name, double otherwise = 0) =>
        e?.Attribute(name)?.Value is { } v ? v switch { "true" => 1, "false" => 0, _ => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : otherwise } : otherwise;
    // (Tiled 1.9 wrote "class" for "type")
    private static string ClassOf(XElement e) => Text(e, "type") is { Length: > 0 } t ? t : Text(e, "class");

    internal static uint Times(uint a, uint b)
    {
        uint r = 0;
        for (int s = 0; s < 32; s += 8)
            r |= (a >> s & 0xff) * (b >> s & 0xff) / 255 << s;
        return r;
    }

    // "#AARRGGBB", "#RRGGBB" or without the #, as 0xAABBGGRR
    private static uint Color(string s)
    {
        s = s.TrimStart('#');
        if (!uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint c))
            throw new FormatException($"\"{s}\" is not a color");
        uint a = s.Length == 8 ? c >> 24 : 0xff;
        return a << 24 | (c & 0xff) << 16 | c & 0xff00 | c >> 16 & 0xff;
    }

    private static TiledProperties PropertiesOf(XElement e, TiledProperties behind)
    {
        var own = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        void Add(XElement from, string prefix)
        {
            foreach (var p in from?.Element("properties")?.Elements("property") ?? Array.Empty<XElement>())
                if (p.Element("properties") != null)
                    Add(p, prefix + Text(p, "name") + ".");
                else
                    own[prefix + Text(p, "name")] = p.Attribute("value")?.Value ?? p.Value;   // (a text of several lines is inside)
        }
        Add(e, "");
        return own.Count == 0 ? behind ?? TiledProperties.None : new TiledProperties(own, behind);
    }

    // ---- JSON as the XML has it ----

    private static XElement FromJson(JsonObject o)
    {
        string type = (string)o["type"] ?? (o["layers"] != null ? "map" : o["object"] != null ? "template" : "tileset");
        return type switch
        {
            "map" => Element("map", o, e =>
            {
                Each(o["tilesets"], t => e.Add(JsonTileset(t)));
                Each(o["layers"], l => e.Add(JsonLayer(l)));
            }),
            "template" => Element("template", o, e =>
            {
                if (o["tileset"] is JsonObject t)
                    e.Add(JsonTileset(t));
                if (o["object"] is JsonObject its)
                    e.Add(JsonObjectOf(its));
            }),
            "tileset" => JsonTileset(o),
            _ => throw new FormatException($"a file of type \"{type}\""),
        };
    }

    private static void Each(JsonNode list, Action<JsonObject> each)
    {
        foreach (var n in list as JsonArray ?? new JsonArray())
            if (n is JsonObject o)
                each(o);
    }

    // The simple values as attributes, the properties, then what is its own.
    private static XElement Element(string name, JsonObject o, Action<XElement> more)
    {
        var e = new XElement(name);
        foreach (var (k, v) in o)
            if (v is JsonValue && XmlConvert.IsStartNCNameChar(k[0]) && k.All(XmlConvert.IsNCNameChar))
                e.SetAttributeValue(k, Plain(v));
        if (o["properties"] is JsonArray list && list.Count > 0)
            e.Add(JsonProperties(list.OfType<JsonObject>().Select(p => ((string)p["name"], p["value"]))));
        more?.Invoke(e);
        return e;
    }

    private static string Plain(JsonNode v) => v?.GetValueKind() switch
    {
        null or JsonValueKind.Null => "",
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.String => (string)v,
        _ => v.ToJsonString(),
    };

    private static XElement JsonProperties(IEnumerable<(string Name, JsonNode Value)> list) => new("properties", list.Select(p =>
        p.Value is JsonObject c ? new XElement("property", new XAttribute("name", p.Name), JsonProperties(c.Select(kv => (kv.Key, kv.Value))))
            : new XElement("property", new XAttribute("name", p.Name), new XAttribute("value", Plain(p.Value)))));

    private static XElement JsonImage(JsonObject o) => (string)o["image"] is not { Length: > 0 } source ? null : new XElement("image", new XAttribute("source", source),
        o["imagewidth"] is { } w ? new XAttribute("width", Plain(w)) : null, o["imageheight"] is { } h ? new XAttribute("height", Plain(h)) : null,
        o["transparentcolor"] is { } c ? new XAttribute("trans", Plain(c)) : null);

    private static XElement JsonTileset(JsonObject o) => Element("tileset", o, e =>
    {
        e.Add(JsonImage(o));
        if (o["tileoffset"] is JsonObject offset)
            e.Add(Element("tileoffset", offset, null));
        Each(o["tiles"], t => e.Add(Element("tile", t, x =>
        {
            x.Add(JsonImage(t));
            if (t["objectgroup"] is JsonObject g)
                x.Add(JsonLayer(g));
            if (t["animation"] is JsonArray frames)
                x.Add(new XElement("animation", frames.OfType<JsonObject>().Select(f => Element("frame", f, null))));
        })));
    });

    private static XElement JsonLayer(JsonObject o)
    {
        string type = (string)o["type"] ?? "objectgroup";
        return Element(type switch { "tilelayer" => "layer", _ => type }, o, e =>
        {
            Each(o["layers"], l => e.Add(JsonLayer(l)));
            Each(o["objects"], x => e.Add(JsonObjectOf(x)));
            if (type == "imagelayer")
                e.Add(JsonImage(o));
            if (type != "tilelayer")
                return;
            XElement Data(string name, JsonObject from) => new(name, from["data"] is JsonArray a ? string.Join(',', a.Select(n => n.ToJsonString())) : Plain(from["data"]));
            var data = o["chunks"] is JsonArray ? new XElement("data") : Data("data", o);
            Each(o["chunks"], c =>
            {
                var chunk = Data("chunk", c);
                foreach (string k in new[] { "x", "y", "width", "height" })
                    chunk.SetAttributeValue(k, Plain(c[k]));
                data.Add(chunk);
            });
            data.SetAttributeValue("encoding", (string)o["encoding"] is { Length: > 0 } encoding ? encoding : "csv");
            data.SetAttributeValue("compression", (string)o["compression"] ?? "");
            e.Add(data);
        });
    }

    private static XElement JsonObjectOf(JsonObject o) => Element("object", o, e =>
    {
        foreach (string shape in new[] { "ellipse", "point", "capsule" })
            if (o[shape] is JsonValue v && v.TryGetValue(out bool on) && on)
                e.Add(new XElement(shape));
        foreach (string line in new[] { "polygon", "polyline" })
            if (o[line] is JsonArray points)
                e.Add(new XElement(line, new XAttribute("points", string.Join(' ', points.OfType<JsonObject>().Select(p => $"{Plain(p["x"])},{Plain(p["y"])}")))));
    });
}
