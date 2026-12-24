using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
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
    void SetData(BmsResultStatisticsData data);
    Drawable CreateCopy();
    void FitSummaryToHeight(float height);
}

internal partial class BmsResultStatisticsGrid : CompositeDrawable
{
    private const float vertical_padding = 8;
    private const float heading_spacing = 4;
    private readonly StatisticSlot gauge;
    private readonly StatisticSlot timeline;
    private readonly StatisticSlot scatter;
    private readonly StatisticSlot offset;
    private readonly OsuScrollContainer scroll;

    [Resolved]
    private BmsResultLayout? layout { get; set; }

    private float plotScale => Math.Clamp(MathF.Sqrt(DrawHeight / 450), 0.9f, 1.35f);

    internal BmsResultStatisticsGrid(GameplayProfile profile, BmsResultStatisticsData? data = null)
    {
        RelativeSizeAxes = Axes.Both;
        gauge = new(this, typeof(BmsResultGauge), BmsStrings.GaugeHistory,
            new BmsGaugeHistoryGraph(data?.Gauges ?? [], data?.StageBoundaries ?? []));
        timeline = new(this, typeof(BmsResultTimeline), BmsStrings.Timeline,
            new BmsTimelineStatistic(data?.Timeline ?? BmsTimelineStatistic.CreateData(profile, new BmsBeatmap(), [], [])));
        scatter = new(this, typeof(BmsResultScatter), BmsStrings.HitScatter,
            new BmsHitScatterStatistic(data?.Scatter ?? new(BmsHitScatterStatistic.FromSortedPoints([], 0), []), profile));
        offset = new(this, typeof(BmsResultOffset), BmsStrings.HitOffset,
            new BmsHitOffsetStatistic(data?.Offset ?? BmsHitOffsetStatistic.CreateStatistics([], []), profile));

        // Let the scrollbar use the cards' right padding. Reserving extra width on overflow
        // can wrap a legend and repeatedly toggle the scrollbar during a scale change.
        InternalChild = scroll = new OsuScrollContainer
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
                        Content = new Drawable[][] { [gauge, timeline] },
                    },
                    scatter,
                    offset,
                ],
            },
        };
    }

    internal void SetData(BmsResultStatisticsData data)
    {
        gauge.SetData(data);
        timeline.SetData(data);
        scatter.SetData(data);
        offset.SetData(data);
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
        var scale = plotScale;
        var offsetHeight = Math.Max(offset.Cell.HeadingHeight + 66 * scale, DrawHeight * 0.22f);
        var remainingHeight = DrawHeight - offsetHeight;
        var firstRowHeight = remainingHeight * 0.52f;
        var half = DrawWidth / 2;
        scroll.Alpha = layout?.IsCustom == true ? 0 : 1;
        gauge.Arrange(Vector2.Zero, new Vector2(half, firstRowHeight), scale);
        timeline.Arrange(new Vector2(half, 0), new Vector2(half, firstRowHeight), scale);
        scatter.Arrange(new Vector2(0, firstRowHeight), new Vector2(DrawWidth, remainingHeight - firstRowHeight), scale);
        offset.Arrange(new Vector2(0, remainingHeight), new Vector2(DrawWidth, offsetHeight), scale);
    }

    // The original column scrolls as a unit. In a custom layout each slot moves its live
    // cell to an independent viewport so expanding a chart cannot displace its neighbours.
    private sealed partial class StatisticSlot : Container
    {
        private readonly BmsResultStatisticsGrid column;
        private readonly Type cardType;
        private readonly LocalisableString title;
        internal readonly StatisticCell Cell;
        private OsuScrollContainer? viewport;
        private Func<Drawable> createCopy;

        internal StatisticSlot(BmsResultStatisticsGrid column, Type cardType, LocalisableString title, Drawable graph)
        {
            this.column = column;
            this.cardType = cardType;
            this.title = title;
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;
            Child = Cell = new StatisticCell(column, title, graph);
            createCopy = createViewport;
        }

        internal void SetData(BmsResultStatisticsData data)
        {
            Cell.Graph.SetData(data);
            createCopy = createViewport;
        }

        // A new factory invalidates existing previews when a late replay fills the original graph.
        private Drawable createViewport()
        {
            var cell = new StatisticCell(column, title, Cell.Graph.CreateCopy());
            var copy = new OsuScrollContainer { RelativeSizeAxes = Axes.Both, Masking = true, Child = cell };
            copy.OnUpdate += v => cell.FitSummaryToHeight(v.DrawHeight, column.plotScale);
            return copy;
        }

        internal void Arrange(Vector2 topLeft, Vector2 size, float scale)
        {
            if (column.layout?.IsCustom == true)
            {
                if (viewport == null)
                {
                    Remove(Cell, false);
                    column.AddInternal(viewport = new OsuScrollContainer { Masking = true, Child = Cell });
                }

                column.layout.Arrange(cardType, viewport, createCopy, topLeft, size);
                Cell.FitSummaryToHeight(viewport.DrawHeight, scale);
                return;
            }

            if (viewport != null)
            {
                viewport.Remove(Cell, false);
                column.RemoveInternal(viewport, true);
                viewport = null;
                Add(Cell);
            }

            Cell.FitSummaryToHeight(size.Y, scale);
            column.layout?.Arrange(cardType, Cell, createCopy);
        }
    }

    private sealed partial class StatisticCell : BmsResultSection
    {
        internal IBmsResultStatistic Graph => (IBmsResultStatistic)statistic;
        private readonly Drawable statistic;
        private readonly Drawable heading;

        internal StatisticCell(BmsResultStatisticsGrid column, LocalisableString title, Drawable graph)
            : base(column)
        {
            statistic = graph;
            RelativeSizeAxes = Axes.X;
            AutoSizeAxes = Axes.Y;
            heading = CreateHeading(title, graph switch
            {
                BmsGaugeHistoryGraph gauge => gauge.EndingValue,
                BmsHitScatterStatistic scatter => scatter.TimingFilter,
                BmsHitOffsetStatistic offset => offset.TimingFilter,
                _ => null,
            });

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
            Graph.FitSummaryToHeight(available);
        }
    }
}
