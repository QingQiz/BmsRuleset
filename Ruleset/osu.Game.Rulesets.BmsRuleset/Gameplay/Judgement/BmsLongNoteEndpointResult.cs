using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;

public enum BmsLongNoteEndpointKind
{
    Head,
    Tail,
}

/// <param name="Source">Chart hold owning this endpoint.</param>
/// <param name="Kind">Head or tail to which the timing applies.</param>
/// <param name="ApplicationTime">Host settlement clock in song milliseconds, including any release grace.</param>
/// <param name="GameplayRate">Playback multiplier at settlement.</param>
/// <param name="Result">Timing grade of this endpoint, not necessarily the combined hold grade.</param>
public readonly record struct BmsLongNoteEndpointResult(
    BmsLongNote Source,
    BmsLongNoteEndpointKind Kind,
    double ApplicationTime,
    double GameplayRate,
    HitResult Result)
{
    /// <summary>Signed endpoint error in engine microseconds, or null for a settlement without timing.</summary>
    internal long? EngineOffset { get; init; }

    /// <summary>Original chart time of this endpoint in milliseconds.</summary>
    public double ExpectedTime => Kind == BmsLongNoteEndpointKind.Head ? Source.StartTime : Source.EndTime;

    /// <summary>Observation time in song milliseconds. A deferred release can precede its settlement.</summary>
    public double EventTime => EngineOffset.HasValue ? ExpectedTime + TimeOffset : ApplicationTime;

    /// <summary>Signed error in milliseconds, using the application clock only for untimed results.</summary>
    public double TimeOffset => EngineOffset / 1000.0 ?? ApplicationTime - ExpectedTime;
}
