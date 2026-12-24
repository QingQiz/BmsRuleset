using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using RhythmEngine.Profiles.Bms;
using RhythmEngine.Profiles.Common;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Gameplay.Judgement;

[TestFixture]
public partial class BmsJudgementProfileCacheTest
{
    [Test]
    public void ConcurrentConfigurationsKeepWindowsAndDeadlinesIsolated()
    {
        var requests = (from layout in new[] { BmsLayoutVariant.Bms5K, BmsLayoutVariant.Bme7KDouble, BmsLayoutVariant.Popn9K }
                        from rate in new[] { .25, .75, 1.3580245 }
                        from column in new[] { 0, 1, 15 }
                        from tail in new[] { false, true }
                        from modifiers in new[] { BmsJudgementModifiers.None, BmsJudgementModifiers.NoBad, BmsJudgementModifiers.Lr2oraja | BmsJudgementModifiers.NoGood }
                        select (layout, rate, column, tail, modifiers)).ToArray();
        var expected = requests.Select(r => BmsTestJudgements.GetTiming(r.layout, r.column, r.rate, r.tail, r.modifiers)).ToArray();
        Parallel.For(0, 4, worker =>
        {
            for (var i = 0; i < requests.Length; i++)
            {
                var index = (i + worker) % requests.Length;
                var r = requests[index];
                var actual = BmsTestJudgements.GetTiming(r.layout, r.column, r.rate, r.tail, r.modifiers);
                Assert.That(actual.Windows.Entries, Is.EqualTo(expected[index].Windows.Entries));
                Assert.That(actual.PassiveDeadline, Is.EqualTo(expected[index].PassiveDeadline));
                Assert.That(actual.LongNoteHeadDeadline, Is.EqualTo(expected[index].LongNoteHeadDeadline));
            }
        });
    }

    [Test]
    public void MineDisplayWindowsFollowLocalRankAndScratchWithoutChangingTheirTrigger()
    {
        var chart = new BmsBeatmap { LayoutVariant = BmsLayoutVariant.Bme7K, ExRank = 120 };
        chart.HitObjects.AddRange([
            new BmsLandmine { Beatmap = chart, Column = 1, StartTime = 1000 },
            new BmsLandmine { Beatmap = chart, Column = 2, StartTime = 1200 },
            new BmsLandmine { Beatmap = chart, Column = 0, StartTime = 1400 },
            new BmsLandmine { Beatmap = chart, Column = 1, StartTime = 1600, ExRank = 80 },
        ]);
        using var score = new BmsScoreProcessor();
        score.ApplyBeatmap(chart);
        // 120% of the normal rank falls just below 0.9 in binary; the scratch window truncates to 26,999 microseconds.
        Assert.That(chart.HitObjects.Select(note => note.HitWindows.WindowFor(HitResult.Perfect)), Is.EqualTo([18, 18, 26.999, 12]));
        var compiled = score.EngineChart;
        Assert.That(chart.HitObjects.Select(note => compiled.TimingFor(note).HeadDeadline), Is.All.Zero);
    }

    [Test]
    public void SelectedProfilesKeepSharedChartAndOtherAttemptsIsolated()
    {
        var decoded = BmsBeatmapDecoder.DecodeBytes("#BPM 120\n#RANK 2\n#00018:01"u8.ToArray());
        var beatmap = (BmsBeatmap)new BmsBeatmapConverter(decoded, new BmsRuleset()).Convert();
        var note = beatmap.HitObjects[0];
        note.ApplyDefaults(beatmap.ControlPointInfo, beatmap.Difficulty);
        var sourceWindows = note.HitWindows;
        var first = new BmsEngineChart(beatmap, GameplayProfile.FromMods([new BmsModNoBad()]));
        var second = new BmsEngineChart(beatmap, GameplayProfile.FromMods([new BmsModLr2()]));
        var original = new BmsEngineChart(beatmap);
        Assert.That(first.TimingFor(note).HeadWindows.Entries.Any(window => window.Result == BmsResults.BAD), Is.False);
        Assert.That(second.Profile.CreateHitWindows(note, second.TimingFor(note), NoteParts.HEAD).WindowFor(HitResult.Perfect), Is.EqualTo(18));
        Assert.That(original.Profile.CreateHitWindows(note, original.TimingFor(note), NoteParts.HEAD).WindowFor(HitResult.Perfect), Is.EqualTo(15));
        Assert.That(note.HitWindows, Is.SameAs(sourceWindows));
        Assert.That(note.CloneForConversion().Beatmap, Is.SameAs(beatmap));

        using var score = new BmsScoreProcessor();
        score.Mods.Value = [new BmsModLr2()];
        score.ApplyBeatmap(beatmap);
        Assert.That(note.HitWindows.WindowFor(HitResult.Perfect), Is.EqualTo(18));
        score.Mods.Value = [];
        score.ApplyBeatmap(beatmap);
        Assert.That(note.HitWindows.WindowFor(HitResult.Perfect), Is.EqualTo(15));
        Assert.That(second.Profile.CreateHitWindows(note, second.TimingFor(note), NoteParts.HEAD).WindowFor(HitResult.Perfect), Is.EqualTo(18));
    }
}
