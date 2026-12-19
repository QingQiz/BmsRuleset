using System;
using System.Linq;
using NUnit.Framework;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Result.Statistic;

[TestFixture]
public class BmsTimelineStatisticTest
{
    [Test]
    public void TestCourseDataKeepsNotesForUnplayedStages()
    {
        var playedBeatmap = new BmsBeatmap
        {
            LayoutVariant = BmsLayoutVariant.Bme7K,
            HitObjects = { new BmsNote { StartTime = 1000, Column = 1 } },
        };
        var unplayedBeatmap = new BmsBeatmap
        {
            LayoutVariant = BmsLayoutVariant.Bme7K,
            HitObjects = { new BmsNote { StartTime = 1000, Column = 2 } },
        };
        var playedScore = new ScoreInfo
        {
            Passed = true,
            HitEvents =
            [
                new HitEvent(0, 1, HitResult.Perfect, new BmsNote { StartTime = 1000, Column = 1 }, null, null),
            ],
        };

        var data = BmsResultStatisticsData.CreateCourse(
        [
            BmsResultStatisticsData.Create(playedScore, playedBeatmap),
            BmsResultStatisticsData.Create(new ScoreInfo(), unplayedBeatmap),
        ]).Timeline;

        Assert.Multiple(() =>
        {
            Assert.That(data.Notes.Sum(category => category.Buckets.Sum()), Is.EqualTo(2));
            Assert.That(data.Judgements.Sum(category => category.Buckets.Sum()), Is.EqualTo(1));
            Assert.That(data.FastSlow.Sum(category => category.Buckets.Sum()), Is.EqualTo(0));
        });
    }

    [Test]
    public void TestCourseDataUsesStageDurationProportions()
    {
        var firstBeatmap = new BmsBeatmap
        {
            LayoutVariant = BmsLayoutVariant.Bme7K,
            HitObjects = { new BmsNote { StartTime = 1000, Column = 1 } },
        };
        var secondBeatmap = new BmsBeatmap
        {
            LayoutVariant = BmsLayoutVariant.Bme7K,
            HitObjects = { new BmsNote { StartTime = 3000, Column = 2 } },
        };
        var data = BmsResultStatisticsData.CreateCourse(
        [
            BmsResultStatisticsData.Create(new ScoreInfo { Passed = true }, firstBeatmap),
            BmsResultStatisticsData.Create(new ScoreInfo { Passed = true }, secondBeatmap),
        ]).Timeline;

        var columnWidths = data.ColumnWidths;

        Assert.Multiple(() =>
        {
            Assert.That(columnWidths.Sum(), Is.EqualTo(1).Within(0.001));
            Assert.That(columnWidths.Take(15).Sum(), Is.EqualTo(0.25f).Within(0.001));
            var notes = data.Notes.Single(category => category.Label == BmsStrings.Note).Buckets;
            Assert.That(notes[14], Is.EqualTo(1));
            Assert.That(notes[59], Is.EqualTo(1));
            Assert.That(data.StageBoundaries, Is.EqualTo([0.25f]).Within(0.001));
        });
    }

    [TestCase(1)]
    [TestCase(7)]
    [TestCase(10)]
    [TestCase(12)]
    [TestCase(20)]
    [TestCase(60)]
    [TestCase(61)]
    [TestCase(120)]
    public void TestPracticeSummaryPreservesCountsWithinSixtyColumns(int rounds)
    {
        var map = new BmsBeatmap { LayoutVariant = BmsLayoutVariant.Bme7K };
        var hits = Enumerable.Range(0, 60).Select(i =>
        {
            var note = new BmsNote { Column = 1, StartTime = i * 1000 + 500 };
            map.HitObjects.Add(note);
            return new HitEvent((i % 3 - 1) * 10, 1, HitResult.Perfect, note, null, null);
        }).ToArray();
        var stage = BmsTimelineStatistic.CreateData(BmsGameplayProfile.INSTANCE, map, hits, hits, 60000);
        var data = BmsTimelineStatistic.CreateCourseData(Enumerable.Repeat(stage, rounds).ToArray());
        var notes = data.Notes.Single(category => category.Label == BmsStrings.Note).Buckets;

        Assert.Multiple(() =>
        {
            Assert.That(data.Duration, Is.EqualTo(60000 * rounds));
            Assert.That(data.ColumnWidths, Has.Count.EqualTo(60));
            Assert.That(data.ColumnWidths.Sum(), Is.EqualTo(1).Within(0.00001));
            Assert.That(data.ColumnWidths, Is.All.GreaterThan(0));
            Assert.That(data.StageBoundaries, Has.Count.EqualTo(Math.Min(rounds, 60) - 1));
            Assert.That(notes.Sum(), Is.EqualTo(60 * rounds));
            Assert.That(data.Judgements.Single(category => category.Label == BmsStrings.ResultJudgement(HitResult.Perfect)).Buckets, Is.EqualTo(notes));
            Assert.That(data.TimingCounts, Is.EqualTo((20 * rounds, 20 * rounds)));
            Assert.That(stage.Notes.Single(category => category.Label == BmsStrings.Note).Buckets, Is.All.EqualTo(1));
            if (rounds == 120 || 60 % rounds == 0)
                Assert.That(notes, Is.All.EqualTo(rounds));
            if (rounds is 60 or 120)
                Assert.That(data.StageBoundaries, Is.EqualTo(Enumerable.Range(1, 59).Select(i => i / 60f)).Within(0.00001));
        });
    }

    [Test]
    public void TestMergedColumnUsesRawCountsForUnequalRounds()
    {
        var early = round(1, -5, HitResult.Perfect);
        var late = round(3, 30, HitResult.Great);
        var combined = BmsTimelineStatistic.CreateCourseData([early, late, .. Enumerable.Repeat(early, 118)]);

        Assert.Multiple(() =>
        {
            Assert.That(combined.FastSlow.Select(category => category.Buckets[0]), Is.EqualTo([1, 3]));
            Assert.That(combined.Judgements.Single(category => category.Label == BmsStrings.ResultJudgement(HitResult.Perfect)).Buckets[0], Is.EqualTo(1));
            Assert.That(combined.Judgements.Single(category => category.Label == BmsStrings.ResultJudgement(HitResult.Great)).Buckets[0], Is.EqualTo(3));
            Assert.That(combined.Notes.Sum(category => category.Buckets[0]), Is.EqualTo(4));
            Assert.That(combined.Notes.Sum(category => category.Buckets[1]), Is.EqualTo(2));
        });

        static BmsTimelineStatistic.TimelineData round(int count, int offset, HitResult result)
        {
            var map = new BmsBeatmap { LayoutVariant = BmsLayoutVariant.Bme7K };
            var hits = Enumerable.Range(1, count).Select(column =>
            {
                var note = new BmsNote { StartTime = 1000, Column = column };
                map.HitObjects.Add(note);
                return new HitEvent(offset, 1, result, note, null, null);
            }).ToArray();
            return BmsTimelineStatistic.CreateData(BmsGameplayProfile.INSTANCE, map, hits, hits);
        }
    }

    [Test]
    public void TestDurationIncludesLongNoteEndTime()
    {
        var beatmap = new BmsBeatmap
        {
            LayoutVariant = BmsLayoutVariant.Bme7K,
            HitObjects = { new BmsLongNote { StartTime = 1000, Duration = 2000, Column = 1 } },
        };

        var data = BmsTimelineStatistic.CreateData(BmsGameplayProfile.INSTANCE, beatmap, [], []);

        Assert.That(data.Duration, Is.EqualTo(3000));
    }

    [Test]
    public void TestNotesExcludeLandmines()
    {
        var note = new BmsNote { StartTime = 1000, Column = 1 };
        var mine = new BmsLandmine { StartTime = 2000, Column = 2 };
        var beatmap = new BmsBeatmap
        {
            LayoutVariant = BmsLayoutVariant.Bme7K,
            HitObjects = { note, mine },
        };

        var data = BmsTimelineStatistic.CreateData(BmsGameplayProfile.INSTANCE, beatmap, [], []);

        Assert.Multiple(() =>
        {
            Assert.That(data.Notes.Select(category => category.Label), Does.Not.Contain(BmsStrings.Mine));
            Assert.That(data.Notes.Sum(category => category.Buckets.Sum()), Is.EqualTo(1));
        });
    }
}
