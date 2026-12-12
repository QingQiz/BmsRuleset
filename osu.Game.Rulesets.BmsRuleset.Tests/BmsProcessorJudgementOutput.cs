#nullable enable
using System;
using System.Collections.Generic;
using RhythmEngine.Core;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Framework;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Tests;

/// <summary>Exercises real framework processors in tests without constructing a drawable playfield.</summary>
internal sealed class BmsProcessorJudgementOutput(BmsScoreProcessor score, BmsHealthProcessor health, Action<double> recordGauge) : IBmsJudgementOutput
{
    public void ApplyMainResult(BmsHitObject note, HitResult type, in BmsFrameContext frame, bool suppressPenalty)
        => apply(new BmsJudgementResult(note, note.CreateJudgement()) { Type = type, SuppressPenalty = suppressPenalty }, frame);

    public void ApplyMainResult(BmsLongNote note, HitResult type, IReadOnlyList<BmsLongNoteEndpointResult> endpoints, in BmsFrameContext frame, bool suppressPenalty)
        => apply(new BmsLongNoteJudgementResult(note, note.CreateJudgement(), endpoints) { Type = type, SuppressPenalty = suppressPenalty }, frame);

    private void apply(BmsJudgementResult result, in BmsFrameContext frame)
    {
        result.SetTiming(frame.SimulationTime, frame.GameplayRate);
        result.EngineResult = frame.EngineResult;
        score.ApplyResult(result);
        health.ApplyResult(result);
        recordGauge(result is BmsLongNoteJudgementResult longNoteResult
            ? longNoteResult.EndpointResults[^1].ApplicationTime
            : result.EventTime);
    }

    public void ApplySyntheticEndpoint(BmsLongNoteEndpointResult endpoint, in BmsFrameContext frame, bool suppressPenalty)
    {
        health.ApplyResult(score.ApplySyntheticLongNoteEndpoint(endpoint, suppressPenalty, frame.EngineResult!));
        // PMS releases apply after their grace period while retaining the key-up judgement time.
        recordGauge(endpoint.ApplicationTime);
    }

    public void ApplyBodyTick(in BmsFrameContext frame)
    {
        score.ApplyEngineScore(frame.EngineResult!.Score);
        health.ApplyEngineTick(frame.EngineResult);
        recordGauge(frame.SimulationTime);
    }

    public void ApplyNonConsumingResult(BmsHitObject note, HitResult result, in BmsFrameContext frame)
    {
        var engineResult = frame.EngineResult!;
        score.RegisterNonConsumingJudgement(result, frame.SimulationTime, note.StartTime, engineResult);
        health.ApplyEngineTick(engineResult);
        recordGauge(frame.SimulationTime);
    }

    public void PublishState(BmsLongNote note, NoteSnapshot state, in BmsFrameContext frame)
    {
    }

    public void PublishState(BmsLandmine note, in BmsLandmineState state, in BmsFrameContext frame)
    {
    }

    public void PlayKeySound(BmsHitObject note, KeySound sound)
    {
    }

    public void PlayLandmineSample(BmsLandmine note)
    {
    }
}
