using System.Linq;
using NUnit.Framework;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Gauge;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;
using osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osuTK;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Result.Statistic;

[TestFixture]
public class BmsGaugeHistoryGraphTest
{
    private static BmsBeatmap createBeatmap(double duration = 2000) => new()
    {
        LayoutVariant = BmsLayoutVariant.Bme7K,
        Total = 200,
        HitObjects =
        {
            new BmsNote { StartTime = duration / 2 },
            new BmsNote { StartTime = duration },
        },
    };

    [Test]
    public void TestAutoGaugeCreatesParallelGaugeSeries()
    {
        var history = new[]
        {
            BmsTestHealth.History(1000,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Hazard, 0, true),
                new BmsGaugeStateSnapshot(BmsGaugeType.ExHard, 0, true),
                new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 0.6, false),
                new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.8, false),
                new BmsGaugeStateSnapshot(BmsGaugeType.Easy, 0.9, false),
                new BmsGaugeStateSnapshot(BmsGaugeType.AssistEasy, 1, false),
            ]),
        };
        var series = BmsGaugeHistoryGraph.CreateSeries(2000, history);

        Assert.That(series.Select(s => s.Name.ToString()), Is.EqualTo([
            "Hazard", "ExHard", "Hard", "Normal", "Easy", "Assist Easy",
        ]));
        Assert.That(series.Single(s => s.Name.ToString() == "Hazard").Segments.Single().Points[^1].Health, Is.Zero);
        var finalGauge = series.Single(s => s.Name.ToString() == "Hard");
        Assert.That(finalGauge.IsFinalUsedGauge, Is.True);
        Assert.That(finalGauge.LineRadius, Is.GreaterThan(series.Where(s => !s.IsFinalUsedGauge).Max(s => s.LineRadius)));
    }

    [Test]
    public void TestEmptyHistoryHasNoSeries()
    {
        Assert.That(BmsGaugeHistoryGraph.CreateSeries(2000, []), Is.Empty);
    }

    [Test]
    public void TestAutoGaugeDisplaysRecordedFailureAndSelectedLayer()
    {
        GameplayHealthHistoryEvent[] history =
        [
            BmsTestHealth.History(1000,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 0, true),
                new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.2, false),
            ]),
            BmsTestHealth.History(3000,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 0, true),
                new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.82, false),
            ]),
        ];

        var data = BmsResultStatisticsData.Create(new ScoreInfo(), createBeatmap(), history);
        Assert.That(data.GaugeDuration, Is.EqualTo(3000));
        var series = data.Gauges;

        var hard = series.Single(s => s.Name.ToString() == "Hard").Segments.Single();
        Assert.That(hard.FailurePoint, Is.Not.Null);
        Assert.That(hard.Points[^1].Health, Is.Zero);
        Assert.That(series.Single(s => s.Name.ToString() == "Normal").IsFinalUsedGauge, Is.True);
    }

    [Test]
    public void TestCourseAutoGaugeCreatesOnlyCourseGaugeSeries()
    {
        var history = new[]
        {
            BmsTestHealth.History(1000,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.ExHardClass, 0, true),
                new BmsGaugeStateSnapshot(BmsGaugeType.ExClass, 0.8, false),
                new BmsGaugeStateSnapshot(BmsGaugeType.Class, 0.9, false),
            ]),
        };
        var series = BmsGaugeHistoryGraph.CreateSeries(2000, history);

        Assert.That(series.Select(s => s.Name.ToString()), Is.EqualTo(["ExHard Class", "ExClass", "Class"]));
        Assert.That(series.Single(s => s.Name.ToString() == "ExClass").IsFinalUsedGauge, Is.True);
    }

    [Test]
    public void TestCourseGaugeDoesNotContinueAfterPreviousStageFailure()
    {
        var firstScore = new ScoreInfo { Mods = [new BmsModAutoGauge()] };
        GameplayHealthHistoryEvent[] firstHistory =
        [
            BmsTestHealth.History(1000,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 0, true),
                new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.5, false),
            ]),
        ];
        var secondScore = new ScoreInfo { Mods = [new BmsModAutoGauge()] };
        GameplayHealthHistoryEvent[] secondHistory =
        [
            BmsTestHealth.History(0,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.5, false),
            ]),
            BmsTestHealth.History(1000,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.6, false),
            ]),
        ];

        var series = BmsResultStatisticsData.CreateCourse(
        [
            BmsResultStatisticsData.Create(firstScore, createBeatmap(), gauges: firstHistory),
            BmsResultStatisticsData.Create(secondScore, createBeatmap(), gauges: secondHistory),
        ]).Gauges;

        Assert.Multiple(() =>
        {
            Assert.That(series.Single(gauge => gauge.Name.ToString() == "Hard").Segments, Has.Count.EqualTo(1));
            var normal = series.Single(gauge => gauge.Name.ToString() == "Normal");
            Assert.That(normal.Segments[1].Points[0].Health, Is.EqualTo(normal.Segments[0].Points[^1].Health));
        });
    }

    [Test]
    public void TestCombinedFailuresEndEachPathAndRetainTheFullTimeline()
    {
        var history = BmsGaugeHistoryGraph.CreateSeries(2000,
        [
            BmsTestHealth.History(0, [new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 1, false)]),
            BmsTestHealth.History(1000, [new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 0, true)]),
        ]);
        var series = BmsGaugeHistoryGraph.CreateCourseSeries([history, history, []], [2000, 2000, 1000]).Single();

        Assert.That(series.IsFinalUsedGauge, Is.True);
        Assert.That(series.Segments.Select(segment => segment.Points[^1].Time), Is.EqualTo([0.2f, 0.6f]).Within(0.001));
        Assert.That(series.Segments.All(segment => segment.FailurePoint == segment.Points[^1]), Is.True);
    }

    [Test]
    public void TestCourseGaugeStartsEachStageAtPreviousEndingHealth()
    {
        var firstHistory = new[]
        {
            BmsTestHealth.History(0, [new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 1, false)]),
            BmsTestHealth.History(1000, [new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 0.6, false)]),
        };
        var secondHistory = new[]
        {
            BmsTestHealth.History(0, [new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 0.6, false)]),
            BmsTestHealth.History(1000, [new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 0.8, false)]),
        };
        var series = BmsGaugeHistoryGraph.CreateCourseSeries(
        [
            BmsGaugeHistoryGraph.CreateSeries(2000, firstHistory),
            BmsGaugeHistoryGraph.CreateSeries(2000, secondHistory),
        ], [2000, 2000]).Single();

        Assert.That(series.Segments, Has.Count.EqualTo(2));
        Assert.That(series.Segments[1].Points[0].Health, Is.EqualTo(series.Segments[0].Points[^1].Health));
    }

    [Test]
    public void TestCourseGaugeUsesStageDurationProportions()
    {
        var firstScore = new ScoreInfo
        {
            Mods = [new BmsModHardGauge()],
            HitEvents = [new HitEvent(0, 1, HitResult.Perfect, new BmsNote { StartTime = 1000 }, null, null)],
        };
        var secondScore = new ScoreInfo
        {
            Mods = [new BmsModHardGauge()],
            HitEvents = [new HitEvent(0, 1, HitResult.Perfect, new BmsNote { StartTime = 3000 }, null, null)],
        };
        var data = BmsResultStatisticsData.CreateCourse(
        [
            BmsResultStatisticsData.Create(firstScore, createBeatmap(1000),
                [BmsTestHealth.History(1000, [new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 1, false)])]),
            BmsResultStatisticsData.Create(secondScore, createBeatmap(3000),
                [BmsTestHealth.History(3000, [new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 1, false)])]),
        ]);
        var series = data.Gauges.Single();
        var boundaries = data.StageBoundaries;

        Assert.Multiple(() =>
        {
            Assert.That(series.Segments[0].Points[^1].Time, Is.EqualTo(0.25f).Within(0.001));
            Assert.That(series.Segments[1].Points[0].Time, Is.EqualTo(0.25f).Within(0.001));
            Assert.That(boundaries, Is.EqualTo([0.25f]).Within(0.001));
        });
    }

    [Test]
    public void TestEndFailureMarkerCentreStaysOnFailurePoint()
    {
        var graphSize = new Vector2(300, 180);
        var position = new BmsGaugeHistoryGraph.GaugePoint(1, 0.4f).Position * graphSize;

        Assert.That(position.X, Is.EqualTo(graphSize.X).Within(0.001));
        Assert.That(position.Y, Is.EqualTo(graphSize.Y * 0.6f).Within(0.001));
    }

    [Test]
    public void TestGaugeFailedByEventAtStageStartIsDisplayed()
    {
        GameplayHealthHistoryEvent[] history =
        [
            BmsTestHealth.History(0,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 0, true),
            ]),
        ];

        var series = BmsGaugeHistoryGraph.CreateSeries(2000, history);

        var segment = series.Single().Segments.Single();
        Assert.That(segment.Points, Has.Count.EqualTo(1));
        Assert.That(segment.FailurePoint!.Value.Time, Is.Zero);
    }

    [Test]
    public void TestSingleGaugeHistoryCreatesSingleSeries()
    {
        var series = BmsGaugeHistoryGraph.CreateSeries(2000,
            [BmsTestHealth.History(1000, [new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 1, false)])]);

        Assert.That(series, Has.Count.EqualTo(1));
        Assert.That(series.Single().Name.ToString(), Is.EqualTo("Hard"));
        Assert.That(series.Single().IsFinalUsedGauge, Is.True);
        Assert.That(series.Single().Segments.Single().Points[^1].Time, Is.EqualTo(1));
    }

    [Test]
    public void TestGrooveGaugeFailurePointIsRecordedAtEndWhenBelowClearThreshold()
    {
        var segment = BmsGaugeHistoryGraph.CreateSeries(2000,
            [BmsTestHealth.History(1000, [new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.4, false)])]).Single().Segments.Single();

        Assert.That(segment.FailurePoint, Is.Not.Null);
        Assert.That(segment.FailurePoint!.Value.Time, Is.EqualTo(1));
        Assert.That(segment.FailurePoint.Value.Health, Is.EqualTo(0.4f).Within(0.001));
    }

    [Test]
    public void TestGrooveGaugeCanRecoverFromMinimumHealth()
    {
        var history = new[]
        {
            BmsTestHealth.History(1000, [new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.02, false)]),
            BmsTestHealth.History(2000, [new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.8, false)]),
        };
        var segment = BmsGaugeHistoryGraph.CreateSeries(2000, history).Single().Segments.Single();

        Assert.That(segment.FailurePoint, Is.Null);
        Assert.That(segment.Points.Min(p => p.Health), Is.EqualTo(0.02f).Within(0.001));
        Assert.That(segment.Points[^1].Health, Is.GreaterThanOrEqualTo(0.8f));
    }

    [Test]
    public void TestGaugeFailureUsesPlayableBeatmapDuration()
    {
        GameplayHealthHistoryEvent[] history =
        [
            BmsTestHealth.History(1500,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 0, true),
            ]),
        ];
        var beatmap = new BmsBeatmap
        {
            LayoutVariant = BmsLayoutVariant.Bme7K,
            HitObjects =
            {
                new BmsLongNote { StartTime = 1000, Duration = 500 },
                new BmsNote { StartTime = 3000 },
            },
        };

        var segment = BmsResultStatisticsData.Create(new ScoreInfo(), beatmap, history).Gauges.Single().Segments.Single();

        Assert.That(segment.FailurePoint, Is.Not.Null);
        Assert.That(segment.FailurePoint!.Value.Time, Is.EqualTo(0.5f));
        Assert.That(segment.Points[^1].Time, Is.EqualTo(0.5f));
    }

    [Test]
    public void TestHistoryPreservesCanonicalSnapshotOrder()
    {
        GameplayHealthHistoryEvent[] history =
        [
            BmsTestHealth.History(2000,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.7, false),
                new BmsGaugeStateSnapshot(BmsGaugeType.Easy, 0.8, false),
            ]),
            BmsTestHealth.History(1000,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.6, false),
                new BmsGaugeStateSnapshot(BmsGaugeType.Easy, 0.9, false),
            ]),
        ];

        var series = BmsGaugeHistoryGraph.CreateSeries(2000, history);

        var easySeries = series.Single(s => s.Name.ToString() == "Easy");

        Assert.That(easySeries.IsFinalUsedGauge, Is.True);
        Assert.That(easySeries.Segments.Single().Points[^1].Health, Is.EqualTo(0.9f));
        Assert.That(easySeries.Segments.Single().Points.Select(p => p.Time), Is.Ordered.Ascending);
    }

    [Test]
    public void TestHistoryUsesSelectedLayer()
    {
        GameplayHealthHistoryEvent[] history =
        [
            BmsTestHealth.History(1000,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.6, false),
                new BmsGaugeStateSnapshot(BmsGaugeType.Easy, 0.7, false),
            ]),
        ];

        var series = BmsGaugeHistoryGraph.CreateSeries(2000, history);

        Assert.That(series.Single(s => s.Name.ToString() == "Easy").IsFinalUsedGauge, Is.True);
        Assert.That(series.Single(s => s.Name.ToString() == "Normal").IsFinalUsedGauge, Is.False);
    }

    [Test]
    public void TestSurvivalGaugeFailurePointIsRecordedAtZeroHealthEvent()
    {
        var history = new[]
        {
            BmsTestHealth.History(1000, [new BmsGaugeStateSnapshot(BmsGaugeType.ExHard, 0.5, false)]),
            BmsTestHealth.History(7000, [new BmsGaugeStateSnapshot(BmsGaugeType.ExHard, 0, true)]),
            BmsTestHealth.History(8000, [new BmsGaugeStateSnapshot(BmsGaugeType.ExHard, 0, true)]),
        };
        var segment = BmsGaugeHistoryGraph.CreateSeries(8000, history).Single().Segments.Single();

        Assert.That(segment.FailurePoint, Is.Not.Null);
        Assert.That(segment.Points, Has.Count.EqualTo(3));
        Assert.That(segment.FailurePoint!.Value.Time, Is.EqualTo(0.875f).Within(0.001));
        Assert.That(segment.FailurePoint.Value.Health, Is.Zero);
    }
}
