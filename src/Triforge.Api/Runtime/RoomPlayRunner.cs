using System;
using System.Collections.Generic;
using System.Linq;
using Triforge.Modding;
using Triforge.ZeldaGame;
using static Triforge.ZeldaGame.Ram;
using GameDungeon = Triforge.ZeldaGame.Dungeon;

namespace Triforge.Api;

/// <summary>The room Link is in, played by its types, frame by frame.</summary>
internal static class RoomPlayRunner
{
    private const string kWon = "Rooms.Won";
    private const int kStartOver = 120;

    private static bool s_installed;
    private static RoomPlay s_play;
    private static bool s_partChanged;
    private static bool s_openParts;   // a room is ready: the doors of a big room's other parts are to be opened (its parts are there a frame or two into play)
    private static readonly HashSet<int> s_nothingBelow = new();   // told once
    private static readonly HashSet<int> s_wonHere = new();   // the parts of the big room won since Link came in

    public static RoomPlay Current => s_play;

    // Some room has a type.
    public static void Install()
    {
        if (s_installed)
            return;
        s_installed = true;
        EventHub.Instance.World.RoomReady.Subscribe(_ =>
        {
            // (after a saved moment is loaded: the room is as it was played then)
            if (!ModHooks.SpritesAreBack || s_play == null || !WaveRunner.SameRoom(s_play.Room.Number, WorldRegistry.Instance.LoadedRoomNumber))
            {
                s_wonHere.Clear();
                Enter();
                s_openParts = true;
            }
        }, HandlerOrder.Late);
        // Another part of a big room, with types of its own: once the part played is not going on.
        EventHub.Instance.World.RoomChanged.Subscribe(_ => s_partChanged = true);
        EventHub.Instance.Player.Damaged.Subscribe(_ => { if (s_play is { State: RoomPlayState.Running } p) p.Hits++; });
        ModHost.World.ChestsHidden = room => TypesOf(room) is { } t && !IsWon(room, t) && !DungBigRoom.Active && RoomRegistry.Instance.BigRoomOf(room) == null
                                             && (Get_save_dung_info(room) & 0xf0) == 0   // (one is open: it was won, they are all there)
                                             && t.Entries.Any(e => e.Type.All().Any(x => x.HidesChests));
    }

    // Those of the room loaded, or of the game's room it stands for.
    private static RoomTypeList TypesOf(int room) =>
        new[] { room, RoomStore.PlayedAs(room) }.Select(r => WorldRegistry.Instance.Rooms[r].Types).FirstOrDefault(t => t.Count > 0);

    private static bool IsWon(int room, RoomTypeList types) => types.Once && ModLoader.CoreFileData.Get<int[]>(kWon)?.Contains(RoomStore.PlayedAs(room)) == true;

    private static void Enter()
    {
        Leave();
        int here = WorldRegistry.Instance.LoadedRoomNumber;
        if (here < 0 || TypesOf(here) is not { } types)
            return;
        var play = s_play = new RoomPlay(WorldRegistry.Instance.Rooms[here], types.Parts()) { FromX = link_x_coord, FromY = link_y_coord };
        if (IsWon(here, types) || s_wonHere.Contains(here))
        {
            play.State = RoomPlayState.Won;
            foreach (var p in play.Parts)
                p.Done = true;
            play.OpenDoors();
            return;
        }
        foreach (var p in play.Parts)
            Call(p, "Entered", p.Type.Entered);
    }

    private static void EnterPart()
    {
        if (!s_partChanged || s_play?.State == RoomPlayState.Running || !WaveRunner.Playing)
            return;
        s_partChanged = false;
        int here = WorldRegistry.Instance.LoadedRoomNumber;
        if (DungBigRoom.Active && s_play?.Room.Number != here && TypesOf(here) != null)
            Enter();
    }

    /// <summary>Only the part of a big room it is in is played (others have types too, or it is not the first): its doors, its enemies.</summary>
    private static bool IsOfPart(RoomPlay play) => DungBigRoom.Active &&
        (play.Room.Number != DungBigRoom.Head || DungBigRoom.ActiveParts.Any(r => r != DungBigRoom.Head && WorldRegistry.Instance.Rooms[r].Types.Count > 0));

    private static void Leave()
    {
        if (s_play is not { } play)
            return;
        s_play = null;
        if (play.State == RoomPlayState.Running)
            End(play);
    }

    private static void End(RoomPlay play)
    {
        ScoreRunner.Over(play.Room, play.State == RoomPlayState.Won);
        foreach (var p in play.Parts)
            Call(p, "Ended", p.Type.Ended);
    }

    public static void Start(RoomPlay play)
    {
        if (play != s_play || play.State == RoomPlayState.Running)
            return;
        (play.State, play.Time, play.Hits, play.StartsNow) = (RoomPlayState.Running, 0, 0, false);
        play.Tries++;
        play.MendFloor();
        foreach (var p in play.Parts)
        {
            p.Done = false;
            p.Data.Clear();
        }
        if (play.Parts.Any(p => p.Type.ShutsDoors))
            play.ShutDoors();
        foreach (var p in play.Parts)
            Call(p, "Started", p.Type.Started);
        ScoreRunner.With(play.Room.Scoring, play.Room, play.Room.Id.ToString());
        EventHub.Instance.World.RoomStarted.Raise(new RoomPlayArgs(play));
    }

    public static void Win(RoomPlay play)
    {
        if (play != s_play || play.State == RoomPlayState.Won)
            return;
        bool ran = play.State == RoomPlayState.Running;
        (play.State, play.Time) = (RoomPlayState.Won, 0);
        if (ran)
            End(play);
        if (TypesOf(play.Room.Number)?.Once == true)
        {
            int room = RoomStore.PlayedAs(play.Room.Number);
            var won = ModLoader.CoreFileData.Get<int[]>(kWon) ?? Array.Empty<int>();
            if (!won.Contains(room))
                ModLoader.CoreFileData.Set(kWon, won.Append(room).Order().ToArray());
        }
        if (DungBigRoom.Active)
            s_wonHere.Add(play.Room.Number);
        play.OpenDoors();
        play.ShowChests();
        foreach (var p in play.Parts)
            Call(p, "Won", p.Type.Won);
        EventHub.Instance.World.RoomWon.Raise(new RoomPlayArgs(play));
    }

    public static void Lose(RoomPlay play)
    {
        if (play != s_play || play.State != RoomPlayState.Running)
            return;
        (play.State, play.Time) = (RoomPlayState.Lost, 0);
        End(play);
        if (TypesOf(play.Room.Number)?.WhenLost != RoomLoss.StartOver)   // (it is over: Link can go)
            play.OpenDoors();
        foreach (var p in play.Parts)
            Call(p, "Lost", p.Type.Lost);
        EventHub.Instance.World.RoomLost.Raise(new RoomPlayArgs(play));
    }

    // The doors of a big room's parts whose types shut them let Link in: they shut when he starts there.
    private static void OpenParts()
    {
        if (!s_openParts || !WaveRunner.Playing || !DungBigRoom.Active && RoomRegistry.Instance.BigRoomOf(WorldRegistry.Instance.LoadedRoomNumber) != null)
            return;
        s_openParts = false;
        foreach (int part in DungBigRoom.ActiveParts)
            if (part != s_play?.Room.Number && TypesOf(part) is { } types && types.Entries.Any(e => e.Type.All().Any(t => t.ShutsDoors)))
                DungBigRoom.OrderShutters(part, false, true);
    }

    public static void AfterFrame()
    {
        OpenParts();
        EnterPart();
        if (s_play is not { } play)
            return;
        if (main_module_index is 0 or 1 || main_module_index is 7 or 9 && !WaveRunner.SameRoom(play.Room.Number, WorldRegistry.Instance.LoadedRoomNumber))
        {
            Leave();
            return;
        }
        if (!WaveRunner.Playing || link_health_current == 0)
            return;
        Do(play);
        if (submodule_index != 0)
            return;
        play.Time++;
        switch (play.State)
        {
            case RoomPlayState.Waiting when play.StartsNow || play.Parts.All(p => Starts(play, p)):
                Start(play);
                break;
            case RoomPlayState.Running:
                foreach (var p in play.Parts)
                    if (play.State == RoomPlayState.Running)
                        Call(p, "Updated", p.Type.Updated);
                if (play.State != RoomPlayState.Running)
                    return;   // (won or lost by a mod's code)
                if (play.Parts.Any(p => !p.Done && Asks(p, "LostWhen", p.Type.LostWhen)))
                {
                    Lose(play);
                    return;
                }
                foreach (var p in play.Parts)
                    p.Done |= p.Type.ReachedWhen != null && Asks(p, "ReachedWhen", p.Type.ReachedWhen);
                if (play.State == RoomPlayState.Running && play.Parts.Any(p => p.Type.ReachedWhen != null) && play.Parts.All(p => p.Done || p.Type.ReachedWhen == null))
                    Win(play);
                break;
            case RoomPlayState.Lost when play.Time >= kStartOver && TypesOf(play.Room.Number)?.WhenLost == RoomLoss.StartOver:
                (play.State, play.StartsNow) = (RoomPlayState.Waiting, play.Parts.All(p => p.Type.StartsWhen == null));
                break;
        }
    }

    private static bool Starts(RoomPlay play, RoomPart p) => p.Type.StartsWhen is { } when
        ? Asks(p, "StartsWhen", when)
        : play.StartsNow || play.Tries > 0 || is_standing_in_doorway == 0 && Math.Abs(link_x_coord - play.FromX) + Math.Abs(link_y_coord - play.FromY) >= 24;

    // What was asked of the room, one thing each frame, when the game has the time.
    private static void Do(RoomPlay play)
    {
        if (play.Mending.Count > 0)
        {
            var (x, y, was) = play.Mending[^1];
            play.Mending.RemoveAt(play.Mending.Count - 1);
            if (!DungBigRoom.Active || !DungBigRoom.PutBlock(x, y, was[0], was[1], was[2], was[3], (byte)was[4]))
                GameDungeon.MendFloor(x, y, was);
        }
        else if (play.Show)
        {
            play.Show = false;
            GameDungeon.ShowHiddenChests();
        }
        else if (play.Open || play.Shut)
        {
            bool open = play.Open;
            (play.Open, play.Shut) = (false, false);
            if (IsOfPart(play))
                DungBigRoom.OrderShutters(play.Room.Number, !open, false);
            else if (DungBigRoom.Active)
            {
                if (RoomRegistry.Instance.BigRoomOf(play.Room.Number) is { } big)
                    for (int n = 0; n < big.WidthRooms * big.HeightRooms; n++)
                        DungBigRoom.OrderShutters(big.TopLeftRoom + n % big.WidthRooms + n / big.WidthRooms * 16, !open, false);
            }
            else if (GameDungeon.HasShutters())
                EventWorld.Shutters(open);
        }
    }

    // ---- what the ready types ask

    /// <summary>No enemy of the room is left, nor a trap that brings some.</summary>
    public static bool IsClear()
    {
        int part = s_play is { } play && IsOfPart(play) ? play.Room.Number : -1;
        for (int k = 0; k < ActorTable.SlotCount; k++)
            if (sprite_state[k] != 0 && (sprite_flags4[k] & 0x40) == 0 && (part < 0 || DungBigRoom.PartOfSprite(k) == part))
                return false;
        return Triforge.ZeldaGame.Sprite.Sprite_CheckIfOverlordsClear();
    }

    /// <summary>The room's torches, in its list's order: their places in the engine's list of objects.</summary>
    public static List<int> Torches()
    {
        var list = new List<int>();
        for (int i = dung_index_of_torches_start >> 1; i < ObjectSlots.End; i++)
            if ((Get_dung_object_tilemap_pos(i) & 0x3fff) != 0)
                list.Add(i);
        return list;
    }

    public static int TorchNumber(int at) => at - (dung_index_of_torches_start >> 1);
    public static bool Burns(int at) => (Get_dung_object_tilemap_pos(at) & 0x8000) != 0;

    /// <summary>The 16 x 16 pixels at a place are floor, all of it, with nothing on it.</summary>
    public static bool IsWhole(int x, int y)
    {
        for (int n = 0; n < 4; n++)
            if (Get_dung_bg2_attr_table(((y + (n >> 1) * 8 & 0x1f8) << 3) + ((x + (n & 1) * 8 & 0x1f8) >> 3)) != 0)
                return false;
        return WalkMap.CanStand(new WalkMap.Walker(), x, y) && (!DungBigRoom.Active || DungBigRoom.Inside(x, y));
    }

    // Where a hole of the room leads to: a room below, or it hurts and gives Link back (else he would fall into room 0).
    private static bool HasBelow() => RoomStore.CurTravelHi[0] >= 0 || Get_dung_hdr_travel_destinations(0) != 0 || GameDungeon.Dungeon_IsPitThatHurtsPlayer();

    public static bool Drop(RoomPlay play, int x, int y)
    {
        if (play == s_play && !HasBelow())
        {
            if (s_nothingBelow.Add(play.Room.Number))
                ModLog.Write("api", $"{play.Room}: its floor cannot fall away, nothing is below it (RoomDefinition.PitsHurt, or a room its holes lead to)");
            return false;
        }
        if (play != s_play || !WaveRunner.Playing || !IsWhole(x, y) || GameDungeon.DropFloor(x, y) is not { } was)
            return false;
        play.Fallen.Add((x, y, was));
        return true;
    }

    // ---- a mod's code

    private static void Call(RoomPart p, string what, Action<RoomPart> call)
    {
        if (call == null)
            return;
        try { call(p); }
        catch (Exception ex) { ModLog.Error(p.Type.Mod, $"api: room type {p.Type} {what} in {p.Play.Room}", ex); }
    }

    private static bool Asks(RoomPart p, string what, Func<RoomPart, bool> ask)
    {
        bool answer = false;
        Call(p, what, ask == null ? null : x => answer = ask(x));
        return answer;
    }

    // ---- saved states

    internal sealed record KeptPart(string Type, bool Done, Dictionary<string, System.Text.Json.JsonElement> Settings, Dictionary<string, System.Text.Json.JsonElement> Data);
    internal sealed record Kept(int Room, int State, int Time, int Hits, int Tries, int FromX, int FromY, bool[] Asked, KeptPart[] Parts, int[][] Fallen, int[][] Mending, int[] WonHere = null);

    private static int[][] Pieces(List<(int X, int Y, ushort[] Was)> of) => of.Select(f => f.Was.Select(w => (int)w).Prepend(f.Y).Prepend(f.X).ToArray()).ToArray();
    private static IEnumerable<(int, int, ushort[])> Pieces(int[][] of) => of.Select(f => (f[0], f[1], f.Skip(2).Select(w => (ushort)w).ToArray()));

    public static Kept Keep() => s_play is not { } p ? null : new Kept(p.Room.Number, (int)p.State, p.Time, p.Hits, p.Tries, p.FromX, p.FromY, new[] { p.Open, p.Shut, p.Show, p.StartsNow },
        p.Parts.Select(x => new KeptPart(x.Type.FullId, x.Done, x.Settings.Keep(), x.Data.Keep())).ToArray(), Pieces(p.Fallen), Pieces(p.Mending),
        s_wonHere.Count == 0 ? null : s_wonHere.Order().ToArray());

    /// <summary>The room of a saved moment as it was played (null: it has none; it is entered, if it has types now).</summary>
    public static void PutBack(Kept k)
    {
        s_play = null;
        s_partChanged = s_openParts = false;
        s_wonHere.Clear();
        s_wonHere.UnionWith(k?.WonHere ?? Array.Empty<int>());
        if (k == null)
        {
            if (s_installed && main_module_index == 7)
                Enter();
            return;
        }
        var parts = new List<RoomPart>();
        foreach (var x in k.Parts)
            if (RoomTypeRegistry.Instance.Find(x.Type) is { } type)
            {
                var part = new RoomPart(type, new RoomValues()) { Done = x.Done };
                part.Settings.PutBack(x.Settings);
                part.Data.PutBack(x.Data);
                parts.Add(part);
            }
        var play = new RoomPlay(WorldRegistry.Instance.Rooms[k.Room], parts)
        {
            State = (RoomPlayState)k.State, Time = k.Time, Hits = k.Hits, Tries = k.Tries, FromX = k.FromX, FromY = k.FromY,
            Open = k.Asked[0], Shut = k.Asked[1], Show = k.Asked[2], StartsNow = k.Asked[3],
        };
        play.Fallen.AddRange(Pieces(k.Fallen));
        play.Mending.AddRange(Pieces(k.Mending));
        s_play = play;
        if (parts.Count == 0)   // (the mod of its types is off now: nothing to reach, Link is not shut in)
        {
            if (play.State == RoomPlayState.Running)
                play.OpenDoors();
            play.State = RoomPlayState.Won;
        }
    }
}
