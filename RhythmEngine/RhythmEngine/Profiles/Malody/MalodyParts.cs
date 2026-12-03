using RhythmEngine.Core;

namespace RhythmEngine.Profiles.Malody;

/// <summary>The unscored critical sub-count has its own identity alongside the ordinary note parts.</summary>
public static class MalodyParts
{
    /// <summary>Part identifier for a V 6.7.22 critical event emitted alongside a qualifying Best judgement.</summary>
    public static readonly PartId CRITICAL = new("critical");
}
