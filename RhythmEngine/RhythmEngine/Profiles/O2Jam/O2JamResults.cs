using RhythmEngine.Core;

namespace RhythmEngine.Profiles.O2Jam;

/// <summary>Result identities emitted and consumed by the O2Jam profiles; ordering and scoring remain configured.</summary>
public static class O2JamResults
{
    /// <summary>The highest judgement tier, awarded inside the tightest timing window or by a pill in the 3.38 profile.</summary>
    public static readonly ResultId COOL = new("cool");

    /// <summary>The second judgement tier, awarded outside the COOL window and within the GOOD window, or by a pill in the Open2Jam profile.</summary>
    public static readonly ResultId GOOD = new("good");

    /// <summary>The lowest hit tier before any pill upgrade.</summary>
    public static readonly ResultId BAD = new("bad");

    /// <summary>A missed tap, hold head, or hold tail.</summary>
    public static readonly ResultId MISS = new("miss");
}
