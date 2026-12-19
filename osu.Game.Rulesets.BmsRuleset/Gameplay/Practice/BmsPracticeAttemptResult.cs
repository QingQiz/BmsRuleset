using System.Collections.Generic;
using System.Linq;
using System;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Events;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;
using osu.Game.Rulesets.Objects;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Practice;

/// <param name="Attempt">One-based index of the completed practice round.</param>
/// <param name="Score">Independent copy of the result in the original chart's time coordinates.</param>
/// <param name="Statistics">Charts relative to the start of the selected interval.</param>
internal sealed record BmsPracticeAttemptResult(
    int Attempt,
    ScoreInfo Score,
    BmsResultStatisticsData Statistics)
{
    /// <summary>Final health as a fraction of the gauge range, or zero if no history was recorded.</summary>
    internal double Health => Statistics.EndingHealth?.Value ?? 0;

    internal static BmsPracticeAttemptResult Create(int attempt, ScoreInfo score,
                                                IReadOnlyList<GameplayHealthHistoryEvent> gaugeHistory, BmsBeatmap beatmap,
                                                BmsPracticeSettings settings, IReadOnlyList<BmsJudgementEvent> judgements)
    {
        // Statistics use a separate zero-based view so late-song intervals fill the existing result plots.
        var view = new BmsBeatmap { LayoutVariant = beatmap.LayoutVariant, Total = beatmap.Total };
        view.HitObjects = beatmap.HitObjects.Select(source =>
        {
            BmsHitObject note = source switch
            {
                BmsLongNote hold => new BmsLongNote { Duration = hold.Duration },
                BmsLandmine => new BmsLandmine(),
                _ => new BmsNote(),
            };
            note.Column = source.Column;
            note.StartTime = source.StartTime - settings.StartTime;
            return note;
        }).ToList();
        var (timing, scoring) = BmsJudgementEventProjection.Project(judgements, settings.StartTime);
        var duration = Math.Max(settings.EndTime - settings.StartTime,
            view.HitObjects.Select(note => note.GetEndTime()).DefaultIfEmpty(0).Max());
        var relativeGauges = gaugeHistory.Select(entry => entry with { Time = Math.Clamp(entry.Time - settings.StartTime, 0, duration) }).ToArray();
        var statistics = BmsResultStatisticsData.Create(score, view, timing, scoring, relativeGauges, duration);
        return new BmsPracticeAttemptResult(attempt, score.DeepClone(), statistics);
    }
}
