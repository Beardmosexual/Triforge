using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Triforge.Modding;
using Triforge.ZeldaGame;

namespace Triforge.Api;

/// <summary>
/// Link drawn whole: one picture for each of his poses, of any size, instead of the head, body and arms the game puts together. Every
/// pose has as many pictures as wished, each shown as long as wished, or in step with the game's own. A pose without any is the game's.
/// Made in code, or read from a drawing of Aseprite or a <c>.json</c> file beside a PNG, both read again when they are saved while the
/// game runs. <see cref="SaveTemplate"/> writes one with all of his poses put together, to paint over.
/// <code>
/// var hero = new LinkBody(ModImage.Load("hero.png"), 32, 48);          // cells of 32 x 48, counted from 0, row by row
/// hero.Add(new PosePictures(BodyPose.Walking, 0) { Walks = false });   // he stands
/// hero.Add(new PosePictures(BodyPose.Walking, 1, 2, 3, 4, 5, 6) { Times = [5], Facing = Facing.Down });
/// Game.Link.Body = hero;
/// </code>
/// </summary>
public sealed class LinkBody
{
    private sealed class Sheet
    {
        public uint[] Pixels;
        public int Width, Height;
        public readonly Dictionary<(int, bool), ModImage> Cells = new();
    }

    private readonly List<PosePictures> _all = new();
    private readonly Dictionary<ModImage, Sheet> _sheets = new();
    private PosePictures _now;
    private int _time, _step;

    /// <summary>A body from a picture cut in cells.</summary>
    /// <param name="image">The picture: cells side by side, counted from 0, row by row.</param>
    /// <param name="width">A cell's width, pixels.</param>
    /// <param name="height">A cell's height, pixels.</param>
    public LinkBody(ModImage image, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        (Image, Width, Height, FootX, FootY) = (image, width, height, width / 2, height);
    }

    /// <summary>The picture with the cells.</summary>
    public ModImage Image { get; set; }
    /// <summary>The same cells in the colors of a mail; without one for the mail he wears: <see cref="Image"/>.</summary>
    public IDictionary<MailColor, ModImage> Mails { get; } = new Dictionary<MailColor, ModImage>();
    /// <summary>A cell's width, pixels.</summary>
    public int Width { get; private set; }
    /// <summary>A cell's height, pixels.</summary>
    public int Height { get; private set; }
    /// <summary>Where the middle between his feet is in a cell, from its left. At first the cell's middle.</summary>
    public int FootX { get; set; }
    /// <summary>Where the ground under his feet is in a cell, from its top. At first the cell's bottom.</summary>
    public int FootY { get; set; }
    /// <summary>Pixels left free at the left of the picture, before the first cell of each row (for names, say).</summary>
    public int Left { get; set; }
    /// <summary>The pictures of his poses. Of those that fit what he does, the one that asks the most is shown; of equals, the last one.</summary>
    public IReadOnlyList<PosePictures> Pictures => _all;

    /// <summary>Adds the pictures of a pose.</summary>
    /// <returns>The body, to add the next one.</returns>
    public LinkBody Add(PosePictures pictures)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        _all.Add(pictures);
        return this;
    }

    /// <summary>Takes pictures out again.</summary>
    public bool Remove(PosePictures pictures) => _all.Remove(pictures);

    // ---------------------------------------------------------------- showing it

    // Once a frame (Game.Link.Body): the picture for what the game shows, and what else of the game's is not drawn with it.
    internal ActorPicture Next(LinkShown shown, out LinkParts hides)
    {
        hides = LinkParts.None;
        PosePictures best = null;
        int most = -1;
        foreach (var p in _all)
            if (p.Fits(shown) is var asks and >= 0 && asks >= most)
                (best, most) = (p, asks);
        // (played once: from its start again when the game's pose begins anew, as at the next swing)
        if (best != _now || best is { Repeats: false } && shown.Step < _step)
            _time = 0;
        else
            _time++;
        (_now, _step) = (best, shown.Step);
        if (best == null)
            return null;
        hides = best.Hides & ~LinkParts.Body;
        int cell = best.CellAt(_time, shown);
        var image = best.Image ?? (Mails.TryGetValue(Mail, out var worn) ? worn : Image);
        return new ActorPicture(Cell(image, cell, best.FlipX), 8 - (best.FlipX ? Width - FootX : FootX) + best.OffsetX, 24 - FootY + best.OffsetY);
    }

    private static MailColor Mail => (MailColor)Math.Clamp((int)Ram.link_armor, 0, 2);

    private ModImage Cell(ModImage image, int cell, bool flip)
    {
        if (!_sheets.TryGetValue(image, out var sheet))
            _sheets[image] = sheet = new Sheet { Pixels = image.SoftPixels(), Width = image.Width, Height = image.Height };
        if (sheet.Cells.TryGetValue((cell, flip), out var made))
            return made;
        int columns = Math.Max(1, (sheet.Width - Left) / Width), x0 = Left + cell % columns * Width, y0 = cell / columns * Height;
        var px = new uint[Width * Height];
        for (int y = 0; y < Height && y0 + y < sheet.Height; y++)
            for (int x = 0; x < Width && x0 + x < sheet.Width; x++)
                px[y * Width + (flip ? Width - 1 - x : x)] = sheet.Pixels[(y0 + y) * sheet.Width + x0 + x];
        return sheet.Cells[(cell, flip)] = new ModImage(Width, Height, px);
    }

    // ---------------------------------------------------------------- files

    /// <summary>
    /// Reads a body from a file: a drawing of Aseprite, or a <c>.json</c> file. In a mod: <see cref="ModContext.LoadLinkBody"/>.
    /// <para>In Aseprite each tag is a pose, named in words: "walking down", "standing left", "swinging sword up", "running", "walking
    /// shield down" (only with a shield), "walking no shield". Without a direction it is for all four. Each frame is shown as long as it is
    /// in Aseprite; "game" in the name plays the frames in step with the game's own pose. A slice named "feet" tells where the ground
    /// under him is: the middle of its bottom.</para>
    /// <para>The <c>.json</c> file: <see cref="SaveTemplate"/> writes one.</para>
    /// </summary>
    /// <exception cref="FormatException">It can't be read, and why.</exception>
    public static LinkBody Load(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (AsepriteFile.IsOne(path))
        {
            var file = AsepriteFile.Load(path);
            var drawn = new LinkBody(file.Image, file.Width, file.Height);
            drawn.Take(file);
            file.Changed.Subscribe(drawn.Take);
            drawn._file = file;
            return drawn;
        }
        var body = new LinkBody(new ModImage(1, 1, new uint[1]), 1, 1);
        string[] files = body.Take(path);
        LiveFiles.Watch(body, () => files, () => files = body.Take(path));
        return body;
    }

    private object _file;   // (as long as the body is used, its drawing is read again)

    private void Take(AsepriteFile file)
    {
        var made = new List<PosePictures>();
        foreach (var tag in file.Tags)
            if (Named(tag.Name, $"the tag \"{tag.Name}\"") is { } p)
            {
                p.Cells = tag.Frames.ToArray();
                p.Repeats = tag.Repeat == 0;
                if (!p.InStep)
                    p.Times = tag.Frames.Select(f => Math.Max(1, (int)Math.Round(file.Durations[f] * 60 / 1000.0))).ToArray();
                made.Add(p);
            }
        var feet = file.Slice("feet")?.Bounds;
        Set(file.Image, file.Width, file.Height, feet is { } b ? b.X + b.Width / 2 : file.Width / 2, feet is { } f2 ? f2.Y + f2.Height : file.Height, 0, made);
    }

    private void Set(ModImage image, int width, int height, int footX, int footY, int left, List<PosePictures> pictures)
    {
        (Image, Width, Height, FootX, FootY, Left) = (image, width, height, footX, footY, left);
        _sheets.Clear();
        _all.Clear();
        _all.AddRange(pictures);
    }

    private static readonly char[] s_between = { ' ', '-', '_', '/', '.' };

    // "Swinging sword up no shield": a pose and what it asks, in words
    private static PosePictures Named(string name, string where)
    {
        var words = name.ToLowerInvariant().Split(s_between, StringSplitOptions.RemoveEmptyEntries).ToList();
        bool Take(string word) => words.Remove(word);
        var p = new PosePictures();
        bool no = words.IndexOf("no") is >= 0 and var at && at + 1 < words.Count && words[at + 1] == "shield";
        if (no) { words.Remove("no"); words.Remove("shield"); p.HasShield = false; }
        else if (Take("shield")) p.HasShield = true;
        p.InStep = Take("game");
        // (the poses "climbing up" and "climbing down" hold a direction's name: the last such word is the direction)
        string pose = string.Concat(words);
        if (!Kind(pose, p))
        {
            if (words.Count == 0 || !Enum.TryParse<Facing>(words[^1], true, out var facing) || !Enum.IsDefined(facing) || char.IsDigit(words[^1][0]))
                throw new FormatException($"{where}: there is no pose of Link's named that");
            p.Facing = facing;
            words.RemoveAt(words.Count - 1);
            if (!Kind(string.Concat(words), p))
                throw new FormatException($"{where}: there is no pose of Link's named that");
        }
        return p;
    }

    private static bool Kind(string word, PosePictures p)
    {
        switch (word)
        {
            case "standing": (p.Pose, p.Walks) = (BodyPose.Walking, false); return true;
            case "running": case "dashing": (p.Pose, p.Runs) = (BodyPose.Walking, true); return true;
        }
        if (word.Length == 0 || char.IsDigit(word[0]) || !Enum.TryParse<BodyPose>(word, true, out var pose) || !Enum.IsDefined(pose))
            return false;
        p.Pose = pose;
        return true;
    }

    // reads the .json file; the files it is made of
    private string[] Take(string path)
    {
        string name = Path.GetFileName(path), folder = Path.GetDirectoryName(Path.GetFullPath(path));
        var files = new List<string> { path };
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var root = doc.RootElement;
            ModImage Picture(JsonElement e)
            {
                files.Add(Path.Combine(folder, e.GetString()));
                return ModImage.Load(files[^1]);
            }
            int Number(string key, int otherwise) => root.TryGetProperty(key, out var e) ? e.GetInt32() : otherwise;
            int width = root.GetProperty("width").GetInt32(), height = root.GetProperty("height").GetInt32();
            if (width < 1 || height < 1)
                throw new FormatException("a cell is at least one pixel wide and high");
            var made = new List<PosePictures>();
            foreach (var e in root.GetProperty("pictures").EnumerateArray())
            {
                string pose = e.GetProperty("pose").GetString();
                var p = Named(pose, $"\"{pose}\"");
                p.Cells = CellsOf(e.GetProperty("cells"));
                if (p.Cells.Length == 0)
                    throw new FormatException($"\"{pose}\" has no cells");
                if (e.TryGetProperty("times", out var times))
                    p.Times = times.ValueKind == JsonValueKind.Array ? times.EnumerateArray().Select(t => Math.Max(1, t.GetInt32())).ToArray() : new[] { Math.Max(1, times.GetInt32()) };
                if (e.TryGetProperty("repeats", out var repeats)) p.Repeats = repeats.GetBoolean();
                if (e.TryGetProperty("flip", out var flip)) p.FlipX = flip.GetBoolean();
                if (e.TryGetProperty("x", out var x)) p.OffsetX = x.GetInt32();
                if (e.TryGetProperty("y", out var y)) p.OffsetY = y.GetInt32();
                if (e.TryGetProperty("image", out var own)) p.Image = Picture(own);
                if (e.TryGetProperty("hides", out var hides))
                    p.Hides = Enum.Parse<LinkParts>(hides.GetString(), true);
                made.Add(p);
            }
            var image = Picture(root.GetProperty("image"));
            var mails = new List<(MailColor, ModImage)>();
            if (root.TryGetProperty("mails", out var worn))
                foreach (var m in worn.EnumerateObject())
                    mails.Add((Enum.Parse<MailColor>(m.Name, true), Picture(m.Value)));
            Set(image, width, height, Number("footX", width / 2), Number("footY", height), Number("left", 0), made);
            Mails.Clear();
            foreach (var (mail, picture) in mails)
                Mails[mail] = picture;
            return files.ToArray();
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or ArgumentException or FormatException)
        {
            throw new FormatException($"{name}: {ex.Message}", ex);
        }
    }

    // [0, 1, 2], 4 or "0-5, 4"
    private static int[] CellsOf(JsonElement e)
    {
        if (e.ValueKind == JsonValueKind.Number)
            return new[] { e.GetInt32() };
        if (e.ValueKind == JsonValueKind.Array)
            return e.EnumerateArray().Select(c => c.GetInt32()).ToArray();
        var cells = new List<int>();
        foreach (string part in e.GetString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var ends = part.Split('-');
            int from = int.Parse(ends[0]), to = ends.Length > 1 ? int.Parse(ends[1]) : from;
            for (int c = from; ; c += Math.Sign(to - from))
            {
                cells.Add(c);
                if (c == to)
                    break;
            }
        }
        return cells.ToArray();
    }

    /// <summary>
    /// Writes a PNG with every pose of a Link put together, head, body and arms in one, a row for each pose and direction with its name
    /// before it, and a <c>.json</c> file of the same name that tells which cells are which pose: paint over it, make the cells taller or
    /// give a pose more of them, and <see cref="Load"/> it. The game's own Link is the original game's: what is written is for
    /// painting over, and never goes into a mod as it is.
    /// </summary>
    /// <param name="path">The PNG to write.</param>
    /// <param name="look">Whose poses; null: Link's as he looks now. His sword and shield are left out: the game draws them.</param>
    /// <param name="width">A cell's width, pixels.</param>
    /// <param name="height">A cell's height, pixels. There is room above his head for a taller one.</param>
    public static void SaveTemplate(string path, LinkLook look = null, int width = 48, int height = 48)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 32);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 32);
        look = look == null ? new LinkLook { Mail = Mail } : look;
        const int left = 160, under = 8;   // (under his feet: some poses reach lower)
        var rows = new List<(string Name, ActorPicture[] Steps)>();
        foreach (var pose in Enum.GetValues<BodyPose>())
        {
            if (pose == BodyPose.Bunny)
                continue;   // (not Link's own body)
            var four = Enum.GetValues<Facing>().Select(f => (Facing: f, Steps: Enumerable.Range(0, PlayerCharacter.StepsOf(pose)).Select(s => look.Body(pose, s, f)).ToArray())).ToArray();
            if (four.All(f => f.Steps.All(s => s == null)))
                continue;
            bool same = four.All(f => f.Steps.Zip(four[0].Steps).All(p => Same(p.First, p.Second)));
            foreach (var (facing, steps) in same ? four[..1] : four)
                rows.Add((WordsOf(pose) + (same ? "" : " " + facing.ToString().ToLowerInvariant()), steps));
        }
        int columns = rows.Max(r => r.Steps.Length), w = left + columns * width, h = rows.Count * height;
        var px = new uint[w * h];
        void Draw(ModImage image, int x0, int y0, int fromX, int toX, int fromY, int toY)
        {
            var src = image.GetPixels();
            for (int y = 0; y < image.Height; y++)
                for (int x = 0; x < image.Width; x++)
                    if (src[y * image.Width + x] >> 24 != 0 && x0 + x >= fromX && x0 + x < toX && y0 + y >= fromY && y0 + y < toY)
                        px[(y0 + y) * w + x0 + x] = src[y * image.Width + x];
        }
        var json = new StringBuilder();
        json.Append($"{{\n  // {rows.Count} poses, each a row of cells; the cells are counted from 0, row by row\n");
        json.Append($"  \"image\": {JsonText(Path.GetFileName(path))},\n  \"width\": {width}, \"height\": {height}, \"left\": {left},\n");
        json.Append($"  \"footX\": {width / 2}, \"footY\": {height - under},\n  \"pictures\": [\n");
        for (int r = 0; r < rows.Count; r++)
        {
            var (name, steps) = rows[r];
            Draw(ModImage.Text(name), 2, r * height + height - under - 12, 0, left, r * height, (r + 1) * height);
            for (int s = 0; s < steps.Length; s++)
                if (steps[s] is { } p)
                {
                    int x = left + s * width;
                    Draw(p.Image, x + width / 2 - 8 + p.OffsetX, (r + 1) * height - under - 24 + p.OffsetY, x, x + width, r * height, (r + 1) * height);
                }
            json.Append($"    {{ \"pose\": \"{name} game\", \"cells\": \"{r * columns}{(steps.Length > 1 ? $"-{r * columns + steps.Length - 1}" : "")}\" }}{(r + 1 < rows.Count ? "," : "")}\n");
        }
        json.Append("  ]\n}\n");
        using (var to = File.Create(path))
            new ModImage(w, h, px).SavePng(to);
        File.WriteAllText(Path.ChangeExtension(path, ".json"), json.ToString());
    }

    private static string JsonText(string text) => "\"" + JsonEncodedText.Encode(text) + "\"";

    private static bool Same(ActorPicture a, ActorPicture b) => a == b ||
        a != null && b != null && a.OffsetX == b.OffsetX && a.OffsetY == b.OffsetY && a.Image.Width == b.Image.Width && a.Image.GetPixels().AsSpan().SequenceEqual(b.Image.GetPixels());

    // "SwingingSword": "swinging sword"
    private static string WordsOf(BodyPose pose) =>
        string.Concat(pose.ToString().Select((c, i) => char.IsUpper(c) && i > 0 ? " " + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));
}

/// <summary>The pictures of one of Link's poses in a <see cref="LinkBody"/>, and when they are shown.</summary>
public sealed class PosePictures
{
    internal PosePictures() { }

    /// <summary>The pictures of a pose, for all four directions until <see cref="Facing"/> is set.</summary>
    /// <param name="pose">The pose the game shows.</param>
    /// <param name="cells">The cells of the body's picture, in the order they are shown.</param>
    public PosePictures(BodyPose pose, params int[] cells)
    {
        if (cells == null || cells.Length == 0)
            throw new ArgumentException("a pose has at least one picture", nameof(cells));
        (Pose, Cells) = (pose, cells);
    }

    /// <summary>The pose of the game's they are for.</summary>
    public BodyPose Pose { get; set; }
    /// <summary>The cells, in the order they are shown.</summary>
    public int[] Cells { get; set; }
    /// <summary>
    /// How many of the game's frames (60 a second) each is shown, the last number for the rest; null: in step with the game's own
    /// pictures of the pose, so that a swing ends when the game's does.
    /// </summary>
    public int[] Times { get; set; }
    /// <summary>With <see cref="Times"/>: from the first again after the last; false: the last one stays.</summary>
    public bool Repeats { get; set; } = true;
    /// <summary>Only when he faces there; null: every way.</summary>
    public Facing? Facing { get; set; }
    /// <summary>Only while he walks (true) or stands (false); null: both. (The game's pose for both is <see cref="BodyPose.Walking"/>.)</summary>
    public bool? Walks { get; set; }
    /// <summary>Only while he runs with the Pegasus Boots (true) or does not (false); null: both.</summary>
    public bool? Runs { get; set; }
    /// <summary>Only when he has a shield (true) or none (false); null: both.</summary>
    public bool? HasShield { get; set; }
    /// <summary>Anything else asked for them; null: nothing.</summary>
    public Func<LinkShown, bool> When { get; set; }
    /// <summary>What of the game's is not drawn with them: his shield or his sword, when the pictures have their own.</summary>
    public LinkParts Hides { get; set; }
    /// <summary>A picture of their own with cells of the body's size; null: the body's.</summary>
    public ModImage Image { get; set; }
    /// <summary>Drawn the other way round: one side's pictures for both.</summary>
    public bool FlipX { get; set; }
    /// <summary>How far to the right of his place they are drawn, pixels.</summary>
    public int OffsetX { get; set; }
    /// <summary>How far below his place they are drawn, pixels.</summary>
    public int OffsetY { get; set; }

    internal bool InStep;   // (asked for in a file)

    // How much they ask, all of it met; -1: they are not for this.
    internal int Fits(LinkShown shown)
    {
        if (shown.Pose != Pose || Cells is not { Length: > 0 })
            return -1;
        int asks = 0;
        bool Met(bool? asked, bool met)
        {
            if (asked == null)
                return true;
            asks++;
            return asked == met;
        }
        if (Facing is { } f && !Met(true, f == shown.Facing) || !Met(Walks, shown.Step != 0) || !Met(Runs, Ram.link_is_running != 0) ||
            !Met(HasShield, Ram.link_shield_type != 0) || When != null && !Met(true, When(shown)))
            return -1;
        return asks;
    }

    internal int CellAt(int time, LinkShown shown)
    {
        int count = Cells.Length;
        if (Times is not { Length: > 0 } times)
        {
            int steps = PlayerCharacter.StepsOf(Pose), step = Math.Clamp(shown.Step, 0, steps - 1);
            if (count == steps)
                return Cells[step];
            // (walking: step 0 is standing, the walk are the others)
            if (Pose == BodyPose.Walking)
                (step, steps) = (Math.Max(0, step - 1), steps - 1);
            return Cells[step * count / steps];
        }
        long all = 0;
        for (int i = 0; i < count; i++)
            all += Math.Max(1, times[Math.Min(i, times.Length - 1)]);
        if (time >= all && !Repeats)
            return Cells[^1];
        long left = time % all;
        for (int i = 0; ; i++)
            if ((left -= Math.Max(1, times[Math.Min(i, times.Length - 1)])) < 0)
                return Cells[i];
    }
}
