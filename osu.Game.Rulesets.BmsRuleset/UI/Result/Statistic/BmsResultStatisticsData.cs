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
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Events;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;

internal sealed record BmsResultStatisticsData(
    IReadOnlyList<BmsGaugeHistoryGraph.GaugeSeries> Gauges,
    IReadOnlyList<float> StageBoundaries,
    BmsTimelineStatistic.TimelineData Timeline,
    BmsHitScatterStatistic.HitScatterStatistics Scatter,
    BmsHitOffsetStatistic.HitOffsetStatistics Offset)
{
    internal IReadOnlyList<HitEvent> HitEvents { get; init; } = [];

    internal double GaugeDuration { get; init; }

    internal HealthState? EndingHealth { get; init; }

    /// <summary>Layer identities and final values available when reconstructing a course replay.</summary>
    internal BmsGaugeSnapshot? EndingGauges { get; init; }

    internal static BmsResultStatisticsData Create(ScoreInfo score, IBeatmap beatmap, IReadOnlyList<GameplayHealthHistoryEvent>? gauges = null)
        => Create(score, beatmap, score.HitEvents, score.HitEvents, gauges ?? []);

    internal static BmsResultStatisticsData? Load(ScoreInfo score, IBeatmap beatmap, Replay replay, CancellationToken cancellationToken,
                                                  IReadOnlyList<BmsGaugeStateSnapshot>? courseGaugeStates = null, BmsGaugeProfileFamily? courseGaugeProfileFamily = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (beatmap is not BmsBeatmap bmsBeatmap || !replay.HasReceivedAllFrames || replay.Frames.Count == 0)
            return score.HitEvents.Count > 0 ? Create(score, beatmap) : null;

        var simulated = BmsReplaySimulation.Run(bmsBeatmap, replay, score, cancellationToken, courseGaugeStates, courseGaugeProfileFamily);
        cancellationToken.ThrowIfCancellationRequested();
        var (timing, scoring) = BmsJudgementEventProjection.Project(simulated.Judgements, 0);
        return Create(score, beatmap, timing, scoring, simulated.Gauges) with { EndingGauges = simulated.EndingGauges };
    }

    internal static BmsResultStatisticsData Create(ScoreInfo score, IBeatmap beatmap, IReadOnlyList<HitEvent> hitEvents,
        IReadOnlyList<HitEvent> scoringEvents, IReadOnlyList<GameplayHealthHistoryEvent> gauges, double minimumDuration = 0)
    {
        var profile = GameplayProfile.FromMods(score.Mods);
        var timeline = BmsTimelineStatistic.CreateData(profile, beatmap, hitEvents, scoringEvents, minimumDuration);
        var (scatter, offset) = BmsResultTimingStatistics.Create(profile, beatmap, hitEvents, minimumDuration);
        return new BmsResultStatisticsData(
            BmsGaugeHistoryGraph.CreateSeries(beatmap, gauges, minimumDuration), [], timeline, scatter, offset)
        {
            HitEvents = hitEvents,
            GaugeDuration = Math.Max(timeline.Duration, gauges.Select(entry => entry.Time).DefaultIfEmpty(0).Max()),
            EndingHealth = gauges.LastOrDefault()?.Health,
        };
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
            BmsGaugeHistoryGraph.CreateCourseStageBoundaries(durations),
            BmsTimelineStatistic.CreateCourseData(stages.Select(stage => stage.Timeline).ToArray()), scatter, offset)
        {
            HitEvents = stages.SelectMany(stage => stage.HitEvents).ToArray(),
            GaugeDuration = durations.Sum(),
        };
    }

    internal static BmsResultStatisticsData Empty() => Create(new ScoreInfo(), new BmsBeatmap());
}
