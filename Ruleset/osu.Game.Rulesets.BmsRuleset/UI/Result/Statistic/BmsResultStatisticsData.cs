using RhythmEngine.Core;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using RhythmEngine.Profiles.Bms;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System;
using osu.Game.Beatmaps;
using osu.Game.Replays;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Events;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;

/// <param name="Gauges">Gauge history grouped by health layer.</param>
/// <param name="StageBoundaries">Fractional positions from 0 to 1 separating consecutive stages or attempts.</param>
/// <param name="Timeline">Scoring and timing totals grouped by time interval.</param>
/// <param name="Scatter">Individual timing observations for the hit scatter graph.</param>
/// <param name="Offset">Offset distributions and summary statistics.</param>
internal sealed record BmsResultStatisticsData(
    IReadOnlyList<BmsGaugeHistoryGraph.GaugeSeries> Gauges,
    IReadOnlyList<float> StageBoundaries,
    BmsTimelineStatistic.TimelineData Timeline,
    BmsHitScatterStatistic.HitScatterStatistics Scatter,
    BmsHitOffsetStatistic.HitOffsetStatistics Offset)
{
    /// <summary>Timing observations for notes and hold endpoints, in song time.</summary>
    internal IReadOnlyList<HitEvent> HitEvents { get; init; } = [];

    /// <summary>Length of the gauge timeline in milliseconds, including any judgement tail.</summary>
    internal double GaugeDuration { get; init; }

    /// <summary>Health after the last judgement, if health history was available.</summary>
    internal HealthState? EndingHealth { get; init; }

    /// <summary>Layer identities and final values available when reconstructing a course replay.</summary>
    internal BmsGaugeSnapshot? EndingGauges { get; init; }

    /// <summary>Original recorded inputs for switching profiles, absent for statistics reconstructed only from hit events.</summary>
    internal BmsReplaySource? ReplaySource { get; init; }

    internal static BmsResultStatisticsData Create(ScoreInfo score, IBeatmap beatmap, IReadOnlyList<GameplayHealthHistoryEvent>? gauges = null)
        => Create(score, beatmap, score.HitEvents, score.HitEvents, gauges ?? []);

    internal static (ScoreInfo Score, BmsResultStatisticsData Data) Simulate(WorkingBeatmap workingBeatmap, BmsReplaySource source,
                                                                           IGameplayProfileMod? target, CancellationToken cancellationToken)
    {
        var (score, beatmap, result) = BmsReplaySimulation.Preview(workingBeatmap, source, target, cancellationToken);
        var (data, timing) = fromReplay(score, beatmap, result, cancellationToken);
        score.HitEvents = timing;
        return (score, data);
    }

    internal static BmsResultStatisticsData? Load(ScoreInfo score, IBeatmap beatmap, Replay replay, CancellationToken cancellationToken,
                                                  IReadOnlyList<BmsGaugeStateSnapshot>? courseGaugeStates = null, BmsGaugeProfileFamily? courseGaugeProfileFamily = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (beatmap is not BmsBeatmap playable || !replay.HasReceivedAllFrames || replay.Frames.Count == 0)
            return score.HitEvents.Count > 0 ? Create(score, beatmap) : null;

        var result = BmsReplaySimulation.Run(playable, replay, score, cancellationToken, courseGaugeStates, courseGaugeProfileFamily);
        return fromReplay(score, playable, result, cancellationToken).Data with
        {
            // Aggregating a course needs its gauge snapshots but can release each stage's inputs immediately.
            ReplaySource = courseGaugeStates == null ? new BmsReplaySource(score, result.Input, result.FinalFrame.Completed) : null,
        };
    }

    private static (BmsResultStatisticsData Data, List<HitEvent> Timing) fromReplay(ScoreInfo score, BmsBeatmap beatmap, BmsReplayResult result,
                                                                                    CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (timing, scoring) = BmsJudgementEventProjection.Project(result.Judgements, 0);
        return (Create(score, beatmap, timing, scoring, result.Gauges) with { EndingGauges = result.EndingGauges }, timing);
    }

    internal static BmsResultStatisticsData Create(ScoreInfo score, IBeatmap beatmap, IReadOnlyList<HitEvent> hitEvents,
                                                   IReadOnlyList<HitEvent> scoringEvents, IReadOnlyList<GameplayHealthHistoryEvent> gauges, double minimumDuration = 0)
    {
        var profile = GameplayProfile.FromMods(score.Mods);
        var timeline = BmsTimelineStatistic.CreateData(profile, beatmap, hitEvents, scoringEvents, minimumDuration);
        var (scatter, offset) = BmsResultTimingStatistics.Create(profile, beatmap, hitEvents, minimumDuration);
        // Keep the full interval for course concatenation even when an individual layer stops at an early failure.
        var gaugeDuration = gauges.Count == 0 ? timeline.Duration : Math.Max(timeline.Duration, gauges.Max(entry => entry.Time));
        return new BmsResultStatisticsData(
            BmsGaugeHistoryGraph.CreateSeries(gaugeDuration, gauges), [], timeline, scatter, offset)
        {
            HitEvents = hitEvents,
            GaugeDuration = gaugeDuration,
            EndingHealth = gauges.LastOrDefault()?.Health,
        };
    }

    internal static IReadOnlyList<float> CreateStageBoundaries(IReadOnlyList<double> durations)
    {
        if (durations.Count < 2)
            return [];

        var totalDuration = durations.Sum();
        var boundaries = new float[durations.Count - 1];
        double elapsed = 0;

        for (var i = 0; i < boundaries.Length; i++)
        {
            elapsed += durations[i];
            boundaries[i] = (float)(elapsed / totalDuration);
        }

        return boundaries;
    }

    internal static BmsResultStatisticsData CreateCourse(IReadOnlyList<BmsResultStatisticsData> stages)
        => combine(stages, stages.Where(stage => stage.HitEvents.Count > 0).ToArray());

    internal static BmsResultStatisticsData Combine(IReadOnlyList<BmsResultStatisticsData> attempts)
        => combine(attempts, attempts);

    private static BmsResultStatisticsData combine(IReadOnlyList<BmsResultStatisticsData> stages,
                                                   IReadOnlyList<BmsResultStatisticsData> timingStages)
    {
        var (scatter, offset) = BmsResultTimingStatistics.Combine(timingStages);
        var durations = stages.Select(stage => stage.GaugeDuration).ToArray();
        return new BmsResultStatisticsData(
            BmsGaugeHistoryGraph.CreateCourseSeries(stages.Select(stage => stage.Gauges).ToArray(), durations),
            CreateStageBoundaries(durations),
            BmsTimelineStatistic.CreateCourseData(stages.Select(stage => stage.Timeline).ToArray()), scatter, offset)
        {
            GaugeDuration = durations.Sum(),
        };
    }
}
