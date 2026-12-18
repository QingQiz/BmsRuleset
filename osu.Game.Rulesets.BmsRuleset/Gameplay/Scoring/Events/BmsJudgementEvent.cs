using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Common;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Events;

public enum BmsTimingObservationKind
{
    Note,
    LongNoteHead,
    LongNoteTail,
}

/// <param name="Kind">Note or hold endpoint represented in timing statistics.</param>
/// <param name="ExpectedTime">Original chart time in milliseconds.</param>
/// <param name="ActualTime">Song time in milliseconds for ordering observations and matching replay input.</param>
/// <param name="GameplayRate">Playback multiplier, or null when unavailable.</param>
/// <param name="Result">Grade associated with this timing sample.</param>
public readonly record struct BmsTimingObservation(
    BmsTimingObservationKind Kind,
    double ExpectedTime,
    double ActualTime,
    double? GameplayRate,
    HitResult Result)
{
    /// <summary>Signed error in engine microseconds. Null denotes an observation without a rule-supplied offset.</summary>
    internal long? EngineOffset { get; init; }

    /// <summary>Timing error in milliseconds, negative for early hits. Passive results keep their clock delta.</summary>
    public double TimeOffset => EngineOffset / 1000.0 ?? ActualTime - ExpectedTime;
}

public enum BmsJudgementSourceKind
{
    Note,
    LongNote,
    Landmine,
    EmptyInput,
    NonConsumingHit,
}

public readonly record struct BmsJudgementSource(
    double StartTime,
    int Column,
    BmsJudgementSourceKind Kind,
    double Duration = 0,
    double LandmineDamagePercent = 0)
{
    public double EndTime => StartTime + Duration;

    public bool IsScoring => Kind is BmsJudgementSourceKind.Note or BmsJudgementSourceKind.LongNote;

    public static BmsJudgementSource From(HitObject hitObject)
    {
        ArgumentNullException.ThrowIfNull(hitObject);

        return new BmsJudgementSource(
            hitObject.StartTime,
            hitObject is BmsHitObject bms ? bms.Column : 0,
            hitObject switch
            {
                BmsLandmine => BmsJudgementSourceKind.Landmine,
                BmsLongNote => BmsJudgementSourceKind.LongNote,
                BmsHitObject => BmsJudgementSourceKind.Note,
                _ => BmsJudgementSourceKind.EmptyInput,
            },
            hitObject is BmsLongNote longNote ? longNote.Duration : 0,
            hitObject is BmsLandmine landmine ? landmine.LandmineDamagePercent : 0);
    }
}

public sealed record BmsJudgementEvent
{
    /// <summary>Chart object or input responsible for this decision.</summary>
    public BmsJudgementSource Source { get; }

    /// <summary>Single scoring result, including when both hold endpoints are timed.</summary>
    public HitResult Result { get; }

    /// <summary>Whether to omit this decision from the penalty and timing projections.</summary>
    public bool SuppressPenalty { get; }

    /// <summary>Nonempty sequence in endpoint order. The last observation anchors the score.</summary>
    public ImmutableArray<BmsTimingObservation> TimingObservations { get; }

    internal static BmsJudgementEvent FromInput(GameplayEventKind kind, HitResult result, double expected, in BmsFrameContext frame)
    {
        var judgement = frame.EngineResult!.Event;
        var source = kind == GameplayEventKind.NonConsumingHit ? BmsJudgementSourceKind.NonConsumingHit : BmsJudgementSourceKind.EmptyInput;
        return new BmsJudgementEvent(new BmsJudgementSource(frame.SimulationTime, judgement.Lane, source), result,
            [new BmsTimingObservation(BmsTimingObservationKind.Note, expected, frame.SimulationTime, frame.GameplayRate, result) { EngineOffset = judgement.Offset }]);
    }

    internal static BmsJudgementEvent FromNote(HitObject note, HitResult result, double time, double? rate, JudgementEvent judgement)
        => new(BmsJudgementSource.From(note), result,
            [new BmsTimingObservation(BmsTimingObservationKind.Note, note.GetEndTime(), time, rate, result) { EngineOffset = judgement.Offset }],
            judgement.SuppressPenalty);

    internal static BmsJudgementEvent FromHold(BmsJudgementSource source, HitResult result,
                                               IReadOnlyList<BmsLongNoteEndpointResult> endpoints, bool suppressPenalty)
    {
        var observations = ImmutableArray.CreateBuilder<BmsTimingObservation>(endpoints.Count);
        for (var i = 0; i < endpoints.Count; i++)
        {
            var endpoint = endpoints[i];
            var kind = endpoint.Kind == BmsLongNoteEndpointKind.Head ? BmsTimingObservationKind.LongNoteHead : BmsTimingObservationKind.LongNoteTail;
            observations.Add(new BmsTimingObservation(kind, endpoint.ExpectedTime, endpoint.EventTime, endpoint.GameplayRate, endpoint.Result)
            {
                EngineOffset = endpoint.EngineOffset,
            });
        }

        return new BmsJudgementEvent(source, result, observations.MoveToImmutable(), suppressPenalty);
    }

    public BmsJudgementEvent(
        BmsJudgementSource source,
        HitResult result,
        ImmutableArray<BmsTimingObservation> timingObservations,
        bool suppressPenalty = false)
    {
        if (timingObservations.IsDefaultOrEmpty)
            throw new ArgumentException(@"At least one timing observation is required.", nameof(timingObservations));

        Source = source;
        Result = result;
        SuppressPenalty = suppressPenalty;

        TimingObservations = timingObservations;
    }
}
