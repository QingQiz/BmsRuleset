using NUnit.Framework;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;
using osu.Game.Rulesets.BmsRuleset.UI.SongSelect.Lamp;
using osu.Game.Scoring;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.SongSelect;

[TestFixture]
public class BmsScoreSelectionModTest
{
    [TestCase(false, false, true)]
    [TestCase(false, true, false)]
    [TestCase(true, false, false)]
    [TestCase(true, true, true)]
    public void Lr2RequiresMatchingProfile(bool scoreHasMod, bool selectionHasMod, bool expectedMatch)
    {
        var score = new ScoreInfo { Mods = scoreHasMod ? [new BmsModLr2()] : [] };

        Assert.That(BmsLampScoreSelector.MatchesSelectedMods(score, selectionHasMod ? [new BmsModLr2()] : []), Is.EqualTo(expectedMatch));
    }

    [TestCase(false, false, true)]
    [TestCase(false, true, true)]
    [TestCase(true, false, false)]
    [TestCase(true, true, true)]
    public void AutoScratchAcceptsScoresWithoutMod(bool scoreHasMod, bool selectionHasMod, bool expectedMatch)
    {
        var score = new ScoreInfo { Mods = scoreHasMod ? [new BmsModAutoScratch()] : [] };

        Assert.That(BmsLampScoreSelector.MatchesSelectedMods(score, selectionHasMod ? [new BmsModAutoScratch()] : []), Is.EqualTo(expectedMatch));
    }

    [Test]
    public void ProfileAndReductionRulesApplyTogether()
    {
        var profile = new ScoreInfo { Mods = [new BmsModLr2()] };
        var combined = new ScoreInfo { Mods = [new BmsModLr2(), new BmsModAutoScratch()] };

        Assert.Multiple(() =>
        {
            Assert.That(BmsLampScoreSelector.MatchesSelectedMods(profile, [new BmsModLr2(), new BmsModAutoScratch()]), Is.True);
            Assert.That(BmsLampScoreSelector.MatchesSelectedMods(combined, [new BmsModLr2(), new BmsModAutoScratch()]), Is.True);
            Assert.That(BmsLampScoreSelector.MatchesSelectedMods(combined, [new BmsModLr2()]), Is.False);
            Assert.That(BmsLampScoreSelector.MatchesSelectedMods(combined, [new BmsModAutoScratch()]), Is.False);
        });
    }

    [Test]
    public void TestSameAcronymDoesNotReplaceOptedInMod()
    {
        var score = new ScoreInfo { Mods = [new BmsModAutoScratch()] };
        Assert.That(BmsLampScoreSelector.MatchesSelectedMods(score, [new UnrelatedMod()]), Is.False);
    }

    [Test]
    public void TestDoubleTimeSelectionRequiresAtLeastSelectedSpeed()
    {
        var score = new ScoreInfo { Mods = [new BmsModDoubleTime { SpeedChange = { Value = 1.5 } }] };

        Assert.Multiple(() =>
        {
            Assert.That(BmsLampScoreSelector.MatchesSelectedMods(score, []), Is.True);
            Assert.That(BmsLampScoreSelector.MatchesSelectedMods(score, [new BmsModDoubleTime { SpeedChange = { Value = 1.2 } }]), Is.True);
            Assert.That(BmsLampScoreSelector.MatchesSelectedMods(score, [new BmsModDoubleTime { SpeedChange = { Value = 1.6 } }]), Is.False);
        });
    }

    [Test]
    public void TestRateEligibilityMatrix()
    {
        double[] rates = [0.5, 0.6, 0.8, 1.0, 1.2, 1.5];
        foreach (var scoreRate in rates)
        foreach (var selectedRate in rates)
        {
            var score = new ScoreInfo { Mods = modsForRate(scoreRate) };
            Assert.That(BmsLampScoreSelector.MatchesSelectedMods(score, modsForRate(selectedRate)),
                Is.EqualTo(scoreRate >= selectedRate), $"Score {scoreRate}, selection {selectedRate}");
            score.Mods = [..score.Mods, new BmsModAutoScratch()];
            Assert.That(BmsLampScoreSelector.MatchesSelectedMods(score, modsForRate(selectedRate)), Is.False);
            Assert.That(BmsLampScoreSelector.MatchesSelectedMods(score, [..modsForRate(selectedRate), new BmsModAutoScratch()]),
                Is.EqualTo(scoreRate >= selectedRate));
        }
    }

    private static Mod[] modsForRate(double rate) => rate switch
    {
        < 1 => [new BmsModHalfTime { SpeedChange = { Value = rate } }],
        > 1 => [new BmsModDoubleTime { SpeedChange = { Value = rate } }],
        _ => [],
    };

    private sealed class UnrelatedMod : BmsModMirror
    {
        public override string Acronym => new BmsModAutoScratch().Acronym;
    }
}
