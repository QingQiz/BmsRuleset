using System;
using System.Runtime.CompilerServices;
using osu.Game.Rulesets.Judgements;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Framework;

public class BmsJudgementResult(HitObject hitObject, Rulesets.Judgements.Judgement judgement) : JudgementResult(hitObject, judgement)
{
    // PMS still consumes a missed note after its earlier BAD/empty POOR, but must not
    // penalise it twice. Keep the framework result for completion and accuracy accounting.
    public bool SuppressPenalty { get; set; }

    internal RhythmEngine.Core.JudgementResult? EngineResult { get; set; }

    /// <summary>Simulation time in milliseconds, or null until the engine publishes a result.</summary>
    private double? eventTime;

    /// <summary>Time for BMS scoring in milliseconds, independent of the framework's rewind check.</summary>
    internal double EventTime => eventTime ?? getRawTime(this) ?? HitObject.GetEndTime();

    internal void RestoreFrameworkTime(double currentTime)
    {
        // A live tick can round up past the drawable clock. osu! would immediately revert that result.
        if (eventTime is { } time)
            setRawTime(this, Math.Min(time, currentTime));
    }

    internal void SetTiming(double time, double rate, double currentTime = double.PositiveInfinity)
    {
        eventTime = time;
        RestoreFrameworkTime(currentTime);
        setGameplayRate(this, rate);
    }

    internal void ResetForReplay()
    {
        Type = HitResult.None;
        eventTime = null;
        setRawTime(this, null);
        SuppressPenalty = false;
        EngineResult = null;
    }

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_RawTime")]
    private static extern double? getRawTime(JudgementResult result);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_RawTime")]
    private static extern void setRawTime(JudgementResult result, double? time);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_GameplayRate")]
    private static extern void setGameplayRate(JudgementResult result, double? rate);
}
