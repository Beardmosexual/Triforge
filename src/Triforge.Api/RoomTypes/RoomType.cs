using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Modding;

namespace Triforge.Api;

/// <summary>Named values: a room type's settings, or what one keeps while it plays. Numbers, texts, lists... anything that can be written as JSON.</summary>
public sealed class RoomValues : ModValues
{
    private protected override void Changed() { }

    internal void Give(IEnumerable<(string Name, object Value)> values)
    {
        foreach (var (name, value) in values)
            Set(name, value is WaveSet w ? w.FullId : value);
    }

    internal void Fill(RoomValues from)
    {
        foreach (var (k, v) in from.Values)
            Values[k] = v;
    }

    internal IEnumerable<string> Names => Values.Keys;
    internal Dictionary<string, System.Text.Json.JsonElement> Keep() => new(Values);
    internal void PutBack(Dictionary<string, System.Text.Json.JsonElement> kept)
    {
        Values.Clear();
        foreach (var (k, v) in kept ?? new())
            Values[k] = v;
    }

    internal void Clear() => Values.Clear();
}

/// <summary>
/// A kind of room (<see cref="ModContext.AddRoomType"/>): when it starts, when it is won or lost, and what happens in it. Any room may have one or
/// several (<see cref="Room.Types"/>), each with settings of its own; the ready ones are in <c>Game.RoomTypes</c>.
/// <code>
/// var collect = ctx.AddRoomType("collect");
/// collect.Name = "Get rich";
/// collect.Settings.Set("rupees", 50);
/// collect.Started = part => part.Data.Set("before", Game.Link.Rupees);
/// collect.ReachedWhen = part => Game.Link.Rupees >= part.Data.Get("before", 0) + part.Get("rupees", 50);
/// Game.World.Rooms[RoomId.LinksHouse].Types.Add(collect, ("rupees", 20));
/// </code>
/// </summary>
public sealed class RoomType
{
    internal RoomType(Mod mod, string id) => (Mod, Id, Name) = (mod, id, id);

    /// <summary>The mod that added it; null for the ready ones.</summary>
    public Mod Mod { get; }
    /// <summary>Its name among the mod's.</summary>
    public string Id { get; }
    /// <summary>Its name among all: "MyMod.collect"; a ready one's id alone.</summary>
    public string FullId => Mod == null ? Id : $"{Mod.Id}.{Id}";
    /// <summary>A name to show; its id until one is given.</summary>
    public string Name { get; set; }

    /// <summary>Its settings and what they are in a room that does not say.</summary>
    public RoomValues Settings { get; } = new();

    /// <summary>
    /// Other types that come with it, with these settings; a room's own settings for this one go to them too. A type may be nothing but others put together:
    /// <c>siege.With(Game.RoomTypes.Survive, ("seconds", 90)).With(Game.RoomTypes.FallingFloor)</c>.
    /// </summary>
    public RoomType With(RoomType other, params (string Name, object Value)[] settings)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (other == this || other.All().Contains(this))
            throw new ArgumentException("a type cannot come with itself", nameof(other));
        var its = new RoomValues();
        its.Give(settings);
        Included.Add((other, its));
        return this;
    }

    internal readonly List<(RoomType Type, RoomValues Settings)> Included = new();
    internal IEnumerable<RoomType> All() => Included.SelectMany(i => i.Type.All()).Prepend(this);

    /// <summary>The room's shutter doors shut as it starts, and shut again when it starts over. They open once the room is won in any case.</summary>
    public bool ShutsDoors { get; set; }
    /// <summary>The room's chests stay hidden until it is won (not in rooms joined into one, nor where the room has two tags of its own).</summary>
    public bool HidesChests { get; set; }

    /// <summary>When the room may start; null: once Link has taken a step or two in it.</summary>
    public Func<RoomPart, bool> StartsWhen { get; set; }
    /// <summary>Its goal: true once it is reached, asked each frame. The room is won when the goals of all its types are. Null: it has none, it only goes on while the others do.</summary>
    public Func<RoomPart, bool> ReachedWhen { get; set; }
    /// <summary>True: the room is lost, asked each frame before the goals. Null: it cannot be lost by this.</summary>
    public Func<RoomPart, bool> LostWhen { get; set; }
    /// <summary>The frames left on its clock, for a picture to show; null, or gives null: it has none.</summary>
    public Func<RoomPart, int?> TimeLeft { get; set; }

    /// <summary>Link came into the room, it has not started yet.</summary>
    public Action<RoomPart> Entered { get; set; }
    /// <summary>It starts, or starts over.</summary>
    public Action<RoomPart> Started { get; set; }
    /// <summary>Each frame it goes on (not during texts, menus or doors).</summary>
    public Action<RoomPart> Updated { get; set; }
    /// <summary>It is over, won or lost, or Link leaves in the middle: what it put there is taken away.</summary>
    public Action<RoomPart> Ended { get; set; }
    /// <summary>The room is won.</summary>
    public Action<RoomPart> Won { get; set; }
    /// <summary>The room is lost.</summary>
    public Action<RoomPart> Lost { get; set; }

    /// <summary>Its full id.</summary>
    public override string ToString() => FullId;
}

/// <summary>What a room does once it is lost (<see cref="RoomTypeList.WhenLost"/>).</summary>
public enum RoomLoss
{
    /// <summary>It starts over after two seconds, its floor whole again.</summary>
    StartOver,
    /// <summary>It stays lost until Link comes in again.</summary>
    StayLost,
}

/// <summary>The types of a room (<see cref="Room.Types"/>), each with its settings there.</summary>
public sealed class RoomTypeList : IEnumerable<RoomType>
{
    private readonly List<(RoomType Type, RoomValues Settings)> _list = new();

    internal RoomTypeList() { }

    /// <summary>Gives the room a type, with settings different from the type's own. Gives the list back, for the next.</summary>
    public RoomTypeList Add(RoomType type, params (string Name, object Value)[] settings)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(settings);
        var its = new RoomValues();
        its.Give(settings);
        _list.Add((type, its));
        RoomPlayRunner.Install();
        return this;
    }

    internal void Add(RoomType type, RoomValues settings)
    {
        _list.Add((type, settings));
        RoomPlayRunner.Install();
    }

    /// <summary>Takes a type away; true: the room had it.</summary>
    public bool Remove(RoomType type) => _list.RemoveAll(t => t.Type == type) > 0;
    /// <summary>Takes them all away. A room being played goes on until Link leaves.</summary>
    public void Clear() => _list.Clear();
    /// <summary>How many it has.</summary>
    public int Count => _list.Count;

    /// <summary>Once won it stays won, in the game file played: its doors are open and its chests there when Link comes back. False: it is played each time.</summary>
    public bool Once { get; set; }
    /// <summary>What happens when it is lost.</summary>
    public RoomLoss WhenLost { get; set; }

    internal IReadOnlyList<(RoomType Type, RoomValues Settings)> Entries => _list;

    // Each type and those that come with it, their settings worked out: the type's own, then what it is included with, then the room's.
    internal List<RoomPart> Parts()
    {
        var parts = new List<RoomPart>();
        void Put(RoomType type, RoomValues given)
        {
            var its = new RoomValues();
            its.Fill(type.Settings);
            its.Fill(given);
            parts.Add(new RoomPart(type, its));
            foreach (var (other, with) in type.Included)
            {
                var theirs = new RoomValues();
                theirs.Fill(with);
                theirs.Fill(given);
                Put(other, theirs);
            }
        }
        foreach (var (type, settings) in _list)
            Put(type, settings);
        return parts;
    }

    /// <summary>The types.</summary>
    public IEnumerator<RoomType> GetEnumerator() => _list.Select(t => t.Type).ToList().GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
