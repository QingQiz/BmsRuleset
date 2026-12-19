using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Localisation;
using osu.Framework.Utils;
using osu.Game.Graphics.Containers;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osuTK;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;

internal interface IBmsResultStatistic
{
    void FitSummaryToHeight(float height);
}

internal partial class BmsResultStatisticsGrid : CompositeDrawable
{
    private const float vertical_padding = 8;
    private const float heading_spacing = 4;
    private readonly StatisticCell[] cells;
    private readonly BmsGaugeHistoryGraph gauge;
    private readonly BmsTimelineStatistic timeline;
    private readonly BmsHitScatterStatistic scatter;
    private readonly BmsHitOffsetStatistic offset;

    internal BmsResultStatisticsGrid(GameplayProfile profile, BmsResultStatisticsData? data = null)
    {
        RelativeSizeAxes = Axes.Both;
        gauge = new BmsGaugeHistoryGraph(data?.Gauges ?? [], data?.StageBoundaries ?? []);
        timeline = new BmsTimelineStatistic(data?.Timeline ?? BmsTimelineStatistic.CreateData(profile, new BmsBeatmap(), [], []));
        scatter = new BmsHitScatterStatistic(data?.Scatter ?? new(BmsHitScatterStatistic.FromSortedPoints([], 0), []), profile);
        offset = new BmsHitOffsetStatistic(data?.Offset ?? BmsHitOffsetStatistic.CreateStatistics([], []), profile);
        cells =
        [
            new StatisticCell(this, BmsStrings.GaugeHistory, gauge, gauge.EndingValue),
            new StatisticCell(this, BmsStrings.Timeline, timeline),
            new StatisticCell(this, BmsStrings.HitScatter, scatter, scatter.TimingFilter),
            new StatisticCell(this, BmsStrings.HitOffset, offset, offset.TimingFilter),
        ];

        // Let the scrollbar use the cards' right padding. Reserving extra width on overflow
        // can wrap a legend and repeatedly toggle the scrollbar during a scale change.
        InternalChild = new OsuScrollContainer
        {
            RelativeSizeAxes = Axes.Both,
            Masking = true,
            Child = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Children =
                [
                    new GridContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        RowDimensions = [new Dimension(GridSizeMode.AutoSize)],
                        Content = new[] { cells.Take(2).Cast<Drawable>().ToArray() },
                    },
                    .. cells.Skip(2),
                ],
            },
        };
    }

    internal void SetData(BmsResultStatisticsData data)
    {
        gauge.SetData(data.Gauges, data.StageBoundaries);
        timeline.SetData(data.Timeline);
        scatter.SetData(data.Scatter);
        offset.SetData(data.Offset);
    }

    internal static IEnumerable<Box> CreateStageDividers(IReadOnlyList<float> boundaries, float alpha = 0.18f)
    {
        // Use the same spacing on each time axis while respecting its own stage durations.
        const float minimum_spacing = 1f / 12;
        var previous = 0f;
        foreach (var boundary in boundaries)
        {
            if (!Precision.AlmostBigger(boundary - previous, minimum_spacing) || !Precision.AlmostBigger(1 - boundary, minimum_spacing))
                continue;

            yield return new Box
            {
                Name = "Stage divider",
                RelativeSizeAxes = Axes.Y,
                RelativePositionAxes = Axes.X,
                Origin = Anchor.TopCentre,
                X = boundary,
                Width = 1,
                Alpha = alpha,
            };

            previous = boundary;
        }
    }

    protected override void UpdateAfterChildren()
    {
        base.UpdateAfterChildren();

        // Allow the plots to shrink faster than their legends and axes when vertical space is tight.
        var plotScale = Math.Clamp(MathF.Sqrt(DrawHeight / 450), 0.9f, 1.35f);
        var offsetHeight = Math.Max(cells[3].HeadingHeight + 66 * plotScale, DrawHeight * 0.22f);
        var remainingHeight = DrawHeight - offsetHeight;
        var firstRowHeight = remainingHeight * 0.52f;
        cells[0].FitSummaryToHeight(firstRowHeight, plotScale);
        cells[1].FitSummaryToHeight(firstRowHeight, plotScale);
        cells[2].FitSummaryToHeight(remainingHeight - firstRowHeight, plotScale);
        cells[3].FitSummaryToHeight(offsetHeight, plotScale);
    }

    private partial class StatisticCell : BmsResultSection
    {
        private readonly Drawable statistic;
        private readonly Drawable heading;

        internal StatisticCell(BmsResultStatisticsGrid column, LocalisableString name, Drawable statistic, Drawable? controls = null)
            : base(column)
        {
            this.statistic = statistic;
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;
            heading = CreateHeading(name, controls);

            Children =
            [
                CreateBackground(),
                new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Padding = new MarginPadding { Horizontal = 12, Vertical = vertical_padding },
                    Spacing = new Vector2(0, heading_spacing),
                    Children =
                    [
                        heading,
                        statistic,
                    ],
                },
            ];
        }

        /// <summary>Vertical space in layout units used by the header, padding and inter-card gap.</summary>
        internal float HeadingHeight => Padding.TotalVertical + vertical_padding * 2 + heading.DrawHeight + heading_spacing;

        internal void FitSummaryToHeight(float height, float scale)
        {
            statistic.Scale = new Vector2(scale);
            statistic.Width = 1 / scale;
            var available = Math.Max(0, height - HeadingHeight) / scale;
            // Only the overall plots share the viewport budget; expanded key rows remain scrollable.
            ((IBmsResultStatistic)statistic).FitSummaryToHeight(available);
        }
    }
}
