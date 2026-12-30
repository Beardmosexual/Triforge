using System;
using System.Runtime.CompilerServices;
using Triforge.Modding;

namespace Triforge.Api;

/// <summary>
/// The look of an actor drawn in Aseprite (<see cref="AsepriteFile.Look"/>): it plays a tag of the file with the frames' own times,
/// from its beginning each time the tag changes.
/// <para>In four directions: with tags named <c>walk-down</c>, <c>walk-up</c>, <c>walk-left</c> and <c>walk-right</c> (or with a space,
/// a dot or _ between), the tag <c>walk</c> is the one of where the actor faces. Left or right alone is enough: the other is its mirror.</para>
/// <para>Its place: the middle of the drawing's bottom edge is where the actor stands. A slice named <c>body</c> says otherwise: that
/// rectangle is put on the 16 x 16 pixels of the actor's place, by its top left.</para>
/// <code>
/// // an enemy that walks, and strikes when Link is near
/// var guard = context.LoadAseprite("Content/guard.aseprite");
/// Game.Sprites[SpriteId.GreenSwordSoldier].Look = new AsepriteLook(guard, "walk")
/// {
///     TagOf = actor => actor.DistanceTo(Game.Link) &lt; 32 ? "strike" : "walk",
/// };
/// </code>
/// </summary>
public class AsepriteLook : Look
{
    private sealed class Playing
    {
        public string Tag;
        public long Since;
    }

    private readonly ConditionalWeakTable<Actor, Playing> _playing = new();
    private string[] _layers;

    /// <summary>A look that plays a tag of a file (null: its first tag, or all of its frames when it has none).</summary>
    public AsepriteLook(AsepriteFile file, string tag = null) : base((file ?? throw new ArgumentNullException(nameof(file))).Image) => (File, Tag) = (file, tag);

    /// <summary>The drawing.</summary>
    public AsepriteFile File { get; }

    /// <summary>The tag played (null: the first one of the file).</summary>
    public string Tag { get; set; }

    /// <summary>The tag to play for an actor, instead of <see cref="Tag"/>: by its state, its health, how far Link is...</summary>
    public Func<Actor, string> TagOf { get; set; }

    /// <summary>The layers to show, by name (<see cref="AsepriteFile.ImageOf"/>); null: those shown in Aseprite.</summary>
    public string[] Layers
    {
        get => _layers;
        set
        {
            if (value != null)
                File.ImageOf(value);   // (a name that is not there is told now)
            _layers = value;
        }
    }

    /// <summary>Draws the frame of the tag for the time the actor has played it.</summary>
    public override void Draw(Actor actor, int priority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        Image = Layers == null ? File.Image : File.ImageOf(Layers);
        string asked = TagOf?.Invoke(actor) ?? Tag;
        var (tag, mirrored) = Find(asked, actor.Facing);
        if (tag == null && asked != null)
            throw new ArgumentException($"{System.IO.Path.GetFileName(File.Path)} has no tag \"{asked}\"");
        var playing = _playing.GetOrCreateValue(actor);
        long now = ModHooks.Frame;
        // (what the mod asked: a turn to another side goes on where it is)
        if (playing.Tag != (asked ?? "") || playing.Since > now)
            (playing.Tag, playing.Since) = (asked ?? "", now);
        int frame = FrameOf?.Invoke(actor) ?? (tag == null ? File.FrameAt(null, Time(now - playing.Since)) : tag.FrameAt(Time(now - playing.Since)));
        var body = File.Slice("body")?.Bounds;
        int x = body is { } b ? -b.X : 8 - File.Width / 2, y = body is { } o ? -o.Y : 16 - File.Height;
        if (mirrored && body is { } m)
            x = m.X + m.Width - File.Width;
        DrawFrame(actor, priority, frame, OffsetX + x, OffsetY + y, mirrored || MirrorWhenFacingLeft && actor.Facing == Facing.Left);
    }

    private static double Time(long frames) => frames * 1000.0 / 60;

    private (AsepriteTag Tag, bool Mirrored) Find(string name, Facing facing)
    {
        if (name != null && File.Tag(name) is { } alone)
            return (alone, false);
        string side = facing switch { Facing.Up => "up", Facing.Left => "left", Facing.Right => "right", _ => "down" };
        if (Side(name, side) is { } there)
            return (there, false);
        if (facing is Facing.Left or Facing.Right && Side(name, facing == Facing.Left ? "right" : "left") is { } other)
            return (other, true);
        // (a side that is not drawn: another one)
        return ((Side(name, "down") ?? Side(name, "right") ?? Side(name, "left") ?? Side(name, "up")) is { } any ? any
            : name == null && File.Tags.Count > 0 ? File.Tags[0] : null, false);
    }

    private AsepriteTag Side(string name, string side) =>
        name == null ? File.Tag(side) : File.Tag($"{name}-{side}") ?? File.Tag($"{name}_{side}") ?? File.Tag($"{name} {side}") ?? File.Tag($"{name}.{side}");
}
