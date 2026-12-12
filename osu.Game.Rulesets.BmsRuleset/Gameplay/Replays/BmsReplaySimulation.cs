using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using RhythmEngine.Core;
using RhythmEngine.Hosting;
using RhythmEngine.Profiles.Bms;
using osu.Framework.Bindables;
using osu.Game.Replays;
using osu.Game.Rulesets.Replays;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Gauge;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Events;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;
using osu.Game.Rulesets.BmsRuleset.IO.Input;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;

internal static class BmsReplaySimulation
{
    internal static (IReadOnlyList<BmsJudgementEvent> Judgements, IReadOnlyList<GameplayHealthHistoryEvent> Gauges, double MaximumScore, BmsGaugeSnapshot? EndingGauges) Run(
        BmsBeatmap beatmap, Replay replay, ScoreInfo source, CancellationToken cancellationToken = default,
        IReadOnlyList<BmsGaugeStateSnapshot>? courseGaugeStates = null, BmsGaugeProfileFamily? courseGaugeProfileFamily = null,
        Action<ScoreState>? onScore = null, bool captureHealthHistory = true)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var frames = replay.Frames.OfType<BmsReplayFrame>().OrderBy(frame => frame.Time).ToArray();
        if (!replay.HasReceivedAllFrames || frames.Length == 0 || frames.Any(frame => !double.IsFinite(frame.Time)))
            throw new ArgumentException(@"A complete BMS input replay with finite timestamps is required.", nameof(replay));

        var mods = source.Mods.Select(mod => mod.DeepClone()).ToArray();

        var profile = GameplayProfile.FromMods(mods);
        var compiled = new BmsEngineChart(beatmap, profile);
        var model = profile.CreateHealthModel(new BindableDouble());
        model.ApplyBeatmap(beatmap);
        BmsModGauge.ApplyReplayGauges(model, mods, courseGaugeStates, courseGaugeProfileFamily);

        var health = model.CreateConfiguration(compiled);
        var gauges = new List<GameplayHealthHistoryEvent>();
        ScoreState? lastScore = null;
        var output = new SimulationOutput(compiled, publishResult);
        var finalHealth = health.InitialState;
        var engine = new BmsJudgementEngine(compiled, _ => output, _ => health, frame => finalHealth = frame.Health);

        publishResult(0, compiled.Configuration.Score.InitialState, health.InitialState);
        AdvanceTo(beatmap, replay, mods, engine, frames[^1].Time, null, cancellationToken, orderedFrames: frames);
        return (output.Judgements, gauges, compiled.MaximumScore, BmsGaugeSnapshot.Capture(health, finalHealth));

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

    internal static void AdvanceTo(BmsBeatmap beatmap, Replay replay, IReadOnlyList<Mod> mods, BmsJudgementEngine engine,
                                   double targetTime, Action<double>? updateClock, CancellationToken cancellationToken = default,
                                   BmsReplayPosition? resume = null, IReadOnlyList<ReplayFrame>? orderedFrames = null)
    {
        var frames = orderedFrames ?? replay.Frames.OfType<BmsReplayFrame>().OrderBy(frame => frame.Time).ToArray();
        var algorithm = BmsReplayFrame.GetAlgorithm(replay);
        var rates = mods.OfType<IApplicableToRate>().ToArray();
        var firstFrameTime = frames.Count > 0 ? frames[0].Time : 0;
        var compiled = engine.Compiled;
        var cadence = ReplayCadence.Create(compiled.Configuration.ReplayFrameInterval, beatmap.HitObjects.FirstOrDefault()?.StartTime - 2000 ?? 0, firstFrameTime);
        var startTime = cadence?.StartTime ?? resume?.Time ?? Math.Min(0, Math.Min(firstFrameTime, compiled.EarliestInputTime));
        var segment = new ReplaySimulation(inputs(), startTime, cadence, replay.HasReceivedAllFrames, resume?.Time);
        engine.AdvanceReplay(segment, targetTime, algorithm, frameAt, cancellationToken);
        updateClock?.Invoke(targetTime);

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
                var input = (BmsReplayFrame)frames[next];
                actions.Clear();
                foreach (var action in input.Actions)
                    actions.Add(action);

                edges.Clear();
                if (!pressed.SetEquals(actions))
                {
                    foreach (var action in pressed)
                    {
                        if (!actions.Contains(action))
                            add(action, false, input.Time);
                    }

                    foreach (var action in actions)
                    {
                        if (!pressed.Contains(action))
                            add(action, true, input.Time);
                    }

                    // An unchanged frame must retain the original press order for later releases.
                    (pressed, actions) = (actions, pressed);
                }

                // The engine owns the immutable batch, but the conversion buffer spans the whole replay.
                yield return new ReplayInputFrame(input.Time, edges.ToImmutable());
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
            Judgements.Add(BmsJudgementEvent.FromInput(compiled.Rules.EventKind(judgement), result, frame.SimulationTime, note.StartTime, judgement));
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
