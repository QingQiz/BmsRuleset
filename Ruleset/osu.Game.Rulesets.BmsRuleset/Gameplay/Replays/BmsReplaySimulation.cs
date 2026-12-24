using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using RhythmEngine.Core;
using RhythmEngine.Hosting;
using RhythmEngine.Profiles.Bms;
using osu.Framework.Bindables;
using osu.Game.Beatmaps;
using osu.Game.Replays;
using osu.Game.Rulesets.Replays;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Gauge;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Events;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;
using osu.Game.Rulesets.BmsRuleset.IO.Input;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;

/// <summary>Stable input order and header shared by replay reconstruction and profile previews.</summary>
internal readonly record struct BmsReplayInput
{
    internal BmsReplayInput(Replay replay, IReadOnlyList<ReplayFrame>? orderedFrames = null)
    {
        Frames = orderedFrames ?? replay.Frames.OfType<BmsReplayFrame>().OrderBy(frame => frame.Time).ToArray();
        Algorithm = BmsReplayFrame.GetAlgorithm(replay);
        Complete = replay.HasReceivedAllFrames;
    }

    /// <summary>Original song times in milliseconds. Equal times preserve the recorded dispatch order.</summary>
    internal IReadOnlyList<ReplayFrame> Frames { get; }

    /// <summary>Candidate selection from the first recorded frame, before sorting.</summary>
    internal BmsJudgementAlgorithm Algorithm { get; }

    /// <summary>Whether the input stream has ended, including an aborted attempt.</summary>
    internal bool Complete { get; }
}

/// <param name="Score">Original score containing the recorded mod order, settings and seeds.</param>
/// <param name="Input">Validated logical inputs of the recorded attempt.</param>
/// <param name="Completed">Whether the original rules reached the end of the chart, including a failed final gauge.</param>
internal sealed record BmsReplaySource(ScoreInfo Score, BmsReplayInput Input, bool Completed);

/// <param name="Judgements">Scoring events in engine emission order.</param>
/// <param name="Gauges">Health samples in judgement order, empty for score-only consumers.</param>
/// <param name="FinalFrame">State after the recorded boundary or natural chart completion.</param>
/// <param name="EndingGauges">Final layered gauges for course inheritance, or null for single-health profiles.</param>
/// <param name="Input">Validated input reused when changing profile on the results screen.</param>
internal sealed record BmsReplayResult(
    IReadOnlyList<BmsJudgementEvent> Judgements,
    IReadOnlyList<GameplayHealthHistoryEvent> Gauges,
    SessionFrame FinalFrame,
    BmsGaugeSnapshot? EndingGauges,
    BmsReplayInput Input)
{
    /// <summary>Maximum score in the profile's own units.</summary>
    internal double MaximumScore => FinalFrame.MaximumScore;
}

internal static class BmsReplaySimulation
{
    internal static BmsReplayResult Run(BmsBeatmap beatmap, Replay replay, ScoreInfo source, CancellationToken cancellationToken = default,
                                        IReadOnlyList<BmsGaugeStateSnapshot>? courseGaugeStates = null, BmsGaugeProfileFamily? courseGaugeProfileFamily = null,
                                        Action<ScoreState>? onScore = null, bool captureHealthHistory = true)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var input = new BmsReplayInput(replay);
        if (!input.Complete || input.Frames.Count == 0 || input.Frames.Any(frame => !double.IsFinite(frame.Time)))
            throw new ArgumentException(@"A complete BMS input replay with finite timestamps is required.", nameof(replay));

        var mods = source.Mods.Select(mod => mod.DeepClone()).ToArray();
        var compiled = new BmsEngineChart(beatmap, GameplayProfile.FromMods(mods));
        var model = createHealth(beatmap, compiled.Profile, mods, courseGaugeStates, courseGaugeProfileFamily);
        return simulate(beatmap, input, mods, compiled, model, input.Frames[^1].Time, cancellationToken, onScore, captureHealthHistory);
    }

    internal static (ScoreInfo Score, BmsBeatmap Beatmap, BmsReplayResult Result) Preview(
        WorkingBeatmap workingBeatmap, BmsReplaySource original, IGameplayProfileMod? target, CancellationToken cancellationToken)
    {
        var (source, input, completed) = original;
        // Replace the profile in place: conversion order, branch decisions and shuffle seeds belong to the recording.
        var mods = new List<Mod>();
        foreach (var mod in source.Mods)
        {
            if (mod is not IGameplayProfileMod)
                mods.Add(mod.DeepClone());
            else if (target != null)
            {
                mods.Add(target.CreateInstance());
                target = null;
            }
        }

        if (target != null)
            mods.Add(target.CreateInstance());

        var score = new ScoreInfo(source.BeatmapInfo, source.Ruleset)
        {
            User = source.User,
            Date = source.Date,
            Mods = [.. GameplayProfile.ResolveModConflicts(mods)],
        };
        var beatmap = (BmsBeatmap)workingBeatmap.GetPlayableBeatmap(score.Ruleset, score.Mods, cancellationToken);
        if (beatmap.HitObjects.Count == 0)
            throw new InvalidOperationException("The selected profile removed all playable objects.");

        using var processor = new BmsScoreProcessor { Mods = { Value = score.Mods } };
        processor.ApplyBeatmap(beatmap);
        var compiled = processor.EngineChart;
        var model = createHealth(beatmap, compiled.Profile, score.Mods);
        // Stream completeness also includes aborted attempts. Only a finished chart can outlive its final recorded frame.
        var result = simulate(beatmap, input, score.Mods, compiled, model, completed ? null : input.Frames[^1].Time, cancellationToken);

        processor.ApplyEngineState(result.FinalFrame);
        score.Passed = result.FinalFrame.Cleared;
        if (score.Passed)
            processor.PopulateScore(score);
        else
            processor.FailScore(score);

        BmsModAutoGauge.ApplyReplayResult(score, result.EndingGauges);
        return (score, beatmap, result);
    }

    private static GameplayHealth createHealth(BmsBeatmap beatmap, GameplayProfile profile, IReadOnlyList<Mod> mods,
                                               IReadOnlyList<BmsGaugeStateSnapshot>? courseGaugeStates = null, BmsGaugeProfileFamily? courseGaugeProfileFamily = null)
    {
        var model = profile.CreateHealthModel(new BindableDouble());
        model.ApplyBeatmap(beatmap);
        BmsModGauge.ApplyReplayGauges(model, mods, courseGaugeStates, courseGaugeProfileFamily);
        return model;
    }

    private static BmsReplayResult simulate(BmsBeatmap beatmap, BmsReplayInput input, IReadOnlyList<Mod> mods, BmsEngineChart compiled,
                                            GameplayHealth model, double? targetTime, CancellationToken cancellationToken,
                                            Action<ScoreState>? onScore = null, bool captureHealthHistory = true)
    {
        var health = model.CreateConfiguration(compiled);
        var gauges = new List<GameplayHealthHistoryEvent>();
        ScoreState? lastScore = null;
        var output = new SimulationOutput(compiled, publishResult);
        SessionFrame finalFrame = null!;
        var engine = new BmsJudgementEngine(compiled, _ => output, _ => health, frame => finalFrame = frame);

        publishResult(0, compiled.Configuration.Score.InitialState, health.InitialState);
        AdvanceTo(beatmap, input, mods, engine, targetTime, null, cancellationToken);
        return new BmsReplayResult(output.Judgements, gauges, finalFrame, BmsGaugeSnapshot.Capture(health, finalFrame.Health), input);

        void publishResult(double time, ScoreState score, HealthState state)
        {
            // Publish in judgement order, not once more at every frame end or idle step.
            if (onScore != null && !ReferenceEquals(lastScore, score))
            {
                lastScore = score;
                onScore(score);
            }

            if (!captureHealthHistory)
                return;

            model.Apply(state);
            var cleared = health.EvaluateOutcome(new SessionOutcomeContext(true, state, score, compiled.Chart.ScorePlan)) == SessionOutcome.Cleared;
            gauges.Add(model.CaptureHistory(time, cleared));
        }
    }

    internal static void AdvanceTo(BmsBeatmap beatmap, BmsReplayInput input, IReadOnlyList<Mod> mods, BmsJudgementEngine engine,
                                   double? targetTime, Action<double>? updateClock, CancellationToken cancellationToken = default,
                                   BmsReplayPosition? resume = null)
    {
        var frames = input.Frames;
        var rates = mods.OfType<IApplicableToRate>().ToArray();
        var firstFrameTime = frames.Count > 0 ? frames[0].Time : 0;
        var compiled = engine.Compiled;
        var cadence = ReplayCadence.Create(compiled.Configuration.ReplayFrameInterval, beatmap.HitObjects.FirstOrDefault()?.StartTime - 2000 ?? 0, firstFrameTime);
        var startTime = cadence?.StartTime ?? resume?.Time ?? Math.Min(0, Math.Min(firstFrameTime, compiled.EarliestInputTime));
        var segment = new ReplaySimulation(inputs(), startTime, cadence, input.Complete, resume?.Time);
        engine.AdvanceReplay(segment, targetTime, input.Algorithm, frameAt, cancellationToken);
        if (targetTime is { } endTime)
            updateClock?.Invoke(endTime);

        BmsFrameContext frameAt(double eventTime)
        {
            updateClock?.Invoke(eventTime);
            var rate = 1.0;
            foreach (var mod in rates)
                rate = mod.ApplyToRate(eventTime, rate);
            return new BmsFrameContext(eventTime, rate);
        }

        IEnumerable<ReplayInputFrame> inputs()
        {
            var pressed = new HashSet<BmsAction>();
            var actions = new HashSet<BmsAction>();
            var next = 0;
            if (resume?.LastFrame is { } lastFrame)
            {
                next = findFrameIndex(frames, lastFrame) + 1;
                pressed.UnionWith(lastFrame.Actions);
            }

            var edges = ImmutableArray.CreateBuilder<InputEvent>();
            for (; next < frames.Count; next++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var frame = (BmsReplayFrame)frames[next];
                actions.Clear();
                foreach (var action in frame.Actions)
                    actions.Add(action);

                if (!pressed.SetEquals(actions))
                {
                    foreach (var action in pressed)
                    {
                        if (!actions.Contains(action))
                            add(action, false, frame.Time);
                    }

                    foreach (var action in actions)
                    {
                        if (!pressed.Contains(action))
                            add(action, true, frame.Time);
                    }

                    // An unchanged frame must retain the original press order for later releases.
                    (pressed, actions) = (actions, pressed);
                }

                if (next + 1 < frames.Count && frames[next + 1].Time == frame.Time)
                    continue;

                yield return new ReplayInputFrame(frame.Time, edges.ToImmutable());
                edges.Clear();
            }

            void add(BmsAction action, bool down, double time)
            {
                if (BmsKeyBindingConfiguration.ActionToColumn(action, compiled.Layout) is { } index && index < compiled.Chart.LaneCount)
                    edges.Add(new InputEvent(Time.FromMilliseconds(time), index, down, BmsKeyBindingConfiguration.IsReverseScratch(action) ? 1 : 0));
            }
        }
    }

    private static int findFrameIndex(IReadOnlyList<ReplayFrame> frames, BmsReplayFrame target)
    {
        var low = 0;
        var high = frames.Count;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (frames[middle].Time < target.Time)
                low = middle + 1;
            else
                high = middle;
        }

        // Advance from the exact edge already delivered, including multiple inputs at one time.
        for (var i = low; i < frames.Count && frames[i].Time == target.Time; i++)
        {
            if (ReferenceEquals(frames[i], target))
                return i;
        }

        return -1;
    }

    private sealed class SimulationOutput(BmsEngineChart compiled, Action<double, ScoreState, HealthState> record) : IBmsJudgementOutput
    {
        /// <summary>Settlements in engine emission order, before projecting the independent timing timeline.</summary>
        internal List<BmsJudgementEvent> Judgements { get; } = [];

        public void ApplyMainResult(BmsHitObject note, HitResult type, in BmsFrameContext frame, bool suppressPenalty)
        {
            Judgements.Add(BmsJudgementEvent.FromNote(note, type, frame.SimulationTime, frame.GameplayRate, frame.EngineResult!.Event));
            publish(frame, frame.SimulationTime);
        }

        public void ApplyMainResult(BmsLongNote note, HitResult type, IReadOnlyList<BmsLongNoteEndpointResult> endpoints, in BmsFrameContext frame, bool suppressPenalty)
        {
            Judgements.Add(BmsJudgementEvent.FromHold(BmsJudgementSource.From(note), type, endpoints, suppressPenalty));
            publish(frame, endpoints[^1].ApplicationTime);
        }

        public void ApplySyntheticEndpoint(BmsLongNoteEndpointResult endpoint, in BmsFrameContext frame, bool suppressPenalty)
        {
            // Independently scored tails have a note-shaped source in historical HitEvents.
            var source = new BmsJudgementSource(endpoint.ExpectedTime, endpoint.Source.Column, BmsJudgementSourceKind.Note);
            Judgements.Add(BmsJudgementEvent.FromHold(source, endpoint.Result, [endpoint], suppressPenalty));
            publish(frame, endpoint.ApplicationTime);
        }

        public void ApplyBodyTick(in BmsFrameContext frame) => publish(frame, frame.SimulationTime);

        public void ApplyNonConsumingResult(BmsHitObject note, HitResult result, in BmsFrameContext frame)
        {
            var judgement = frame.EngineResult!.Event;
            Judgements.Add(BmsJudgementEvent.FromInput(compiled.Rules.EventKind(judgement), result, note.StartTime, frame));
            publish(frame, frame.SimulationTime);
        }

        private void publish(in BmsFrameContext frame, double time)
        {
            var result = frame.EngineResult!;
            record(time, result.Score, result.Health);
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
}
