using System;
using System.Text.Json;

namespace Triforge.Engine.Play;

/// <summary>
/// Where a game made for a benchmark begins: a place, and what Link carries. The game makes a new game file from it by itself
/// (Triforge.Modding.GameStarts), the same one every time, so nothing of the original game goes with the benchmark's file.
/// </summary>
/// <param name="Indoors">In a room, else in an area of the overworld.</param>
/// <param name="Place">The room's number, or the area's.</param>
/// <param name="X">Link's tile (16 pixels) in it.</param>
/// <param name="Y">Its row.</param>
/// <param name="Dark">On the Dark World's side.</param>
/// <param name="World">A mod's own world, by its full id; null: the game's.</param>
/// <param name="Items">What Link carries: the game file's bytes from <see cref="ItemsAt"/>.</param>
/// <param name="Story">How far the story is: the game file's bytes from <see cref="StoryAt"/>.</param>
public sealed record GameStart(bool Indoors, int Place, int X, int Y, bool Dark, string World, byte[] Items, byte[] Story)
{
    /// <summary>In a game file: Link's items, hearts, magic, rupees and keys (up to the name, which is not taken).</summary>
    public const int ItemsAt = 0x340, ItemsSize = 0x4c;
    /// <summary>In a game file: the story's progress, its flags, the map's marks, the starting point, and the flags after it.</summary>
    public const int StoryAt = 0x3c5, StorySize = 5;

    internal bool IsGood => Items is { Length: ItemsSize } && Story is { Length: StorySize } && Place is >= 0 and < 0x10000 && X is >= 0 and < 1024 && Y is >= 0 and < 1024;

    internal byte[] ToBytes() => JsonSerializer.SerializeToUtf8Bytes(this);
    internal static GameStart FromBytes(byte[] b) => JsonSerializer.Deserialize<GameStart>(b) is { IsGood: true } s ? s : null;
}
