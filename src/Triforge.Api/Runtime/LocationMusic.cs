using System;
using System.Collections.Generic;
using Triforge.Api;
using Triforge.ZeldaGame;

namespace Triforge.Modding;

// Only persistent songs from the two banks the entrance loader supports.
// A missing choice leaves the door's original song and volume command intact.
internal static class LocationMusic
{
    internal static readonly MusicTrack[] Indoor =
    [
        MusicTrack.Kakariko, MusicTrack.Shop, MusicTrack.Sanctuary, MusicTrack.HyruleCastle,
        MusicTrack.Cave, MusicTrack.FairyFountain, MusicTrack.SecretWay, MusicTrack.LightWorldDungeon,
        MusicTrack.DarkWorldDungeon, MusicTrack.FortuneTeller
    ];

    private static readonly Dictionary<int,MusicTrack> Tracks=new();
    private static int _fighting=-1;
    internal static bool Any=>Tracks.Count!=0;

    internal static void Load(RoomBook book)
    {
        Tracks.Clear();
        _fighting=-1;
        if(book==null)return;
        foreach(var r in book.Rooms)
            if(Array.IndexOf(Indoor,(MusicTrack)r.Music)>=0)Tracks[r.Id]=(MusicTrack)r.Music;
    }

    internal static MusicTrack? Choose(int room,bool liveGuardian)=>
        Tracks.TryGetValue(room,out var song)?liveGuardian?MusicTrack.Boss:song:null;

    internal static MusicTrack? Entrance(int room)=>Choose(room,RoomBook.ActiveGuardian(room));

    // A direct room-to-room transfer or a crossing on foot can skip the
    // entrance loader. Never leave the outdoor bank loaded for a dungeon cue.
    internal static bool OutdoorBank(MusicTrack song)=>song is MusicTrack.Shop or MusicTrack.Kakariko;

    // Deluxe indexes its regional tracks by area and its dungeons by
    // entrance. A custom field has its own local origin and each generated
    // door is outside the original entrance table.
    internal static int OriginalPlace(MusicTrack cue,bool night)=>cue switch
    {
        MusicTrack.LightWorld=>(int)AreaId.CastleSouthField,
        MusicTrack.Kakariko=>(int)AreaId.Kakariko,
        MusicTrack.LostWoods=>(int)AreaId.LostWoods,
        MusicTrack.DarkWorld=>(int)AreaId.CastleSouthField|0x40,
        MusicTrack.DeathMountain=>(int)(night?AreaId.DarkDeathMountainWest:AreaId.DeathMountainWest),
        MusicTrack.HyruleCastle=>(int)EntranceId.HyruleCastleMain,
        MusicTrack.LightWorldDungeon=>(int)EntranceId.DesertPalaceMain,
        MusicTrack.Cave=>(int)EntranceId.OldMansCaveUpper,
        MusicTrack.DarkWorldDungeon=>(int)EntranceId.PalaceOfDarkness,
        MusicTrack.FortuneTeller=>(int)EntranceId.FortuneTeller1,
        MusicTrack.FairyFountain=>(int)EntranceId.FairyCave1,
        _=>-1
    };

    internal static int PackLocation(MusicTrack track)
    {
        if(Game.Memory.player_is_indoors!=0)
            return Tracks.GetValueOrDefault(Game.Memory.dungeon_room_index)==track?OriginalPlace(track,false):-1;
        var map=WorldBook.VisitedField(WorldBook.MapOf(Game.World.ModWorlds.Current));
        return map!=null && map.Music==(int)track?OriginalPlace(track,map.Campaign?.Dark==true || map.Look>=0x40):-1;
    }

    internal static bool MayStart(int requested,int pending,bool file,bool playing)=>
        requested>0 && !file && !playing && (pending==0 || pending==requested);

    internal static void Arrive(BookMap field,int room,bool changed)
    {
        if(!changed && (_fighting<0 || _fighting!=room || RoomBook.ActiveGuardian(room)))return;
        bool victory=!changed;
        _fighting=-1;
        MusicTrack? song=room>=0?Entrance(room):field is {Music:>0}?(MusicTrack)field.Music:null;
        if(song is not {} cue)return;
        if(room>=0 && cue==MusicTrack.Boss)_fighting=room;
        // Give the native victory sequence or a script first refusal. If the
        // guardian died silently, release the battle loop into the room theme.
        if(victory && !Audio.ZeldaIsPlayingMusicTrack((byte)MusicTrack.Boss))return;
        int pending=Game.Memory.music_control;
        if(pending>0 && pending<0xf0 && Audio.ZeldaIsPlayingMusicTrack((byte)pending))pending=0;
        if(!MayStart((int)cue,pending,MapEventRunner.Instance.HasMusicFile,Audio.ZeldaIsPlayingMusicTrack((byte)cue)))return;
        if(room>=0 && OutdoorBank(cue)!=(Game.Memory.flag_which_music_type==0))
        {
            byte previous=Game.Memory.queued_music_control;
            Game.Memory.queued_music_control=(byte)cue;
            try { Triforge.ZeldaGame.Dungeon.Dungeon_LoadSongBankIfNeeded(); }
            finally { Game.Memory.queued_music_control=previous; }
        }
        Game.Sound.PlayMusic(cue);
    }
}
