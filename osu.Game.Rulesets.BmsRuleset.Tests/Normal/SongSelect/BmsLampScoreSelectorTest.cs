using System;
using System.Collections.Generic;
using NUnit.Framework;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Gauge;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.LongNoteMode;
using osu.Game.Rulesets.BmsRuleset.UI.SongSelect.Lamp;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.SongSelect;

[TestFixture]
public class BmsScoreSelectorLampTest
{
    [TestCase(typeof(BmsModHideScratch))]
    [TestCase(typeof(BmsModNoMine))]
    [TestCase(typeof(BmsModAutoScratch))]
    [TestCase(typeof(BmsModConstant))]
    [TestCase(typeof(BmsModHalfTime))]
    public void TestNoSelectedModsExcludesSignificantModScores(Type modType)
    {
        var noModScore = score(900);
        var modScore = score(1_000, create(modType));

        Assert.That(BmsLampScoreSelector.SelectPanelResult([modScore, noModScore], []).Score, Is.SameAs(noModScore));
    }

    [TestCase(typeof(BmsModHideScratch))]
    [TestCase(typeof(BmsModNoMine))]
    public void TestSelectedNoteRemovalModKeepsNoModScore(Type modType)
    {
        var noModScore = score(1_000);
        var modScore = score(900, create(modType));

        Assert.That(BmsLampScoreSelector.SelectPanelResult([noModScore, modScore], [create(modType)]).Score, Is.SameAs(noModScore));
    }

    [Test]
    public void TestSelectedAutoScratchKeepsNoModScore()
    {
        var noModScore = score(1_000);
        var autoScratchScore = score(900, new BmsModAutoScratch());

        Assert.That(BmsLampScoreSelector.SelectPanelResult([noModScore, autoScratchScore], [new BmsModAutoScratch()]).Score, Is.SameAs(noModScore));
    }

    [TestCase(typeof(BmsModHalfTime), typeof(BmsModDoubleTime))]
    [TestCase(typeof(BmsModDoubleTime), typeof(BmsModHalfTime))]
    public void TestRateAdjustModsAcceptFasterScores(Type selectedRateModType, Type otherRateModType)
    {
        var selectedRateScore = score(900, create(selectedRateModType));
        var otherRateScore = score(1_000, create(otherRateModType));

        Assert.That(BmsLampScoreSelector.SelectPanelResult([otherRateScore, selectedRateScore], [create(selectedRateModType)]).Score, Is.SameAs(selectedRateModType == typeof(BmsModHalfTime) ? otherRateScore : selectedRateScore));
    }

    [TestCase(typeof(BmsModHalfTime), 0.80)]
    [TestCase(typeof(BmsModDoubleTime), 1.75)]
    public void TestRateAdjustModsMatchSpeedChange(Type rateModType, double selectedSpeed)
    {
        var selectedRateScore = score(900, rateMod(rateModType, selectedSpeed));
        var defaultRateScore = score(1_000, create(rateModType));

        Assert.That(BmsLampScoreSelector.SelectPanelResult([defaultRateScore, selectedRateScore], [rateMod(rateModType, selectedSpeed)]).Score, Is.SameAs(selectedRateScore));
        Assert.That(BmsLampScoreSelector.SelectPanelResult([selectedRateScore], [create(rateModType)]).Score, Is.SameAs(selectedRateScore));
    }

    [TestCase(typeof(BmsModHalfTime))]
    [TestCase(typeof(BmsModDoubleTime))]
    public void TestRateAdjustModsIgnorePitchSetting(Type rateModType)
    {
        var mod = create(rateModType);

        switch (mod)
        {
            case BmsModHalfTime halfTime:
                halfTime.AdjustPitch.Value = true;
                break;

            case BmsModDoubleTime doubleTime:
                doubleTime.AdjustPitch.Value = true;
                break;
        }

        var existingScore = score(1_000, mod);

        Assert.That(BmsLampScoreSelector.SelectPanelResult([existingScore], [create(rateModType)]).Score, Is.SameAs(existingScore));
    }

    [Test]
    public void TestSelectedHalfTimeKeepsNoModScore()
    {
        var noModScore = score(1_000);
        var halfTimeScore = score(900, new BmsModHalfTime());

        Assert.That(BmsLampScoreSelector.SelectPanelResult([noModScore, halfTimeScore], [new BmsModHalfTime()]).Score, Is.SameAs(noModScore));
    }

    [Test]
    public void TestSelectedConstantKeepsNoModScore()
    {
        var noModScore = score(1_000);
        var constantScore = score(900, new BmsModConstant());

        Assert.That(BmsLampScoreSelector.SelectPanelResult([noModScore, constantScore], [new BmsModConstant()]).Score, Is.SameAs(noModScore));
    }

    [Test]
    public void TestOtherModsDoNotAffectMatching()
    {
        var mirrorScore = score(1_000, new BmsModMirror());
        var noModScore = score(900);

        Assert.That(BmsLampScoreSelector.SelectPanelResult([noModScore, mirrorScore], []).Score, Is.SameAs(mirrorScore));
        Assert.That(BmsLampScoreSelector.SelectPanelResult([noModScore, mirrorScore], [new BmsModMirror()]).Score, Is.SameAs(mirrorScore));
    }

    [Test]
    public void TestSelectedDoubleTimeHidesScoreWithoutMod()
    {
        Assert.That(BmsLampScoreSelector.SelectPanelResult([score(1_000)], [new BmsModDoubleTime()]).Score, Is.Null);
    }

    [TestCase(typeof(BmsModHardGauge))]
    [TestCase(typeof(BmsModExHardGauge))]
    [TestCase(typeof(BmsModHazardGauge))]
    public void TestSelectedNonDoubleTimeModKeepsScore(Type modType)
    {
        var existingScore = score(1_000);

        Assert.That(BmsLampScoreSelector.SelectPanelResult([existingScore], [create(modType)]).Score, Is.SameAs(existingScore));
    }

    [Test]
    public void TestOnlyAdditionalDoubleTimeHidesExistingLamp()
    {
        var autoScratchScore = score(1_000, new BmsModAutoScratch());

        Assert.That(BmsLampScoreSelector.SelectPanelResult([autoScratchScore], [new BmsModAutoScratch(), new BmsModHideScratch()]).Score, Is.SameAs(autoScratchScore));
        Assert.That(BmsLampScoreSelector.SelectPanelResult([autoScratchScore], [new BmsModAutoScratch(), new BmsModHardGauge()]).Score, Is.SameAs(autoScratchScore));
        Assert.That(BmsLampScoreSelector.SelectPanelResult([autoScratchScore], [new BmsModAutoScratch(), new BmsModDoubleTime()]).Score, Is.Null);
    }

    [Test]
    public void TestDifficultyReductionModsUseSubsetMatching()
    {
        var hideScratchScore = score(1_000, new BmsModHideScratch());
        var hideScratchConstantScore = score(1_000, new BmsModHideScratch(), new BmsModConstant());

        Assert.That(BmsLampScoreSelector.SelectPanelResult([hideScratchScore], [new BmsModHideScratch(), new BmsModConstant()]).Score, Is.SameAs(hideScratchScore));
        Assert.That(BmsLampScoreSelector.SelectPanelResult([hideScratchConstantScore], [new BmsModHideScratch()]).Score, Is.Null);
        Assert.That(BmsLampScoreSelector.SelectPanelResult([hideScratchConstantScore], [new BmsModHideScratch(), new BmsModConstant(), new BmsModHalfTime()]).Score, Is.SameAs(hideScratchConstantScore));
        Assert.That(BmsLampScoreSelector.SelectPanelResult([hideScratchConstantScore], [new BmsModHideScratch(), new BmsModHalfTime()]).Score, Is.Null);
    }

    [TestCase(typeof(BmsModLongNote))]
    [TestCase(typeof(BmsModChargeNote))]
    [TestCase(typeof(BmsModHellChargeNote))]
    public void TestLongNoteModeModsDoNotAffectMatching(Type modType)
    {
        var noModScore = score(900);
        var modeScore = score(1_000, create(modType));

        // LongNote mode scores remain eligible for an unmodified selection.
        Assert.That(BmsLampScoreSelector.SelectPanelResult([modeScore, noModScore], []).Score, Is.SameAs(modeScore));
        // Selecting a LongNote mode does not hide an unmodified score.
        Assert.That(BmsLampScoreSelector.SelectPanelResult([noModScore], [create(modType)]).Score, Is.SameAs(noModScore));
        Assert.That(BmsLampScoreSelector.SelectPanelResult([modeScore], [create(modType)]).Score, Is.SameAs(modeScore));
    }

    [TestCase(typeof(BmsModLongNote), typeof(BmsModChargeNote))]
    [TestCase(typeof(BmsModLongNote), typeof(BmsModHellChargeNote))]
    [TestCase(typeof(BmsModChargeNote), typeof(BmsModLongNote))]
    [TestCase(typeof(BmsModChargeNote), typeof(BmsModHellChargeNote))]
    [TestCase(typeof(BmsModHellChargeNote), typeof(BmsModLongNote))]
    [TestCase(typeof(BmsModHellChargeNote), typeof(BmsModChargeNote))]
    public void TestDifferentLongNoteModeScoresCrossMatch(Type scoreModType, Type selectedModType)
    {
        var modeScore = score(1_000, create(scoreModType));

        Assert.That(BmsLampScoreSelector.SelectPanelResult([modeScore], [create(selectedModType)]).Score, Is.SameAs(modeScore));
    }

    [Test]
    public void TestBetterLampFromEasierScoreIsSelected()
    {
        var harderClear = score(1_000, ScoreRank.D, stats((HitResult.Perfect, 1), (HitResult.Ok, 1)));
        var easierFullCombo = score(900, ScoreRank.A, stats((HitResult.Perfect, 1), (HitResult.Good, 1)), new BmsModHideScratch());

        Assert.That(BmsLampScoreSelector.SelectPanelResult([harderClear, easierFullCombo], [new BmsModHideScratch()]).Score, Is.SameAs(easierFullCombo));
    }

    [TestCase(typeof(BmsModNoGood))]
    [TestCase(typeof(BmsModNoGreat))]
    public void TestNoGoodNoGreatModsDoNotAffectMatching(Type modType)
    {
        var noModScore = score(1_000);
        var constrainedScore = score(900, create(modType));

        // NG/NE scores remain eligible for an unmodified selection.
        Assert.That(BmsLampScoreSelector.SelectPanelResult([constrainedScore], []).Score, Is.SameAs(constrainedScore));

        // Selecting NG/NE does not hide an unmodified score.
        Assert.That(BmsLampScoreSelector.SelectPanelResult([noModScore], [create(modType)]).Score, Is.SameAs(noModScore));

        // A NG/NE score remains eligible regardless of the selected Mod.
        Assert.That(BmsLampScoreSelector.SelectPanelResult([constrainedScore], [create(modType)]).Score, Is.SameAs(constrainedScore));
    }

    [Test]
    public void TestNoGoodAndNoGreatScoresCrossMatch()
    {
        var noGoodScore = score(1_000, new BmsModNoGood());
        var noGreatScore = score(900, new BmsModNoGreat());

        Assert.That(BmsLampScoreSelector.SelectPanelResult([noGreatScore], [new BmsModNoGood()]).Score, Is.SameAs(noGreatScore));
        Assert.That(BmsLampScoreSelector.SelectPanelResult([noGoodScore], [new BmsModNoGreat()]).Score, Is.SameAs(noGoodScore));
    }

    [Test]
    public void TestBestMatchingScoreUsesPanelLocalRankOrdering()
    {
        var earlierScore = score(1_000, date: new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var laterScore = score(1_000, date: new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero));
        var lowerScore = score(900, date: new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero));

        Assert.That(BmsLampScoreSelector.SelectPanelResult([laterScore, lowerScore, earlierScore], []).Score, Is.SameAs(earlierScore));
    }

    [Test]
    public void BestLampAndHighestRankCanComeFromDifferentAttempts()
    {
        var highScoreClear = score(1_000, ScoreRank.A, stats((HitResult.Perfect, 1), (HitResult.Ok, 1)));
        var lowScoreHardClear = score(900, ScoreRank.D, stats((HitResult.Perfect, 1), (HitResult.Ok, 1)), new BmsModHardGauge());

        var result = BmsLampScoreSelector.SelectPanelResult([highScoreClear, lowScoreHardClear], []);
        Assert.That(result.Score, Is.SameAs(lowScoreHardClear));
        Assert.That(result.Rank, Is.EqualTo(ScoreRank.A));
    }

    private static ScoreInfo score(long totalScore, params Mod[] mods) =>
        score(totalScore, DateTimeOffset.UtcNow, mods);

    private static ScoreInfo score(long totalScore, DateTimeOffset date, params Mod[] mods) => new()
    {
        TotalScore = totalScore,
        Date = date,
        Mods = mods,
    };

    private static ScoreInfo score(long totalScore, ScoreRank rank, Dictionary<HitResult, int> statistics, params Mod[] mods)
    {
        var score = BmsScoreSelectorLampTest.score(totalScore, mods);
        score.Rank = rank;
        score.Statistics = statistics;
        return score;
    }

    private static Dictionary<HitResult, int> stats(params (HitResult result, int count)[] entries)
    {
        var statistics = new Dictionary<HitResult, int>();

        foreach (var (result, count) in entries)
            statistics[result] = count;

        return statistics;
    }

    private static Mod create(Type type) => (Mod)Activator.CreateInstance(type)!;

    private static Mod rateMod(Type type, double speedChange)
    {
        var mod = (ModRateAdjust)create(type);
        mod.SpeedChange.Value = speedChange;
        return mod;
    }
}
