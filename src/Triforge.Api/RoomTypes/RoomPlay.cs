using System;
using System.Collections.Generic;
using System.Linq;

namespace Triforge.Api;

/// <summary>Where a room with room types is.</summary>
public enum RoomPlayState
{
    /// <summary>Link is in it, it has not started.</summary>
    Waiting,
    /// <summary>It goes on.</summary>
    Running,
    /// <summary>All its goals are reached.</summary>
    Won,
    /// <summary>It is lost.</summary>
    Lost,
}

/// <summary>One type at work in the room Link is in: its settings there and what it keeps. Saved states keep it.</summary>
public sealed class RoomPart
{
    internal RoomPart(RoomType type, RoomValues settings) => (Type, Settings) = (type, settings);

    /// <summary>Which type.</summary>
    public RoomType Type { get; }
    /// <summary>The room it is in.</summary>
    public RoomPlay Play { get; internal set; }
    /// <summary>Its settings in this room, the type's own where the room does not say.</summary>
    public RoomValues Settings { get; }
    /// <summary>What it keeps while it plays, in saved states too; emptied when it starts.</summary>
    public RoomValues Data { get; } = new();
    /// <summary>Its goal is reached.</summary>
    public bool Done { get; internal set; }
    /// <summary>Frames since it started.</summary>
    public int Time => Play.Time;
    /// <summary>How many times Link was hurt since it started.</summary>
    public int Hits => Play.Hits;

    /// <summary>A setting, or <paramref name="otherwise"/> when neither the room nor the type has it.</summary>
    public T Get<T>(string setting, T otherwise = default) => Settings.Get(setting, otherwise);

    /// <summary>The frames left on its clock; null: it has none.</summary>
    public int? TimeLeft => Type.TimeLeft?.Invoke(this) is { } left ? Math.Max(0, left) : null;

    /// <summary>Its type's full id.</summary>
    public override string ToString() => Type.FullId;
}

/// <summary>The room Link is in, played by its types (<see cref="RoomTypeRegistry.Playing"/>).</summary>
public sealed class RoomPlay
{
    internal readonly List<(int X, int Y, ushort[] Was)> Fallen = new(), Mending = new();
    internal bool Open, Shut, Show;        // asked for, done as soon as the game can
    internal int FromX, FromY;
    internal bool StartsNow;

    internal RoomPlay(Room room, List<RoomPart> parts)
    {
        (Room, Parts) = (room, parts);
        foreach (var p in parts)
            p.Play = this;
    }

    /// <summary>Which room.</summary>
    public Room Room { get; }
    /// <summary>Its types at work, those that come with others too.</summary>
    public IReadOnlyList<RoomPart> Parts { get; }
    /// <summary>Not started, going on, won or lost.</summary>
    public RoomPlayState State { get; internal set; }
    /// <summary>Frames since it started, or since it was won or lost.</summary>
    public int Time { get; internal set; }
    /// <summary>How many times Link was hurt since it started.</summary>
    public int Hits { get; internal set; }
    /// <summary>How many times it was started since Link came in.</summary>
    public int Tries { get; internal set; }

    /// <summary>The least time left on its types' clocks; null: none has one.</summary>
    public int? TimeLeft => State == RoomPlayState.Running ? Parts.Where(p => !p.Done).Min(p => p.TimeLeft) : null;

    /// <summary>The part of a type; null: the room has it not.</summary>
    public RoomPart Part(RoomType type) => Parts.FirstOrDefault(p => p.Type == type);

    /// <summary>Starts it now, not waiting for Link to walk in.</summary>
    public void Start() => RoomPlayRunner.Start(this);
    /// <summary>It is won now, whatever its goals.</summary>
    public void Win() => RoomPlayRunner.Win(this);
    /// <summary>It is lost now.</summary>
    public void Lose() => RoomPlayRunner.Lose(this);

    /// <summary>Its shutter doors open, as soon as the game can (nothing in a room without any).</summary>
    public void OpenDoors() => (Open, Shut) = (true, false);
    /// <summary>Its shutter doors shut.</summary>
    public void ShutDoors() => (Open, Shut) = (false, true);
    /// <summary>The chests a type kept hidden appear (<see cref="RoomType.HidesChests"/>).</summary>
    public void ShowChests() => Show = true;

    /// <summary>
    /// The floor falls away at a world pixel, 16 x 16 of it: what stands there falls. False: there is no whole floor, or it cannot be now. It is there
    /// again when the room starts over, or by <see cref="MendFloor"/>; and as always when Link comes back.
    /// </summary>
    public bool DropFloor(int x, int y) => RoomPlayRunner.Drop(this, x & ~7, y & ~7);
    /// <summary>The floor that fell away by <see cref="DropFloor"/> is put back, a piece each frame.</summary>
    public void MendFloor()
    {
        Mending.AddRange(Fallen);
        Fallen.Clear();
    }
    /// <summary>How many pieces of the floor are gone.</summary>
    public int FloorGone => Fallen.Count;

    /// <summary>The room and its state.</summary>
    public override string ToString() => $"{Room} {State}";
}

/// <summary>A room with room types started, was won or was lost (<see cref="EventHub.WorldEvents.RoomStarted"/>).</summary>
/// <param name="Play">The room as it is played.</param>
public readonly record struct RoomPlayArgs(RoomPlay Play);
