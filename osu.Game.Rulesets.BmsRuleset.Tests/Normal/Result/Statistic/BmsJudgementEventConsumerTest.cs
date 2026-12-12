using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Events;
using osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Result.Statistic;

[TestFixture]
public class BmsJudgementEventConsumerTest
{
    private static (List<HitEvent> Timing, List<HitEvent> Scoring) createStandardLongNoteScore(HitResult result)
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
        return BmsJudgementEventProjection.Project(events, 0);
    }

    private static BmsBeatmap createBeatmap() => new()
    {
        LayoutVariant = BmsLayoutVariant.Bme7K,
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
        var data = BmsResultTimingStatistics.Create(BmsGameplayProfile.INSTANCE, createBeatmap(), score.Timing).Scatter;

        Assert.Multiple(() =>
        {
            Assert.That(score.Timing[0].HitObject, Is.TypeOf<BmsNote>());
            Assert.That(score.Timing[1].HitObject, Is.TypeOf<BmsLongNoteTailHitObject>());
            Assert.That(data.Overall.Points.Select(point => point.IsRelease), Is.EqualTo([false, true]));
        });
    }

    [Test]
    public void TestTimelineUsesCanonicalResultAndBothTimingObservations()
    {
        var score = createStandardLongNoteScore(HitResult.Great);
        var data = BmsTimelineStatistic.CreateData(BmsGameplayProfile.INSTANCE, createBeatmap(), score.Timing, score.Scoring);

        Assert.Multiple(() =>
        {
            Assert.That(data.Judgements.Categories.Sum(category => category.Buckets.Sum()), Is.EqualTo(1));
            Assert.That(data.FastSlow.Categories.Sum(category => category.Buckets.Sum()), Is.EqualTo(2));
        });
    }
}
