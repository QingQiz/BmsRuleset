using System.Collections.Generic;
using System.Linq;
using System;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering.Vertices;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shaders;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osuTK.Graphics;
using osuTK;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;

public sealed partial class BmsHitScatterStatistic : CompositeDrawable, IBmsResultStatistic
{
    public override bool HandlePositionalInput => true;

    private const float graph_height = 200;
    private const float key_graph_height = 140;
    private const float axis_width = 52;
    private const float x_axis_height = 19;
    private const float label_width = 108;
    private const float point_padding = 3;
    private const double minimum_offset_range = 150;
    private const double maximum_offset_range = 300;

    private readonly GameplayProfile profile;
    private HitScatterStatistics statistics;
    private FillFlowContainer content = null!;
    private bool expanded;
    private Drawable legend = null!;
    private Drawable overallRow = null!;
    private float summaryHeight = graph_height;

    internal BmsResultTimingFilter TimingFilter { get; }

    internal BmsHitScatterStatistic(HitScatterStatistics statistics, GameplayProfile profile)
    {
        RelativeSizeAxes = Axes.X;
        AutoSizeAxes = Axes.Y;
        this.statistics = statistics;
        this.profile = profile;
        TimingFilter = new BmsResultTimingFilter(rebuild);
    }

    internal static ScatterData FromSortedPoints(IReadOnlyList<BmsResultTimingPoint> points, double minimumDuration)
    {
        var duration = Math.Max(Math.Max(1, minimumDuration), points.Count > 0 ? points[^1].Time : 0);
        var offsetRange = calculateOffsetRange(points);
        return new ScatterData(points, duration, offsetRange, offsetTicks(offsetRange), []);
    }

    protected override bool OnClick(ClickEvent e)
    {
        expanded = !expanded;
        rebuild();

        return true;
    }

    internal static HitScatterStatistics CombineStatistics(IReadOnlyList<HitScatterStatistics> stages, IReadOnlyList<LocalisableString> keyLabels)
    {
        var durations = stages.Select(stage => stage.Overall.Duration).ToArray();
        var duration = Math.Max(1, durations.Sum());
        var boundaries = BmsResultStatisticsData.CreateStageBoundaries(durations);
        return new HitScatterStatistics(
            combine(stage => stage.Overall),
            keyLabels.Select((label, column) => new KeyHitScatterStatistics(label,
                combine(stage => stage.Keys.ElementAtOrDefault(column)?.Data))).ToArray());

        ScatterData combine(Func<HitScatterStatistics, ScatterData?> select)
        {
            var offsetRange = minimum_offset_range;
            var points = new List<BmsResultTimingPoint>();
            double elapsed = 0;

            foreach (var stage in stages)
            {
                if (select(stage) is { } data)
                {
                    offsetRange = Math.Max(offsetRange, data.OffsetRange);
                    foreach (var point in data.Points)
                        points.Add(point with { Time = elapsed + point.Time });
                }

                // A missing key still occupies its stage's full span in every row.
                elapsed += stage.Overall.Duration;
            }

            return new ScatterData(points, duration, offsetRange, offsetTicks(offsetRange), boundaries);
        }
    }

    private Drawable createLegend(ScatterData data)
    {
        var children = new List<Drawable>
        {
            new OsuSpriteText
            {
                Text = BmsStrings.HitCount(data.Points.Count),
                Font = OsuFont.GetFont(size: 14, weight: FontWeight.Bold),
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
            },
        };

        foreach (var result in profile.DisplayJudgements)
        {
            children.Add(new FillFlowContainer
            {
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(4, 0),
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Children =
                [
                    new Circle
                    {
                        Size = new Vector2(8),
                        Colour = profile.JudgementColour(result),
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                    },
                    new OsuSpriteText
                    {
                        Text = profile.JudgementLabel(result),
                        Font = OsuFont.GetFont(size: 13, weight: FontWeight.SemiBold),
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                    },
                ],
            });
        }

        return new FillFlowContainer
        {
            RelativeSizeAxes = Axes.X,
            AutoSizeAxes = Axes.Y,
            Direction = FillDirection.Full,
            Spacing = new Vector2(10, 2),
            Children = children,
        };
    }

    private Drawable createRow(LocalisableString label, ScatterData data, float height) => new GridContainer
    {
        RelativeSizeAxes = Axes.X,
        Height = height + x_axis_height,
        ColumnDimensions =
        [
            new Dimension(GridSizeMode.Absolute, label_width),
            new Dimension(),
        ],
        Content = new[]
        {
            new[]
            {
                createLabel(label, data),
                createGraph(data),
            },
        },
    };

    private static Drawable createLabel(LocalisableString label, ScatterData data) => new FillFlowContainer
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
                Font = OsuFont.GetFont(size: 15, weight: FontWeight.Bold),
            },
            new OsuSpriteText
            {
                Text = BmsStrings.HitCount(data.Points.Count),
                Colour = Color4.White,
                Alpha = 0.75f,
                Font = OsuFont.GetFont(size: 12),
            },
        ],
    };

    private Drawable createGraph(ScatterData data) => new Container
    {
        RelativeSizeAxes = Axes.Both,
        Children =
        [
            new GridContainer
            {
                RelativeSizeAxes = Axes.Both,
                RowDimensions =
                [
                    new Dimension(),
                    new Dimension(GridSizeMode.Absolute, x_axis_height),
                ],
                Content = new[]
                {
                    new[] { createPlot(data) },
                    [createXAxis(data)],
                },
            },
            new Container
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopRight,
                Width = axis_width,
                RelativeSizeAxes = Axes.Y,
                Padding = new MarginPadding { Bottom = x_axis_height },
                Child = createYAxis(data),
            },
        ],
    };

    private static Drawable createYAxis(ScatterData data) => new Container
    {
        RelativeSizeAxes = Axes.Y,
        Width = axis_width,
        Children = data.OffsetTicks.SelectMany(tick => new[] { createYAxisTick(data, tick), createYAxisMark(data, tick) }).ToArray(),
    };

    private static Drawable createYAxisTick(ScatterData data, double tick)
    {
        var y = yFor(data, tick);

        return new OsuSpriteText
        {
            Anchor = Anchor.TopRight,
            Origin = Anchor.CentreRight,
            RelativePositionAxes = Axes.Y,
            Y = y,
            X = -10,
            Text = BmsStrings.ResultOffsetTick(tick),
            Colour = tick < 0 ? BmsResultColours.FAST : tick > 0 ? BmsResultColours.SLOW : Color4.White,
            Alpha = tick == 0 ? 0.9f : 0.75f,
            Font = OsuFont.GetFont(size: 12, weight: tick == 0 ? FontWeight.SemiBold : FontWeight.Regular),
        };
    }

    private static Drawable createYAxisMark(ScatterData data, double tick) => new Box
    {
        Anchor = Anchor.TopRight,
        Origin = Anchor.CentreRight,
        RelativePositionAxes = Axes.Y,
        Y = yFor(data, tick),
        X = 0,
        Width = tick == 0 ? 8 : 5,
        Height = tick == 0 ? 2 : 1,
        Colour = Color4.White,
        Alpha = tick == 0 ? 0.45f : 0.25f,
    };

    private Drawable createPlot(ScatterData data)
    {
        var dataAreaChildren = new List<Drawable>();

        foreach (var tick in data.OffsetTicks)
            dataAreaChildren.Add(createGridLine(data, tick));

        var points = new Container
        {
            Name = "Hit scatter data",
            RelativeSizeAxes = Axes.Both,
            Padding = new MarginPadding(point_padding),
            Alpha = 0,
        };
        if (data.Points.Count > 0)
            points.Child = new ScatterPoints(data, profile);

        points.OnLoadComplete += _ => points.FadeIn(450, Easing.OutQuint);
        dataAreaChildren.Add(points);

        dataAreaChildren.Add(createTimingDirectionLabel(BmsStrings.Fast, BmsResultColours.FAST, Anchor.TopRight));
        dataAreaChildren.Add(createTimingDirectionLabel(BmsStrings.Slow, BmsResultColours.SLOW, Anchor.BottomRight));

        return new Container
        {
            RelativeSizeAxes = Axes.Both,
            Masking = true,
            Children =
            [
                new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.Black, Alpha = 0.18f },
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Children = [.. dataAreaChildren, .. BmsResultStatisticsGrid.CreateStageDividers(data.StageBoundaries)],
                },
            ],
        };
    }

    private static Drawable createGridLine(ScatterData data, double tick)
    {
        var y = yFor(data, tick);

        return new Box
        {
            RelativeSizeAxes = Axes.X,
            Height = 1,
            RelativePositionAxes = Axes.Y,
            Anchor = Anchor.TopLeft,
            Origin = Anchor.CentreLeft,
            Y = y,
            Colour = Color4.White,
            Alpha = tick == 0 ? 0.2f : 0.1f,
        };
    }

    private static Drawable createTimingDirectionLabel(LocalisableString text, Color4 colour, Anchor anchor) => new OsuSpriteText
    {
        Anchor = anchor,
        Origin = anchor,
        X = -6,
        Y = anchor == Anchor.TopRight ? 6 : -6,
        Text = text,
        Colour = colour,
        Alpha = 0.72f,
        Font = OsuFont.GetFont(size: 13, weight: FontWeight.Bold),
    };

    private static Drawable createXAxis(ScatterData data) => new Container
    {
        RelativeSizeAxes = Axes.Both,
        Children =
        [
            new OsuSpriteText
            {
                Anchor = Anchor.TopLeft,
                Origin = Anchor.TopLeft,
                Text = BmsStrings.Start,
                Colour = Color4.White,
                Alpha = 0.75f,
                Font = OsuFont.GetFont(size: 12),
            },
            new OsuSpriteText
            {
                Anchor = Anchor.TopCentre,
                Origin = Anchor.TopCentre,
                Text = BmsStrings.Time,
                Colour = Color4.White,
                Alpha = 0.75f,
                Font = OsuFont.GetFont(size: 12, weight: FontWeight.SemiBold),
            },
            new OsuSpriteText
            {
                Anchor = Anchor.TopRight,
                Origin = Anchor.TopRight,
                Text = BmsStrings.TimelineTime(data.Duration / 1000),
                Colour = Color4.White,
                Alpha = 0.75f,
                Font = OsuFont.GetFont(size: 12),
            },
        ],
    };

    private static float yFor(ScatterData data, double offset) => (float)Math.Clamp((offset + data.OffsetRange) / (data.OffsetRange * 2), 0, 1);

    internal sealed partial class ScatterPoints : Drawable
    {
        private readonly ScatterData data;
        private readonly GameplayProfile profile;
        private IShader shader = null!;

        internal ScatterPoints(ScatterData data, GameplayProfile profile)
        {
            this.data = data;
            this.profile = profile;
            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load(ShaderManager shaders) => shader = shaders.Load(VertexShaderDescriptor.TEXTURE_2, "FastCircle");

        protected override DrawNode CreateDrawNode() => new ScatterDrawNode(this);

        internal sealed class ScatterDrawNode(ScatterPoints source) : DrawNode(source)
        {
            private ScatterPoints source => (ScatterPoints)Source;

            /// <summary>Plot dimensions inside the padding, in local units.</summary>
            private Vector2 drawSize;

            /// <summary>Shared diameter for every visible hit in the plot, in local units.</summary>
            private float diameter;

            /// <summary>Anti-aliased edge width in local units.</summary>
            private Vector2 blend;

            private IVertexBatch<TexturedVertex2D>? quadBatch;

            public override void ApplyState()
            {
                base.ApplyState();
                drawSize = source.DrawSize;
                if (drawSize.X <= 0 || drawSize.Y <= 0)
                    return;

                // Size the whole plot together so isolated hits and chords carry the same visual weight.
                var pixelSize = DrawInfo.MatrixInverse.ExtractScale().X;
                var spacing = MathF.Sqrt(drawSize.X * drawSize.Y / source.data.Points.Count);
                diameter = Math.Min(4, Math.Max(2.25f * pixelSize, 1.2f + spacing / 5));
                blend = new Vector2(Math.Min(pixelSize, diameter * 0.3f));
            }

            internal RectangleF GetMarkerBounds(BmsResultTimingPoint point)
            {
                var position = new Vector2(
                    Math.Clamp((float)(point.Time / source.data.Duration), 0, 1),
                    yFor(source.data, point.DisplayOffset(source.data.OffsetRange))) * drawSize;
                return new RectangleF(position - new Vector2(diameter / 2), new Vector2(diameter));
            }

            protected override void Draw(IRenderer renderer)
            {
                base.Draw(renderer);

                if (drawSize.X <= 0 || drawSize.Y <= 0 || !renderer.BindTexture(renderer.WhitePixel))
                    return;

                var points = source.data.Points;
                quadBatch ??= renderer.CreateQuadBatch<TexturedVertex2D>(Math.Min(points.Count, IRenderer.MAX_QUADS), 2);
                source.shader.Bind();
                var vertexAction = quadBatch.AddAction;
                var drawRectangle = new Vector4(0, 0, diameter, diameter);

                for (var i = 0; i < points.Count; i++)
                {
                    var point = points[i];
                    var quad = Quad.FromRectangle(GetMarkerBounds(point)) * DrawInfo.Matrix;
                    var colour = DrawColourInfo.Colour;
                    colour.ApplyChild(ColourInfo.SingleColour(source.profile.JudgementColour(point.Result)));
                    colour = colour.MultiplyAlpha(point.Kind == ResultTimingKind.Timed ? 0.6f : 0.95f);

                    vertexAction(new TexturedVertex2D(renderer)
                    {
                        Position = quad.BottomLeft,
                        TexturePosition = new Vector2(0, diameter),
                        TextureRect = drawRectangle,
                        BlendRange = blend,
                        Colour = colour.BottomLeft.SRGB,
                    });
                    vertexAction(new TexturedVertex2D(renderer)
                    {
                        Position = quad.BottomRight,
                        TexturePosition = new Vector2(diameter),
                        TextureRect = drawRectangle,
                        BlendRange = blend,
                        Colour = colour.BottomRight.SRGB,
                    });
                    vertexAction(new TexturedVertex2D(renderer)
                    {
                        Position = quad.TopRight,
                        TexturePosition = new Vector2(diameter, 0),
                        TextureRect = drawRectangle,
                        BlendRange = blend,
                        Colour = colour.TopRight.SRGB,
                    });
                    vertexAction(new TexturedVertex2D(renderer)
                    {
                        Position = quad.TopLeft,
                        TexturePosition = Vector2.Zero,
                        TextureRect = drawRectangle,
                        BlendRange = blend,
                        Colour = colour.TopLeft.SRGB,
                    });
                }

                source.shader.Unbind();
            }

            protected override void Dispose(bool isDisposing)
            {
                base.Dispose(isDisposing);
                quadBatch?.Dispose();
            }
        }
    }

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

    Drawable IBmsResultStatistic.CreateCopy() => new BmsHitScatterStatistic(statistics, profile);

    void IBmsResultStatistic.SetData(BmsResultStatisticsData data)
    {
        statistics = data.Scatter;
        if (LoadState >= LoadState.Ready)
            rebuild();
    }

    private void rebuild()
    {
        content.Clear();

        var overall = FilterData(statistics.Overall, TimingFilter.ShowPresses, TimingFilter.ShowReleases);
        content.Add(legend = createLegend(overall));
        content.Add(overallRow = createRow(BmsStrings.Overall, overall, summaryHeight));

        if (expanded)
        {
            foreach (var key in statistics.Keys)
                content.Add(createRow(key.Label, FilterData(key.Data, TimingFilter.ShowPresses, TimingFilter.ShowReleases), key_graph_height));
        }
    }

    internal static ScatterData FilterData(ScatterData data, bool showPresses, bool showReleases)
    {
        if (showPresses && showReleases)
            return data;

        var points = data.Points
            .Where(point => point.IsRelease ? showReleases : showPresses)
            .ToArray();
        var offsetRange = calculateOffsetRange(points);
        return data with { Points = points, OffsetRange = offsetRange, OffsetTicks = offsetTicks(offsetRange) };
    }

    private static double calculateOffsetRange(IEnumerable<BmsResultTimingPoint> points)
    {
        var maxMagnitude = Math.Clamp(
            points.Where(point => point.Kind == ResultTimingKind.Timed).Select(point => Math.Abs(point.Offset)).DefaultIfEmpty(0).Max(),
            minimum_offset_range,
            maximum_offset_range);
        return Math.Ceiling(maxMagnitude / 50) * 50;
    }

    private static double[] offsetTicks(double range) => [-range, -range / 2, 0, range / 2, range];

    void IBmsResultStatistic.FitSummaryToHeight(float height)
    {
        if (!IsLoaded)
            return;

        summaryHeight = Math.Max(0, height - legend.DrawHeight - 8 - x_axis_height);
        overallRow.Height = summaryHeight + x_axis_height;
    }

    internal sealed record HitScatterStatistics(ScatterData Overall, IReadOnlyList<KeyHitScatterStatistics> Keys);

    internal sealed record KeyHitScatterStatistics(LocalisableString Label, ScatterData Data);

    internal sealed record ScatterData(IReadOnlyList<BmsResultTimingPoint> Points, double Duration, double OffsetRange, IReadOnlyList<double> OffsetTicks, IReadOnlyList<float> StageBoundaries);
}
