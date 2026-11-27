using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using System.Linq;
using NUnit.Framework;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Events;
using osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Result.Statistic;

[TestFixture]
public class BmsJudgementEventConsumerTest
{
    private static (ScoreInfo Score, BmsJudgementEvent[] Events) createStandardLongNoteScore(HitResult result)
    {
        var longNote = new BmsLongNote { StartTime = 1000, Duration = 500, Column = 1 };
        BmsJudgementEvent[] events =
        [
            new(BmsJudgementSource.From(longNote), result,
            [
                new BmsTimingObservation(BmsTimingObservationKind.LongNoteHead, 1000, 988, 1, HitResult.Perfect),
                new BmsTimingObservation(BmsTimingObservationKind.LongNoteTail, 1500, 1519, 1, result),
            ]),
        ];
        var score = new ScoreInfo
        {
            Passed = true, HitEvents = BmsJudgementEventProjection.CreateTimingHitEvents(events)
        };
        return (score, events);
    }

    private static BmsBeatmap createBeatmap() => new()
    {
        LayoutVariant = BmsLayoutVariant.Bme7K,
        TotalColumns = 8,
        Total = 200,
        HitObjects =
        {
            new BmsLongNote { StartTime = 1000, Duration = 500, Column = 1 },
            new BmsNote { StartTime = 2000, Column = 2 },
        },
    };

    [Test]
    public void TestTimingProjectionMarksLongNoteRelease()
    {
        var score = createStandardLongNoteScore(HitResult.Great);
        var data = BmsResultTimingStatistics.Create(BmsGameplayProfile.INSTANCE, createBeatmap(), score.Score.HitEvents).Scatter;

        Assert.Multiple(() =>
        {
            Assert.That(score.Score.HitEvents[0].HitObject, Is.TypeOf<BmsNote>());
            Assert.That(score.Score.HitEvents[1].HitObject, Is.TypeOf<BmsLongNoteTailHitObject>());
            Assert.That(data.Overall.Points.Select(point => point.IsRelease), Is.EqualTo([false, true]));
        });
    }

    [Test]
    public void TestTimelineUsesCanonicalResultAndBothTimingObservations()
    {
        var score = createStandardLongNoteScore(HitResult.Great);
        var data = BmsTimelineStatistic.CreateData(BmsGameplayProfile.INSTANCE, createBeatmap(), score.Score.HitEvents,
            BmsJudgementEventProjection.CreateScoringHitEvents(score.Events));

        Assert.Multiple(() =>
        {
            Assert.That(data.Judgements.Categories.Sum(category => category.Buckets.Sum()), Is.EqualTo(1));
            Assert.That(data.FastSlow.Categories.Sum(category => category.Buckets.Sum()), Is.EqualTo(2));
        });
    }
}
