using RhythmEngine.Core;

namespace RhythmEngine.Profiles.Common;

/// <summary>Part identities shared by the built-in key-mode rules. Custom rules may declare additional parts.</summary>
public static class NoteParts
{
    /// <summary>Part identifier for a single tap judgement.</summary>
    public static readonly PartId TAP = new("tap");
    /// <summary>Part identifier for an empty press judgement outside the note's resolving window.</summary>
    public static readonly PartId EMPTY = new("empty");
    /// <summary>Part identifier for the start of a hold or a single note represented as a head.</summary>
    public static readonly PartId HEAD = new("head");
    /// <summary>Part identifier for a hold's sustained state and intermediate events such as ticks and drops.</summary>
    public static readonly PartId BODY = new("body");
    /// <summary>Part identifier for the end of a hold.</summary>
    public static readonly PartId TAIL = new("tail");
    /// <summary>Part identifier for a mine hit or avoidance.</summary>
    public static readonly PartId MINE = new("mine");
}
