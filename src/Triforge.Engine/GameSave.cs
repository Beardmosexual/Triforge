using System;
using Triforge.ZeldaGame;
using static Triforge.ZeldaGame.Ram;

namespace Triforge.Engine;

/// <summary>
/// Saving the game file while playing (Escape menu SAVE). The original only saves on "save and quit" or after a
/// death, through Death_Func15 which also resets Link; here only its steps that store progress are kept (room
/// flags of the current dungeon room, the dungeon's keys), then SaveGameFile writes the slot like the original. The
/// file starts again as after a save and quit: in the Light World until Agahnim is beaten, without the followers who
/// leave Link then, with the hearts he comes back with; the game going on keeps them all.
/// </summary>
public static class GameSave
{
    // The mod layer owns generated campaigns and per-slot event and dungeon data.
    internal static Func<bool> InGeneratedQuest;
    internal static Func<int, bool> HasUnsavedFileData;

    /// <summary>A game file is being played, outside of a transition (module 11: the special areas, as Zora's Domain).</summary>
    public static bool CanSave()
    {
        int mod = main_module_index == 14 ? saved_module_for_menu : main_module_index;
        bool idle = main_module_index == 14 || submodule_index == 0;
        return (mod == 7 || mod == 9 || mod == 11) && idle && (srm_var1 >> 1) is >= 1 and <= 3
            && (sram_progress_indicator != 0 || InGeneratedQuest?.Invoke() == true);
    }

    /// <summary>The played game file has changed since it was last saved (native save area, map events or dungeon inventory).</summary>
    public static bool HasUnsavedProgress()
    {
        if (!CanSave())
            return false;
        int file = srm_var1 >> 1;
        if (HasUnsavedFileData?.Invoke(file) == true)
            return true;
        int offs = (file - 1) * 0x500;
        return AsWritten(() =>
        {
            var current = g_ram.AsSpan(save_dung_info_offset, 0x4fe);
            var saved = ZeldaRtl.Env.sram.AsSpan(offs, 0x4fe);
            if (current.SequenceEqual(saved))
                return false;
            // A quest reloads on the field with no local key counter. The saved dungeon count
            // still lives in DungeonStore. Ignore only that HUD byte, never universal keys.
            const int counter = 0xF36F - save_dung_info_offset; // Ram.link_num_keys
            return player_is_indoors != 0 || link_num_keys != 0xff || GameHost.Items.UniversalKeys
                || InGeneratedQuest?.Invoke() != true || !current[..counter].SequenceEqual(saved[..counter])
                || !current[(counter + 1)..].SequenceEqual(saved[(counter + 1)..]);
        });
    }

    public static void Save()
    {
        if (player_is_indoors != 0)
            Dungeon.Dungeon_FlagRoomData_Quadrants();
        // Custom dungeon IDs have a separate key store, outside the original key table.
        Dungeon.SaveDungeonKeys();
        AsWritten(() => { Messaging.SaveGameFile(); return true; });
    }

    // The world, the follower and the health as Death_Func15 leaves them in the file, during f; then as they are in play.
    private static bool AsWritten(Func<bool> f)
    {
        var (world, follower, health) = (savegame_is_darkworld, follower_indicator, link_health_current);
        if (!GameHost.StoryAnswer(GameHost.kStoryDarkWorldRespawn, sram_progress_indicator >= 3))
            savegame_is_darkworld = 0;
        if (follower is 6 or 9 or 10 or 13)
            follower_indicator = 0;
        link_health_current = Messaging.HealthAfterDeath();
        try { return f(); }
        finally { (savegame_is_darkworld, follower_indicator, link_health_current) = (world, follower, health); }
    }
}
