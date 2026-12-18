using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using NUnit.Framework;
using RhythmEngine.Core;
using RhythmEngine.Hosting;
using RhythmEngine.Profiles.Bms;
using RhythmEngine.Profiles.Common;
using osu.Framework.Localisation;
using osu.Game.Beatmaps.Formats;
using osu.Game.IO;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Framework;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Randomisation;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Gauge;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Events;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;
using osu.Game.Rulesets.BmsRuleset.IO.Input;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Tests.Normal.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Tests.Beatmaps;
using ReplayData = osu.Game.Replays.Replay;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Replay;

[TestFixture]
public class BmsReplaySimulationTest
{
    [Test]
    public void CustomScoreTableSurvivesModifiersFrameworkProjectionAndClonedReplay()
    {
        var beatmap = createBeatmap();
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 1, StartTime = 1000 });
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 2, StartTime = 2000 });
        Mod[] mods = [new WeightedScoreMod(), new BmsModNoBad()];
        using var score = new BmsScoreProcessor();
        using var health = new BmsHealthProcessor();
        score.Mods.Value = mods;
        health.Mods = mods;
        score.ApplyBeatmap(beatmap);
        health.ApplyBeatmap(beatmap);
        var output = new BmsProcessorJudgementOutput(score, health, _ => { });
        Action<SessionFrame> publish = score.ApplyEngineState;
        publish += health.ApplyEngineState;
        var engine = new BmsJudgementEngine(score.EngineChart, _ => output, health.CreateEngineHealth, publish);
        var replay = createReplay(new BmsReplayFrame(1000, BmsAction.Key1), new BmsReplayFrame(1010),
            new BmsReplayFrame(2030, BmsAction.Key2), new BmsReplayFrame(3000));
        BmsReplaySimulation.AdvanceTo(beatmap, new BmsReplayInput(replay), mods, engine, 3000, null);
        var saved = new ScoreInfo { Ruleset = new BmsRuleset().RulesetInfo, Mods = mods };
        score.PopulateScore(saved);
        var profile = GameplayProfile.FromMods(saved.Mods);
        var states = new List<ScoreState>();
        var history = BmsReplaySimulation.Run(beatmap, replay, saved, onScore: states.Add);
        Assert.That(history.Judgements.Select(j => j.Result), Is.EqualTo([HitResult.Perfect, HitResult.Great]));
        Assert.That(history.MaximumScore, Is.EqualTo(10));
        Assert.That(states.Select(state => state.Score), Is.EqualTo([0, 5, 9]));
        Assert.That(states[^1].AccuracyMaximum, Is.EqualTo(20));
        Assert.That(profile.StoredScore(saved), Is.EqualTo(states[^1].Score));
        Assert.That(profile.StoredMaximumScore(saved), Is.EqualTo(history.MaximumScore));
        Assert.That(saved.Accuracy, Is.EqualTo(.7).Within(1e-9));
        Assert.That(saved.TotalScoreWithoutMods, Is.EqualTo(900_000));
        Assert.That(saved.Rank, Is.EqualTo(ScoreRank.S));
        Assert.That(profile.ScoreForRank(ScoreRank.S, history.MaximumScore), Is.Null);
        Assert.That(profile.StoredScore(new ScoreInfo { Accuracy = .7 }, history.MaximumScore), Is.Null);
    }

    private sealed class WeightedScoreMod : Mod, IApplicableToGameplayProfile
    {
        /// <summary>Different base units for score and accuracy, with a 70% S cutoff.</summary>
        private static readonly ResultRules scoring = BmsProfiles.Results with
        {
            Values = BmsProfiles.Results.Values.SetItem(BmsResults.PGREAT, new ResultValue(5, 10, ComboChange.Increment))
                .SetItem(BmsResults.GREAT, new ResultValue(4, 4, ComboChange.Increment)),
            Grades = new AccuracyGrades(.7, .6, .5, .4),
        };

        public override string Name => nameof(WeightedScoreMod);
        public override string Acronym => "WS";
        public override LocalisableString Description => Name;

        GameplayProfile IApplicableToGameplayProfile.ApplyToGameplayProfile(GameplayProfile profile, IEnumerable<Mod> mods)
            => new BmsGameplayProfile(scoring: scoring);
    }

    [Test]
    public void NonzeroPoorUsesSavedScoreRatherThanCountingAMineAsEarnedPoints()
    {
        var scoring = BmsProfiles.Results with
        {
            Values = BmsProfiles.Results.Values.SetItem(BmsResults.POOR, new ResultValue(1, 0, ComboChange.Reset)),
        };
        var profile = new BmsGameplayProfile(scoring: scoring);
        var beatmap = createBeatmap();
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 1, StartTime = 1000 });
        beatmap.HitObjects.Add(new BmsLandmine { Beatmap = beatmap, Column = 2, StartTime = 1500, LandmineDamagePercent = 5 });
        var compiled = new BmsEngineChart(beatmap, profile);
        var session = compiled.Rules.CreateSession();
        session.AdvanceTo(2_000_000, [new InputEvent(1_000_000, 1, true), new InputEvent(1_490_000, 2, true)]);
        var saved = new ScoreInfo
        {
            TotalScoreWithoutMods = 1_000_000,
            Statistics = new Dictionary<HitResult, int> { [HitResult.Perfect] = 1, [HitResult.Meh] = 1 },
            MaximumStatistics = new Dictionary<HitResult, int> { [HitResult.Perfect] = 1 },
        };
        Assert.That(profile.StoredScore(saved), Is.EqualTo(profile.DisplayScore(session.Score.Score, compiled.MaximumScore)));
        Assert.That(profile.StoredMaximumScore(saved), Is.Null);
    }

    [Test]
    public void ManiaIdleFramesDoNotDuplicateScoreProgression()
    {
        var beatmap = createBeatmap();
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 1, StartTime = 1000 });
        var replay = createReplay(new BmsReplayFrame(0), new BmsReplayFrame(1000, BmsAction.Key1), new BmsReplayFrame(1500));
        var states = new List<ScoreState>();
        BmsReplaySimulation.Run(beatmap, replay, new ScoreInfo { Mods = [new BmsModManiaProfile()] }, onScore: states.Add, captureHealthHistory: false);
        Assert.That(states.Select(state => state.JudgedOpportunities), Is.EqualTo([0, 1]));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void SkippingHealthHistoryPreservesScoreNotificationsAndJudgements(int profile)
    {
        var beatmap = createBeatmap();
        beatmap.HitObjects.AddRange([
            new BmsLongNote { Beatmap = beatmap, Column = 1, StartTime = 1000, Duration = 1000 },
            new BmsNote { Beatmap = beatmap, Column = 2, StartTime = 2250 },
        ]);
        var replay = createReplay(new BmsReplayFrame(1000, BmsAction.Key1), new BmsReplayFrame(1500),
            new BmsReplayFrame(1600, BmsAction.Key1), new BmsReplayFrame(2000));
        var source = new ScoreInfo
        {
            Mods = profile == 0 ? [] : [new BmsModManiaProfile { UseLazer = { Value = profile == 1 } }],
        };
        var recorded = new List<ScoreState>();
        var unrecorded = new List<ScoreState>();
        var withHistory = BmsReplaySimulation.Run(beatmap, replay, source, onScore: recorded.Add);
        var withoutHistory = BmsReplaySimulation.Run(beatmap, replay, source, onScore: unrecorded.Add, captureHealthHistory: false);
        Assert.Multiple(() =>
        {
            Assert.That(withHistory.Gauges, Is.Not.Empty);
            Assert.That(withoutHistory.Gauges, Is.Empty);
            Assert.That(withoutHistory.Judgements.Select(entry => (entry.Source, entry.Result, entry.SuppressPenalty)),
                Is.EqualTo(withHistory.Judgements.Select(entry => (entry.Source, entry.Result, entry.SuppressPenalty))));
            Assert.That(withoutHistory.Judgements.SelectMany(entry => entry.TimingObservations),
                Is.EqualTo(withHistory.Judgements.SelectMany(entry => entry.TimingObservations)));
            Assert.That(unrecorded.Select(state => (state.Score, state.Accuracy, state.Combo, state.MaximumCombo, state.JudgedOpportunities)),
                Is.EqualTo(recorded.Select(state => (state.Score, state.Accuracy, state.Combo, state.MaximumCombo, state.JudgedOpportunities))));
        });
    }

    [Test]
    public void RebuildsInputTimingAndPassiveMisses()
    {
        var beatmap = createBeatmap();
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 1, StartTime = 1000 });
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 2, StartTime = 2000 });
        var result = simulate(beatmap, createReplay(new BmsReplayFrame(1010, BmsAction.Key1), new BmsReplayFrame(1020)));

        Assert.That(result.Judgements.Count(entry => entry.Result == HitResult.Perfect), Is.EqualTo(1));
        Assert.That(result.Judgements.Count(entry => entry.Result == HitResult.Meh), Is.EqualTo(1));
        Assert.That(result.HitEvents[0].TimeOffset, Is.EqualTo(10));
        Assert.That(result.Gauges, Has.Count.EqualTo(3));
    }

    [TestCase(BmsLongNoteMode.LongNote, 1)]
    [TestCase(BmsLongNoteMode.ChargeNote, 2)]
    [TestCase(BmsLongNoteMode.HellChargeNote, 2)]
    public void RebuildsLongNoteEndpoints(BmsLongNoteMode mode, int count)
    {
        var beatmap = createBeatmap(mode);
        beatmap.HitObjects.Add(new BmsLongNote { Kind = beatmap.LockedLongNoteMode.ToNoteKind(), Beatmap = beatmap, Column = 1, StartTime = 1000, Duration = 1000 });
        var result = simulate(beatmap, createReplay(new BmsReplayFrame(1000, BmsAction.Key1), new BmsReplayFrame(2000)));

        Assert.That(result.Judgements.Count(entry => entry.Result == HitResult.Perfect), Is.EqualTo(count));
        Assert.That(result.HitEvents, Has.Count.EqualTo(2));
        Assert.That(result.HitEvents.Select(entry => entry.TimeOffset), Is.All.EqualTo(0));
    }

    [TestCase(BmsLongNoteMode.LongNote, 1)]
    [TestCase(BmsLongNoteMode.ChargeNote, 2)]
    [TestCase(BmsLongNoteMode.HellChargeNote, 2)]
    public void LongNoteTimingKeepsEndpointGradesSeparateFromTheScoringResult(BmsLongNoteMode mode, int count)
    {
        var beatmap = createBeatmap(mode);
        beatmap.HitObjects.Add(new BmsLongNote { Kind = mode.ToNoteKind(), Beatmap = beatmap, Column = 1, StartTime = 1000, Duration = 1000 });
        var result = simulate(beatmap, createReplay(new BmsReplayFrame(1040, BmsAction.Key1), new BmsReplayFrame(1990)));

        Assert.Multiple(() =>
        {
            Assert.That(result.Judgements, Has.Count.EqualTo(count));
            Assert.That(result.Judgements[0].Result, Is.EqualTo(HitResult.Great));
            Assert.That(result.HitEvents.Select(entry => entry.Result), Is.EqualTo([HitResult.Great, HitResult.Perfect]));
            Assert.That(result.HitEvents.Select(entry => entry.TimeOffset), Is.EqualTo([40d, -10d]));
        });

        var statistics = BmsResultStatisticsData.Create(new ScoreInfo(), beatmap, result.HitEvents, result.Scoring, result.Gauges);
        var presses = BmsHitScatterStatistic.FilterData(statistics.Scatter.Overall, true, false);
        var releases = BmsHitScatterStatistic.FilterData(statistics.Scatter.Overall, false, true);
        var releaseOffsets = BmsHitOffsetStatistic.FilterStatistics(statistics.Offset, false, true);

        Assert.Multiple(() =>
        {
            Assert.That(presses.Points.Select(point => (point.Time, point.Offset)), Is.EqualTo(new[] { (1000d, 40d) }));
            Assert.That(releases.Points.Select(point => (point.Time, point.Offset)), Is.EqualTo(new[] { (2000d, -10d) }));
            Assert.That(releaseOffsets.Keys[1].Summary.Count, Is.EqualTo(1));
            Assert.That(releaseOffsets.Overall.AverageOffset, Is.EqualTo(-10));
        });
    }

    [Test]
    public void BrokenManiaHoldKeepsTheTailPenaltyInTimingObservations()
    {
        var beatmap = createBeatmap();
        beatmap.HitObjects.Add(new BmsLongNote { Kind = beatmap.LockedLongNoteMode.ToNoteKind(), Beatmap = beatmap, Column = 1, StartTime = 1000, Duration = 2000 });
        var replay = createReplay(new BmsReplayFrame(1000, BmsAction.Key1), new BmsReplayFrame(1500),
            new BmsReplayFrame(1600, BmsAction.Key1), new BmsReplayFrame(3000));
        var result = simulate(beatmap, replay, new ScoreInfo { Mods = [new BmsModManiaProfile()] });

        Assert.Multiple(() =>
        {
            Assert.That(result.Judgements.Select(entry => entry.Result), Is.EqualTo([HitResult.Perfect, HitResult.Meh]));
            Assert.That(result.HitEvents.Select(entry => entry.Result), Is.EqualTo([HitResult.Perfect, HitResult.Meh]));
            Assert.That(result.HitEvents.Select(entry => entry.TimeOffset), Is.EqualTo([0d, 0d]));
        });
    }

    [Test]
    public void HellChargeTicksFollowElapsedTimeAcrossCompaction()
    {
        var beatmap = createBeatmap(BmsLongNoteMode.HellChargeNote);
        beatmap.HitObjects.Add(new BmsLongNote { Kind = beatmap.LockedLongNoteMode.ToNoteKind(), Beatmap = beatmap, Column = 1, StartTime = 1000, Duration = 1000 });
        var replay = createReplay(new BmsReplayFrame(1000, BmsAction.Key1), new BmsReplayFrame(1250, BmsAction.Key1),
            new BmsReplayFrame(1500, BmsAction.Key1), new BmsReplayFrame(1750, BmsAction.Key1), new BmsReplayFrame(2000));
        var compact = BmsTestReplayArchive.RoundTrip(new Score { Replay = replay });
        var original = simulate(beatmap, replay);
        var restored = simulate(beatmap, compact.Replay);
        var gauges = original.Gauges;
        var restoredGauges = restored.Gauges;
        Assert.That(restoredGauges.Select(entry => entry.Time), Is.EqualTo(gauges.Select(entry => entry.Time)));
        Assert.That(restoredGauges.SelectMany(entry => entry.Health.Layers), Is.EqualTo(gauges.SelectMany(entry => entry.Health.Layers)));
        Assert.That(gauges.Select(entry => entry.Time), Is.EqualTo(new[]
        {
            0d, 1000, 1200.001, 1400.001, 1600.001, 1800.001, 2000,
        }));
    }

    [Test]
    public void HellChargeGaugeDoesNotDependOnUnchangedReplayFrames()
    {
        var beatmap = createBeatmap(BmsLongNoteMode.HellChargeNote);
        beatmap.HitObjects.Add(new BmsLongNote { Kind = beatmap.LockedLongNoteMode.ToNoteKind(), Beatmap = beatmap, Column = 1, StartTime = 1000, Duration = 2000 });
        var inputs = new[]
        {
            new BmsReplayFrame(1000, BmsAction.Key1), new BmsReplayFrame(1100),
            new BmsReplayFrame(1200, BmsAction.Key1), new BmsReplayFrame(1300),
            new BmsReplayFrame(1400, BmsAction.Key1), new BmsReplayFrame(3000),
        };
        var dense = new List<BmsReplayFrame>();

        for (var i = 0; i < inputs.Length - 1; i++)
        {
            dense.Add(inputs[i]);
            for (var time = inputs[i].Time + 1; time < inputs[i + 1].Time; time++)
                dense.Add(new BmsReplayFrame(time, inputs[i].Actions.ToArray()));
        }

        dense.Add(inputs[^1]);
        var sparseResult = simulate(beatmap, createReplay(inputs));
        var denseResult = simulate(beatmap, createReplay(dense.ToArray()));

        Assert.That(sparseResult.Gauges.Select(entry => entry.Time), Is.EqualTo(denseResult.Gauges.Select(entry => entry.Time)));
        Assert.That(sparseResult.Gauges.SelectMany(entry => entry.Health.Layers), Is.EqualTo(denseResult.Gauges.SelectMany(entry => entry.Health.Layers)));
        Assert.That(sparseResult.Gauges.Select(entry => entry.Time), Is.EqualTo(new[]
        {
            0d, 1000, 1100, 1600.001, 1800.001, 2000.001,
            2200.001, 2400.001, 2600.001, 2800.001,
        }));
    }

    [Test]
    public void PassiveMissesUseTheirDeadlineWithoutRecordedUpdates()
    {
        var beatmap = createBeatmap(BmsLongNoteMode.HellChargeNote);
        beatmap.HitObjects.Add(new BmsLongNote { Kind = beatmap.LockedLongNoteMode.ToNoteKind(), Beatmap = beatmap, Column = 1, StartTime = 1000, Duration = 1000 });
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 2, StartTime = 1000 });
        var result = simulate(beatmap, createReplay(new BmsReplayFrame(0), new BmsReplayFrame(1000), new BmsReplayFrame(1500)));
        var deadline = 1000.001 + BmsTestJudgements.GetTiming(beatmap.LayoutVariant, 1, beatmap.Rank, false).SlowWindowFor(HitResult.Ok);
        Assert.That(result.Judgements.SelectMany(entry => entry.TimingObservations).Single(observation => observation.Kind == BmsTimingObservationKind.LongNoteHead).ActualTime,
            Is.EqualTo(deadline));
    }

    [TestCase(1130, false, HitResult.Miss)]
    [TestCase(1130, true, HitResult.Miss)]
    [TestCase(1128, false, HitResult.Perfect)]
    [TestCase(1128, true, HitResult.Miss)]
    public void ManiaReplayChecksTimeoutsOnIdleStepsAndBetweenEqualTimeFrames(double pressTime, bool idleFrame, HitResult first)
    {
        var beatmap = createBeatmap();
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 1, StartTime = 1000 });
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 2, StartTime = 1140 });
        var source = new ScoreInfo { Ruleset = new BmsRuleset().RulesetInfo, Mods = [new BmsModManiaProfile()] };
        var replay = createReplay(new BmsReplayFrame(0), new BmsReplayFrame(pressTime, BmsAction.Key2), new BmsReplayFrame(1400));
        if (idleFrame)
            replay.Frames.Insert(1, new BmsReplayFrame(1128));

        var judgements = simulate(beatmap, replay, source).Judgements;

        Assert.That(judgements.Select(entry => entry.Result), Is.EqualTo(first == HitResult.Miss
            ? new[] { HitResult.Miss, HitResult.Perfect }
            : new[] { HitResult.Perfect, HitResult.Miss }));
        Assert.That(judgements.Single(entry => entry.Result == HitResult.Miss).TimingObservations.Single().ActualTime, Is.EqualTo(1128));
    }

    [Test]
    public void ManiaForwardSeekContinuesWithTheRemainingInputAtTheSameTime()
    {
        var beatmap = createBeatmap();
        var first = new BmsNote { Beatmap = beatmap, Column = 1, StartTime = 1000 };
        var second = new BmsNote { Beatmap = beatmap, Column = 2, StartTime = 1000 };
        beatmap.HitObjects.AddRange([first, second]);
        Mod[] mods = [new BmsModManiaProfile()];
        var compiled = new BmsEngineChart(beatmap, GameplayProfile.FromMods(mods));
        var output = new BmsRecordingJudgementOutput();
        var engine = new BmsJudgementEngine(compiled,
            _ => output);
        var firstFrame = new BmsReplayFrame(1000, BmsAction.Key1);
        var replay = createReplay(new BmsReplayFrame(1600), firstFrame, new BmsReplayFrame(1000, BmsAction.Key2));
        var handler = new BmsFramedReplayInputHandler(replay);

        engine.QueueInput(firstFrame.Time, first.Column, true, false);
        engine.ProcessFrame(new BmsFrameContext(firstFrame.Time, 1), 0);
        BmsReplaySimulation.AdvanceTo(beatmap, new BmsReplayInput(replay, handler.OrderedCompleteFrames), mods, engine, 1500, null,
            resume: new BmsReplayPosition(firstFrame.Time, firstFrame));

        Assert.That(output.MainResults, Is.EqualTo(2));
        Assert.That(output.GetMainResult(second).Type, Is.EqualTo(HitResult.Perfect));
    }

    [Test]
    public void ReorderedHeldKeysKeepTheirReleaseOrderBeforeANewPress()
    {
        var beatmap = createBeatmap(BmsLongNoteMode.ChargeNote);
        foreach (var column in new[] { 1, 2 })
            beatmap.HitObjects.Add(new BmsLongNote { Beatmap = beatmap, Column = column, Kind = beatmap.LockedLongNoteMode.ToNoteKind(), StartTime = 1000, Duration = 500 });
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 3, StartTime = 1500 });

        var result = simulate(beatmap, createReplay(
            new BmsReplayFrame(1000, BmsAction.Key2, BmsAction.Key1),
            new BmsReplayFrame(1200, BmsAction.Key1, BmsAction.Key2),
            new BmsReplayFrame(1500, BmsAction.Key3)));

        Assert.That(result.Judgements.Select(entry => entry.Source.Column), Is.EqualTo([2, 1, 2, 1, 3]));
        Assert.That(result.Judgements.Select(entry => entry.Result), Is.All.EqualTo(HitResult.Perfect));
    }

    [Test]
    public void PreservesReleaseThenPressAtTheSameTime()
    {
        var beatmap = createBeatmap();
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 1, StartTime = 1000 });
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 1, StartTime = 1100 });
        var result = simulate(beatmap, createReplay(new BmsReplayFrame(1000, BmsAction.Key1), new BmsReplayFrame(1100), new BmsReplayFrame(1100, BmsAction.Key1)));
        Assert.That(result.Judgements.Count(entry => entry.Result == HitResult.Perfect), Is.EqualTo(2));
    }

    [Test]
    public void DetectsHeldKeyLandmines()
    {
        var beatmap = createBeatmap();
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 1, StartTime = 1000 });
        beatmap.HitObjects.Add(new BmsLandmine { Beatmap = beatmap, Column = 1, StartTime = 1100, LandmineDamagePercent = 20 });
        var result = simulate(beatmap, createReplay(new BmsReplayFrame(1000, BmsAction.Key1), new BmsReplayFrame(1200)));
        Assert.That(result.Judgements.Count(entry => entry.Source.Kind == BmsJudgementSourceKind.Landmine), Is.EqualTo(1));
    }

    [TestCase(1100, 0)]
    [TestCase(1100.001, 1)]
    public void LandmineUsesTheStateAtItsTimestamp(double releaseTime, int hits)
    {
        var beatmap = createBeatmap();
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 1, StartTime = 1000 });
        beatmap.HitObjects.Add(new BmsLandmine { Beatmap = beatmap, Column = 1, StartTime = 1100, LandmineDamagePercent = 20 });
        var result = simulate(beatmap, createReplay(new BmsReplayFrame(1000, BmsAction.Key1), new BmsReplayFrame(releaseTime)));
        Assert.That(result.Judgements.Count(entry => entry.Source.Kind == BmsJudgementSourceKind.Landmine), Is.EqualTo(hits));
    }

    [TestCase(BmsLongNoteMode.LongNote)]
    [TestCase(BmsLongNoteMode.ChargeNote)]
    [TestCase(BmsLongNoteMode.HellChargeNote)]
    public void JudgementsAndGaugeOrderingDoNotDependOnIdleFrames(BmsLongNoteMode mode)
    {
        var beatmap = createBeatmap(mode);
        beatmap.HitObjects.Add(new BmsLongNote { Kind = beatmap.LockedLongNoteMode.ToNoteKind(), Beatmap = beatmap, Column = 1, StartTime = 1000, Duration = 2000 });
        beatmap.HitObjects.Add(new BmsLongNote { Kind = beatmap.LockedLongNoteMode.ToNoteKind(), Beatmap = beatmap, Column = 2, StartTime = 1050, Duration = 1800 });
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 3, StartTime = 1600 });
        beatmap.HitObjects.Add(new BmsLandmine { Beatmap = beatmap, Column = 1, StartTime = 1500, LandmineDamagePercent = 20 });
        var inputs = new[]
        {
            new BmsReplayFrame(1000, BmsAction.Key1), new BmsReplayFrame(1050, BmsAction.Key1, BmsAction.Key2),
            new BmsReplayFrame(1600, BmsAction.Key2), new BmsReplayFrame(1700, BmsAction.Key1, BmsAction.Key2),
            new BmsReplayFrame(2850, BmsAction.Key1), new BmsReplayFrame(3000),
        };
        var sparse = simulate(beatmap, createReplay(inputs));
        var dense = new List<BmsReplayFrame>();

        for (var i = 0; i < inputs.Length; i++)
        {
            dense.Add(inputs[i]);
            if (i + 1 == inputs.Length) continue;
            for (var time = inputs[i].Time + 17.25; time < inputs[i + 1].Time; time += 17.25)
                dense.Add(new BmsReplayFrame(time, inputs[i].Actions.ToArray()));
        }

        var sampled = simulate(beatmap, createReplay(dense.ToArray()));
        Assert.That(sampled.Judgements.Select(entry => (entry.Source, entry.Result, entry.SuppressPenalty)),
            Is.EqualTo(sparse.Judgements.Select(entry => (entry.Source, entry.Result, entry.SuppressPenalty))));
        Assert.That(sampled.Judgements.SelectMany(entry => entry.TimingObservations), Is.EqualTo(sparse.Judgements.SelectMany(entry => entry.TimingObservations)));
        Assert.That(sampled.Gauges.Select(entry => (entry.Time, entry.SelectedLayer)), Is.EqualTo(sparse.Gauges.Select(entry => (entry.Time, entry.SelectedLayer))));
        Assert.That(sampled.Gauges.SelectMany(entry => entry.Health.Layers), Is.EqualTo(sparse.Gauges.SelectMany(entry => entry.Health.Layers)));
    }

    [Test]
    public void ReopeningDetailsRecalculatesWithoutMutatingTheScore()
    {
        var beatmap = createBeatmap();
        var note = new BmsNote { Beatmap = beatmap, Column = 1, StartTime = 1000 };
        beatmap.HitObjects.Add(note);
        note.ApplyDefaults(beatmap.ControlPointInfo, beatmap.Difficulty);
        var source = new ScoreInfo { Passed = true, TotalScore = 123456, MaxCombo = 17 };
        source.Statistics[HitResult.Great] = 42;
        var replay = createReplay(new BmsReplayFrame(1010, BmsAction.Key1));
        var originalHitEvents = source.HitEvents;
        var first = BmsResultStatisticsData.Load(source, beatmap, replay, default)!;
        replay.Frames[0].Time = 1020;
        var second = BmsResultStatisticsData.Load(source, beatmap, replay, default)!;
        Assert.That(first.HitEvents.Single().TimeOffset, Is.EqualTo(10));
        Assert.That(second.HitEvents.Single().TimeOffset, Is.EqualTo(20));
        Assert.That(source.HitEvents, Is.SameAs(originalHitEvents).And.Empty);
        Assert.That(source.TotalScore, Is.EqualTo(123456));
        Assert.That(source.MaxCombo, Is.EqualTo(17));
        Assert.That(source.Statistics[HitResult.Great], Is.EqualTo(42));
    }

    [Test]
    public void ProfilePreviewRestoresNativeChartAndPreservesOriginalSettings()
    {
        var ruleset = new BmsRuleset().RulesetInfo;
        var decoded = BmsBeatmapDecoder.DecodeBytes("#BPM 120\n#LNMODE 2\n#00151:0101\n#00211:01"u8.ToArray());
        decoded.BeatmapInfo.Ruleset = ruleset;
        var working = new TestWorkingBeatmap(decoded);
        var original = new BmsModLr2 { UseOriginal = { Value = true } };
        var rate = new BmsModDoubleTime { SpeedChange = { Value = 1.2 } };
        var replay = new Score
        {
            ScoreInfo = new ScoreInfo(decoded.BeatmapInfo, ruleset) { Mods = [original, rate] },
            Replay = createReplay(new BmsReplayFrame(2000, BmsAction.Key1), new BmsReplayFrame(3000),
                new BmsReplayFrame(4000, BmsAction.Key1), new BmsReplayFrame(4500)),
        };
        var (preview, data) = BmsResultStatisticsData.Simulate(working, loadSource(working, replay), null, CancellationToken.None);
        Assert.That(preview.Mods.Single(), Is.TypeOf<BmsModDoubleTime>().And.Not.SameAs(rate));
        Assert.That(((BmsModDoubleTime)preview.Mods.Single()).SpeedChange.Value, Is.EqualTo(1.2).Within(1e-6));
        Assert.That(preview.MaximumStatistics[HitResult.Perfect], Is.EqualTo(3));
        Assert.That(preview.Statistics[HitResult.Perfect], Is.EqualTo(3));
        Assert.That(preview.HitEvents.Select(hit => hit.Result), Is.EqualTo([HitResult.Perfect, HitResult.Perfect, HitResult.Perfect]));
        Assert.That(data.HitEvents.Select(hit => hit.TimeOffset), Is.EqualTo([0d, 0d, 0d]));
        Assert.That(replay.ScoreInfo.Mods, Is.EqualTo(new Mod[] { original, rate }));
        Assert.That(original.UseOriginal.Value, Is.True);
    }

    [Test]
    public void ProfilePreviewUsesFailedOutcomeAndRecalculatesAutoGaugeTier()
    {
        var ruleset = new BmsRuleset().RulesetInfo;
        var decoded = BmsBeatmapDecoder.DecodeBytes("#BPM 120\n#00111:0101010101010101010101010101010101010101010101010101010101010101"u8.ToArray());
        decoded.BeatmapInfo.Ruleset = ruleset;
        var replay = new Score
        {
            ScoreInfo = new ScoreInfo(decoded.BeatmapInfo, ruleset)
            {
                Mods = [new BmsModLr2 { UseOriginal = { Value = true } }, new BmsModAutoGauge(), new BmsModEasyGauge()],
                Passed = false,
                Rank = ScoreRank.F,
            },
            Replay = createReplay(new BmsReplayFrame(0), new BmsReplayFrame(5000)),
        };
        var working = new TestWorkingBeatmap(decoded);
        var (preview, _) = BmsResultStatisticsData.Simulate(working, loadSource(working, replay), null, CancellationToken.None);
        Assert.That(preview.Passed, Is.False);
        Assert.That(preview.Rank, Is.EqualTo(ScoreRank.F));
        Assert.That(preview.Statistics[HitResult.Meh], Is.EqualTo(32));
        Assert.That(preview.Mods.OfType<BmsModGauge>().Single(), Is.TypeOf<BmsModAssistEasyGauge>());
        Assert.That(replay.ScoreInfo.Mods.OfType<BmsModGauge>().Single(), Is.TypeOf<BmsModEasyGauge>());
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ProfilePreviewOnlySettlesPastRecordingEndForFinishedCharts(bool finished)
    {
        var ruleset = new BmsRuleset().RulesetInfo;
        var decoded = BmsBeatmapDecoder.DecodeBytes("#PLAYER 1\n#BPM 120\n#00111:01010101\n#003D1:0A"u8.ToArray());
        decoded.BeatmapInfo.Ruleset = ruleset;
        var working = new TestWorkingBeatmap(decoded);
        // Mania removes the trailing mine. A persisted score also defaults to Passed even for an aborted attempt.
        var replay = new Score
        {
            ScoreInfo = new ScoreInfo(decoded.BeatmapInfo, ruleset) { Mods = [new BmsModManiaProfile()], Rank = finished ? ScoreRank.X : ScoreRank.F },
            Replay = createReplay(new BmsReplayFrame(2000, BmsAction.Key1), new BmsReplayFrame(2050)),
        };
        if (finished)
        {
            for (var time = 2500; time <= 3500; time += 500)
            {
                replay.Replay.Frames.Add(new BmsReplayFrame(time, BmsAction.Key1));
                replay.Replay.Frames.Add(new BmsReplayFrame(time + 50));
            }
        }

        replay.Replay.Frames.Add(new BmsReplayFrame(finished ? 4550 : 2150));
        var source = loadSource(working, replay);
        var (preview, _) = BmsResultStatisticsData.Simulate(working, source, null, default);
        Assert.That(preview.Passed, Is.EqualTo(finished));
        Assert.That(preview.Rank, Is.EqualTo(finished ? ScoreRank.X : ScoreRank.F));
        Assert.That(preview.MaximumStatistics[HitResult.Perfect], Is.EqualTo(4));
        Assert.That(preview.Statistics[HitResult.Perfect], Is.EqualTo(finished ? 4 : 1));
        Assert.That(preview.Statistics.GetValueOrDefault(HitResult.Meh), Is.Zero);
    }

    [Test]
    public void ProfilePreviewRejectsAnEmptyConversion()
    {
        var ruleset = new BmsRuleset().RulesetInfo;
        var decoded = BmsBeatmapDecoder.DecodeBytes("#PLAYER 1\n#BPM 120\n#001D1:0A"u8.ToArray());
        decoded.BeatmapInfo.Ruleset = ruleset;
        var working = new TestWorkingBeatmap(decoded);
        var replay = new Score
        {
            ScoreInfo = new ScoreInfo(decoded.BeatmapInfo, ruleset),
            Replay = createReplay(new BmsReplayFrame(0), new BmsReplayFrame(3000)),
        };
        var source = loadSource(working, replay);
        Assert.Throws<InvalidOperationException>(() => BmsResultStatisticsData.Simulate(working, source, new BmsModManiaProfile(), default));
    }

    [Test]
    public void ProfilePreviewUsesRecordedBranchAndLaneMappingForEachTarget()
    {
        var ruleset = new BmsRuleset().RulesetInfo;
        var decoded = BmsBeatmapDecoder.DecodeBytes("#BPM 120\n#RANDOM 2\n#IF 1\n#00111:01\n#ENDIF\n#IF 2\n#00112:0101\n#00215:01\n#ENDIF\n#ENDRANDOM"u8.ToArray());
        decoded.BeatmapInfo.Ruleset = ruleset;
        var working = new TestWorkingBeatmap(decoded);
        var branch = new BmsModBranchReplay { Decisions = { Value = "2:2" } };
        var random = new BmsModLaneRandom { Seed = { Value = 413 } };
        var score = new ScoreInfo(decoded.BeatmapInfo, ruleset) { Mods = [branch, random, new BmsModHardGauge()] };
        var playable = (BmsBeatmap)working.GetPlayableBeatmap(ruleset, score.Mods);
        var replay = new BmsAutoGenerator(playable, score.Mods).Generate();
        replay.Frames.Add(new BmsReplayFrame(5000));
        var source = BmsResultStatisticsData.Load(score, playable, replay, default)!.ReplaySource!;

        var (mania, _) = BmsResultStatisticsData.Simulate(working, source, new BmsModManiaProfile(), default);
        var (lr2, _) = BmsResultStatisticsData.Simulate(working, source, new BmsModLr2(), default);
        Assert.That(mania.Statistics[HitResult.Perfect], Is.EqualTo(3));
        Assert.That(mania.Mods.OfType<BmsModHardGauge>(), Is.Empty);
        Assert.That(lr2.Statistics[HitResult.Perfect], Is.EqualTo(3));
        Assert.That(lr2.Mods.OfType<BmsModHardGauge>(), Has.Exactly(1).Items);
        Assert.That(lr2.Mods.OfType<BmsModBranchReplay>().Single().Decisions.Value, Is.EqualTo("2:2"));
        Assert.That(lr2.Mods.OfType<BmsModLaneRandom>().Single().Seed.Value, Is.EqualTo(413));
    }

    private static BmsReplaySource loadSource(TestWorkingBeatmap working, Score replay)
    {
        var score = replay.ScoreInfo;
        var playable = working.GetPlayableBeatmap(score.Ruleset, score.Mods);
        return BmsResultStatisticsData.Load(score, playable, replay.Replay, default)!.ReplaySource!;
    }

    [Test]
    public void HitEventsWithoutCompleteReplayProvideTimingButNoGaugeHistory()
    {
        var beatmap = createBeatmap();
        var note = new BmsNote { Beatmap = beatmap, Column = 1, StartTime = 1000 };
        beatmap.HitObjects.Add(note);
        note.ApplyDefaults(beatmap.ControlPointInfo, beatmap.Difficulty);
        var source = new ScoreInfo { HitEvents = [new HitEvent(10, 1, HitResult.Perfect, note, null, null)] };

        var missingReplay = BmsResultStatisticsData.Load(source, beatmap, new ReplayData(), default)!;
        Assert.That(missingReplay.Gauges, Is.Empty);
        Assert.That(missingReplay.HitEvents, Is.EqualTo(source.HitEvents));
        var replay = createReplay(new BmsReplayFrame(1010, BmsAction.Key1));
        replay.HasReceivedAllFrames = false;
        var incompleteReplay = BmsResultStatisticsData.Load(source, beatmap, replay, default)!;
        Assert.That(incompleteReplay.Gauges, Is.Empty);
        Assert.That(incompleteReplay.HitEvents, Is.EqualTo(source.HitEvents));
        Assert.That(BmsResultStatisticsData.Load(new ScoreInfo(), beatmap, new ReplayData(), default), Is.Null);
        Assert.That(source.HitEvents, Has.Count.EqualTo(1));
    }

    [Test]
    public void RecalculatesTimingStatisticsWithoutMutatingSavedHitEvents()
    {
        var beatmap = createBeatmap();
        var note = new BmsNote { Beatmap = beatmap, Column = 1, StartTime = 1000 };
        beatmap.HitObjects.Add(note);
        note.ApplyDefaults(beatmap.ControlPointInfo, beatmap.Difficulty);
        var source = new ScoreInfo { HitEvents = [new HitEvent(42, 1, HitResult.Great, note, null, null)] };
        var saved = source.HitEvents;
        var replay = createReplay(new BmsReplayFrame(1010, BmsAction.Key1));
        var data = BmsResultStatisticsData.Load(source, beatmap, replay, default)!;
        Assert.That(source.HitEvents, Is.SameAs(saved));
        Assert.That(data.HitEvents.Single().TimeOffset, Is.EqualTo(10));
        Assert.That(data.Gauges, Is.Not.Empty);
    }

    [Test]
    public void CourseChartsConsumeSimulatedDataWithoutWritingStageScores()
    {
        var beatmap = createBeatmap();
        var note = new BmsNote { Beatmap = beatmap, Column = 1, StartTime = 1000 };
        beatmap.HitObjects.Add(note);
        note.ApplyDefaults(beatmap.ControlPointInfo, beatmap.Difficulty);
        var source = new ScoreInfo { Passed = true };
        var stage = BmsResultStatisticsData.Load(source, beatmap, createReplay(new BmsReplayFrame(1010, BmsAction.Key1)), default)!;
        var unplayed = createBeatmap();
        unplayed.LayoutVariant = BmsLayoutVariant.Popn9KDouble;
        unplayed.HitObjects.Add(new BmsNote { Beatmap = unplayed, Column = 17, StartTime = 3000 });
        var course = BmsResultStatisticsData.CreateCourse(
            [stage, BmsResultStatisticsData.Create(new ScoreInfo(), unplayed)]);

        Assert.That(course.HitEvents.Single().TimeOffset, Is.EqualTo(10));
        Assert.That(course.StageBoundaries.Single(), Is.EqualTo(1010f / 4010).Within(0.001));
        Assert.That(course.Gauges.Single().Segments, Has.Count.EqualTo(1));
        Assert.That(course.Timeline.Notes.Categories.Sum(category => category.Buckets.Sum()), Is.EqualTo(2));
        Assert.That(course.Timeline.Judgements.Categories.Sum(category => category.Buckets.Sum()), Is.EqualTo(1));
        Assert.That(course.Scatter.Overall.Points, Has.Count.EqualTo(1));
        Assert.That(course.Scatter.Keys, Has.Count.EqualTo(stage.Scatter.Keys.Count));
        Assert.That(course.Offset.Keys, Has.Count.EqualTo(stage.Offset.Keys.Count));
        Assert.That(source.HitEvents, Is.Empty);
    }

    [Test]
    public void AutomaticLongNoteTailPrecedesALaterRelease()
    {
        var beatmap = createBeatmap();
        beatmap.HitObjects.Add(new BmsLongNote { Kind = beatmap.LockedLongNoteMode.ToNoteKind(), Beatmap = beatmap, Column = 1, StartTime = 1000, Duration = 1000 });
        var result = simulate(beatmap, createReplay(new BmsReplayFrame(990, BmsAction.Key1), new BmsReplayFrame(2000.1)));
        Assert.That(result.HitEvents.Select(entry => entry.TimeOffset), Is.All.EqualTo(-10));
    }

    [Test]
    public void PauseMetadataDoesNotAlterInputJudgements()
    {
        var beatmap = createBeatmap();
        beatmap.HitObjects.Add(new BmsLongNote { Kind = beatmap.LockedLongNoteMode.ToNoteKind(), Beatmap = beatmap, Column = 1, StartTime = 1000, Duration = 1000 });
        var replay = createReplay(new BmsReplayFrame(1000, BmsAction.Key1), new BmsReplayFrame(2000));
        var source = new ScoreInfo();
        source.Pauses.Add(1200);
        var paused = simulate(beatmap, replay, source);
        var uninterrupted = simulate(beatmap, replay, new ScoreInfo());
        Assert.That(JsonSerializer.Serialize(paused.Judgements), Is.EqualTo(JsonSerializer.Serialize(uninterrupted.Judgements)));
        Assert.That(JsonSerializer.Serialize(paused.Gauges), Is.EqualTo(JsonSerializer.Serialize(uninterrupted.Gauges)));
    }

    [Test]
    public void RestoresTheInitialCourseGaugeState()
    {
        var beatmap = createBeatmap();
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 1, StartTime = 1000 });
        var source = new ScoreInfo
        {
            Passed = true,
            Mods =
            [
                new BmsModClassGauge
                {
                    GaugeProfileFamily = { Value = BmsGaugeProfileFamily.Lr2 },
                    InitialHealth = { Value = 0.4 },
                },
            ],
        };
        var result = simulate(beatmap, createReplay(new BmsReplayFrame(1000, BmsAction.Key1)), source);
        var gauges = result.Gauges;
        Assert.That(gauges[0].Health.Layers.Single().Value, Is.EqualTo(0.4));
        Assert.That(gauges[^1].Health.Layers.Single().Value, Is.GreaterThan(0.4));
    }

    [TestCase(BmsJudgementAlgorithm.Combo, 1000, HitResult.Good)]
    [TestCase(BmsJudgementAlgorithm.Duration, 1100, HitResult.Perfect)]
    [TestCase(BmsJudgementAlgorithm.Lowest, 1000, HitResult.Good)]
    [TestCase(BmsJudgementAlgorithm.Score, 1100, HitResult.Perfect)]
    public void UsesTheArchivedAlgorithm(BmsJudgementAlgorithm algorithm, double expectedTime, HitResult expectedResult)
    {
        var beatmap = createBeatmap();
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 1, StartTime = 1000 });
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 1, StartTime = 1100 });
        var original = new Score
        {
            Replay = createReplay(new BmsReplayFrame(0) { Algorithm = algorithm }, new BmsReplayFrame(1100, BmsAction.Key1)),
        };
        var restored = BmsTestReplayArchive.RoundTrip(original.DeepClone());
        var result = simulate(beatmap, restored.Replay, restored.ScoreInfo);
        Assert.That(result.Judgements.Single(entry => entry.Source.StartTime == expectedTime).Result, Is.EqualTo(expectedResult));
    }

    [Test]
    public void RestoresSurvivingCourseAutoGaugesWithoutApplyingTheAttributedGauge()
    {
        var beatmap = createBeatmap();
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 1, StartTime = 1000 });
        var source = new ScoreInfo
        {
            Mods =
            [
                new BmsModAutoGauge
                {
                    ClassHealth = { Value = 0.8 },
                    ExClassHealth = { Value = 0.4 },
                    GaugeProfileFamily = { Value = BmsGaugeProfileFamily.Lr2 },
                },
                new BmsModClassGauge(),
            ],
        };
        var result = simulate(beatmap, createReplay(new BmsReplayFrame(1000, BmsAction.Key1)), source);
        Assert.That(result.Gauges[0].Health.Layers, Is.EqualTo(BmsTestHealth.ToState(new[]
        {
            new BmsGaugeStateSnapshot(BmsGaugeType.ExClass, 0.4, false),
            new BmsGaugeStateSnapshot(BmsGaugeType.Class, 0.8, false),
        }).Layers));
        Assert.That(result.Gauges[^1].Health.Layers, Has.Length.EqualTo(2));
    }

    [Test]
    public void FailedAttemptStopsAtItsLastRecordedFrame()
    {
        var beatmap = createBeatmap();
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 1, StartTime = 1000 });
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 1, StartTime = 5000 });
        var result = simulate(beatmap, createReplay(new BmsReplayFrame(1000, BmsAction.Key1), new BmsReplayFrame(1200)), new ScoreInfo { Passed = false });
        Assert.That(result.HitEvents, Has.Count.EqualTo(1));
    }

    [TestCase(BmsLongNoteMode.LongNote, 1, HitResult.Ok)]
    [TestCase(BmsLongNoteMode.ChargeNote, 1, HitResult.Meh)]
    [TestCase(BmsLongNoteMode.HellChargeNote, 1, HitResult.Meh)]
    [TestCase(BmsLongNoteMode.ChargeNote, 0, HitResult.Meh)]
    [TestCase(BmsLongNoteMode.HellChargeNote, 0, HitResult.Meh)]
    public void AbortedHoldSettlesAtTheTerminalTimeWithoutPauseMetadata(BmsLongNoteMode mode, int column, HitResult tailResult)
    {
        var beatmap = createBeatmap(mode);
        beatmap.HitObjects.Add(new BmsLongNote { Kind = beatmap.LockedLongNoteMode.ToNoteKind(), Beatmap = beatmap, Column = column, StartTime = 3000, Duration = 1000 });
        var action = column == 0 ? BmsAction.Scratch : BmsAction.Key1;
        var result = simulate(beatmap, createReplay(new BmsReplayFrame(3000, action), new BmsReplayFrame(3500.375, action)), new ScoreInfo());
        var tail = result.Judgements.SelectMany(entry => entry.TimingObservations).Single(entry => entry.Kind == BmsTimingObservationKind.LongNoteTail);

        Assert.That(tail.ActualTime, Is.EqualTo(3500.375));
        Assert.That(tail.Result, Is.EqualTo(tailResult));
        Assert.That(result.Gauges[^1].Time, Is.EqualTo(3500.375));
    }

    [Test]
    public void SimultaneousHellChargeTicksKeepTheOrdinaryLaneBeforeScratch()
    {
        var beatmap = createBeatmap(BmsLongNoteMode.HellChargeNote);
        beatmap.Total = 1000;
        beatmap.HitObjects.Add(new BmsLongNote { Kind = beatmap.LockedLongNoteMode.ToNoteKind(), Beatmap = beatmap, Column = 0, StartTime = 1000, Duration = 3000 });
        beatmap.HitObjects.Add(new BmsLongNote { Kind = beatmap.LockedLongNoteMode.ToNoteKind(), Beatmap = beatmap, Column = 1, StartTime = 1000, Duration = 3000 });
        var source = new ScoreInfo { Mods = [new BmsModHardGauge { InitialHealth = { Value = .0459 } }] };
        var result = simulate(beatmap, createReplay(new BmsReplayFrame(1000, BmsAction.Scratch, BmsAction.Key1),
            new BmsReplayFrame(1100, BmsAction.Key1), new BmsReplayFrame(1401, BmsAction.Key1)), source);
        var beforeStop = result.Gauges.Where(entry => entry.Time < 1401).Last().Health.Layers.Single();

        Assert.That(beforeStop.HasFailed, Is.False);
        Assert.That(beforeStop.Value, Is.EqualTo(.0001).Within(1e-12));
    }

    [Test]
    public void AttemptEndUsesTheTerminalBoundaryWithoutCompletingTheChart()
    {
        var beatmap = createBeatmap();
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 1, StartTime = 1000 });
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 2, StartTime = 2000 });
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 3, StartTime = 5000 });
        var replay = createReplay(new BmsReplayFrame(1000, BmsAction.Key1), new BmsReplayFrame(3000, BmsAction.Key1));
        var result = simulate(beatmap, replay, new ScoreInfo { Passed = false });
        Assert.That(result.Judgements.Select(entry => entry.Source.Column), Is.EqualTo(new[] { 1, 2 }));
    }

    [Test]
    public void UsesTheScoresRateAndSelectedJudgementConfiguration()
    {
        var beatmap = createBeatmap();
        beatmap.HitObjects.Add(new BmsNote { Beatmap = beatmap, Column = 1, StartTime = 1000 });
        var result = simulate(beatmap, createReplay(new BmsReplayFrame(1080, BmsAction.Key1)),
            new ScoreInfo { Passed = true, Ruleset = new BmsRuleset().RulesetInfo, Mods = [new BmsModDoubleTime(), new BmsModNoGood()] });
        Assert.That(result.HitEvents.Single().Result, Is.EqualTo(HitResult.Ok));
        Assert.That(result.HitEvents.Single().TimeOffset, Is.EqualTo(80));
        Assert.That(result.HitEvents.Single().GameplayRate, Is.EqualTo(1.5));
    }

    [TestCase(1.1, 17, 26, HitResult.Perfect)]
    [TestCase(0.75, 13, 19, HitResult.Great)]
    public void ManiaFixedRatesScaleTapHeadAndTailWindows(double rate, double pressOffset, double releaseOffset, HitResult expected)
    {
        const string chart = """
                             osu file format v14

                             [General]
                             Mode:3

                             [Metadata]
                             Title:Fixed rate windows
                             Artist:Test
                             Creator:Test
                             Version:7K

                             [Difficulty]
                             CircleSize:7
                             OverallDifficulty:8

                             [TimingPoints]
                             0,500,4,1,0,100,1,0

                             [HitObjects]
                             36,192,1000,1,0,0:0:0:0:
                             36,192,2000,128,0,3000:0:0:0:0:
                             """;
        using var reader = new LineBufferedReader(new MemoryStream(Encoding.UTF8.GetBytes(chart)));
        var source = new LegacyBeatmapDecoder().Decode(reader);
        source.BeatmapInfo.Ruleset = new RulesetInfo { OnlineID = 3, ShortName = "mania" };
        var mania = new BmsModManiaProfile();
        Mod[] mods = rate > 1
            ? [mania, new BmsModDoubleTime { SpeedChange = { Value = rate } }]
            : [new BmsModHalfTime { SpeedChange = { Value = rate } }, mania];
        var ruleset = new BmsRuleset().RulesetInfo;
        var beatmap = (BmsBeatmap)new TestWorkingBeatmap(source).GetPlayableBeatmap(ruleset, mods);
        var replay = createReplay(new BmsReplayFrame(1000 + pressOffset, BmsAction.Key1), new BmsReplayFrame(1100),
            new BmsReplayFrame(2000 + pressOffset, BmsAction.Key1), new BmsReplayFrame(3000 + releaseOffset), new BmsReplayFrame(3500));
        var result = BmsReplaySimulation.Run(beatmap, replay, new ScoreInfo { Ruleset = ruleset, BeatmapInfo = source.BeatmapInfo, Mods = mods });
        var observations = result.Judgements.SelectMany(entry => entry.TimingObservations).ToArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(observations.Select(entry => entry.Kind), Is.EqualTo(new[]
            {
                BmsTimingObservationKind.Note, BmsTimingObservationKind.LongNoteHead, BmsTimingObservationKind.LongNoteTail,
            }));
            Assert.That(observations.Select(entry => entry.Result), Is.All.EqualTo(expected));
        }
    }

    [Test]
    public void RejectsIncompleteReplaysAndSupportsCancellation()
    {
        var replay = createReplay(new BmsReplayFrame(0));
        replay.HasReceivedAllFrames = false;
        Assert.Throws<ArgumentException>(() => BmsReplaySimulation.Run(createBeatmap(), replay, new ScoreInfo()));
        Assert.Throws<OperationCanceledException>(() => BmsReplaySimulation.Run(createBeatmap(), replay, new ScoreInfo(), new CancellationToken(true)));
    }

    private static BmsBeatmap createBeatmap(BmsLongNoteMode mode = BmsLongNoteMode.LongNote) => new()
    {
        LayoutVariant = BmsLayoutVariant.Bme7K,
        Rank = 2,
        LockedLongNoteMode = mode,
    };

    private static (IReadOnlyList<BmsJudgementEvent> Judgements, IReadOnlyList<GameplayHealthHistoryEvent> Gauges, List<HitEvent> HitEvents, List<HitEvent> Scoring)
        simulate(BmsBeatmap beatmap, ReplayData replay, ScoreInfo? source = null)
    {
        foreach (var note in beatmap.HitObjects)
            note.ApplyDefaults(beatmap.ControlPointInfo, beatmap.Difficulty);

        if (source == null)
        {
            var last = (BmsReplayFrame)replay.Frames[^1];
            var endTime = beatmap.HitObjects.Select(note => note.GetEndTime() + 1000).DefaultIfEmpty(last.Time).Max();
            if (last.Time < endTime)
                replay.Frames.Add(new BmsReplayFrame(endTime, last.Actions.ToArray()));
        }

        var result = BmsReplaySimulation.Run(beatmap, replay, source ?? new ScoreInfo { Passed = true });
        var (timing, scoring) = BmsJudgementEventProjection.Project(result.Judgements, 0);
        return (result.Judgements, result.Gauges, timing, scoring);
    }

    private static ReplayData createReplay(params BmsReplayFrame[] frames) => new()
    {
        HasReceivedAllFrames = true,
        Frames = frames.Cast<osu.Game.Rulesets.Replays.ReplayFrame>().ToList(),
    };
}
