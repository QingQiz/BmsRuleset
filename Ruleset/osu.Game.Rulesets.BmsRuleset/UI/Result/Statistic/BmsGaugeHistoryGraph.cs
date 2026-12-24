using System.Collections.Generic;
using System.Linq;
using System;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Lines;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Rendering.Vertices;
using osu.Framework.Graphics.Shaders;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics;
using osu.Framework.Utils;
using osu.Framework.Localisation;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osuTK.Graphics;
using osuTK;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;

public sealed partial class BmsGaugeHistoryGraph : CompositeDrawable, IBmsResultStatistic
{
    private const float legend_height = 22;
    private const float final_line_radius = 1.65f;
    private const float secondary_line_radius = 1.1f;
    private const float secondary_line_alpha = 0.20f;
    private const float final_line_depth = -1;
    private const float failure_marker_size = 9;

    private IReadOnlyList<GaugeSeries> series;
    private IReadOnlyList<float> stageBoundaries;

    /// <summary>Final gauge reading shown in the section heading when history is available.</summary>
    internal FillFlowContainer EndingValue { get; } = new()
    {
        Anchor = Anchor.CentreRight,
        Origin = Anchor.CentreRight,
        AutoSizeAxes = Axes.Both,
        Direction = FillDirection.Horizontal,
        Padding = new MarginPadding { Left = 10 },
        Spacing = new Vector2(7, 0),
    };

    internal BmsGaugeHistoryGraph(IReadOnlyList<GaugeSeries> series, IReadOnlyList<float> stageBoundaries)
    {
        RelativeSizeAxes = Axes.X;
        Height = 180 + legend_height;
        this.series = series;
        this.stageBoundaries = stageBoundaries;
    }

    [BackgroundDependencyLoader]
    private void load() => rebuild();

    Drawable IBmsResultStatistic.CreateCopy() => new BmsGaugeHistoryGraph(series, stageBoundaries);

    void IBmsResultStatistic.SetData(BmsResultStatisticsData data)
    {
        series = data.Gauges;
        stageBoundaries = data.StageBoundaries;
        if (LoadState >= LoadState.Ready)
            rebuild();
    }

    private void rebuild()
    {
        var selected = series.FirstOrDefault(gauge => gauge.IsFinalUsedGauge);
        EndingValue.Clear();
        if (selected != null)
        {
            EndingValue.Add(createLegendItem(selected));
            EndingValue.Add(new OsuSpriteText
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Text = BmsStrings.ResultPercentage(selected.Segments[^1].Points[^1].Health),
                Font = OsuFont.GetFont(size: 19, weight: FontWeight.Bold),
            });
        }

        if (series.Count <= 1)
        {
            InternalChild = createGraph();
            return;
        }

        // Keep the plot aligned with the timeline when the automatic gauge legend gets wider.
        InternalChild = new GridContainer
        {
            RelativeSizeAxes = Axes.Both,
            RowDimensions = [new Dimension(), new Dimension(GridSizeMode.Absolute, legend_height)],
            Content = new Drawable[][] { [createGraph()], [createLegend()] },
        };
    }

    void IBmsResultStatistic.FitSummaryToHeight(float height) => Height = height;

    internal static IReadOnlyList<GaugeSeries> CreateSeries(double duration, IReadOnlyList<GameplayHealthHistoryEvent> gaugeHistory)
    {
        if (gaugeHistory.Count == 0)
            return [];

        return Enumerable.Range(0, gaugeHistory[0].Layers.Length)
            .Select(index => createSeries(gaugeHistory, index, duration)).ToArray();
    }

    internal static IReadOnlyList<GaugeSeries> CreateCourseSeries(
        IReadOnlyList<IReadOnlyList<GaugeSeries>> stageSeries, IReadOnlyList<double> durations)
    {
        var totalDuration = durations.Sum();
        var stageOffsets = new double[stageSeries.Count];

        for (var i = 1; i < stageOffsets.Length; i++)
            stageOffsets[i] = stageOffsets[i - 1] + durations[i - 1];

        // A course may include empty slots after the last played stage.
        var finalGauge = stageSeries.LastOrDefault(stage => stage.Count > 0)?.Single(gauge => gauge.IsFinalUsedGauge);
        var names = stageSeries.SelectMany(stage => stage.Select(gauge => gauge.Name)).Distinct().ToArray();

        return names.Select(name =>
        {
            var matching = stageSeries.Select(stage => stage.FirstOrDefault(gauge => gauge.Name == name)).ToArray();
            var template = matching.Last(gauge => gauge != null)!;
            var segments = new List<GaugeSegment>();

            for (var i = 0; i < matching.Length; i++)
            {
                if (matching[i] is not { } gauge)
                    continue;

                // Keep each attempt's endpoint with its path, even if several attempts failed on the same gauge.
                foreach (var segment in gauge.Segments)
                {
                    segments.Add(segment with
                    {
                        Points = segment.Points.Select(point => point with
                        {
                            Time = (float)((stageOffsets[i] + point.Time * durations[i]) / totalDuration),
                        }).ToArray(),
                    });
                }
            }

            return template with
            {
                Segments = segments,
                IsFinalUsedGauge = ReferenceEquals(template, finalGauge),
            };
        }).ToArray();
    }

    // Late LN results must retain their application order, so clamp their plotted time instead of reordering gauge states.
    private static float monotonicGraphTime(double eventTime, double duration, float previousTime)
        => Math.Max(previousTime, (float)Math.Clamp(eventTime / duration, 0, 1));

    private static GaugeSeries createSeries(IReadOnlyList<GameplayHealthHistoryEvent> history, int index, double duration)
    {
        var first = history[0].Layers[index];
        var final = history[^1];
        var failed = false;
        var points = new List<GaugePoint>(final.Layers[index].Failed ? 0 : history.Count + 2);
        if (history[0].Time > 0)
            points.Add(new GaugePoint(0, (float)first.Value));
        float previousTime = 0;
        foreach (var entry in history)
        {
            var layer = entry.Layers[index];
            var point = new GaugePoint(monotonicGraphTime(entry.Time, duration, previousTime), (float)layer.Value);
            previousTime = point.Time;
            points.Add(point);
            if (layer.Failed)
            {
                failed = true;
                break;
            }
        }

        // A recoverable gauge can still clear until the chart ends. Only a latched failure cuts the line short.
        if (!failed && points[^1].Time < 1)
            points.Add(new GaugePoint(1, points[^1].Health));

        return new GaugeSeries(first.Name, first.Colour, final.SelectedLayer == index, [new GaugeSegment(points, failed || !final.Layers[index].Cleared)]);
    }

    private Drawable createGraph()
    {
        var plotBackground = new Box
        {
            RelativeSizeAxes = Axes.Both,
            Colour = Color4.Black,
            Alpha = 0.22f,
        };

        var plot = new Container
        {
            RelativeSizeAxes = Axes.Both,
            Children =
            [
                plotBackground,
                createHorizontalLine(1),
                createHorizontalLine(0.75f),
                createHorizontalLine(0.5f),
                createHorizontalLine(0.25f),
                createHorizontalLine(0),
                .. BmsResultStatisticsGrid.CreateStageDividers(stageBoundaries),
            ],
        };

        var dataLayer = new Container { Name = "Gauge data", RelativeSizeAxes = Axes.Both, Alpha = 0 };
        plot.Add(dataLayer);
        dataLayer.OnLoadComplete += _ => dataLayer.FadeIn(450, Easing.OutQuint);

        // About 30 markers fit across the compact plot with a gap. Thin strokes and markers together for longer sessions.
        var scale = Math.Min(1, 30f / (stageBoundaries.Count + 1));
        foreach (var gauge in series)
        {
            foreach (var segment in gauge.Segments)
            {
                var path = segment.Points;
                if (gauge.IsFinalUsedGauge && path.Count > 1)
                {
                    dataLayer.Add(new GaugeArea(path)
                    {
                        RelativeSizeAxes = Axes.Both,
                        Depth = 1,
                        Alpha = 0.17f,
                        Colour = ColourInfo.GradientVertical(gauge.Colour, gauge.Colour.Opacity(0)),
                    });
                }

                dataLayer.Add(new GaugePath(path)
                {
                    PathRadius = gauge.LineRadius * scale,
                    Colour = gauge.Colour,
                    Alpha = gauge.LineAlpha,
                    Depth = gauge.IsFinalUsedGauge ? final_line_depth : 0,
                    Name = $"{gauge.Name} gauge history",
                });
            }

            // Draw the endpoints after all segments so the next stage cannot cover the shared marker.
            foreach (var segment in gauge.Segments)
            {
                if (segment.FailurePoint is { } failurePoint)
                    dataLayer.Add(createFailureMarker(gauge, failurePoint, scale));
                else if (gauge.IsFinalUsedGauge)
                {
                    dataLayer.Add(new CircularContainer
                    {
                        RelativePositionAxes = Axes.Both,
                        Position = segment.Points[^1].Position,
                        Size = new Vector2(7),
                        Scale = new Vector2(scale),
                        Origin = Anchor.Centre,
                        Masking = true,
                        Depth = final_line_depth,
                        BorderColour = Color4.White,
                        BorderThickness = 1.25f,
                        Child = new Box { RelativeSizeAxes = Axes.Both, Colour = gauge.Colour },
                    });
                }
            }
        }

        return new Container
        {
            RelativeSizeAxes = Axes.Both,
            Padding = new MarginPadding { Left = 35, Right = 7, Vertical = 7 },
            Child = plot,
        };
    }

    private static Drawable createFailureMarker(GaugeSeries gauge, GaugePoint failurePoint, float scale)
    {
        const float shadow_width = 2.5f;
        const float line_width = 1.2f;

        return new GaugeFailureMarker(failurePoint)
        {
            Scale = new Vector2(scale),
            Alpha = gauge.LineAlpha,
            Depth = gauge.IsFinalUsedGauge ? final_line_depth : 0,
            Children =
            [
                createMarkerLine(Color4.Black, shadow_width, 45, 0.6f),
                createMarkerLine(Color4.Black, shadow_width, -45, 0.6f),
                createMarkerLine(gauge.Colour, line_width, 45, 1),
                createMarkerLine(gauge.Colour, line_width, -45, 1),
            ],
        };

        static Drawable createMarkerLine(Color4 colour, float height, float rotation, float alpha) => new Box
        {
            Anchor = Anchor.Centre,
            Origin = Anchor.Centre,
            Width = failure_marker_size,
            Height = height,
            EdgeSmoothness = new Vector2(0.5f),
            Colour = colour,
            Alpha = alpha,
            Rotation = rotation,
        };
    }

    private Drawable createLegend() => new BmsResultFittedContainer(new FillFlowContainer
    {
        Anchor = Anchor.BottomLeft,
        Origin = Anchor.BottomLeft,
        AutoSizeAxes = Axes.Both,
        Direction = FillDirection.Horizontal,
        Spacing = new Vector2(8, 0),
        Children = series.Select(createLegendItem).ToArray(),
    });

    private static Drawable createLegendItem(GaugeSeries gauge) => new FillFlowContainer
    {
        Anchor = Anchor.CentreLeft,
        Origin = Anchor.CentreLeft,
        AutoSizeAxes = Axes.Both,
        Direction = FillDirection.Horizontal,
        Spacing = new Vector2(5, 0),
        Alpha = gauge.IsFinalUsedGauge ? 1 : 0.72f,
        Children =
        [
            new Circle
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Size = new Vector2(gauge.IsFinalUsedGauge ? 12 : 7, gauge.IsFinalUsedGauge ? 5 : 7),
                Colour = gauge.Colour,
            },
            new OsuSpriteText
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Text = gauge.Name,
                Font = OsuFont.GetFont(size: 13, weight: gauge.IsFinalUsedGauge ? FontWeight.Bold : FontWeight.SemiBold),
            },
        ],
    };

    private static Drawable createHorizontalLine(float health) => new Container
    {
        RelativeSizeAxes = Axes.X,
        Height = 1,
        RelativePositionAxes = Axes.Y,
        Y = 1 - health,
        Origin = Anchor.CentreLeft,
        Children =
        [
            new Box
            {
                RelativeSizeAxes = Axes.X,
                Height = 1,
                Colour = Color4.White,
                Alpha = health is 0 or 1 ? 0.14f : 0.08f,
            },
            new OsuSpriteText
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreRight,
                X = -6,
                Text = BmsStrings.GaugeAxisPercentage(health),
                Colour = BmsResultColours.SECONDARY,
                Font = OsuFont.GetFont(size: 12, weight: FontWeight.SemiBold),
            },
        ],
    };

    /// <param name="Name">Localised gauge label supplied by the gameplay profile.</param>
    /// <param name="Colour">Gauge colour shared by the curve, marker and legend.</param>
    /// <param name="IsFinalUsedGauge">Whether this layer determined the displayed result.</param>
    /// <param name="Segments">Independent chart, course stage or practice attempt histories.</param>
    internal sealed record GaugeSeries(LocalisableString Name, Color4 Colour, bool IsFinalUsedGauge, IReadOnlyList<GaugeSegment> Segments)
    {
        /// <summary>Half the curve width in plot units.</summary>
        internal float LineRadius => IsFinalUsedGauge ? final_line_radius : secondary_line_radius;

        /// <summary>Curve opacity at the end of the chart's entrance animation.</summary>
        internal float LineAlpha => IsFinalUsedGauge ? 1 : secondary_line_alpha;
    }

    /// <param name="Points">Samples in application order through the first failure or the end of the interval.</param>
    /// <param name="Failed">Whether this layer failed immediately or ended below its clear threshold.</param>
    internal sealed record GaugeSegment(IReadOnlyList<GaugePoint> Points, bool Failed)
    {
        /// <summary>Location of the failure mark, or null when the segment cleared.</summary>
        internal GaugePoint? FailurePoint => Failed ? Points[^1] : null;
    }

    /// <param name="Time">Fraction of the full chart or combined timeline, from 0 to 1.</param>
    /// <param name="Health">Fraction of full health, from 0 to 1.</param>
    internal readonly record struct GaugePoint(float Time, float Health)
    {
        /// <summary>Position relative to the plot, whose vertical axis runs downwards.</summary>
        internal Vector2 Position => new(Time, 1 - Health);
    }

    // Draw the fill from the same samples as the line, without a drawable for every judgement.
    private sealed partial class GaugeArea(IReadOnlyList<GaugePoint> points) : Drawable, ITexturedShaderDrawable
    {
        public IShader TextureShader { get; private set; } = null!;

        [BackgroundDependencyLoader]
        private void load(ShaderManager shaders) => TextureShader = shaders.Load(VertexShaderDescriptor.TEXTURE_2, FragmentShaderDescriptor.TEXTURE);

        protected override DrawNode CreateDrawNode() => new AreaDrawNode(this, points);

        private sealed class AreaDrawNode(GaugeArea source, IReadOnlyList<GaugePoint> path) : TexturedShaderDrawNode(source)
        {
            private IVertexBatch<TexturedVertex2D>? batch;
            private Vector2 size;

            public override void ApplyState()
            {
                base.ApplyState();
                size = source.DrawSize;
            }

            protected override void Draw(IRenderer renderer)
            {
                base.Draw(renderer);
                batch ??= renderer.CreateQuadBatch<TexturedVertex2D>(Math.Min(path.Count - 1, IRenderer.MAX_QUADS), 2);
                BindTextureShader(renderer);

                var left = path[0];
                for (var i = 1; i < path.Count; i++)
                {
                    var right = path[i];
                    if (right.Time > left.Time)
                    {
                        var quad = new Quad(
                            left.Position * size, right.Position * size,
                            new Vector2(left.Time, 1) * size,
                            new Vector2(right.Time, 1) * size);
                        // Sample one gradient across the plot so abrupt losses don't leave vertical bands.
                        var colour = DrawColourInfo.Colour;
                        colour.TopLeft.MultiplyAlpha(left.Health);
                        colour.TopRight.MultiplyAlpha(right.Health);
                        renderer.DrawQuad(renderer.WhitePixel, quad * DrawInfo.Matrix, colour, vertexAction: batch.AddAction);
                    }

                    left = right;
                }

                UnbindTextureShader(renderer);
            }

            protected override void Dispose(bool isDisposing)
            {
                base.Dispose(isDisposing);
                batch?.Dispose();
            }
        }
    }

    internal partial class GaugePath : SmoothPath
    {
        private readonly IReadOnlyList<GaugePoint> points;

        public GaugePath(IReadOnlyList<GaugePoint> points)
        {
            this.points = points;
            AutoSizeAxes = Axes.None;
        }

        protected override void Update()
        {
            base.Update();

            if (Parent == null)
                return;

            // Allow the stroke to extend beyond the plot without moving its centre off the grid.
            var plotSize = Parent.DrawSize;
            var padding = new Vector2(PathRadius);
            var paddedSize = plotSize + 2 * padding;
            if (Precision.AlmostEquals(Size, paddedSize) && Position == -padding)
                return;

            Size = paddedSize;
            Position = -padding;
            ClearVertices();
            foreach (var point in points)
                AddVertex(point.Position * plotSize + padding);
        }
    }

    internal partial class GaugeFailureMarker : Container
    {
        public GaugeFailureMarker(GaugePoint failurePoint)
        {
            Size = new Vector2(failure_marker_size);
            Origin = Anchor.Centre;
            RelativePositionAxes = Axes.Both;
            Position = failurePoint.Position;
        }
    }
}
