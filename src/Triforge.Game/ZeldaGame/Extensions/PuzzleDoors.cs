using System;
using System.Collections.Generic;
using System.Linq;

namespace Triforge.ZeldaGame;

using static Ram;

// Coordinates use the room's 8px grid. A shutter is addressed by wall and
// position, never by the transient slot assigned during room loading.
internal sealed class DoorGroup
{
    public int Room { get; set; }
    public string Name { get; set; }
    public int Side { get; set; }
    public int Position { get; set; }
    public int Required { get; set; }
    // A stable identity survives renaming. Empty means momentary.
    public Guid CompletionId { get; set; }
    public int KeyType { get; set; }
    public int[] Inputs { get; set; }
    // Bits 0..11 = cell, 12 = lower floor, 13 = pressure switch, 14 = pushed block.
    internal bool Valid => KeyType is 0 or 0x1c or 0x1e && Room >= 0 && Side is >= 0 and < 4 && Position is >= 0 and < 12 &&
        Inputs is { Length: > 0 and <= 512 } && Required > 0 && Required <= Inputs.Length &&
        Inputs.All(i => i >= 0 && i < 24576 && (i & 63) < 63 && (i & 4095) < 4032) && Inputs.Distinct().Count() == Inputs.Length;
}

public static partial class Dungeon
{
    private static Dictionary<int, DoorGroup[]> puzzleDoors;
    private static Func<Guid,bool> solved;
    private static Action<Guid> remember;
    private static readonly Dictionary<int,int> blockOrigins = new();
    private static readonly HashSet<int> pushedBlocks = new();
    internal static void ClearPuzzleBlocks()
    {
        blockOrigins.Clear();
        pushedBlocks.Clear();
    }

    internal static void SetPuzzleDoors(List<DoorGroup> groups, Func<Guid,bool> read = null, Action<Guid> write = null)
    {
        solved = read;
        remember = write;
        puzzleDoors = groups?.Where(g => g?.Valid == true).GroupBy(g => g.Room)
            .ToDictionary(r => r.Key, r => r.GroupBy(g => (g.Side, g.Position)).Where(x => x.Count() == 1).Select(x => x.First()).ToArray());
    }

    private static DoorGroup[] CurrentGroups() =>
        puzzleDoors != null && !DungBigRoom.Active && puzzleDoors.TryGetValue(dungeon_room_index, out var groups) ? groups : null;

    internal static int GroupSlot(DoorGroup group)
    {
        var positions = group.Side switch
        {
            0 => kDoorPositionToTilemapOffs_Up,
            1 => kDoorPositionToTilemapOffs_Down,
            2 => kDoorPositionToTilemapOffs_Left,
            _ => kDoorPositionToTilemapOffs_Right
        };
        int end = RoomStore.AllDoors(dungeon_room_index) ? Math.Max(8, DoorSlots.NextTwin) : 8;
        for (int j = 0; j < end; j++)
        {
            int type = Get_door_type_and_slot(j) & 0xfe;
            if (group.KeyType != 0 ? type != group.KeyType : type is not (kDoorType_Shutter or kDoorType_ShuttersTwoWay)) continue;
            if ((Get_dung_door_direction(j) & 3) == group.Side && (Get_dung_door_tilemap_address(j) & 0x1fff) == positions[group.Position])
                return j;
        }
        return -1;
    }

    private static bool OwnedShutter(int slot)
    {
        var groups = CurrentGroups();
        if (groups == null) return false;
        foreach (var g in groups)
        {
            int j = GroupSlot(g);
            if (j >= 0 && (slot == j || slot == DoorTwin(j))) return true;
        }
        return false;
    }

    private static bool ConditionMet(DoorGroup group)
    {
        var id = group.CompletionId;
        if (id != Guid.Empty && solved?.Invoke(id) == true) return true;
        if (!GroupActive(group)) return false;
        if (id != Guid.Empty) remember?.Invoke(id);
        return true;
    }

    // Gate entry into the native lock handler. The game retains key use,
    // unlock animation, counterpart updates and the opened-door save bits.
    internal static bool PuzzleAllowsKey(int slot)
    {
        var groups = CurrentGroups();
        if (groups != null)
            foreach (var g in groups)
            {
                if (g.KeyType == 0) continue;
                int j = GroupSlot(g);
                if (j >= 0 && (slot == j || slot == DoorTwin(j))) return ConditionMet(g);
            }
        return true;
    }

    internal static bool GroupActive(DoorGroup group)
    {
        int count = 0;
        foreach (int key in group.Inputs)
        {
            int pos = key & 8191;
            bool on = false;
            if ((key & 16384) != 0) on = pushedBlocks.Contains(pos);
            else if ((key & 8192) != 0)
            {
                // Same four foot probes as RoomTag_MaybeCheckShutters, without
                // touching the scratch register used by the room's other rules.
                int p = RoomTag_GetTilemapCoords();
                int attr = DungAttrWord(pos);
                on = (pos == p || pos == p + 1 || pos == p + 64 || pos == p + 65)
                    && (attr == 0x2323 || attr == 0x2424) && DungAttrWord(pos + 64) == attr;
            }
            else
            {
                for (int i = dung_index_of_torches_start >> 1; i < ObjectSlots.Used; i++)
                {
                    int raw = Get_dung_object_tilemap_pos(i);
                    if (((raw >> 1) & 4095 | (raw & 0x4000) >> 2) == pos && (raw & 0x8000) != 0) { on = true; break; }
                }
            }
            if (on && ++count >= group.Required) return true;
        }
        return false;
    }

    internal static bool GroupDoorOpen(int j) => DoorInclOpen(DoorBit(j, j & 7));

    private static bool InDoor(int slot)
    {
        int p = (Get_dung_door_tilemap_address(slot) & 0x1fff) >> 1;
        return Math.Abs((link_x_coord & 511) + 8 - ((p & 63) * 8 + 16)) < 26 &&
            Math.Abs((link_y_coord & 511) + 16 - ((p >> 6) * 8 + 16)) < 30;
    }

    // A single door and its inner-wall reverse face fit in one overlay upload.
    // Leave the upload buffer to existing animations whenever it is busy.
    internal static void UpdatePuzzleDoors()
    {
        var groups = CurrentGroups();
        if (groups == null || main_module_index != 7 || submodule_index != 0) return;
        bool busy = nmi_copy_packets_flag != 0 || nmi_disable_core_updates != 0;
        foreach (var g in groups)
        {
            int j = GroupSlot(g);
            if (j < 0) continue;
            bool open = ConditionMet(g);
            if (busy || g.KeyType != 0) continue;
            if (GroupDoorOpen(j) == open) continue;
            int twin = DoorTwin(j);
            if (!RoomStore.AllDoors(dungeon_room_index) && (g.Side is not (0 or 2) || g.Position < 6)) twin = -1;
            if (!open && (InDoor(j) || twin >= 0 && InDoor(twin))) continue;
            int bit = DoorBit(j, j & 7);
            if (open) SetDoorIncl(bit); else ClearDoorIncl(bit);
            var prior = door_open_closed_counter;
            var priorIdx = dung_cur_door_idx;
            var priorKey = dung_which_key_x2;
            door_open_closed_counter = (byte)(open ? 4 : 0);
            int offset = 0;
            void Redraw(int slot)
            {
                DrawShutterDoorSteps(slot);
                offset = Misc.Dungeon_PrepOverlayDma_nextPrep(offset, Get_dung_door_tilemap_address(slot));
                Dungeon_LoadToggleDoorAttr_OtherEntry(slot);
            }
            Redraw(j);
            if (twin >= 0)
            {
                if (!RoomStore.AllDoors(dungeon_room_index))
                {
                    if (open) SetDoorIncl(twin); else ClearDoorIncl(twin);
                }
                Redraw(twin);
            }
            door_open_closed_counter = prior;
            dung_cur_door_idx = priorIdx;
            dung_which_key_x2 = priorKey;
            sound_effect_2 = (byte)(open ? 21 : 22);
            nmi_disable_core_updates = nmi_copy_packets_flag = 1;
            busy = true;
        }
    }
}