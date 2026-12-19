using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using System.Linq;
using NUnit.Framework;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Framework;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Events;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Result.Statistic;

[TestFixture]
public class BmsHitOffsetStatisticTest
{
    [TestCase(BmsLongNoteMode.LongNote)]
    [TestCase(BmsLongNoteMode.ChargeNote)]
    [TestCase(BmsLongNoteMode.HellChargeNote)]
    public void TestLongNoteEndpointsKeepRealOffsets(BmsLongNoteMode mode)
    {
        var longNote = new BmsLongNote { Kind = mode.ToNoteKind(), Column = 1, StartTime = 1000, Duration = 500 };
        var beatmap = createBeatmap(BmsLayoutVariant.Bms5K);
        beatmap.LockedLongNoteMode = mode;
        beatmap.HitObjects.Add(longNote);
        longNote.Beatmap = beatmap;

        var processor = new BmsScoreProcessor();
        processor.ApplyBeatmap(beatmap);

        if (mode == BmsLongNoteMode.LongNote)
        {
            var endpoints = new[]
            {
                new BmsLongNoteEndpointResult(longNote, BmsLongNoteEndpointKind.Head, 987, 1, HitResult.Great),
                new BmsLongNoteEndpointResult(longNote, BmsLongNoteEndpointKind.Tail, 1519, 1, HitResult.Great),
            };
            processor.ApplyTestResult(new BmsLongNoteJudgementResult(longNote, longNote.CreateJudgement(), endpoints) { Type = HitResult.Great });
        }
        else
        {
            processor.ApplyTestSyntheticEndpoint(
                new BmsLongNoteEndpointResult(longNote, BmsLongNoteEndpointKind.Head, 987, 1, HitResult.Great));
            processor.ApplyTestSyntheticEndpoint(
                new BmsLongNoteEndpointResult(longNote, BmsLongNoteEndpointKind.Tail, 1519, 1, HitResult.Great));
        }

        var score = new ScoreInfo();
        processor.PopulateScore(score);
        var statistics = BmsResultTimingStatistics.Create(BmsGameplayProfile.INSTANCE, beatmap, score.HitEvents).Offset;

        Assert.Multiple(() =>
        {
            Assert.That(score.HitEvents.Select(e => e.TimeOffset), Is.EqualTo([-13, 19]));
            Assert.That(score.HitEvents.Select(e => e.HitObject.StartTime), Is.EqualTo([1000, 1500]));
            Assert.That(score.HitEvents[0].HitObject, Is.TypeOf<BmsNote>());
            Assert.That(score.HitEvents[1].HitObject, Is.TypeOf<BmsLongNoteTailHitObject>());
            Assert.That(score.HitEvents.Select(e => e.TimeOffset), Does.Not.Contain(0));
            Assert.That(statistics.Overall.Count, Is.EqualTo(2));
            Assert.That(statistics.Overall.BinsByResult.Values.SelectMany(b => b).Sum(), Is.EqualTo(2));
        });
    }

    private static BmsBeatmap createBeatmap(BmsLayoutVariant variant) => new()
    {
        LayoutVariant = variant,
    };

    [Test]
    public void TestPmsStatisticsHaveNoScratch()
    {
        var statistics = BmsResultTimingStatistics.Create(BmsGameplayProfile.INSTANCE,
            createBeatmap(BmsLayoutVariant.Popn9K),
            [
                new HitEvent(12, 1, HitResult.Great, new BmsNote { Column = 0, StartTime = 1000 }, null, null),
                new HitEvent(-8, 1, HitResult.Perfect, new BmsNote { Column = 8, StartTime = 1500 }, null, null),
            ]).Offset;

        Assert.That(statistics.Keys.Select(k => k.Label), Is.EqualTo(Enumerable.Range(1, 9).Select(BmsStrings.Key)));
        Assert.That(statistics.Keys[0].Summary.Count, Is.EqualTo(1));
        Assert.That(statistics.Keys[8].Summary.Count, Is.EqualTo(1));
        Assert.That(statistics.Keys.Any(k => k.Label == BmsStrings.Scratch), Is.False);
    }

    [Test]
    public void TestPoorUsesEdgeMatchingTimingDirection()
    {
        var statistics = BmsResultTimingStatistics.Create(BmsGameplayProfile.INSTANCE,
            createBeatmap(BmsLayoutVariant.Bms5K),
            [
                new HitEvent(-500, 1, HitResult.Meh, new BmsNote { Column = 0, StartTime = 1000 }, null, null),
                new HitEvent(500, 1, HitResult.Meh, new BmsNote { Column = 0, StartTime = 2000 }, null, null),
            ]).Offset;

        var poorBins = statistics.Overall.BinsByResult[HitResult.Meh];

        Assert.Multiple(() =>
        {
            Assert.That(poorBins[0], Is.EqualTo(1));
            Assert.That(poorBins[^1], Is.EqualTo(1));
        });
    }

    [Test]
    public void TestCourseHistogramRebinsOriginalOffsetsAcrossStages()
    {
        var beatmap = createBeatmap(BmsLayoutVariant.Bms5K);
        var first = BmsResultStatisticsData.Create(new ScoreInfo
        {
            HitEvents = [new HitEvent(-12, 1, HitResult.Good, new BmsNote { Column = 1, StartTime = 1000 }, null, null)],
        }, beatmap);
        var second = BmsResultStatisticsData.Create(new ScoreInfo
        {
            HitEvents = [new HitEvent(187, 1, HitResult.Good, new BmsNote { Column = 1, StartTime = 1000 }, null, null)],
        }, beatmap);

        var course = BmsResultStatisticsData.CreateCourse([first, second]);

        Assert.Multiple(() =>
        {
            Assert.That(first.Offset.Overall.BinSize, Is.EqualTo(1));
            Assert.That(second.Offset.Overall.BinSize, Is.EqualTo(4));
            Assert.That(course.Offset.Overall.BinSize, Is.EqualTo(4));
            Assert.That(course.Offset.Overall.BinsByResult[HitResult.Good][47], Is.EqualTo(1));
            Assert.That(course.Offset.Overall.BinsByResult[HitResult.Good][97], Is.EqualTo(1));
            Assert.That(course.Offset.Keys[1].Summary.Count, Is.EqualTo(2));
        });
    }

    [Test]
    public void TestStatisticsAreGroupedByKey()
    {
        var statistics = BmsResultTimingStatistics.Create(BmsGameplayProfile.INSTANCE,
            createBeatmap(BmsLayoutVariant.Bms5K),
            [
                new HitEvent(-12, 1, HitResult.Great, new BmsNote { Column = 0, StartTime = 1000 }, null, null),
                new HitEvent(8, 1, HitResult.Perfect, new BmsNote { Column = 0, StartTime = 1500 }, null, null),
                new HitEvent(30, 1, HitResult.Good, new BmsNote { Column = 1, StartTime = 2000 }, null, null),
                new HitEvent(-20, 1, HitResult.Ok, new BmsNote { Column = 1, StartTime = 2500 }, null, null),
                new HitEvent(500, 1, HitResult.Meh, new BmsNote { Column = 0, StartTime = 2750 }, null, null),
                new HitEvent(100, 1, HitResult.Miss, new BmsNote { Column = 0, StartTime = 3000 }, null, null),
                new HitEvent(0, 1, HitResult.Miss, new HitObject { StartTime = 3250 }, null, null),
                new HitEvent(5, 1, HitResult.Great, new HitObject { StartTime = 3500 }, null, null),
            ]).Offset;

        Assert.That(statistics.Overall.Count, Is.EqualTo(7));
        Assert.That(statistics.Overall.AverageOffset, Is.EqualTo(1.5).Within(0.001));
        Assert.That(statistics.Overall.StandardDeviation, Is.EqualTo(19.358).Within(0.001));
        Assert.That(statistics.Overall.BinSize, Is.EqualTo(1));
        Assert.That(statistics.Overall.BinsByResult.Values, Has.All.Length.EqualTo(101));
        Assert.That(statistics.Overall.BinsByResult.Values.SelectMany(b => b).Sum(), Is.EqualTo(7));
        Assert.That(statistics.Overall.BinsByResult[HitResult.Meh][^1], Is.EqualTo(1));
        Assert.That(statistics.Overall.BinsByResult[HitResult.Miss][0], Is.EqualTo(2));

        Assert.That(statistics.Keys.Select(k => k.Label), Is.EqualTo(new[] { BmsStrings.Scratch }.Concat(Enumerable.Range(1, 5).Select(BmsStrings.Key))));
        Assert.That(statistics.Keys[0].Summary.Count, Is.EqualTo(4));
        Assert.That(statistics.Keys[0].Summary.AverageOffset, Is.EqualTo(-2).Within(0.001));
        Assert.That(statistics.Keys[0].Summary.StandardDeviation, Is.EqualTo(10).Within(0.001));
        Assert.That(statistics.Keys[1].Summary.Count, Is.EqualTo(2));
        Assert.That(statistics.Keys[1].Summary.AverageOffset, Is.EqualTo(5).Within(0.001));
        Assert.That(statistics.Keys[1].Summary.StandardDeviation, Is.EqualTo(25).Within(0.001));
        Assert.That(statistics.Keys[2].Summary.Count, Is.Zero);
        Assert.That(statistics.Keys[2].Summary.StandardDeviation, Is.Zero);
    }

    [Test]
    public void TestHistogramRoundsInEventOrderWhileScatterSortsByChartTime()
    {
        var beatmap = createBeatmap(BmsLayoutVariant.Bms5K);
        var data = BmsResultStatisticsData.Create(new ScoreInfo
        {
            HitEvents =
            [
                new HitEvent(0.5, 1, HitResult.Great, new BmsNote { Column = 0, StartTime = 1001 }, null, null),
                new HitEvent(1.5, 1, HitResult.Perfect, new BmsNote { Column = 1, StartTime = 1000 }, null, null),
                new HitEvent(0.75, 1, HitResult.Good, new BmsNote { Column = 0, StartTime = 1001 }, null, null),
            ],
        }, beatmap);

        Assert.Multiple(() =>
        {
            Assert.That(data.Scatter.Overall.Points.Select(point => point.Offset), Is.EqualTo([1.5, 0.5, 0.75]));
            Assert.That(data.Scatter.Keys[0].Data.Points.Select(point => point.Offset), Is.EqualTo([0.5, 0.75]));
            Assert.That(data.Offset.Overall.BinsByResult[HitResult.Great][51], Is.EqualTo(1));
            Assert.That(data.Offset.Overall.BinsByResult[HitResult.Perfect][51], Is.EqualTo(1));
        });
    }

    [Test]
    public void TestPressAndReleaseFiltersRecalculateOffsetSummary()
    {
        var statistics = BmsResultTimingStatistics.Create(BmsGameplayProfile.INSTANCE,
            createBeatmap(BmsLayoutVariant.Bms5K),
            [
                new HitEvent(20, 1, HitResult.Great, new BmsNote { Column = 0, StartTime = 1000 }, null, null),
                new HitEvent(40, 1, HitResult.Great, new BmsNote { Column = 0, StartTime = 2000 }, null, null),
                new HitEvent(-10, 1, HitResult.Great, new BmsLongNoteTailHitObject { Column = 0, StartTime = 3000 }, null, null),
            ]).Offset;

        var press = BmsHitOffsetStatistic.FilterStatistics(statistics, true, false, includeKeys: true);
        var release = BmsHitOffsetStatistic.FilterStatistics(statistics, false, true, includeKeys: true);
        var none = BmsHitOffsetStatistic.FilterStatistics(statistics, false, false, includeKeys: true);
        var collapsed = BmsHitOffsetStatistic.FilterStatistics(statistics, false, true, includeKeys: false);

        Assert.Multiple(() =>
        {
            Assert.That(press.Overall.Count, Is.EqualTo(2));
            Assert.That(press.Overall.AverageOffset, Is.EqualTo(30));
            Assert.That(press.Overall.BinsByResult[HitResult.Great].Sum(), Is.EqualTo(2));
            Assert.That(release.Overall.Count, Is.EqualTo(1));
            Assert.That(release.Overall.AverageOffset, Is.EqualTo(-10));
            Assert.That(release.Keys[0].Summary.Count, Is.EqualTo(1));
            Assert.That(collapsed.Overall.AverageOffset, Is.EqualTo(release.Overall.AverageOffset));
            Assert.That(collapsed.Keys, Is.Empty);
            Assert.That(none.Overall.Count, Is.Zero);
            Assert.That(none.Overall.BinsByResult, Is.Empty);
        });
    }
}
