using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Events;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;

/// <param name="Time">Chart time of the observed note or endpoint in milliseconds.</param>
/// <param name="Offset">Signed hit offset in milliseconds, negative for early hits.</param>
/// <param name="Result">Judgement displayed by the selected gameplay profile.</param>
/// <param name="Kind">Whether the observation is timed, untimed, or an empty input.</param>
/// <param name="Column">Zero-based lane, or null if the observation has no lane.</param>
/// <param name="IsRelease">Whether the observation belongs to a long-note tail.</param>
internal readonly record struct BmsResultTimingPoint(double Time, double Offset, HitResult Result, ResultTimingKind Kind, int? Column, bool IsRelease)
{
    internal double DisplayOffset(double offsetRange) => Kind switch
    {
        ResultTimingKind.EmptyInput => -offsetRange,
        ResultTimingKind.Untimed => Math.Clamp(Offset, -offsetRange, offsetRange),
        _ => Offset,
    };
}

internal static class BmsResultTimingStatistics
{
    internal static (BmsHitScatterStatistic.HitScatterStatistics Scatter, BmsHitOffsetStatistic.HitOffsetStatistics Offset) Create(
        GameplayProfile profile, IBeatmap beatmap, IReadOnlyList<HitEvent> hitEvents, double minimumDuration = 0)
    {
        // The scatter plot orders by chart time. Histogram midpoint rounding follows event order.
        var observations = hitEvents.Where(profile.IsTimingEvent).Select(hit => new BmsResultTimingPoint(
            hit.HitObject.StartTime, hit.TimeOffset, hit.Result, profile.TimingKindFor(hit.Result),
            (hit.HitObject as BmsHitObject)?.Column, hit.HitObject is BmsLongNoteTailHitObject)).ToArray();
        var ordered = observations.OrderBy(point => point.Time).ToArray();
        var byColumn = GroupByColumn(ordered);
        var variant = beatmap is BmsBeatmap bms ? bms.LayoutVariant : BmsLayoutVariant.Bms5K;
        var columnCount = beatmap is BmsBeatmap { TotalColumns: > 0 } withColumns
            ? withColumns.TotalColumns
            : Math.Max(BmsLayout.GetTotalColumns(variant), byColumn.Keys.Select(column => column + 1).DefaultIfEmpty(0).Max());

        var scatterKeys = new BmsHitScatterStatistic.KeyHitScatterStatistics[columnCount];
        var labels = new LocalisableString[columnCount];
        var key = 0;
        for (var column = 0; column < columnCount; column++)
        {
            var hits = byColumn.GetValueOrDefault(column) ?? [];
            labels[column] = BmsLayout.IsScratchColumn(column, variant) ? BmsStrings.Scratch : BmsStrings.Key(++key);
            scatterKeys[column] = new BmsHitScatterStatistic.KeyHitScatterStatistics(labels[column], BmsHitScatterStatistic.FromSortedPoints(hits, minimumDuration));
        }

        return (new BmsHitScatterStatistic.HitScatterStatistics(BmsHitScatterStatistic.FromSortedPoints(ordered, minimumDuration), scatterKeys),
            BmsHitOffsetStatistic.CreateStatistics(observations, labels));
    }

    internal static (BmsHitScatterStatistic.HitScatterStatistics Scatter, BmsHitOffsetStatistic.HitOffsetStatistics Offset) Combine(
        IReadOnlyList<BmsResultStatisticsData> stages)
    {
        var keyCount = stages.Select(stage => stage.Offset.Keys.Count).DefaultIfEmpty(0).Max();
        var labels = Enumerable.Range(0, keyCount)
            .Select(column => stages.First(stage => stage.Offset.Keys.Count > column).Offset.Keys[column].Label).ToArray();

        return (BmsHitScatterStatistic.CombineStatistics(stages.Select(stage => stage.Scatter).ToArray(), labels),
            BmsHitOffsetStatistic.CreateStatistics(stages.SelectMany(stage => stage.Offset.Observations).ToArray(), labels));
    }

    internal static Dictionary<int, List<BmsResultTimingPoint>> GroupByColumn(IReadOnlyList<BmsResultTimingPoint> observations)
    {
        var byColumn = new Dictionary<int, List<BmsResultTimingPoint>>();
        foreach (var observation in observations)
        {
            if (observation.Column is not int column)
                continue;

            if (!byColumn.TryGetValue(column, out var hits))
                byColumn[column] = hits = [];

            hits.Add(observation);
        }

        return byColumn;
    }
}
