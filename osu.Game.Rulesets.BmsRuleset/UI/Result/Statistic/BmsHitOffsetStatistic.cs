using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.Scoring;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;

public sealed partial class BmsHitOffsetStatistic : CompositeDrawable, IBmsResultStatistic
{
    private const float graph_height = 200;
    private const float key_graph_height = 100;
    private const int bins_per_side = 50;
    private const int bin_count = bins_per_side * 2 + 1;
    private const int centre_bin_index = bins_per_side;
    private const int axis_points = 5;
    private const float minimum_bar_height = 0.02f;
    private const float label_width = 96;

    private HitOffsetStatistics statistics;

    private FillFlowContainer content = null!;
    private bool expanded;
    private Drawable overallRow = null!;
    private float summaryHeight = graph_height;

    internal BmsResultTimingFilter TimingFilter { get; }

    private readonly GameplayProfile profile;

    internal BmsHitOffsetStatistic(HitOffsetStatistics statistics, GameplayProfile profile)
    {
        RelativeSizeAxes = Axes.X;
        AutoSizeAxes = Axes.Y;
        this.statistics = statistics;
        this.profile = profile;
        TimingFilter = new BmsResultTimingFilter(rebuild);
    }

    public override bool HandlePositionalInput => true;

    [BackgroundDependencyLoader]
    private void load()
    {
        InternalChild = content = new FillFlowContainer
        {
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
            Direction = FillDirection.Vertical,
            Spacing = new Vector2(0, 8),
        };

        rebuild();
    }

    internal void SetData(HitOffsetStatistics data)
    {
        statistics = data;
        if (LoadState >= LoadState.Ready)
            rebuild();
    }

    internal static HitOffsetStatistics CombineStatistics(IReadOnlyList<HitOffsetStatistics> stages, IReadOnlyList<LocalisableString> keyLabels)
    {
        // Keep each stage's interpretation and original offsets when choosing new histogram bins.
        var observations = stages.SelectMany(stage => stage.Observations).ToArray();
        return createStatistics(observations, keyLabels);
    }

    private void rebuild()
    {
        content.Clear();

        var filtered = FilterStatistics(statistics, TimingFilter.ShowPresses, TimingFilter.ShowReleases);
        content.Add(overallRow = createRow(BmsStrings.Overall, filtered.Overall, summaryHeight));

        if (expanded)
        {
            foreach (var key in filtered.Keys)
                content.Add(createRow(key.Label, key.Summary, key_graph_height));
        }
    }

    internal static HitOffsetStatistics FilterStatistics(HitOffsetStatistics statistics, bool showPresses, bool showReleases)
    {
        if (showPresses && showReleases)
            return statistics;

        var observations = statistics.Observations.Where(observation => observation.IsRelease ? showReleases : showPresses).ToArray();
        return createStatistics(observations, statistics.Keys.Select(key => key.Label));
    }

    private static HitOffsetStatistics createStatistics(IReadOnlyList<BmsResultTimingPoint> observations, IEnumerable<LocalisableString> keyLabels)
    {
        var byColumn = BmsResultTimingStatistics.GroupByColumn(observations);
        return new HitOffsetStatistics(
            CreateSummary(observations),
            keyLabels.Select((label, column) => new KeyHitOffsetStatistics(label, CreateSummary(byColumn.GetValueOrDefault(column) ?? []))).ToArray(),
            observations);
    }

    void IBmsResultStatistic.FitSummaryToHeight(float height)
    {
        summaryHeight = Math.Max(0, height);
        if (IsLoaded)
            overallRow.Height = summaryHeight;
    }

    protected override bool OnClick(ClickEvent e)
    {
        expanded = !expanded;
        rebuild();

        return true;
    }

    private Drawable createRow(LocalisableString label, HitOffsetSummary summary, float height) => new GridContainer
    {
        RelativeSizeAxes = Axes.X,
        Height = height,
        ColumnDimensions =
        [
            new Dimension(GridSizeMode.Absolute, label_width),
            new Dimension(),
        ],
        Content = new[]
        {
            new[]
            {
                createLabel(label, summary),
                new OffsetHistogram(summary, profile),
            },
        },
    };

    private static Drawable createLabel(LocalisableString label, HitOffsetSummary summary) => new FillFlowContainer
    {
        RelativeSizeAxes = Axes.X,
        AutoSizeAxes = Axes.Y,
        Anchor = Anchor.CentreLeft,
        Origin = Anchor.CentreLeft,
        Direction = FillDirection.Vertical,
        Spacing = new Vector2(0, 2),
        Children =
        [
            new OsuSpriteText
            {
                Text = label,
                Font = OsuFont.GetFont(size: 13, weight: FontWeight.Bold),
            },
            new OsuSpriteText
            {
                Text = BmsStrings.MeanOffsetMilliseconds(summary.AverageOffset),
                Colour = summary.AverageOffset < 0 ? BmsResultColours.FAST : BmsResultColours.SLOW,
                Font = OsuFont.GetFont(size: 12, weight: FontWeight.SemiBold),
            },
            new OsuSpriteText
            {
                Text = BmsStrings.StandardDeviation(summary.StandardDeviation),
                Colour = Color4.White,
                Alpha = 0.75f,
                Font = OsuFont.GetFont(size: 10),
            },
            new OsuSpriteText
            {
                Text = BmsStrings.HitCount(summary.Count),
                Colour = Color4.White,
                Alpha = 0.55f,
                Font = OsuFont.GetFont(size: 10),
            },
        ],
    };

    internal static HitOffsetSummary CreateSummary(IReadOnlyList<BmsResultTimingPoint> observations)
    {
        var timedValues = observations.Where(observation => observation.Kind == ResultTimingKind.Timed).Select(observation => observation.Offset).ToArray();
        var averageOffset = timedValues.Length == 0 ? 0 : timedValues.Average();
        var standardDeviation = timedValues.Length == 0
            ? 0
            : Math.Sqrt(timedValues.Sum(value => Math.Pow(value - averageOffset, 2)) / timedValues.Length);
        var binsByResult = new Dictionary<HitResult, int[]>();
        var binSize = Math.Max(1, Math.Ceiling(timedValues.Select(Math.Abs).DefaultIfEmpty(0).Max() / bins_per_side));
        var roundUp = true;

        foreach (var observation in observations)
        {
            var (offset, result) = (observation.Offset, observation.Result);
            if (observation.Kind != ResultTimingKind.Timed)
            {
                if (!binsByResult.TryGetValue(result, out var untimedBins))
                    binsByResult[result] = untimedBins = new int[bin_count];
                untimedBins[observation.Kind == ResultTimingKind.EmptyInput || offset < 0 ? 0 : bin_count - 1]++;
                continue;
            }

            var binOffset = offset / binSize;

            // Alternating exact midpoints avoids visually biasing the distribution toward either side.
            if (Math.Abs(binOffset - (int)binOffset) == 0.5)
            {
                binOffset = (int)binOffset + Math.Sign(binOffset) * (roundUp ? 1 : 0);
                roundUp = !roundUp;
            }

            var bin = Math.Clamp(centre_bin_index + (int)Math.Round(binOffset, MidpointRounding.AwayFromZero), 0, bin_count - 1);

            if (!binsByResult.TryGetValue(result, out var bins))
                binsByResult[result] = bins = new int[bin_count];
            bins[bin]++;
        }

        var results = binsByResult.Keys.OrderBy(r => r.GetIndexForOrderedDisplay()).ToArray();

        return new HitOffsetSummary(
            observations.Count,
            averageOffset,
            standardDeviation,
            binSize,
            results,
            binsByResult);
    }

    internal sealed record HitOffsetStatistics(HitOffsetSummary Overall, IReadOnlyList<KeyHitOffsetStatistics> Keys, IReadOnlyList<BmsResultTimingPoint> Observations);

    internal sealed record KeyHitOffsetStatistics(LocalisableString Label, HitOffsetSummary Summary);

    internal sealed record HitOffsetSummary(
        int Count,
        double AverageOffset,
        double StandardDeviation,
        double BinSize,
        IReadOnlyList<HitResult> Results,
        IReadOnlyDictionary<HitResult, int[]> BinsByResult);

    private partial class OffsetHistogram : CompositeDrawable
    {
        private readonly HitOffsetSummary summary;
        private readonly List<(OsuSpriteText Fast, OsuSpriteText Slow, float Alpha)> axisTicks = [];
        private OsuSpriteText zeroLabel = null!;

        private readonly GameplayProfile profile;

        public OffsetHistogram(HitOffsetSummary summary, GameplayProfile profile)
        {
            this.summary = summary;
            this.profile = profile;

            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            var maxTotal = Math.Max(1, Enumerable.Range(0, bin_count)
                .Select(b => summary.Results.Sum(r => summary.BinsByResult[r][b]))
                .DefaultIfEmpty(0)
                .Max());

            Padding = new MarginPadding { Horizontal = 5 };

            InternalChild = new GridContainer
            {
                RelativeSizeAxes = Axes.Both,
                RowDimensions =
                [
                    new Dimension(),
                    new Dimension(GridSizeMode.Absolute, 13),
                ],
                Content = new[]
                {
                    new[] { createPlot(maxTotal) },
                    new[] { createAxis() },
                },
            };
        }

        private Drawable createPlot(int maxTotal)
        {
            var bars = new GridContainer
            {
                Name = "Hit offset data",
                RelativeSizeAxes = Axes.Both,
                Anchor = Anchor.BottomLeft,
                Origin = Anchor.BottomLeft,
                ColumnDimensions = Enumerable.Range(0, bin_count).Select(_ => new Dimension()).ToArray(),
                Content = new[]
                {
                    Enumerable.Range(0, bin_count).Select(b => createBar(b, maxTotal)).ToArray(),
                },
            };
            if (summary.Count > 0)
            {
                bars.Scale = new Vector2(1, 0);
                bars.OnLoadComplete += _ => bars.ScaleTo(Vector2.One, 450, Easing.OutQuint);
            }

            return new Container { RelativeSizeAxes = Axes.Both, Child = bars };
        }

        private Drawable createAxis()
        {
            var axis = new Container
            {
                Name = "Hit offset axis",
                RelativeSizeAxes = Axes.Both,
            };

            axis.Add(zeroLabel = new OsuSpriteText
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Text = "0",
                Font = OsuFont.GetFont(size: 13, weight: FontWeight.SemiBold),
            });

            var maxValue = bins_per_side * summary.BinSize;
            var axisValueStep = maxValue / axis_points;

            for (var i = 1; i <= axis_points; i++)
            {
                var axisValue = i * axisValueStep;
                var position = (float)(axisValue / maxValue);
                var alpha = 1f - position * 0.8f;

                var fast = createTickLabel(-axisValue, -position / 2, alpha);
                var slow = createTickLabel(axisValue, position / 2, alpha);
                axisTicks.Add((fast, slow, alpha));
                axis.AddRange([fast, slow]);
            }

            return axis;
        }

        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();

            var left = zeroLabel.ScreenSpaceDrawQuad.AABBFloat.Left;
            var right = zeroLabel.ScreenSpaceDrawQuad.AABBFloat.Right;
            foreach (var (fast, slow, alpha) in axisTicks)
            {
                var fastBounds = fast.ScreenSpaceDrawQuad.AABBFloat;
                var slowBounds = slow.ScreenSpaceDrawQuad.AABBFloat;
                var visible = fastBounds.Right + 4 <= left && slowBounds.Left - 4 >= right;
                fast.Alpha = slow.Alpha = visible ? alpha : 0;
                if (visible)
                {
                    left = fastBounds.Left;
                    right = slowBounds.Right;
                }
            }
        }

        private static OsuSpriteText createTickLabel(double offset, float x, float alpha) => new()
        {
            Anchor = Anchor.Centre,
            Origin = x <= -0.5f ? Anchor.CentreLeft : x >= 0.5f ? Anchor.CentreRight : Anchor.Centre,
            RelativePositionAxes = Axes.X,
            X = x,
            Text = offset.ToString("+0;-0;0"),
            Alpha = alpha,
            Font = OsuFont.GetFont(size: 13, weight: FontWeight.SemiBold),
        };

        private Drawable createBar(int binIndex, int maxTotal)
        {
            var bar = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Masking = true,
            };

            var values = summary.Results
                .Select(result => (result, count: summary.BinsByResult[result][binIndex]))
                .Where(value => value.count > 0)
                .ToArray();

            if (values.Length == 0)
            {
                bar.Add(new Circle
                {
                    RelativeSizeAxes = Axes.Both,
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    Height = minimum_bar_height,
                    Colour = binIndex == centre_bin_index ? Color4.White : Color4.Gray,
                });
                return bar;
            }

            float cumulativeBelow = 0;

            for (var i = 0; i < values.Length; i++)
            {
                var (result, count) = values[i];
                var height = minimum_bar_height + (1 - minimum_bar_height) * count / maxTotal;
                bar.Add(new Circle
                {
                    RelativeSizeAxes = Axes.Both,
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    RelativePositionAxes = Axes.Y,
                    Y = -(1 - minimum_bar_height) * cumulativeBelow / maxTotal,
                    Height = height,
                    Colour = binIndex == centre_bin_index && i == 0
                        ? Color4.White
                        : profile.JudgementColour(result),
                });
                cumulativeBelow += count;
            }

            return bar;
        }
    }
}
