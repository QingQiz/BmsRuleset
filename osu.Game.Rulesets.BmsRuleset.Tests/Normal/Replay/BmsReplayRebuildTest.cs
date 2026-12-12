using System.Linq;
using NUnit.Framework;
using RhythmEngine.Profiles.Bms;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Framework;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Replay;

[TestFixture]
public class BmsReplayRebuildTest
{
    [Test]
    public void ScoreResetClearsFailureAndTheUnmodifiedScore()
    {
        var note = new BmsNote { StartTime = 1000, Column = 1 };
        var beatmap = new BmsBeatmap { LayoutVariant = BmsLayoutVariant.Bms5K, HitObjects = { note } };
        note.Beatmap = beatmap;
        using var processor = new BmsScoreProcessor();
        processor.ApplyBeatmap(beatmap);
        processor.ApplyTestResult(new BmsJudgementResult(note, note.CreateJudgement()) { Type = HitResult.Perfect });
        processor.FailScore(new ScoreInfo());
        Assert.That(processor.Rank.Value, Is.EqualTo(ScoreRank.F));
        Assert.That(processor.TotalScoreWithoutMods.Value, Is.GreaterThan(0));

        processor.ResetReplayState();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(processor.Rank.Value, Is.EqualTo(ScoreRank.X));
            Assert.That(processor.TotalScore.Value, Is.Zero);
            Assert.That(processor.TotalScoreWithoutMods.Value, Is.Zero);
            Assert.That(processor.Accuracy.Value, Is.EqualTo(1));
            Assert.That(processor.Combo.Value, Is.Zero);
            Assert.That(processor.HasCompleted.Value, Is.False);
            Assert.That(processor.JudgementEvents, Is.Empty);
        }
    }

    [Test]
    public void GaugeResetPreservesTheOriginalSeed([Values] bool course, [Values] bool explicitSeed)
    {
        using var processor = new BmsHealthProcessor();
        processor.Gauge().SetGaugeType(course ? BmsGaugeType.ExClass : BmsGaugeType.Hard, BmsGaugeProfileFamily.Lr2, explicitSeed ? 0.43 : null);
        var expected = explicitSeed ? 0.43 : processor.Gauge().GaugeProfile.InitialHealth;

        for (var attempt = 0; attempt < 3; attempt++)
        {
            processor.ApplyTestBodyTick(false);
            processor.ResetReplayState();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(processor.Health.Value, Is.EqualTo(expected));
                Assert.That(processor.Gauge().CurrentGaugeStates.Single().Health, Is.EqualTo(expected));
                Assert.That(processor.HasFailed, Is.False);
                Assert.That(processor.CurrentHealth.HasFailed, Is.False);
            }
        }
    }

    [Test]
    public void SilentRebuildPreservesFailurePolicyAndRestoresNotifications([Values] bool allowFailure)
    {
        using var score = new BmsScoreProcessor();
        score.ApplyBeatmap(new BmsBeatmap { LayoutVariant = BmsLayoutVariant.Bme7K });
        using var health = new BmsHealthProcessor();
        health.Gauge().SetGaugeType(BmsGaugeType.Hazard);
        var failures = 0;
        var judgements = 0;
        var nonConsuming = 0;
        health.Failed += () =>
        {
            failures++;
            return true;
        };
        health.NewJudgement += _ => judgements++;
        score.NewJudgement += _ => judgements++;
        score.NonConsumingJudgementRegistered += _ => nonConsuming++;
        var note = new BmsNote { StartTime = 1000, Column = 1 };

        using (new BmsReplayRebuildScope(score, health, () => allowFailure))
        {
            var result = new BmsJudgementResult(note, note.CreateJudgement()) { Type = HitResult.Ok };
            health.ApplyTestResult(result);
            score.ApplyTestResult(result);
            score.ApplyTestEmptyPoor(1001);
            Assert.That(health.HasFailed, Is.EqualTo(allowFailure));
            Assert.That(health.CurrentHealth.HasFailed, Is.True);
        }

        Assert.That(failures + judgements + nonConsuming, Is.Zero);
        health.ResetReplayState();
        health.TriggerFailure();
        score.ApplyTestResult(new BmsJudgementResult(note, note.CreateJudgement()) { Type = HitResult.Perfect });
        score.ApplyTestEmptyPoor(2000);
        Assert.Multiple(() =>
        {
            Assert.That(failures, Is.EqualTo(1));
            Assert.That(judgements, Is.EqualTo(1));
            Assert.That(nonConsuming, Is.EqualTo(1));
        });
    }
}
