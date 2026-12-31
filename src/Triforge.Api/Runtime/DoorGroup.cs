using System;
using System.Collections.Generic;
using System.Linq;

namespace Triforge.Api;

// Coordinates use the room's 8px grid. A shutter is addressed by wall and
// position, never by the transient slot assigned during room loading.
/// <summary>A Story Studio door, its required inputs and optional saved identity.</summary>
public sealed class DoorGroup
{
    public int Room { get; set; }
    public string Name { get; set; }
    public int Side { get; set; }
    public int Position { get; set; }
    public int Required { get; set; }
    // A stable identity survives renaming. Empty means momentary.
    public Guid CompletionId { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string PuzzleId => CompletionId == Guid.Empty ? $"gd:{Room}:{Side}:{Position}" : CompletionId.ToString("N");
    public bool WeightedPlates { get; set; }
    public int KeyType { get; set; }
    public int[] Inputs { get; set; }
    // Bits 0..11 = cell, 12 = lower floor, 13 = pressure switch, 14 = pushed block.
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Valid => KeyType is 0 or 0x1c or 0x1e && Room >= 0 && Side is >= 0 and < 4 && Position is >= 0 and < 12 &&
        Inputs is { Length: > 0 and <= 512 } && Required > 0 && Required <= Inputs.Length &&
        Inputs.All(i => i >= 0 && i < 24576 && (i & 63) < 63 && (i & 4095) < 4032) && Inputs.Distinct().Count() == Inputs.Length;
}
