using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Framework;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Events;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.IO.Input;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Tests.Beatmaps;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Gameplay.Scoring;

[TestFixture]
public partial class BmsScoreProcessorTest
{
    private static IEnumerable<TestCaseData> timingProfiles()
    {
        yield return new TestCaseData<Mod[]>([]).SetArgDisplayNames("BMS");
        yield return new TestCaseData<Mod[]>([new BmsModLr2()]).SetArgDisplayNames("LR2oraja");
        yield return new TestCaseData<Mod[]>([new BmsModLr2 { UseOriginal = { Value = true } }]).SetArgDisplayNames("LR2 beta3");
        yield return new TestCaseData<Mod[]>([new BmsModManiaProfile()]).SetArgDisplayNames("lazer");
        yield return new TestCaseData<Mod[]>([new BmsModManiaProfile { UseLazer = { Value = false } }]).SetArgDisplayNames("stable");

        foreach (var client in Enum.GetValues<BmsMalodyClient>())
            yield return new TestCaseData<Mod[]>([new BmsModMalodyProfile { Client = { Value = client } }]).SetArgDisplayNames(client.ToString());
    }

    [TestCaseSource(nameof(timingProfiles))]
    public void FractionalChordKeepsZeroOffsetsInPlayAndReplay(Mod[] mods)
    {
        // Measure 001 starts at 1333.333... ms. Both presses land on its exact engine tick.
        var ruleset = new BmsRuleset().RulesetInfo;
        var decoded = BmsBeatmapDecoder.DecodeBytes("#BPM 180\n#LNMODE 1\n#00111:0100\n#00152:0101"u8.ToArray());
        decoded.BeatmapInfo.Ruleset = ruleset;
        var beatmap = (BmsBeatmap)new TestWorkingBeatmap(decoded).GetPlayableBeatmap(ruleset, mods);
        const double press = 1333.333;
        using var play = new CompletionPlay(beatmap, selectedMods: mods);
        play.Engine.QueueInput(press, 1, true, false);
        play.Input(press, 2, true);
        play.Input(1350, 1, false);
        play.Input(2000, 2, false);
        play.Advance(2500);
        var saved = new ScoreInfo { Ruleset = ruleset, Mods = mods };
        play.Processor.PopulateScore(saved);
        var recorded = BmsTestReplayArchive.RoundTrip(new Score
        {
            ScoreInfo = saved,
            Replay =
            {
                Frames =
                [
                    new BmsReplayFrame(press, BmsAction.Key1, BmsAction.Key2), new BmsReplayFrame(1350, BmsAction.Key2),
                    new BmsReplayFrame(2000), new BmsReplayFrame(2500),
                ],
            },
        });
        var replay = BmsReplaySimulation.Run(beatmap, recorded.Replay, recorded.ScoreInfo);
        var (timing, scoring) = BmsJudgementEventProjection.Project(replay.Judgements, 1000.125);
        Assert.That(saved.HitEvents.Select(hit => ((BmsHitObject)hit.HitObject).Column).Distinct(), Is.EquivalentTo([1, 2]));
        Assert.That(saved.HitEvents.Select(hit => hit.TimeOffset), Is.All.Zero);
        Assert.That(timing.Select(hit => hit.TimeOffset), Is.EqualTo(saved.HitEvents.Select(hit => hit.TimeOffset)));
        Assert.That(scoring.Select(hit => hit.TimeOffset), Is.All.Zero);
    }

    [Test]
    public void TestRebuildPreservesInterleavedAndEqualTimeObservations()
    {
        var (processor, source) = createLongNoteProcessor();
        var results = Enumerable.Range(0, 24).Select(i => createLongNoteResult(
            new BmsLongNote { StartTime = 1000 + i * 10, Duration = 500, Column = i % 8, Beatmap = source.Beatmap },
            1100 + i % 4 * 10, i % 3 == 0 ? 1100 + i % 4 * 10 : 1600 + i % 4 * 10)).ToArray();
        foreach (var result in results)
            processor.ApplyTestResult(result);
        var expected = BmsJudgementEventProjection.Project(processor.JudgementEvents, 0).Timing;
        var score = new ScoreInfo();
        processor.PopulateScore(score);
        processor.ResetReplayState();
        Assert.That(score.HitEvents, Is.Empty);
        foreach (var result in results)
            processor.ApplyTestResult(result);
        Assert.That(score.HitEvents.Select(e => (e.HitObject.StartTime, e.TimeOffset, e.Result, ((BmsHitObject)e.HitObject).Column)),
            Is.EqualTo(expected.Select(e => (e.HitObject.StartTime, e.TimeOffset, e.Result, ((BmsHitObject)e.HitObject).Column))));
        for (var i = 0; i < score.HitEvents.Count; i++)
            Assert.That(score.HitEvents[i].LastHitObject, Is.SameAs(i == 0 ? null : score.HitEvents[i - 1].HitObject));

        processor.Dispose();
    }

    private static BmsLongNoteJudgementResult createLongNoteResult(BmsLongNote source, double headEventTime, double tailEventTime)
        => new(source, source.CreateJudgement(),
        [
            new BmsLongNoteEndpointResult(source, BmsLongNoteEndpointKind.Head, headEventTime, 1, HitResult.Great),
            new BmsLongNoteEndpointResult(source, BmsLongNoteEndpointKind.Tail, tailEventTime, 1, HitResult.Great),
        ])
        {
            Type = HitResult.Great,
        };

    private static BmsLongNoteJudgementResult createEndpointResult(
        BmsLongNote source,
        BmsLongNoteEndpointKind kind,
        double eventTime)
    {
        var endpoint = new BmsLongNoteEndpointResult(source, kind, eventTime, 1, HitResult.Great);
        var hitObject = BmsTestJudgements.CreateEndpoint(source, endpoint.ExpectedTime);
        return new BmsLongNoteJudgementResult(hitObject, hitObject.CreateJudgement(), [endpoint])
        {
            Type = HitResult.Great,
        };
    }

    private static (TestBmsScoreProcessor processor, BmsLongNote source) createLongNoteProcessor(BmsLongNoteMode mode = BmsLongNoteMode.LongNote)
    {
        var source = new BmsLongNote { Kind = mode.ToNoteKind(), StartTime = 1000, Duration = 500, Column = 1 };
        var beatmap = new BmsBeatmap
        {
            LayoutVariant = BmsLayoutVariant.Bme7K,
            LockedLongNoteMode = mode,
            HitObjects = { source },
        };
        source.Beatmap = beatmap;
        var processor = new TestBmsScoreProcessor();
        processor.ApplyBeatmap(beatmap);
        return (processor, source);
    }

    private static BmsBeatmap createThreeNoteBeatmap()
    {
        var beatmap = new BmsBeatmap
        {
            LayoutVariant = BmsLayoutVariant.Bme7K,
            HitObjects =
            {
                new BmsHitObject { StartTime = 1000, Column = 1 },
                new BmsHitObject { StartTime = 2000, Column = 2 },
                new BmsHitObject { StartTime = 3000, Column = 3 },
            },
        };
        foreach (var note in beatmap.HitObjects)
            note.Beatmap = beatmap;
        return beatmap;
    }

    private sealed partial class TestBmsScoreProcessor : BmsScoreProcessor
    {
        public void UpdateCompletion() => Update();

        public void ResetProcessor() => Reset(false);
    }

    [Test]
    [TestCase(ScoreRank.X, 1.0)]
    [TestCase(ScoreRank.XH, 1.0)]
    [TestCase(ScoreRank.S, 8.0 / 9.0)]
    [TestCase(ScoreRank.SH, 8.0 / 9.0)]
    [TestCase(ScoreRank.A, 7.0 / 9.0)]
    [TestCase(ScoreRank.B, 6.0 / 9.0)]
    [TestCase(ScoreRank.C, 5.0 / 9.0)]
    [TestCase(ScoreRank.D, 0.0)]
    public void TestAccuracyCutoffFromRankUsesBmsDjLevelThresholds(ScoreRank rank, double expectedAccuracy)
    {
        var processor = new BmsScoreProcessor();

        Assert.That(processor.AccuracyCutoffFromRank(rank), Is.EqualTo(expectedAccuracy).Within(1e-9));
    }

    [Test]
    public void TestChargeEndpointsAreSeparateJudgementEvents()
    {
        var (processor, source) = createLongNoteProcessor(BmsLongNoteMode.ChargeNote);

        processor.ApplyTestResult(createEndpointResult(source, BmsLongNoteEndpointKind.Head, 1012));
        processor.ApplyTestResult(createEndpointResult(source, BmsLongNoteEndpointKind.Tail, 1490));

        Assert.Multiple(() =>
        {
            Assert.That(processor.JudgementEvents, Has.Count.EqualTo(2));
            Assert.That(processor.JudgementEvents.Select(e => e.TimingObservations.Single().Kind),
                Is.EqualTo([BmsTimingObservationKind.LongNoteHead, BmsTimingObservationKind.LongNoteTail]));
        });
    }

    [Test]
    public void TestCompletionClearsAfterRewind()
    {
        var beatmap = createThreeNoteBeatmap();
        using var play = new CompletionPlay(beatmap);
        finish();
        play.Engine.Reset();
        play.Processor.ResetReplayState();
        play.Health.ResetReplayState();
        play.Advance(0);
        Assert.That(play.Processor.HasCompleted.Value, Is.False);
        finish();

        void finish()
        {
            foreach (var note in beatmap.HitObjects)
            {
                play.Input(note.StartTime, note.Column, true);
                play.Input(note.StartTime + 1, note.Column, false);
            }
            play.Advance(10000);
            Assert.That(play.Processor.HasCompleted.Value, Is.True);
            Assert.That(play.Processor.ScoringJudgementEventCount, Is.EqualTo(beatmap.HitObjects.Count));
        }
    }

    [Test]
    public void TestConcurrentLongNotesKeepEndpointSourcesSeparate()
    {
        var (processor, first) = createLongNoteProcessor();
        var second = new BmsLongNote
        {
            StartTime = 2000,
            Duration = 500,
            Column = 2,
            Beatmap = first.Beatmap,
        };
        processor.ApplyTestResult(createLongNoteResult(first, 1012, 1490));
        processor.ApplyTestResult(createLongNoteResult(second, 2015, 2492));

        var score = new ScoreInfo();
        processor.PopulateScore(score);
        Assert.Multiple(() =>
        {
            Assert.That(score.HitEvents.Where(e => e.HitObject.StartTime < 2000).Select(e => e.TimeOffset),
                Is.EqualTo([12, -10]));
            Assert.That(score.HitEvents.Where(e => e.HitObject.StartTime >= 2000).Select(e => e.TimeOffset),
                Is.EqualTo([15, -8]));
        });
    }

    [Test]
    public void TestEmptyPoorDoesNotBlockXRank()
    {
        var processor = new BmsScoreProcessor();
        var results = new Dictionary<HitResult, int>
        {
            [HitResult.Miss] = 5,
        };

        var rank = processor.RankFromScore(1.0, results);

        Assert.That(rank, Is.EqualTo(ScoreRank.X));
    }

    [Test]
    public void TestLongNoteEndpointEventsResetAtomicallyAndDoNotDuplicateOnReplay()
    {
        var (processor, source) = createLongNoteProcessor();
        var result = createLongNoteResult(source, 1012, 1490);
        processor.ApplyTestResult(result);

        processor.ResetReplayState();

        Assert.That(processor.HitEvents, Is.Empty);
        Assert.That(processor.JudgementEvents, Is.Empty);

        var rewoundScore = new ScoreInfo();
        processor.PopulateScore(rewoundScore);
        Assert.That(rewoundScore.HitEvents, Is.Empty);

        processor.ApplyTestResult(createLongNoteResult(source, 1015, 1490));

        var populatedScore = new ScoreInfo();
        processor.PopulateScore(populatedScore);

        Assert.Multiple(() =>
        {
            Assert.That(populatedScore.HitEvents, Has.Count.EqualTo(2));
            Assert.That(populatedScore.HitEvents.Select(e => e.TimeOffset), Is.EqualTo([15, -10]));
        });
    }

    [Test]
    public void TestLongNoteResultProducesBothEndpointEvents()
    {
        var (processor, source) = createLongNoteProcessor();
        var endpoints = new[]
        {
            new BmsLongNoteEndpointResult(source, BmsLongNoteEndpointKind.Head, 1012, 1.5, HitResult.Great),
            new BmsLongNoteEndpointResult(source, BmsLongNoteEndpointKind.Tail, 1490, 1.5, HitResult.Great),
        };
        var result = new BmsLongNoteJudgementResult(source, source.CreateJudgement(), endpoints) { Type = HitResult.Great };

        processor.ApplyTestResult(result);

        var populatedScore = new ScoreInfo();
        processor.PopulateScore(populatedScore);
        Assert.Multiple(() =>
        {
            Assert.That(processor.HitEvents, Has.Count.EqualTo(1));
            Assert.That(processor.JudgementEvents, Has.Count.EqualTo(1));
            Assert.That(processor.JudgementEvents.Single().TimingObservations, Has.Length.EqualTo(2));
            Assert.That(populatedScore.HitEvents.Select(e => e.TimeOffset), Is.EqualTo([12, -10]));
            Assert.That(populatedScore.HitEvents.Select(e => e.GameplayRate), Is.All.EqualTo(1.5));
            Assert.That(processor.Statistics.GetValueOrDefault(HitResult.Great), Is.EqualTo(1));
        });
    }

    [Test]
    public void TestPopulatedScoreTracksIncrementalJudgementEvents()
    {
        var processor = new BmsScoreProcessor();
        processor.ApplyBeatmap(new BmsBeatmap { LayoutVariant = BmsLayoutVariant.Bme7K });
        var score = new ScoreInfo();
        processor.PopulateScore(score);

        processor.ApplyTestEmptyPoor(1234);

        Assert.Multiple(() =>
        {
            Assert.That(score.HitEvents, Has.Count.EqualTo(1));
            Assert.That(score.HitEvents.Single().HitObject.StartTime, Is.EqualTo(1234));
            Assert.That(processor.JudgementEvents, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void TestRegisterEmptyPoorDoesNotBreakCombo()
    {
        var processor = new BmsScoreProcessor();
        var beatmap = new BmsBeatmap
        {
            LayoutVariant = BmsLayoutVariant.Bme7K,
            HitObjects = { new BmsHitObject { StartTime = 1000, Column = 1 } },
        };
        beatmap.HitObjects[0].Beatmap = beatmap;
        processor.ApplyBeatmap(beatmap);

        processor.ApplyTestResult(new BmsJudgementResult(beatmap.HitObjects[0], beatmap.HitObjects[0].CreateJudgement())
            { Type = HitResult.Perfect });
        Assert.That(processor.Combo.Value, Is.EqualTo(1));

        processor.ApplyTestEmptyPoor();
        Assert.That(processor.Combo.Value, Is.EqualTo(1), "E-POOR must not break combo");
    }

    [Test]
    public void TestRegisterEmptyPoorIncrementsStatisticsCounter()
    {
        var processor = new BmsScoreProcessor();
        processor.ApplyBeatmap(new BmsBeatmap { LayoutVariant = BmsLayoutVariant.Bme7K });

        Assert.That(processor.Statistics.GetValueOrDefault(HitResult.Miss), Is.EqualTo(0));

        processor.ApplyTestEmptyPoor();
        Assert.That(processor.Statistics.GetValueOrDefault(HitResult.Miss), Is.EqualTo(1));

        processor.ApplyTestEmptyPoor();
        processor.ApplyTestEmptyPoor();
        Assert.That(processor.Statistics.GetValueOrDefault(HitResult.Miss), Is.EqualTo(3));
    }

    [Test]
    public void TestRegisterEmptyPoorRecordsHitEventAtPressTime()
    {
        var processor = new BmsScoreProcessor();
        processor.ApplyBeatmap(new BmsBeatmap { LayoutVariant = BmsLayoutVariant.Bme7K });

        processor.ApplyTestEmptyPoor(1234);

        var score = new ScoreInfo();
        processor.PopulateScore(score);

        Assert.That(processor.JudgementEvents, Has.Count.EqualTo(1));
        Assert.That(processor.JudgementEvents.Single().Result, Is.EqualTo(HitResult.Miss));
        Assert.That(score.HitEvents.Single().HitObject.StartTime, Is.EqualTo(1234));
    }

    [Test]
    public void TestRegisterEmptyPoorUsesNextNoteOffset()
    {
        var processor = new BmsScoreProcessor();
        processor.ApplyBeatmap(new BmsBeatmap { LayoutVariant = BmsLayoutVariant.Bme7K });
        BmsTimingObservation? registeredObservation = null;
        processor.NonConsumingJudgementRegistered += observation => registeredObservation = observation;

        processor.ApplyTestEmptyPoor(600, 1000, 2);

        var score = new ScoreInfo();
        processor.PopulateScore(score);
        var judgementEvent = processor.JudgementEvents.Single();

        Assert.Multiple(() =>
        {
            Assert.That(judgementEvent.Source.StartTime, Is.EqualTo(600));
            Assert.That(judgementEvent.Source.Column, Is.EqualTo(2));
            Assert.That(judgementEvent.TimingObservations.Single().TimeOffset, Is.EqualTo(-400));
            Assert.That(registeredObservation?.TimeOffset, Is.EqualTo(-400));
            Assert.That(score.HitEvents.Single().HitObject.StartTime, Is.EqualTo(600));
            Assert.That(score.HitEvents.Single().TimeOffset, Is.EqualTo(-400));
        });
    }

    [TestCase(600, HitResult.Miss)]
    [TestCase(850, HitResult.Ok)]
    public void NonConsumingInputKeepsRateAndSongOffsetInPlayAndReplay(double time, HitResult result)
    {
        var beatmap = completionBeatmap(new BmsNote { StartTime = 1000, Column = 1 });
        beatmap.LayoutVariant = BmsLayoutVariant.Popn9K;
        beatmap.Rank = 2;
        using var play = new CompletionPlay(beatmap, selectedMods: [new BmsModDoubleTime()]);
        play.Engine.QueueInput(time, 1, true, false);
        play.Engine.ProcessFrame(new BmsFrameContext(time, 1.5), 0);
        play.Processor.PopulateScore(play.Score.ScoreInfo);

        play.Score.Replay.Frames.Add(new BmsReplayFrame(time, BmsAction.PmsKey2));
        var replay = BmsReplaySimulation.Run(beatmap, play.Score.Replay, play.Score.ScoreInfo);
        var projected = BmsJudgementEventProjection.Project(replay.Judgements, 0);
        foreach (var hit in new[] { play.Score.ScoreInfo.HitEvents.Single(), projected.Timing.Single() })
            Assert.That((hit.Result, hit.GameplayRate, hit.TimeOffset), Is.EqualTo((result, (double?)1.5, time - 1000)));
    }

    [Test]
    public void TestResetClearsJudgementLedger()
    {
        var (processor, source) = createLongNoteProcessor();
        processor.ApplyTestResult(createLongNoteResult(source, 1012, 1490));
        processor.ApplyTestEmptyPoor(2000);

        Assert.That(processor.ScoringJudgementEventCount, Is.EqualTo(1));

        processor.ResetProcessor();

        Assert.Multiple(() =>
        {
            Assert.That(processor.JudgementEvents, Is.Empty);
            Assert.That(processor.ScoringJudgementEventCount, Is.Zero);
        });
        var score = new ScoreInfo();
        processor.PopulateScore(score);
        Assert.That(score.HitEvents, Is.Empty);
    }

    [Test]
    public void TestRebuildRepairsTimingHitEventChainAfterOutOfOrderInsertion()
    {
        var (processor, earlierNote) = createLongNoteProcessor(BmsLongNoteMode.ChargeNote);
        var laterNote = new BmsLongNote
        {
            StartTime = 2000,
            Duration = 500,
            Column = 2,
            Beatmap = earlierNote.Beatmap,
        };
        var laterResult = createEndpointResult(laterNote, BmsLongNoteEndpointKind.Head, 2010);
        var earlierResult = createEndpointResult(earlierNote, BmsLongNoteEndpointKind.Head, 990);

        processor.ApplyTestResult(laterResult);
        processor.ApplyTestResult(earlierResult);
        processor.ResetReplayState();
        processor.ApplyTestResult(laterResult);

        var score = new ScoreInfo();
        processor.PopulateScore(score);

        Assert.Multiple(() =>
        {
            Assert.That(score.HitEvents.Select(e => e.HitObject.StartTime), Is.EqualTo([2000]));
            Assert.That(score.HitEvents.Single().LastHitObject, Is.Null);
        });
    }

    [Test]
    public void TestRebuildingBeforeChargeTailKeepsHeadEndpoint()
    {
        var (processor, source) = createLongNoteProcessor(BmsLongNoteMode.ChargeNote);
        var head = createEndpointResult(source, BmsLongNoteEndpointKind.Head, 1012);
        var tail = createEndpointResult(source, BmsLongNoteEndpointKind.Tail, 1490);

        processor.ApplyTestResult(head);
        processor.ApplyTestResult(tail);
        processor.ResetReplayState();
        processor.ApplyTestResult(head);

        var score = new ScoreInfo();
        processor.PopulateScore(score);
        Assert.Multiple(() =>
        {
            Assert.That(processor.JudgementEvents, Has.Count.EqualTo(1));
            Assert.That(score.HitEvents, Has.Count.EqualTo(1));
            Assert.That(score.HitEvents.Single().HitObject.StartTime, Is.EqualTo(source.StartTime));
            Assert.That(score.HitEvents.Single().TimeOffset, Is.EqualTo(12));
        });
    }

    [Test]
    public void TestScoreProcessorBadBreaksCombo()
    {
        var processor = new BmsScoreProcessor();
        var beatmap = createThreeNoteBeatmap();
        processor.ApplyBeatmap(beatmap);

        processor.ApplyTestResult(new BmsJudgementResult(beatmap.HitObjects[0], beatmap.HitObjects[0].CreateJudgement())
            { Type = HitResult.Perfect });
        processor.ApplyTestResult(new BmsJudgementResult(beatmap.HitObjects[1], beatmap.HitObjects[1].CreateJudgement())
            { Type = HitResult.Perfect });
        Assert.That(processor.Combo.Value, Is.EqualTo(2));

        processor.ApplyTestResult(new BmsJudgementResult(beatmap.HitObjects[2], beatmap.HitObjects[2].CreateJudgement())
            { Type = HitResult.Ok });
        Assert.That(processor.Combo.Value, Is.EqualTo(0));
    }

    [Test]
    public void MinesDoNotDiluteTheEngineScore([Values] bool detonate)
    {
        var beatmap = createThreeNoteBeatmap();
        var mine = new BmsLandmine { Beatmap = beatmap, Column = 4, StartTime = 1500 };
        beatmap.HitObjects.Add(mine);
        using var processor = new BmsScoreProcessor();
        processor.ApplyBeatmap(beatmap);

        foreach (var note in beatmap.HitObjects.Where(note => note is not BmsLandmine))
            processor.ApplyTestResult(new BmsJudgementResult(note, note.CreateJudgement()) { Type = HitResult.Perfect });
        if (detonate)
            processor.ApplyTestResult(new BmsJudgementResult(mine, mine.CreateJudgement()) { Type = HitResult.Meh });

        Assert.That(processor.TotalScoreWithoutMods.Value, Is.EqualTo(1_000_000));
        Assert.That(processor.MaximumTotalScore, Is.EqualTo(1_000_000));
    }

    [Test]
    public void TestScoreProcessorBaseScoreIsPgreatTwo()
    {
        var processor = new BmsScoreProcessor();

        Assert.That(processor.GetBaseScoreForResult(HitResult.Perfect), Is.EqualTo(2));
        Assert.That(processor.GetBaseScoreForResult(HitResult.Great), Is.EqualTo(1));
        Assert.That(processor.GetBaseScoreForResult(HitResult.Good), Is.EqualTo(0));
        Assert.That(processor.GetBaseScoreForResult(HitResult.Ok), Is.EqualTo(0));
        Assert.That(processor.GetBaseScoreForResult(HitResult.Meh), Is.EqualTo(0));
        Assert.That(processor.GetBaseScoreForResult(HitResult.Miss), Is.EqualTo(0));
    }

    [Test]
    public void TestScoreProcessorPoorBreaksCombo()
    {
        var processor = new BmsScoreProcessor();
        var beatmap = createThreeNoteBeatmap();
        processor.ApplyBeatmap(beatmap);

        processor.ApplyTestResult(new BmsJudgementResult(beatmap.HitObjects[0], beatmap.HitObjects[0].CreateJudgement())
            { Type = HitResult.Perfect });
        processor.ApplyTestResult(new BmsJudgementResult(beatmap.HitObjects[1], beatmap.HitObjects[1].CreateJudgement())
            { Type = HitResult.Perfect });
        Assert.That(processor.Combo.Value, Is.EqualTo(2));

        processor.ApplyTestResult(new BmsJudgementResult(beatmap.HitObjects[2], beatmap.HitObjects[2].CreateJudgement())
            { Type = HitResult.Meh });
        Assert.That(processor.Combo.Value, Is.EqualTo(0));
    }

    [Test]
    [TestCase(1.0, ScoreRank.X)]
    [TestCase(8.0 / 9.0, ScoreRank.S)]
    [TestCase(7.0 / 9.0, ScoreRank.A)]
    [TestCase(6.0 / 9.0, ScoreRank.B)]
    [TestCase(5.0 / 9.0, ScoreRank.C)]
    [TestCase(4.0 / 9.0, ScoreRank.D)]
    public void TestScoreProcessorRankFromAccuracy(double accuracy, ScoreRank expectedRank)
    {
        var processor = new BmsScoreProcessor();

        var results = new Dictionary<HitResult, int>();
        if (accuracy < 1.0)
            results[HitResult.Meh] = 1;

        var rank = processor.RankFromScore(accuracy, results);

        Assert.That(rank, Is.EqualTo(expectedRank));
    }

    [Test]
    public void TestScoreProcessorRankNeverF()
    {
        var processor = new BmsScoreProcessor();
        var results = new Dictionary<HitResult, int> { [HitResult.Meh] = 100 };

        var rank = processor.RankFromScore(0.0, results);

        Assert.That(rank, Is.Not.EqualTo(ScoreRank.F));
        Assert.That(rank, Is.EqualTo(ScoreRank.D));
    }

    [Test]
    public void TestScoreProcessorRankXRequiresNoNonPgreat()
    {
        var processor = new BmsScoreProcessor();
        var resultsWithGreat = new Dictionary<HitResult, int> { [HitResult.Great] = 1 };

        var rank = processor.RankFromScore(1.0, resultsWithGreat);

        Assert.That(rank, Is.Not.EqualTo(ScoreRank.X));
    }

    [Test]
    public void TestScoringJudgementEventCountIgnoresLandmines()
    {
        var processor = new BmsScoreProcessor();
        var landmine = new BmsLandmine { StartTime = 1000, Column = 1 };
        var beatmap = new BmsBeatmap { LayoutVariant = BmsLayoutVariant.Bms5K, HitObjects = { landmine } };
        landmine.Beatmap = beatmap;
        processor.ApplyBeatmap(beatmap);
        var result = new BmsJudgementResult(landmine, landmine.CreateJudgement()) { Type = HitResult.Meh };

        processor.ApplyTestResult(result);

        Assert.Multiple(() =>
        {
            Assert.That(processor.JudgementEvents, Has.Count.EqualTo(1));
            Assert.That(processor.ScoringJudgementEventCount, Is.Zero);
        });

        processor.ResetReplayState();
        Assert.That(processor.ScoringJudgementEventCount, Is.Zero);
    }

    [Test]
    public void TestScoringJudgementEventCountTracksRewindAndReplay()
    {
        var (processor, source) = createLongNoteProcessor(BmsLongNoteMode.ChargeNote);
        var head = createEndpointResult(source, BmsLongNoteEndpointKind.Head, 1012);
        var tail = createEndpointResult(source, BmsLongNoteEndpointKind.Tail, 1490);

        processor.ApplyTestResult(head);
        processor.ApplyTestResult(tail);
        processor.ApplyTestEmptyPoor(1600);

        Assert.That(processor.ScoringJudgementEventCount, Is.EqualTo(2));

        processor.ResetReplayState();
        processor.ApplyTestResult(head);
        Assert.That(processor.ScoringJudgementEventCount, Is.EqualTo(1));

        processor.ApplyTestResult(createEndpointResult(source, BmsLongNoteEndpointKind.Tail, 1495));
        Assert.That(processor.ScoringJudgementEventCount, Is.EqualTo(2));
    }

    [Test]
    public void TestSingleEndpointResultUsesDomainTiming()
    {
        var (processor, source) = createLongNoteProcessor(BmsLongNoteMode.ChargeNote);
        var endpoint = new BmsLongNoteEndpointResult(source, BmsLongNoteEndpointKind.Head, 988, 1, HitResult.Great);

        processor.ApplyTestResult(new BmsLongNoteJudgementResult(source, source.CreateJudgement(), [endpoint]) { Type = HitResult.Great });

        var score = new ScoreInfo();
        processor.PopulateScore(score);
        var hitEvent = score.HitEvents.Single();
        Assert.Multiple(() =>
        {
            Assert.That(hitEvent.TimeOffset, Is.EqualTo(-12));
            Assert.That(hitEvent.HitObject, Is.InstanceOf<BmsNote>());
            Assert.That(hitEvent.HitObject.StartTime, Is.EqualTo(source.StartTime));
            Assert.That(score.HitEvents.Select(e => e.TimeOffset), Does.Not.Contain(0));
        });
    }

    [Test]
    public void TestTimingHitEventsRemainSortedWhenAppliedOutOfOrder()
    {
        var (processor, earlierNote) = createLongNoteProcessor(BmsLongNoteMode.ChargeNote);
        var laterNote = new BmsLongNote
        {
            StartTime = 2000,
            Duration = 500,
            Column = 2,
            Beatmap = earlierNote.Beatmap,
        };

        processor.ApplyTestResult(createEndpointResult(laterNote, BmsLongNoteEndpointKind.Head, 2010));
        processor.ApplyTestResult(createEndpointResult(earlierNote, BmsLongNoteEndpointKind.Head, 990));

        var score = new ScoreInfo();
        processor.PopulateScore(score);

        Assert.Multiple(() =>
        {
            Assert.That(score.HitEvents.Select(e => e.HitObject.StartTime), Is.EqualTo([1000, 2000]));
            Assert.That(score.HitEvents[0].LastHitObject, Is.Null);
            Assert.That(score.HitEvents[1].LastHitObject, Is.SameAs(score.HitEvents[0].HitObject));
        });
    }
}
