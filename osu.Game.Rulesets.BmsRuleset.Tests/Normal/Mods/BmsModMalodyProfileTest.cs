using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Common;
using RhythmEngine.Profiles.Malody;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.IO.Input;
using osu.Game.Rulesets.BmsRuleset.Tests.Normal.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.UI.SongSelect;
using osu.Game.Rulesets.BmsRuleset.UI.SongSelect.Lamp;
using osu.Game.Online.Leaderboards;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Tests.Beatmaps;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Mods;

[TestFixture]
public class BmsModMalodyProfileTest
{
    [TestCase(BmsMalodyClient.ClassicPc, HitResult.Great)]
    [TestCase(BmsMalodyClient.ClassicMobile, HitResult.Perfect)]
    [TestCase(BmsMalodyClient.VStandard, HitResult.Perfect)]
    [TestCase(BmsMalodyClient.VPro, HitResult.Great)]
    public void ClientPresetAffectsReplayAndAutoplay(BmsMalodyClient client, HitResult tapResult)
    {
        var ruleset = new BmsRuleset();
        var mod = (BmsModMalodyProfile)ruleset.GetModsFor(ModType.Fun).Single(mod => mod is BmsModMalodyProfile);
        mod.Client.Value = client;
        Mod[] mods = [mod];
        var beatmap = createPlayableBeatmap(mods);
        using var score = new BmsScoreProcessor();
        score.Mods.Value = mods;
        score.ApplyBeatmap(beatmap);

        Assert.That(beatmap.HitObjects.OfType<BmsLandmine>(), Is.Empty);
        var hold = beatmap.HitObjects.OfType<BmsLongNote>().Single();
        Assert.That(hold.Kind, Is.EqualTo(KeyNoteKind.Hold));
        Assert.That(score.MaximumCombo, Is.EqualTo(12));

        var tap = beatmap.HitObjects.OfType<BmsNote>().Single();
        var replay = new osu.Game.Replays.Replay
        {
            HasReceivedAllFrames = true,
            Frames = [new BmsReplayFrame(tap.StartTime + 40, BmsAction.Key1), new BmsReplayFrame(tap.StartTime + 41),
                new BmsReplayFrame(hold.StartTime, BmsAction.Key2), new BmsReplayFrame(hold.EndTime + 1)],
        };
        var stored = BmsTestReplayArchive.RoundTrip(new Score
        {
            ScoreInfo = new ScoreInfo { Ruleset = ruleset.RulesetInfo, Mods = mods },
            Replay = replay,
        });
        Assert.That(stored.ScoreInfo.Mods.OfType<BmsModMalodyProfile>().Single().Client.Value, Is.EqualTo(client));
        var states = new List<ScoreState>();
        var simulation = BmsReplaySimulation.Run(beatmap, stored.Replay, stored.ScoreInfo, onScore: states.Add);
        Assert.That(simulation.Judgements.Select(judgement => judgement.Result), Is.EqualTo(new[] { tapResult, HitResult.Perfect }));
        Assert.That(states[^1].Combo, Is.EqualTo(12));
        Assert.That(states[^1].ResultCounts[MalodyResults.HOLD_TICK], Is.EqualTo(10));
        Assert.That(states[^1].Accuracy, Is.EqualTo(tapResult == HitResult.Perfect ? 1 : 0.875));

        var autoplay = new BmsModAutoplay().CreateReplayData(beatmap, mods).Replay;
        autoplay.Frames.Add(new BmsReplayFrame(hold.EndTime + 10));
        autoplay.HasReceivedAllFrames = true;
        states.Clear();
        var automatic = BmsReplaySimulation.Run(beatmap, autoplay, stored.ScoreInfo, onScore: states.Add);
        Assert.That(automatic.Judgements.All(judgement => judgement.Result == HitResult.Perfect), Is.True);
        Assert.That(states[^1].Score, Is.EqualTo(score.EngineChart.MaximumScore));
        Assert.That(states[^1].Combo, Is.EqualTo(score.MaximumCombo));
        Assert.That(score.EngineChart.Profile.DisplayScore(states[^1].Score, automatic.MaximumScore), Is.EqualTo(1_000_000));
    }

    [Test]
    public void EarlyReleaseBreaksComboWithoutAddingAnAccuracyMiss()
    {
        var mod = new BmsModMalodyProfile();
        var beatmap = createPlayableBeatmap([mod]);
        var tap = beatmap.HitObjects.OfType<BmsNote>().Single();
        var hold = beatmap.HitObjects.OfType<BmsLongNote>().Single();
        var replay = new osu.Game.Replays.Replay
        {
            HasReceivedAllFrames = true,
            Frames = [new BmsReplayFrame(tap.StartTime, BmsAction.Key1), new BmsReplayFrame(tap.StartTime + 1),
                new BmsReplayFrame(hold.StartTime, BmsAction.Key2), new BmsReplayFrame(hold.StartTime + 400), new BmsReplayFrame(hold.EndTime)],
        };
        var states = new List<ScoreState>();
        var simulation = BmsReplaySimulation.Run(beatmap, replay, new ScoreInfo { Mods = [mod] }, onScore: states.Add);
        Assert.That(simulation.Judgements.Select(judgement => judgement.Result), Is.EqualTo(new[] { HitResult.Perfect, HitResult.Perfect }));
        Assert.That(states[^1].Accuracy, Is.EqualTo(1));
        Assert.That(states[^1].Combo, Is.Zero);
        Assert.That(states[^1].ResultCounts[MalodyResults.HOLD_DROP], Is.EqualTo(1));
    }

    [TestCase(BmsMalodyClient.ClassicPc, false)]
    [TestCase(BmsMalodyClient.ClassicMobile, false)]
    [TestCase(BmsMalodyClient.VStandard, true)]
    [TestCase(BmsMalodyClient.VPro, true)]
    public void HoldPresentationUsesTheSelectedClient(BmsMalodyClient client, bool stopOnJudge)
    {
        var mod = new BmsModMalodyProfile { Client = { Value = client } };
        var beatmap = createPlayableBeatmap([mod]);
        var hold = beatmap.HitObjects.OfType<BmsLongNote>().Single();
        var run = new BmsLongNoteTestContext(hold, profile: GameplayProfile.FromMods([mod]));
        run.Press(hold.StartTime);

        var drop = hold.StartTime + 400;
        run.Release(drop);
        var dropped = run.Presentation(false, drop);
        Assert.That(dropped.KeepAlive, Is.True);
        Assert.That(dropped.PinHead, Is.EqualTo(stopOnJudge));
        Assert.That(dropped.HoldLightActive, Is.False);

        run.Repress(hold.StartTime + 500);
        var release = hold.EndTime - 40;
        run.Release(release);
        var settled = run.Presentation(false, release);
        Assert.That(run.Column.GetNote(hold).Completed, Is.True);
        Assert.That(settled.Retired, Is.EqualTo(stopOnJudge));
        Assert.That(settled.KeepAlive, Is.EqualTo(!stopOnJudge));
        Assert.That(settled.PinHead, Is.False);
    }

    [Test]
    public void ScoreSelectionSeparatesBothClientAndJudge()
    {
        var ruleset = new BmsRuleset().RulesetInfo;
        var selected = new BmsModMalodyProfile { Client = { Value = BmsMalodyClient.VPro }, Judge = { Value = BmsMalodyJudge.Expert } };
        var expected = scoreWith(selected.DeepClone());
        var differentClient = scoreWith(new BmsModMalodyProfile { Judge = { Value = BmsMalodyJudge.Expert } });
        var differentJudge = scoreWith(new BmsModMalodyProfile { Client = { Value = BmsMalodyClient.VPro } });
        var standard = new ScoreInfo { BeatmapHash = "chart", Ruleset = ruleset };
        ScoreInfo[] scores = [differentClient, differentJudge, expected, standard];
        Mod[] selectedMods = [selected];

        var matchesProfile = GameplayProfile.CreateModMatcher(selectedMods);
        Assert.That(scores.Where(score => matchesProfile(score.Mods)), Is.EqualTo(new[] { expected }));
        Assert.That(scores.Where(score => BmsLampScoreSelector.MatchesSelectedMods(score, selectedMods)), Is.EqualTo(new[] { expected }));
        Assert.That(BmsLocalLeaderboardService.SelectScores(scores, "chart", ruleset.ShortName, selectedMods, LeaderboardSortMode.Score)
            .Select(score => score.Mods.OfType<BmsModMalodyProfile>().Single()), Is.EqualTo(new[] { selected }));
        Assert.That(BmsLampScoreSelector.MatchesSelectedMods(expected, []), Is.False);

        var restored = new ScoreInfo { Ruleset = ruleset, ModsJson = expected.ModsJson };
        Assert.That(restored.Mods, Is.EqualTo(selectedMods));

        ScoreInfo scoreWith(Mod mod) => new() { BeatmapHash = "chart", Ruleset = ruleset, Mods = [mod] };
    }

    private static BmsBeatmap createPlayableBeatmap(Mod[] mods)
    {
        var ruleset = new BmsRuleset().RulesetInfo;
        var decoded = new BmsDecodedBeatmap
        {
            RawLines = ["#BPM 120", "#LNMODE 2", "#00111:01000000", "#00152:00010001", "#001D3:00010000"],
        };
        decoded.BeatmapInfo.Ruleset = ruleset;
        var parsed = BmsChartParser.Parse(decoded.RawLines);
        decoded.CopyFrom(parsed);
        foreach (var note in parsed.HitObjects)
            decoded.HitObjects.Add(BmsBeatmapDecoder.CreateHitObject(note, decoded));
        return (BmsBeatmap)new TestWorkingBeatmap(decoded).GetPlayableBeatmap(ruleset, mods);
    }
}
