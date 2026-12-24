using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Difficulty;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Framework;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;
using osu.Game.Rulesets.BmsRuleset.Tests.Visualize;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Tests.Beatmaps;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Difficulty;

[TestFixture]
public partial class BmsStarRatingProcessorTest
{
    [Test]
    public void ExRankRetainsSmallPositiveWindowsAndExplicitZero([Values] bool lr2, [Values] bool timed, [Values(0, .1, 1)] double exRank)
    {
        var beatmap = new BmsBeatmap
        {
            BeatmapInfo = new BeatmapInfo(new BmsRuleset().RulesetInfo),
            LayoutVariant = BmsLayoutVariant.Bme7K, Rank = 2, ExRank = exRank,
        };
        for (var i = 0; i < 20; i++)
            beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 1 + i % 7, StartTime = i * 75 });
        BmsTestBeatmaps.SetupBeatmapInfo(beatmap, beatmap.BeatmapInfo.Ruleset);
        new BmsDifficultyInfo { Rank = 2, ExRank = exRank, LayoutVariant = BmsLayoutVariant.Bme7K }.WriteToOsuDifficulty(beatmap);
        var calculator = new BmsDifficultyCalculator(new BmsRuleset().RulesetInfo, new TestWorkingBeatmap(beatmap));
        Mod[] mods = lr2 ? [new BmsModLr2()] : [];
        var ratings = timed
            ? calculator.CalculateTimed(mods).Select(result => result.Attributes.StarRating).ToArray()
            : [calculator.Calculate(mods).StarRating];
        Assert.That(ratings, Is.Not.Empty);

        var greatWindow = BmsTestJudgements.GetTiming(beatmap.HitObjects[0], false).FrameworkWindowFor(HitResult.Great);

        if (exRank == 0)
        {
            Assert.That(ratings, Is.All.EqualTo(0));
            Assert.That(greatWindow, Is.Zero);
        }
        else
        {
            Assert.That(ratings, Is.All.GreaterThanOrEqualTo(0));
            Assert.That(ratings[^1], Is.GreaterThan(0));
            Assert.That(greatWindow, Is.GreaterThan(0));
        }
    }

    [TestCase(-1)]
    [TestCase(double.NaN)]
    [TestCase(double.PositiveInfinity)]
    public void InvalidResolvedToleranceIsRejected(double tolerance)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BmsStarRatingProcessor.Compute(createSparseNoteTimings(), BmsLayoutVariant.Bme7K, tolerance));
    }

    [Test]
    public void ZeroToleranceLeavesChartUnrated()
    {
        var unrated = BmsStarRatingProcessor.Compute(createSparseNoteTimings(), BmsLayoutVariant.Bme7K, 0);
        Assert.That(unrated.StarRating, Is.Zero);
        Assert.That(unrated.Percentile93, Is.Zero);
        Assert.That(unrated.WeightedMean, Is.Zero);
    }

    [Test]
    public void ResultConstraintsPreserveFiniteBaseRatings([Values] bool lr2, [Values] bool timed,
                                                           [Values(0, 1, 2, 3)] int constraintKind, [Values(0, 1, 2)] int pattern)
    {
        var beatmap = new BmsBeatmap
        {
            BeatmapInfo = new BeatmapInfo(new BmsRuleset().RulesetInfo),
            LayoutVariant = BmsLayoutVariant.Bme7K, Rank = 2,
        };
        var timings = pattern == 0
            ? createSparseNoteTimings()
            : Enumerable.Range(0, 20).Select(i => new BmsNoteTiming(1 + i % 7, i * 75, i * 75 + (pattern == 2 ? 200 : 0))).ToList();

        foreach (var timing in timings)
        {
            BmsHitObject note = timing.EndTime > timing.StartTime ? new BmsLongNote { Duration = timing.EndTime - timing.StartTime } : new BmsNote();
            note.Beatmap = beatmap;
            note.Column = timing.Column;
            note.StartTime = timing.StartTime;
            beatmap.HitObjects.Add(note);
        }

        BmsTestBeatmaps.SetupBeatmapInfo(beatmap, beatmap.BeatmapInfo.Ruleset);
        new BmsDifficultyInfo { Rank = 2, LayoutVariant = BmsLayoutVariant.Bme7K }.WriteToOsuDifficulty(beatmap);
        var calculator = new BmsDifficultyCalculator(new BmsRuleset().RulesetInfo, new TestWorkingBeatmap(beatmap));
        Mod[] baseMods = lr2 ? [new BmsModLr2()] : [];
        Mod[] constraints = constraintKind switch
        {
            0 => [new BmsModNoBad()],
            1 => [new BmsModNoGood()],
            2 => [new BmsModNoGreat()],
            _ => [new BmsModNoGreat(), new BmsModNoBad()],
        };
        var baseline = timed
            ? calculator.CalculateTimed(baseMods).Select(result => result.Attributes.StarRating).ToArray()
            : [calculator.Calculate(baseMods).StarRating];
        var actual = timed
            ? calculator.CalculateTimed([.. constraints, .. baseMods]).Select(result => result.Attributes.StarRating).ToArray()
            : [calculator.Calculate([.. constraints, .. baseMods]).StarRating];
        Assert.That(actual, Is.Not.Empty);
        Assert.That(actual.All(double.IsFinite), Is.True);
        Assert.That(actual, Is.EqualTo(baseline).Within(1e-12));
        var expected = BmsStarRatingProcessor.Compute(timings, beatmap.LayoutVariant, computeExpectedHitLeniency(lr2 ? 40 : 45));
        Assert.That(actual[^1], Is.EqualTo(expected.StarRating).Within(1e-12));
    }

    [TestCase(BmsLayoutVariant.Bme7K, 2, 45)]
    [TestCase(BmsLayoutVariant.Bms5K, 2, 37.5)]
    [TestCase(BmsLayoutVariant.Popn9K, 2, 35)]
    public void TestStarRatingProcessorHitLeniencyUsesBmsGreatWindow(BmsLayoutVariant layout, int rank, double greatWindow)
    {
        Assert.That(BmsGameplayProfile.INSTANCE.RatingWindowFor(layout, rank, null), Is.EqualTo(greatWindow).Within(1e-12));
    }

    private static List<BmsNoteTiming> createDenseNoteTimings()
    {
        var noteTimings = new List<BmsNoteTiming>(2500);

        for (var i = 0; i < 2500; i++)
        {
            var startTime = i * 37;
            var column = i % 8;

            noteTimings.Add(i % 11 == 0 ? new BmsNoteTiming(column, startTime, startTime + 420) : new BmsNoteTiming(column, startTime, startTime));
        }

        return noteTimings;
    }

    private static List<BmsNoteTiming> createSparseNoteTimings() =>
    [
        new(0, 0, 0),
        new(3, 180, 180),
        new(5, 360, 720),
        new(1, 1080, 1080),
        new(6, 1320, 1320),
        new(2, 1680, 2100),
        new(7, 2460, 2460),
    ];

    private static List<BmsNoteTiming> createSimpleNoteTimings(int totalColumns) =>
    [
        new(0, 0, 0),
        new(Math.Min(1, totalColumns - 1), 180, 180),
        new(Math.Min(2, totalColumns - 1), 360, 720),
    ];

    private static BmsBeatmap createSimpleBeatmap(int rank = 2, double? exRank = null)
    {
        var beatmap = new BmsBeatmap
        {
            BeatmapInfo = new BeatmapInfo(new BmsRuleset().RulesetInfo),
            LayoutVariant = BmsLayoutVariant.Bme7K, Rank = rank, ExRank = exRank,
        };
        beatmap.HitObjects.AddRange([
            new BmsNote { Beatmap = beatmap, Column = 0, StartTime = 0 },
            new BmsNote { Beatmap = beatmap, Column = 1, StartTime = 180 },
            new BmsLongNote { Beatmap = beatmap, Column = 2, StartTime = 360, Duration = 360 },
        ]);
        BmsTestBeatmaps.SetupBeatmapInfo(beatmap, beatmap.BeatmapInfo.Ruleset);
        new BmsDifficultyInfo { Rank = rank, ExRank = exRank, LayoutVariant = beatmap.LayoutVariant }.WriteToOsuDifficulty(beatmap);
        return beatmap;
    }

    private static double computeExpectedHitLeniency(double greatWindowMs)
    {
        var x = 0.3 * Math.Sqrt(greatWindowMs / 500.0);
        return Math.Min(x, 0.6 * (x - 0.09) + 0.09);
    }

    [Test]
    public void TestDifficultyCalculatorUsesModRate()
    {
        var beatmap = createSimpleBeatmap();

        var calculator = new BmsDifficultyCalculator(new BmsRuleset().RulesetInfo, new TestWorkingBeatmap(beatmap));
        var doubleTime = new BmsModDoubleTime
        {
            SpeedChange =
            {
                Value = 1.75,
            },
        };

        var attributes = calculator.Calculate([doubleTime]);
        var expected = BmsStarRatingProcessor.Compute(createSimpleNoteTimings(8), beatmap.LayoutVariant, computeExpectedHitLeniency(45), 1.75).StarRating;

        Assert.That(attributes.StarRating, Is.EqualTo(expected).Within(1e-12));
    }

    [Test]
    public void TestDifficultyCalculatorTimedPathUsesExRank()
    {
        var beatmap = createSimpleBeatmap(0, 200);

        var calculator = new BmsDifficultyCalculator(new BmsRuleset().RulesetInfo, new TestWorkingBeatmap(beatmap));
        var result = calculator.CalculateTimed();
        var expected = BmsStarRatingProcessor.Compute(createSimpleNoteTimings(8), beatmap.LayoutVariant, computeExpectedHitLeniency(90));
        Assert.That(result[^1].Attributes.StarRating, Is.EqualTo(expected.StarRating).Within(1e-12));
    }

    [Test]
    public void TestMixedChartWithSimultaneousHoldTailsKeepsItsRating()
    {
        var notes = Enumerable.Range(0, 24).SelectMany(index =>
        {
            var time = 500d + index * 240;
            return new BmsNoteTiming[]
            {
                new(index % 4 + 1, time, time + 180),
                new(index % 3 + 5, time + 30, time + 180),
                new((index % 4 + 2) % 4 + 1, time + 60, time + 60),
                new((index % 4 + 3) % 4 + 1, time + 120, time + 120),
            };
        }).ToArray();
        var result = BmsStarRatingProcessor.Compute(notes, BmsLayoutVariant.Bme7K, computeExpectedHitLeniency(45));

        Assert.Multiple(() =>
        {
            Assert.That(result.StarRating, Is.EqualTo(4.154662137003555).Within(1e-10));
            Assert.That(result.Percentile93, Is.EqualTo(6.901563444524515).Within(1e-10));
            Assert.That(result.Percentile83, Is.EqualTo(6.8670714585773585).Within(1e-10));
            Assert.That(result.WeightedMean, Is.EqualTo(6.6540182045334815).Within(1e-10));
        });
    }

    [Test]
    public void DifferentChartSizesKeepIndependentResults()
    {
        var denseNoteTimings = createDenseNoteTimings();
        var sparseNoteTimings = createSparseNoteTimings();
        var tolerance = computeExpectedHitLeniency(45);
        var dense = BmsStarRatingProcessor.Compute(denseNoteTimings, BmsLayoutVariant.Bme7K, tolerance);
        var denseReference = dense.StarRating;
        var sparse = BmsStarRatingProcessor.Compute(sparseNoteTimings, BmsLayoutVariant.Bme7K, tolerance);

        Assert.Multiple(() =>
        {
            Assert.That(dense.StarRating, Is.EqualTo(denseReference));
            Assert.That(sparse.StarRating, Is.LessThan(denseReference));
        });
    }
}
