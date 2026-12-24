using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osuTK;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;

internal partial class BmsResultOverview : CompositeDrawable
{
    private readonly BmsResultSection headerSection;
    private readonly ScoreSection scoreSection;
    private readonly ScoreSection timingSection;
    private readonly ScoreSection judgementsSection;
    private readonly BmsResultSection? ratingSection;
    private readonly Drawable headerRow;

    [Resolved]
    private BmsResultLayout? layout { get; set; }

    private readonly Func<Drawable> copyHeader;
    private readonly Func<Drawable> copyRating;

    /// <summary>Initial score, play count and highest single-play combo limit. Zero indicates an unknown limit.</summary>
    private readonly (ScoreInfo Score, int Count, int MaximumCombo) summary;

    private readonly bool showComparison;
    private readonly bool simulated;

    internal ScoreInfo Score { get; private set; } = null!;

    internal BmsAccuracyCircle? AccuracyCircle { get; private set; }

    internal BmsResultOverview(ScoreInfo score, Func<Drawable>? header = null, bool showComparison = true, BmsResultProfileSelector? selector = null,
                               IEnumerable<ScoreInfo>? plays = null, (int Fast, int Slow)? timing = null)
    {
        if (plays == null)
            summary = (score, 1, score.GetMaximumAchievableCombo());
        else
        {
            // Standardised scores add across plays, but combo restarts on each stage or attempt.
            var count = 0;
            var maximum = 0;
            foreach (var play in plays)
            {
                count++;
                maximum = Math.Max(maximum, play.GetMaximumAchievableCombo());
            }

            summary = (score, count, score.MaximumStatistics.Count == 0 ? 0 : maximum);
        }

        simulated = selector?.IsSimulation == true;
        this.showComparison = header == null && showComparison;
        BmsResultSection createHeader() => header == null
            ? new BmsResultSection(this)
            {
                Name = "Result beatmap card",
                RelativeSizeAxes = Axes.Both,
                Child = new BmsResultBeatmapBanner(score.BeatmapInfo!),
            }
            : new BmsResultSection(this, header());
        headerSection = createHeader();
        copyRating = () => createRating(score, null, true);
        if (header == null)
            ratingSection = createRating(score, selector, false);

        // An individual practice result combines the banner and rating in its header slot.
        copyHeader = () => ratingSection != null && layout?.Scene == BmsResultScene.Practice
            ? createHeaderRow(createHeader(), copyRating())
            : createHeader();

        RelativeSizeAxes = Axes.Both;
        InternalChild = new GridContainer
        {
            RelativeSizeAxes = Axes.Both,
            // Give the rank the remaining space so every judgement stays visible at large UI scales.
            RowDimensions =
            [
                new Dimension(),
                new Dimension(GridSizeMode.Relative, 0.21f, minSize: 104, maxSize: 184),
                new Dimension(GridSizeMode.Relative, 0.066f, minSize: 40, maxSize: 60),
                new Dimension(GridSizeMode.Relative, 0.26f, minSize: 150),
            ],
            Content = new Drawable[][]
            {
                [headerRow = ratingSection == null ? headerSection : createHeaderRow(headerSection, ratingSection)],
                [scoreSection = new ScoreSection(this, 5)],
                [timingSection = new ScoreSection(this)],
                [judgementsSection = new ScoreSection(this)],
            },
        };
        SetScore(score, timing);
    }

    private static GridContainer createHeaderRow(Drawable header, Drawable rating) => new()
    {
        RelativeSizeAxes = Axes.Both,
        RowDimensions = [new Dimension(GridSizeMode.Relative, 0.215f, minSize: 48, maxSize: 96), new Dimension()],
        Content = new Drawable[][] { [header], [rating] },
    };

    private BmsResultSection createRating(ScoreInfo score, BmsResultProfileSelector? selector, bool copy)
    {
        var circle = new BmsAccuracyCircle(score)
        {
            SkipIntro = simulated || copy,
            Anchor = Anchor.Centre,
            Origin = Anchor.Centre,
            Size = new Vector2(230),
        };
        if (!copy)
            AccuracyCircle = circle;

        var rank = new DrawSizePreservingFillContainer
        {
            // Include the outer badges without reserving extra square margins.
            TargetDrawSize = new Vector2(300, 260),
            Child = circle,
        };
        var badges = new DrawSizePreservingFillContainer
        {
            TargetDrawSize = new Vector2(190, 24),
            Child = new BmsResultModDisplay(score, selector: selector),
        };
        return new BmsResultSection(this, new GridContainer
        {
            RelativeSizeAxes = Axes.Both,
            RowDimensions = [new Dimension(), new Dimension(GridSizeMode.Relative, 0.115f, minSize: 24, maxSize: 34)],
            Content = new Drawable[][] { [rank], [badges] },
        });
    }

    internal void SetScore(ScoreInfo score, (int Fast, int Slow)? timing = null)
    {
        if (ReferenceEquals(Score, score))
            return;

        Score = score;
        var profile = GameplayProfile.FromMods(score.Mods);
        var isSummary = ReferenceEquals(score, summary.Score);
        var maximumCombo = isSummary ? summary.MaximumCombo : score.GetMaximumAchievableCombo();
        scoreSection.SetContent(() => createScoreCard(profile, score, isSummary ? summary.Count : 1, maximumCombo > 0 ? maximumCombo : null));
        SetTiming(timing ?? BmsResultFastSlow.Count(profile, score.HitEvents));

        var results = profile.DisplayJudgements.ToArray();
        var totalJudgements = results.Sum(result => score.Statistics.GetValueOrDefault(result));
        judgementsSection.SetContent(createJudgements);

        Drawable createJudgements()
        {
            var rows = results.Select(result => new BmsResultJudgementRow(profile, result, score.Statistics.GetValueOrDefault(result), totalJudgements)).ToArray();
            // Keep the heading during a preview so switching profiles doesn't move the judgement rows.
            var heading = showComparison
                ? BmsResultSection.CreateHeading(BmsStrings.ResultJudgements, simulated ? null : new BmsResultComparisonButton(score))
                : null;
            return new GridContainer
            {
                RelativeSizeAxes = Axes.Both,
                RowDimensions = [new Dimension(GridSizeMode.AutoSize), new Dimension()],
                Content = new Drawable?[][] { [heading], [new JudgementRows(rows)] },
            };
        }
    }

    // Keep each displayed section and its preview on the same score. Late timing updates
    // replace only that section, preserving any open judgement comparison.
    private sealed partial class ScoreSection : BmsResultSection
    {
        private readonly Container content;
        internal Drawable? Current => content.Children.SingleOrDefault();
        internal Func<Drawable> CreateCopy { get; private set; } = null!;

        internal ScoreSection(Drawable column, float verticalPadding = 4)
            : base(column)
        {
            content = CreateContent(verticalPadding);
        }

        internal void SetContent(Func<Drawable> create)
        {
            content.Child = create();
            CreateCopy = () => new BmsResultSection(Column, create(), content.Padding.Top);
        }
    }

    private partial class JudgementRows : GridContainer
    {
        private readonly BmsResultJudgementRow[] rows;

        internal JudgementRows(BmsResultJudgementRow[] rows)
        {
            this.rows = rows;
            RelativeSizeAxes = Axes.Both;
            Content = rows.Select(row => new Drawable[] { row }).ToArray();
        }

        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();
            BmsResultJudgementRow.AlignBars(rows);
        }
    }

    internal void SetTiming((int Fast, int Slow) timing)
    {
        if (timingSection.Current is BmsResultFastSlow current && timing == (current.FastCount, current.SlowCount))
            return;

        timingSection.SetContent(() => new BmsResultFastSlow(timing));
    }

    protected override void UpdateAfterChildren()
    {
        base.UpdateAfterChildren();
        if (layout != null)
        {
            // A practice attempt's banner and rank occupy the same slot as the aggregate attempt list.
            if (ratingSection != null && layout.Scene == BmsResultScene.Solo)
            {
                layout.Arrange(typeof(BmsResultHeader), headerSection, copyHeader);
                layout.Arrange(typeof(BmsResultRating), ratingSection, copyRating);
            }
            else
                layout.Arrange(typeof(BmsResultHeader), headerRow, copyHeader);

            layout.Arrange(typeof(BmsResultScore), scoreSection, scoreSection.CreateCopy);
            layout.Arrange(typeof(BmsResultTiming), timingSection, timingSection.CreateCopy);
            layout.Arrange(typeof(BmsResultJudgements), judgementsSection, judgementsSection.CreateCopy);
        }
    }

    private static GridContainer createScoreCard(GameplayProfile profile, ScoreInfo score, int scoreCount, int? maximumCombo)
    {
        var combo = metric("Result combo", BmsStrings.ResultCombo, new BmsResultTextGroup(score.MaxCombo, maximumCombo, 38, Anchor.Centre),
            (double)score.MaxCombo / maximumCombo);
        var accuracy = metric("Result accuracy", BmsStrings.ResultAccuracy,
            new BmsResultFittedText(BmsStrings.ResultPercentage(score.Accuracy), 38, Anchor.Centre, useFullGlyphHeight: false), score.Accuracy);
        var details = new GridContainer
        {
            RelativeSizeAxes = Axes.Both,
            Padding = new MarginPadding { Top = 4 },
            ColumnDimensions = [new Dimension(), new Dimension(GridSizeMode.Absolute, 14), new Dimension()],
            Content = new Drawable?[][] { [combo, null, accuracy] },
        };
        return new GridContainer
        {
            RelativeSizeAxes = Axes.Both,
            RowDimensions = [new Dimension(GridSizeMode.Relative, 0.46f), new Dimension()],
            Content = new Drawable[][]
            {
                [createScore(profile, score, scoreCount)],
                [details],
            },
        };
    }

    private static GridContainer createScore(GameplayProfile profile, ScoreInfo score, int scoreCount)
    {
        var maximum = profile.StoredMaximumScore(score);
        var value = profile.StoredScore(score, maximum);
        // Prefer the chart's own scale. Standardised totals sum one full scale per contributing play.
        var progress = maximum > 0 ? value.GetValueOrDefault() / maximum.Value
            : scoreCount > 0 && value.HasValue ? score.TotalScoreWithoutMods / (ScoreProcessor.MAX_SCORE * scoreCount) : 0;
        var headline = new GridContainer
        {
            RelativeSizeAxes = Axes.Both,
            Padding = new MarginPadding { Bottom = 4 },
            ColumnDimensions = [new Dimension(GridSizeMode.Relative, 0.3f), new Dimension(GridSizeMode.Absolute, 9), new Dimension()],
            Content = new Drawable?[][]
            {
                [
                    new BmsResultFittedText(profile.ScoreLabel, 34, colour: BmsResultColours.ACCENT),
                    null,
                    new BmsResultTextGroup(value, maximum, 68, Anchor.CentreRight) { Name = "Score value" },
                ],
            },
        };
        return new GridContainer
        {
            Name = "Result score",
            RelativeSizeAxes = Axes.Both,
            RowDimensions = [new Dimension(), new Dimension(GridSizeMode.Relative, 0.19f, maxSize: 14)],
            Content = new Drawable[][]
            {
                [headline],
                [new BmsResultBar(progress, BmsResultColours.PROGRESS)],
            },
        };
    }

    private static GridContainer metric(string name, LocalisableString label, Drawable value, double? proportion) => new()
    {
        Name = name,
        RelativeSizeAxes = Axes.Both,
        RowDimensions =
        [
            new Dimension(GridSizeMode.Relative, 0.35f),
            new Dimension(),
            new Dimension(GridSizeMode.Relative, 0.145f, maxSize: 11),
        ],
        Content = new Drawable?[][]
        {
            [new BmsResultFittedText(label, 24, Anchor.Centre, BmsResultColours.SECONDARY)],
            [new Container { RelativeSizeAxes = Axes.Both, Padding = new MarginPadding { Top = 2, Bottom = 4 }, Child = value }],
            [proportion.HasValue ? new BmsResultBar(proportion.Value, BmsResultColours.PROGRESS) { Name = name + " progress" } : null],
        },
    };
}
