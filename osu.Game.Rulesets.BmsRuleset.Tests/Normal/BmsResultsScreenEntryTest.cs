using NUnit.Framework;
using osu.Game.Rulesets.BmsRuleset.UI.Result;
using osu.Game.Scoring;
using osu.Game.Screens.Play;
using osu.Game.Screens.Ranking;
using osu.Game.Screens.RankingV2;
using osu.Game.Screens.OnlinePlay.DailyChallenge;
using NativeSongSelect = osu.Game.Screens.Select.SongSelect;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal;

[TestFixture]
public class BmsResultsScreenEntryTest
{
    private ScoreInfo score = null!;

    [SetUp]
    public void SetUp() => score = new ScoreInfo { Ruleset = new BmsRuleset().RulesetInfo };

    [TestCase(ScoreRank.A, 0.6, false)]
    [TestCase(ScoreRank.A, 7.0 / 9, true)]
    [TestCase(ScoreRank.SH, 0.8, false)]
    [TestCase(ScoreRank.X, 0.98, true)]
    [TestCase(ScoreRank.F, 0, true)]
    public void TestArgonRankAnimationWithStoredAccuracy(ScoreRank rank, double accuracy, bool expected)
    {
        score.Rank = rank;
        score.Accuracy = accuracy;
        Assert.That(BmsResultLayout.CanAnimateArgonRank(score), Is.EqualTo(expected));
    }

    [Test]
    public void TestSoloResultsPreserveScoreAndCapabilities([Values] bool useV2, [Values] bool retry, [Values] bool replay)
    {
        using ScreenWithBeatmapBackground original = useV2
            ? new SoloResultsScreenV2(score) { CanRetry = retry, AllowWatchingReplay = replay }
            : new SoloResultsScreen(score) { AllowRetry = retry, AllowWatchingReplay = replay };
        using var replacement = BmsResultsScreenEntryPatcher.GetReplacement(original);

        Assert.Multiple(() =>
        {
            Assert.That(BmsResultsScreenEntryPatcher.IsInstalled, Is.True);
            Assert.That(replacement, Is.Not.Null);
            Assert.That(replacement!.Score, Is.SameAs(score));
            Assert.That(replacement.SelectedScore.Value, Is.SameAs(score));
            Assert.That(replacement.AllowRetry, Is.EqualTo(retry));
            Assert.That(replacement.AllowWatchingReplay, Is.EqualTo(replay));
        });
    }

    [Test]
    public void TestOtherRulesetKeepsNativeResults([Values] bool useV2)
    {
        score.Ruleset = new RulesetInfo { ShortName = "mania" };
        using ScreenWithBeatmapBackground screen = useV2 ? new SoloResultsScreenV2(score) : new SoloResultsScreen(score);
        Assert.That(BmsResultsScreenEntryPatcher.GetReplacement(screen), Is.Null);
    }

    [Test]
    public void TestSpecialisedNativeResultsAreNotReplaced()
    {
        using var screen = new SpectatorResultsScreen(score);
        Assert.That(BmsResultsScreenEntryPatcher.GetReplacement(screen), Is.Null);
    }

    [Test]
    public void TestOwnedScreenIsNotReplaced()
    {
        using var screen = new BmsResultsScreen(score);
        Assert.That(BmsResultsScreenEntryPatcher.GetReplacement(screen), Is.Null);
    }

    [Test]
    public void TestMatchingResultCanStartReplayWithoutLeavingScreen()
    {
        using var screen = new BmsResultsScreen(score);
        using var nativeScreen = new SoloResultsScreen(score);
        var validScreens = new[] { typeof(NativeSongSelect), typeof(DailyChallenge) };

        Assert.That(BmsResultsScreenEntryPatcher.ShouldUseResultAsReplayOrigin(screen, validScreens), Is.True);
        Assert.That(BmsResultsScreenEntryPatcher.ShouldUseResultAsReplayOrigin(nativeScreen, validScreens), Is.False);
        Assert.That(BmsResultsScreenEntryPatcher.ShouldUseResultAsReplayOrigin(screen, [typeof(NativeSongSelect)]), Is.False);
    }
}
