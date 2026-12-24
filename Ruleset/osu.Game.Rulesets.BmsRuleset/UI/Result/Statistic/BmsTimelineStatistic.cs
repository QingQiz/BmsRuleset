using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;

public sealed partial class BmsTimelineStatistic : CompositeDrawable, IBmsResultStatistic
{
    private const int bucket_count = 60;
    private static readonly float[] uniform_widths = Enumerable.Repeat(1f / bucket_count, bucket_count).ToArray();
    private static readonly OsuColour colours = new();

    private static readonly Color4 note_colour = colours.Blue;
    private static readonly Color4 ln_colour = colours.GreenLight;
    private static readonly Color4 scratch_colour = colours.Yellow;
    private TimelineData data;

    internal BmsTimelineStatistic(TimelineData data)
    {
        RelativeSizeAxes = Axes.X;
        Height = 190;
        this.data = data;
    }

    [BackgroundDependencyLoader]
    private void load() => rebuild();

    Drawable IBmsResultStatistic.CreateCopy() => new BmsTimelineStatistic(data);

    void IBmsResultStatistic.SetData(BmsResultStatisticsData statistics)
    {
        data = statistics.Timeline;
        if (LoadState >= LoadState.Ready)
            rebuild();
    }

    internal static TimelineData CreateData(GameplayProfile profile, IBeatmap playableBeatmap, IReadOnlyList<HitEvent> timingEvents, IReadOnlyList<HitEvent> scoringEvents,
                                            double minimumDuration = 0)
    {
        var variant = playableBeatmap is BmsBeatmap bms ? bms.LayoutVariant : BmsLayoutVariant.Bms5K;

        var beatmapMax = playableBeatmap.HitObjects.Select(h => h.GetEndTime()).DefaultIfEmpty(0).Max();
        var hitEventsMax = timingEvents.Count == 0 ? 0 : timingEvents.Max(e => e.HitObject.GetEndTime());
        var duration = Math.Max(Math.Max(1, minimumDuration), Math.Max(beatmapMax, hitEventsMax));

        var notes = createNotesSubplot(playableBeatmap, variant, duration);
        var judgements = createJudgementSubplot(profile, scoringEvents, duration);
        var fastSlow = createFastSlowSubplot(profile, timingEvents, duration);
        return new TimelineData(notes, judgements, fastSlow, uniform_widths, [], duration);
    }

    internal static TimelineData CreateCourseData(IReadOnlyList<TimelineData> stageData)
    {
        if (stageData.Count <= 1)
            return stageData.Single();

        var totalDuration = stageData.Sum(stage => stage.Duration);
        var widths = new float[bucket_count];
        var boundaries = new List<float>();
        var notes = new Dictionary<LocalisableString, CategoryData>();
        var judgements = new Dictionary<LocalisableString, CategoryData>();
        var fastSlow = new Dictionary<LocalisableString, CategoryData>();
        Span<int> columns = stackalloc int[bucket_count];
        var start = 0;
        double elapsed = 0;

        for (var i = 0; i < stageData.Count; i++)
        {
            var stage = stageData[i];
            elapsed += stage.Duration;
            var boundary = (float)(elapsed / totalDuration * bucket_count);
            var remaining = stageData.Count - i - 1;
            // Reserve a column per stage when possible. For longer sessions, close a column after its time is covered.
            var end = stageData.Count <= bucket_count
                ? Math.Clamp((int)MathF.Round(boundary), start + 1, bucket_count - remaining)
                : Math.Min((int)boundary, remaining > 0 ? bucket_count - 1 : bucket_count);
            var count = Math.Max(1, end - start);
            for (var bucket = 0; bucket < bucket_count; bucket++)
            {
                var column = start + bucket * count / bucket_count;
                columns[bucket] = column;
                widths[column] += (float)(stage.ColumnWidths[bucket] * stage.Duration / totalDuration);
            }

            merge(notes, stage.Notes, columns);
            merge(judgements, stage.Judgements, columns);
            merge(fastSlow, stage.FastSlow, columns);

            // A divider inside a merged column would suggest precision the plot no longer has.
            if (end > start && remaining > 0)
                boundaries.Add(boundary / bucket_count);
            start = end;
        }

        return new TimelineData(notes.Values.ToArray(), judgements.Values.ToArray(), fastSlow.Values.ToArray(), widths, boundaries, totalDuration);

        static void merge(Dictionary<LocalisableString, CategoryData> combined, IReadOnlyList<CategoryData> categories, ReadOnlySpan<int> columns)
        {
            foreach (var category in categories)
            {
                if (!combined.TryGetValue(category.Label, out var target))
                    combined.Add(category.Label, target = category with { Buckets = new int[bucket_count] });

                for (var i = 0; i < columns.Length; i++)
                    target.Buckets[columns[i]] += category.Buckets[i];
            }
        }
    }

    private static IReadOnlyList<CategoryData> createNotesSubplot(IBeatmap playableBeatmap, BmsLayoutVariant variant, double duration)
    {
        var note = new int[bucket_count];
        var ln = new int[bucket_count];
        var scratch = new int[bucket_count];

        foreach (var h in playableBeatmap.HitObjects.OfType<BmsHitObject>())
        {
            if (h is BmsLandmine)
                continue;

            var b = bucketFor(h.StartTime, duration);

            switch (classifyNote(h, variant))
            {
                case NoteKind.Note: note[b]++; break;

                case NoteKind.LongNote: ln[b]++; break;

                case NoteKind.Scratch: scratch[b]++; break;
            }
        }

        return
        [
            new CategoryData(BmsStrings.Scratch, scratch_colour, scratch),
            new CategoryData(BmsStrings.LongNote, ln_colour, ln),
            new CategoryData(BmsStrings.Note, note_colour, note),
        ];
    }

    private static IReadOnlyList<CategoryData> createJudgementSubplot(GameplayProfile profile, IReadOnlyList<HitEvent> hitEvents, double duration)
    {
        var categories = profile.DisplayJudgements
            .Where(result => profile.TimingKindFor(result) != ResultTimingKind.EmptyInput)
            .OrderByDescending(result => result.GetIndexForOrderedDisplay())
            .ToDictionary(result => result, result => new CategoryData(profile.JudgementLabel(result), profile.JudgementColour(result), new int[bucket_count]));
        foreach (var hit in hitEvents.Where(profile.IsTimingEvent))
        {
            if (categories.TryGetValue(hit.Result, out var category))
                category.Buckets[bucketFor(hit.HitObject.GetEndTime(), duration)]++;
        }

        return categories.Values.ToArray();
    }

    private static IReadOnlyList<CategoryData> createFastSlowSubplot(GameplayProfile profile, IReadOnlyList<HitEvent> hitEvents, double duration)
    {
        var fast = new int[bucket_count];
        var slow = new int[bucket_count];

        foreach (var e in hitEvents.Where(hit => profile.IsTimingEvent(hit) && profile.CountsForFastSlow(hit.Result)))
        {
            var b = bucketFor(e.HitObject.GetEndTime(), duration);

            if (e.TimeOffset < 0) fast[b]++;
            else if (e.TimeOffset > 0) slow[b]++;
        }

        return
        [
            new CategoryData(BmsStrings.Fast, BmsResultColours.FAST, fast),
            new CategoryData(BmsStrings.Slow, BmsResultColours.SLOW, slow),
        ];
    }

    private static int bucketFor(double time, double duration) => Math.Clamp((int)Math.Floor(time / duration * bucket_count), 0, bucket_count - 1);

    // The scratch lane takes priority over long-note vs short note.
    private static NoteKind classifyNote(BmsHitObject h, BmsLayoutVariant variant)
    {
        if (BmsLayout.IsScratchColumn(h.Column, variant)) return NoteKind.Scratch;
        if (h is BmsLongNote) return NoteKind.LongNote;

        return NoteKind.Note;
    }

    void IBmsResultStatistic.FitSummaryToHeight(float height) => Height = height;

    private void rebuild()
    {
        var notes = data.Notes.Reverse().ToArray();
        var judgements = data.Judgements.Reverse().ToArray();
        InternalChild = new GridContainer
        {
            RelativeSizeAxes = Axes.Both,
            RowDimensions =
            [
                new Dimension(GridSizeMode.Absolute, 17),
                // Density varies in height, so give its peaks more room than the two full-height ratios.
                new Dimension(minSize: 12),
                new Dimension(GridSizeMode.Absolute, 23),
                new Dimension(),
                new Dimension(GridSizeMode.Absolute, 23),
                new Dimension(),
                new Dimension(GridSizeMode.Absolute, 16),
            ],
            Content = new[]
            {
                new[] { createLegend(BmsStrings.Notes, notes) },
                [createPlot(notes, BarStyle.Density)],
                [createLegend(BmsStrings.Judgement, judgements)],
                [createPlot(judgements, BarStyle.Proportion)],
                [createLegend(BmsStrings.FastSlow, data.FastSlow)],
                [createPlot(data.FastSlow, BarStyle.Split)],
                [createTimeAxis(data.Duration)],
            },
        };
    }

    private static Drawable createLegend(LocalisableString title, IReadOnlyList<CategoryData> categories) => new GridContainer
    {
        RelativeSizeAxes = Axes.X,
        Anchor = Anchor.BottomLeft,
        Origin = Anchor.BottomLeft,
        Height = 17,
        ColumnDimensions = [new Dimension(GridSizeMode.AutoSize), new Dimension()],
        Content = new[]
        {
            new Drawable[]
            {
                new OsuSpriteText
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Text = title,
                    Font = OsuFont.GetFont(size: 14, weight: FontWeight.Bold),
                    Margin = new MarginPadding { Right = 6 },
                },
                new BmsResultFittedContainer(new FillFlowContainer
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(8, 0),
                    Children = categories.Select(createLegendItem).ToArray(),
                }),
            },
        },
    };

    private static Drawable createLegendItem(CategoryData category) => new FillFlowContainer
    {
        AutoSizeAxes = Axes.Both,
        Direction = FillDirection.Horizontal,
        Spacing = new Vector2(3, 0),
        Children =
        [
            new Circle
            {
                Size = new Vector2(6),
                Colour = category.Colour,
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
            },
            new OsuSpriteText
            {
                Text = category.Label,
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Font = OsuFont.GetFont(size: 13, weight: FontWeight.SemiBold),
            },
        ],
    };

    private Drawable createPlot(IReadOnlyList<CategoryData> categories, BarStyle style)
    {
        var widths = data.ColumnWidths;
        var bars = new Container
        {
            Name = "Timeline data",
            RelativeSizeAxes = Axes.Both,
            Anchor = Anchor.BottomLeft,
            Origin = Anchor.BottomLeft,
            Scale = new Vector2(1, 0),
        };
        bars.OnLoadComplete += _ => bars.ScaleTo(Vector2.One, 450, Easing.OutQuint);

        var totals = Enumerable.Range(0, widths.Count).Select(i => categories.Sum(c => c.Buckets[i])).ToArray();
        // A column may cover more original intervals than its neighbours. Compare notes per unit time.
        var peak = style == BarStyle.Density ? totals.Select((total, i) => total / widths[i]).Max() : 1;
        float x = 0;
        for (var i = 0; i < widths.Count; i++)
        {
            var width = widths[i];
            var centre = x + width / 2;
            x += width;
            if (totals[i] == 0)
                continue;

            var bar = style == BarStyle.Split
                ? createTimingBar(categories, i, totals[i])
                : createStackedBar(categories, i, totals[i], style == BarStyle.Proportion);

            bar.RelativePositionAxes = Axes.X;
            bar.RelativeSizeAxes = Axes.Both;
            bar.Anchor = Anchor.BottomLeft;
            bar.Origin = Anchor.BottomCentre;
            bar.X = centre;
            // Leave at least a pixel between the square note columns in the compact 4:3 layout.
            bar.Width = width * (style == BarStyle.Density ? 0.79f : 0.83f);
            bar.Height = style == BarStyle.Density ? totals[i] / widths[i] / peak : 1;
            bars.Add(bar);
        }

        return new Container
        {
            RelativeSizeAxes = Axes.Both,
            Children =
            [
                new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.Black, Alpha = 0.1f },
                bars,
                .. style == BarStyle.Split ? createMidline() : [],
                .. BmsResultStatisticsGrid.CreateStageDividers(data.StageBoundaries, 0.45f),
            ],
        };
    }

    private static Drawable createStackedBar(IReadOnlyList<CategoryData> categories, int bucket, int total, bool rounded)
    {
        var bar = new Container { Masking = rounded, CornerRadius = rounded ? 1.4f : 0 };
        var bottom = 0;
        foreach (var category in categories)
        {
            var count = category.Buckets[bucket];
            if (count == 0)
                continue;

            bar.Add(new Box
            {
                RelativePositionAxes = Axes.Y,
                RelativeSizeAxes = Axes.Both,
                Anchor = Anchor.BottomLeft,
                Origin = Anchor.BottomLeft,
                Y = -(float)bottom / total,
                Height = (float)count / total,
                Colour = category.Colour,
            });
            bottom += count;
        }

        return bar;
    }

    private static Drawable createTimingBar(IReadOnlyList<CategoryData> categories, int bucket, int total)
    {
        var bar = new Container();
        addPart(categories[0], Anchor.TopLeft);
        addPart(categories[1], Anchor.BottomLeft);
        return bar;

        void addPart(CategoryData category, Anchor anchor)
        {
            var count = category.Buckets[bucket];
            if (count == 0)
                return;

            // Reserve the gap only when both directions occur, keeping their visible heights proportional.
            bar.Add(new Container
            {
                RelativeSizeAxes = Axes.Both,
                Anchor = anchor,
                Origin = anchor,
                Height = count == total ? 1 : 0.95f * count / total,
                Masking = true,
                CornerRadius = 1.2f,
                Child = new Box { RelativeSizeAxes = Axes.Both, Colour = category.Colour, Alpha = 0.94f },
            });
        }
    }

    private static IEnumerable<Drawable> createMidline()
    {
        const int dashes = 90;
        for (var i = 0; i < dashes; i++)
        {
            yield return new Box
            {
                RelativePositionAxes = Axes.X,
                RelativeSizeAxes = Axes.X,
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                X = (float)i / dashes,
                Width = 0.5f / dashes,
                Height = 0.8f,
                Alpha = 0.65f,
            };
        }
    }

    private static Drawable createTimeAxis(double duration)
    {
        var axis = new Container { RelativeSizeAxes = Axes.Both };
        var seconds = duration / 1000;
        if (seconds < 0.5)
            return axis;

        // Limit the axis to five intervals and keep the last centred label clear of the end time.
        var interval = seconds switch
        {
            <= 25 => 5,
            <= 50 => 10,
            <= 75 => 15,
            <= 150 => 30,
            _ => 60 * (int)Math.Ceiling(seconds / 300),
        };

        addTick(0, Anchor.BottomLeft);
        for (var time = interval; time < seconds * 0.84; time += interval)
            addTick(time, Anchor.BottomCentre);
        addTick(seconds, Anchor.BottomRight);

        return axis;

        void addTick(double time, Anchor origin) => axis.Add(new OsuSpriteText
        {
            Anchor = Anchor.BottomLeft,
            Origin = origin,
            RelativePositionAxes = Axes.X,
            X = (float)(time / seconds),
            Text = BmsStrings.TimelineTime(time),
            Colour = BmsResultColours.SECONDARY,
            Font = OsuFont.GetFont(size: 12, weight: FontWeight.SemiBold),
        });
    }

    private enum BarStyle
    {
        Density,
        Proportion,
        Split,
    }

    private enum NoteKind
    {
        Note,
        LongNote,
        Scratch
    }

    /// <param name="Notes">Note counts grouped by note type and start time.</param>
    /// <param name="Judgements">Scoring results grouped by judgement and end time.</param>
    /// <param name="FastSlow">Early and late timing observations, in that order, excluding exact hits.</param>
    /// <param name="ColumnWidths">Fraction of the total time covered by each column, shared by all three plots.</param>
    /// <param name="StageBoundaries">Stage or attempt boundaries between columns as fractions of the total time.</param>
    /// <param name="Duration">Total time shown in milliseconds, at least one millisecond.</param>
    internal sealed record TimelineData(
        IReadOnlyList<CategoryData> Notes,
        IReadOnlyList<CategoryData> Judgements,
        IReadOnlyList<CategoryData> FastSlow,
        IReadOnlyList<float> ColumnWidths,
        IReadOnlyList<float> StageBoundaries,
        double Duration)
    {
        /// <summary>Directional hit counts for the overview, excluding hits exactly on time.</summary>
        internal (int Fast, int Slow) TimingCounts => (FastSlow[0].Buckets.Sum(), FastSlow[1].Buckets.Sum());
    }

    /// <param name="Label">Localisable legend entry and identity when merging stages.</param>
    /// <param name="Colour">Fill colour shared with the legend.</param>
    /// <param name="Buckets">Event count in each interval, zero for intervals with no matching events.</param>
    internal sealed record CategoryData(LocalisableString Label, Color4 Colour, int[] Buckets);
}
