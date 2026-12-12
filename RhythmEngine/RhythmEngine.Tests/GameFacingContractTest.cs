using NUnit.Framework;
using RhythmEngine.Core;
using RhythmEngine.Hosting;
using RhythmEngine.Profiles.Bms;
using RhythmEngine.Profiles.Common;
using RhythmEngine.Profiles.Etterna;
using RhythmEngine.Profiles.Malody;
using RhythmEngine.Profiles.Mania;
using RhythmEngine.Profiles.O2Jam;

namespace RhythmEngine.Tests;

[TestFixture]
public class GameFacingContractTest
{
    [Test]
    public void EtternaReplaysWithoutPresentationOrAutoplayAndCountsOnlyScoringParts()
    {
        var chart = new KeyChart(2,
        [
            new KeyNote(7, 0, 1_000_000, 2_000_000, KeyNoteKind.Hold),
            new KeyNote(19, 1, 1_500_000, 1_500_000, KeyNoteKind.Mine),
        ]);
        var profile = EtternaProfile.Create(chart);
        Assert.That(profile.Chart.Notes.All(note => note.Rule is INoteTiming), Is.True);
        var live = new GameplaySession(profile.Chart, profile.Configuration);
        var replay = live.Clone();
        var press = new InputEvent(1_000_000, 0, true);
        var mine = new InputEvent(1_500_000, 1, true);
        var expected = live.AdvanceFrame(2_500_000, [press, mine]);
        var history = new List<JudgementResult>();
        var simulation = new ReplaySimulation([new(1000, [press]), new(1500, [mine]), new(2500, [])], 0, null, true);
        simulation.AdvanceTo(replay, 2500, (_, frame) => history.AddRange(frame.Transitions.SelectMany(t => t.Judgements)));

        Assert.That(history.Select(j => j.Event), Is.EqualTo(expected.Events));
        Assert.That(history.Select(j => profile.EventKind(j.Event)), Is.EqualTo([
            GameplayEventKind.Note, GameplayEventKind.MineHit, GameplayEventKind.Auxiliary,
        ]));
        Assert.That(history.Select(j => j.Health), Is.EqualTo(expected.Transitions.SelectMany(t => t.Judgements).Select(j => j.Health)));
        var final = replay.Current;
        Assert.That(final.Score.JudgedOpportunities, Is.EqualTo(1));
        Assert.That(final.Score.ResultCounts.Keys, Is.EquivalentTo([EtternaResults.W1, EtternaResults.MINE_HIT, EtternaResults.HELD]));
        Assert.That(final.Score.Score, Is.EqualTo(expected.Score.Score));
        Assert.That(final.Score.Combo, Is.EqualTo(expected.Score.Combo));
        Assert.That(final.Outcome, Is.EqualTo(expected.Outcome));
        Assert.That(final.Completed, Is.True);
    }

    [Test]
    public void CustomBmsRulesBindTimingScoreAccuracyComboAndGaugeBeforeCompilation()
    {
        var source = new KeyChart(1, [new KeyNote(42, 0, 1_000_000, 1_000_000)]);
        var standard = new BmsGameplayRules(BmsJudgementRules.For(BmsJudgementMode.SevenKey), BmsProfiles.Results,
            new BmsGaugeLayer(BmsGauge.Normal, BmsGaugeProfiles.Create(BmsGauge.Normal)), BmsGaugeProfileFamily.SevenKeys);
        var custom = standard with
        {
            Timing = BmsJudgementRules.For(BmsJudgementMode.Keyboard),
            Scoring = standard.Scoring with
            {
                Values = standard.Scoring.Values.SetItem(BmsResults.PGREAT, new ResultValue(7, 3, ComboChange.Preserve))
                    .SetItem(BmsResults.GREAT, new ResultValue(4, 2, ComboChange.Preserve))
                    .SetItem(BmsResults.GOOD, new ResultValue(1, 1, ComboChange.Preserve)),
            },
            Gauge = new BmsGaugeLayer(BmsGauge.Hazard, BmsGaugeProfiles.Create(BmsGauge.Hazard)),
        };
        var profile = custom.Compile(source);
        var session = new GameplaySession(profile.Chart, profile.Configuration);
        var input = new InputEvent(1_020_000, 0, true);
        var hit = session.AdvanceFrame(2_000_000, [input]);
        Assert.That(hit.Events.Single().Result, Is.EqualTo(BmsResults.PGREAT));
        Assert.That(hit.Score.Score, Is.EqualTo(7));
        Assert.That(hit.MaximumScore, Is.EqualTo(7));
        Assert.That(hit.Score.AccuracyMaximum, Is.EqualTo(3));
        Assert.That(hit.Score.Combo, Is.Zero);
        Assert.That(profile.Chart.ScorePlan.MaximumCombo, Is.Zero);
        Assert.That(profile.Results!.AchievementFor(new ClearStatistics(hit.Score.ResultCounts, hit.Score.MaximumCombo,
            profile.Chart.ScorePlan.MaximumCombo)), Is.EqualTo(ClearAchievement.Max));
        Assert.That(session.Reconstruct(2_000_000, []).Outcome, Is.EqualTo(SessionOutcome.Failed));
        Assert.That(session.Reconstruct(2_000_000, [input]).Score.Score, Is.EqualTo(7));

        var original = standard.Compile(source).CreateSession();
        original.AdvanceTo(2_000_000, [input]);
        Assert.That(original.Score.ResultCounts[BmsResults.GREAT], Is.EqualTo(1));
        Assert.That(original.Score.Combo, Is.EqualTo(1));
        Assert.That(original.MaximumScore, Is.EqualTo(2));
    }

    [Test]
    public void LowerGradeCanAdvanceComboWhenPerfectPreservesIt()
    {
        var scoring = BmsProfiles.Results with
        {
            Values = BmsProfiles.Results.Values.SetItem(BmsResults.PGREAT, new ResultValue(2, 2, ComboChange.Preserve)),
        };
        var rules = new BmsGameplayRules(BmsJudgementRules.For(BmsJudgementMode.SevenKey), scoring,
            new BmsGaugeLayer(BmsGauge.Normal, BmsGaugeProfiles.Create(BmsGauge.Normal)), BmsGaugeProfileFamily.SevenKeys);
        var source = new KeyChart(1, [new KeyNote(42, 0, 1_000_000, 1_000_000)]);
        var profile = rules.Compile(source);
        var session = profile.CreateSession();
        session.AdvanceTo(2_000_000, [new InputEvent(1_030_000, 0, true)]);
        Assert.That(session.Score.ResultCounts[BmsResults.GREAT], Is.EqualTo(1));
        Assert.That(session.Score.Combo, Is.EqualTo(1));
        Assert.That(profile.Chart.ScorePlan.MaximumCombo, Is.EqualTo(1));

        var restricted = rules with { Timing = BmsJudgementRules.For(BmsJudgementMode.SevenKey, BmsJudgementModifiers.NoGreat) };
        Assert.That(restricted.Compile(source).Chart.ScorePlan.MaximumCombo, Is.Zero);
    }

    [Test]
    public void MineBreaksTheChainAndPreventsPerfectWithoutChangingAccuracy()
    {
        var chart = new KeyChart(2, [new KeyNote(1, 0, 1_000_000, 1_000_000), new KeyNote(2, 1, 1_500_000, 1_500_000, KeyNoteKind.Mine)]);
        var profile = BmsProfiles.CreateBeatoraja(chart);
        var session = profile.CreateSession();
        session.AdvanceTo(2_000_000, [new InputEvent(1_000_000, 0, true), new InputEvent(1_490_000, 1, true)]);
        var score = session.Score;
        Assert.That(session.Cleared, Is.True);
        Assert.That(score.Combo, Is.Zero);
        Assert.That(score.Accuracy, Is.EqualTo(1));
        Assert.That(score.ResultCounts[BmsResults.MINE_HIT], Is.EqualTo(1));
        Assert.That(profile.Results!.Grades.GradeFor(score.Accuracy, score.ResultCounts), Is.EqualTo(ScoreGrade.S));
        Assert.That(profile.Results.AchievementFor(new ClearStatistics(score.ResultCounts, score.MaximumCombo, profile.Chart.ScorePlan.MaximumCombo)),
            Is.EqualTo(ClearAchievement.Clear));
    }

    [Test]
    public void RebindingAFullChartPreservesTheExactClearBoundary()
    {
        // 20 PGREAT, 22 POOR. Rescaling TOTAL by 42/42 rounds recovery just below 80%.
        var notes = Enumerable.Range(1, 42).Select(i => new KeyNote(i, 0, i * 1_000_000, i * 1_000_000));
        var inputs = Enumerable.Range(1, 42).Where(i => i * 20 / 42 != (i - 1) * 20 / 42)
            .SelectMany(i => new[] { new InputEvent(i * 1_000_000, 0, true), new InputEvent(i * 1_000_000 + 20_000, 0, false) }).ToArray();
        var rules = new BmsGameplayRules(BmsJudgementRules.For(BmsJudgementMode.SevenKey), BmsProfiles.Results,
            new BmsGaugeLayer(BmsGauge.Normal, BmsGaugeProfiles.Create(BmsGauge.Normal)), BmsGaugeProfileFamily.SevenKeys);
        var source = new KeyChart(1, notes);
        var profile = rules.Compile(source, total: 403.2);
        var health = (BmsGaugeHealth)profile.Configuration.Health;
        var direct = profile.CreateSession();
        var rebound = new JudgementSession(profile.Chart, profile.Configuration with { Health = health.WithLayers(health.Gauges, rules.GaugeFamily) });
        direct.AdvanceTo(43_000_000, inputs);
        rebound.AdvanceTo(43_000_000, inputs);
        Assert.That(direct.Cleared, Is.True);
        Assert.That(rebound.Health.Value, Is.EqualTo(direct.Health.Value));
        Assert.That(rebound.Cleared, Is.True);

        var practice = rules.Compile(source, total: 403.2, fullGaugeOpportunities: 42).CreateSession();
        practice.AdvanceTo(43_000_000, inputs);
        Assert.That(practice.Health.Value, Is.EqualTo(direct.Health.Value));
    }

    [Test]
    public void MalodyHoldSettlementIncludesThePressTiming([Values] MalodyClient client, [Values(-25, 25)] int offsetMs)
    {
        var chart = new KeyChart(1, [new KeyNote(8, 0, 1_000_000, 2_000_000, KeyNoteKind.Hold)]);
        var profile = MalodyProfile.CompileGameplay(chart, new MalodyOptions(client), []);
        var press = new InputEvent(1_000_000 + offsetMs * 1000, 0, true);
        var transition = profile.CreateSession().AdvanceTo(press.Time, [press]).Transitions.Single();
        var head = transition.Judgements.Single(j => j.Event.Part == NoteParts.HEAD);
        var result = profile.SettleHold(transition.After, head.Event);
        Assert.That(result.First.Time, Is.EqualTo(press.Time));
        Assert.That(result.First.Offset, Is.EqualTo(offsetMs * 1000));
    }

    [Test]
    public void O2JamCountsTheFirstStepOncePerChainNotOncePerNote()
    {
        var clock = new O2JamClock([new O2JamClockPoint(0, 0), new O2JamClockPoint(4000, 384)]);
        var profile = O2Jam338Profile.Create(1, [new O2JamTickNote(9, 0, 96), new O2JamTickNote(4, 0, 192, 288)], clock);
        var plan = profile.Chart.ScorePlan;
        var session = profile.CreateSession();
        session.AdvanceTo(1_000_000, [new InputEvent(1_000_000, 0, true)]);
        Assert.That(session.Score.Combo, Is.Zero);
        var prefix = plan.ChainContributions(id => id)[9];
        Assert.That(plan.ComboForChain(prefix), Is.Zero);
        session.AdvanceTo(3_000_000, [new InputEvent(1_100_000, 0, false), new InputEvent(2_000_000, 0, true), new InputEvent(3_000_000, 0, false)]);
        Assert.That(session.Score.ResultCounts[O2JamResults.COOL], Is.EqualTo(3));
        Assert.That(session.Score.JudgedOpportunities, Is.EqualTo(3));
        Assert.That(session.Score.MaximumCombo, Is.EqualTo(2));
        Assert.That(plan.MaximumCombo, Is.EqualTo(session.Score.MaximumCombo));
        Assert.That(session.Score.AccuracyMaximum, Is.EqualTo(plan.MaximumAccuracy));
    }

    [Test]
    public void ReboundGaugesKeepMineDamageAndSurvivorIdentities()
    {
        var source = new KeyChart(1, [new KeyNote(41, 0, 1_000_000, 1_000_000, KeyNoteKind.Mine, MineDamage: 25)]);
        var rules = BmsJudgementRules.For(BmsJudgementMode.SevenKey);
        var profile = new BmsGameplayRules(rules, BmsProfiles.Results, new BmsGaugeLayer(BmsGauge.Normal, BmsGaugeProfiles.Create(BmsGauge.Normal)),
            BmsGaugeProfileFamily.SevenKeys).Compile(source, rank: 3);
        var gauges = new BmsGaugeLayers([
            new BmsGaugeLayer(BmsGauge.Grade, BmsGaugeProfiles.Create(BmsGauge.Grade), new HealthState(.8, false)),
            new BmsGaugeLayer(BmsGauge.GradeExHard, BmsGaugeProfiles.Create(BmsGauge.GradeExHard), new HealthState(0, false)),
            new BmsGaugeLayer(BmsGauge.GradeHard, BmsGaugeProfiles.Create(BmsGauge.GradeHard), new HealthState(.1, false)),
        ]);
        var health = ((BmsGaugeHealth)profile.Configuration.Health).WithLayers(gauges, BmsGaugeProfileFamily.SevenKeys);
        var session = new GameplaySession(profile.Chart, profile.Configuration with { Health = health });
        var frame = session.AdvanceFrame(1_000_000, [new InputEvent(900_000, 0, true)]);
        Assert.That(health.InitialState.ActiveLayerIndex, Is.EqualTo(1));
        var survivor = gauges.Survivors(frame.Health).Single();
        Assert.That(survivor.Type, Is.EqualTo(BmsGauge.Grade));
        Assert.That(survivor.State.Value, Is.EqualTo(.55).Within(1e-9));
        Assert.That(session.Restart().Health, Is.EqualTo(health.InitialState));
    }

    [Test]
    public void TickPotentialIsIndependentOfAccuracyAndUsesChartIds()
    {
        var chart = new KeyChart(2, [new KeyNote(12, 0, 0, 1_000_000, KeyNoteKind.Hold), new KeyNote(7, 1, 500_000, 500_000)]);
        var stable = ManiaProfiles.CreateStable(chart).Chart.ScorePlan;
        var lazer = ManiaProfiles.CreateLazer(chart).Chart.ScorePlan;
        var malody = MalodyProfile.Create(chart).Chart.ScorePlan;
        Assert.That(stable.ChainContributions(id => id)[12], Is.EqualTo(12));
        Assert.That(lazer.ChainContributions(id => id)[12], Is.EqualTo(2));
        Assert.That(malody.ChainContributions(id => id)[12], Is.EqualTo(11));
        Assert.That(stable.Opportunities, Has.Length.EqualTo(2));
        Assert.That(lazer.Opportunities, Has.Length.EqualTo(3));
        Assert.That(malody.Opportunities, Has.Length.EqualTo(2));
    }

    [Test]
    public void AggregateHoldRetainsHeadTimingAcrossCloneAndInterveningTap()
    {
        var source = new KeyChart(2, [new KeyNote(10, 0, 1_000_000, 2_000_000, KeyNoteKind.Hold), new KeyNote(11, 1, 1_500_000, 1_500_000)]);
        var profile = BmsProfiles.CreateBeatoraja(source);
        var session = new GameplaySession(profile.Chart, profile.Configuration);
        var head = session.AdvanceFrame(990_000, [new InputEvent(990_000, 0, true)]).Transitions.Single();
        Assert.That(profile.SettleHold(head.After, head.Judgements.Single().Event).Kind, Is.EqualTo(HoldSettlementKind.Deferred));
        var copy = session.Clone();
        var frame = copy.AdvanceFrame(1_980_000, [new InputEvent(1_500_000, 1, true), new InputEvent(1_980_000, 0, false)]);
        Assert.That(frame.Score.JudgedOpportunities, Is.EqualTo(2));
        Assert.That(frame.Events.Select(e => e.NoteId), Is.EqualTo([11, 10]));
        var tail = frame.Transitions.Last();
        var result = profile.SettleHold(tail.After, tail.Judgements.Single().Event);
        Assert.That(result.Kind, Is.EqualTo(HoldSettlementKind.Main));
        Assert.That(result.First.Offset, Is.EqualTo(-10_000));
        Assert.That(result.Second?.Offset, Is.EqualTo(-20_000));
        Assert.That(session.Current.Score.JudgedOpportunities, Is.Zero);
    }

    [Test]
    public void IncrementalFramesContainOnlyNewResults()
    {
        var session = createSession();
        var hit = session.AdvanceTo(1000000, [new InputEvent(1000000, 0, true)]);
        var silence = session.AdvanceTo(3000000);
        Assert.That(hit.Events.Single().Result.Value, Is.EqualTo("perfect"));
        Assert.That(hit.Events.Single().Lane, Is.Zero);
        Assert.That(hit.Events.Single().ExpectedTime, Is.EqualTo(1000000));
        Assert.That(hit.IsSnapshot, Is.False);
        Assert.That(silence.Events, Is.Empty);
        Assert.That(silence.Generation, Is.EqualTo(hit.Generation));
        Assert.That(session.GetNote(10).Completed, Is.True);
        Assert.That(session.ProfileId, Is.EqualTo("osu-lazer-mania-standardised"));
    }

    [Test]
    public void HostFramePreservesAppendedThenNewInputsAndTheirKeySounds()
    {
        var profile = BmsProfiles.CreateBeatoraja(new KeyChart(2,
            [new KeyNote(10, 0, 1_000_000, 1_000_000), new KeyNote(11, 1, 1_100_000, 1_100_000)]));
        IGameplaySession session = new GameplaySession(profile.Chart, profile.Configuration);
        session.AdvanceFrame(1_000_000);

        var first = new InputEvent(1_000_000, 0, true);
        var second = new InputEvent(1_100_000, 1, true);
        var frame = session.AdvanceFrame(1_100_000, [first, second]);

        Assert.That(frame.Events.Select(result => result.NoteId), Is.EqualTo(new[] { 10, 11 }));
        Assert.That(frame.Inputs, Is.EqualTo(new[]
        {
            new InputDispatch(first, 0, 1, new KeySound(10)),
            new InputDispatch(second, 1, 1, new KeySound(11)),
        }));
        Assert.That(session.Current.Inputs, Is.Empty);
    }

    [Test]
    public void ReconstructionMarksHistoricalResultsAndReplacesPresentationGeneration()
    {
        var session = createSession();
        var missed = session.AdvanceTo(3000000);
        var replayed = session.Reconstruct(2000000, [new InputEvent(1000000, 0, true)]);
        Assert.That(missed.Events.Single().Result.Value, Is.EqualTo("miss"));
        Assert.That(replayed.Events.Single().Result.Value, Is.EqualTo("perfect"));
        Assert.That(replayed.Generation, Is.GreaterThan(missed.Generation));
        Assert.That(replayed.IsSnapshot, Is.True);
        Assert.That(replayed.Inputs, Is.Empty);
        Assert.That(replayed.Score.Score, Is.EqualTo(1000000));
        Assert.That(session.Current.Events, Is.Empty);
    }

    [Test]
    public void RejectedReconstructionPreservesLiveSession()
    {
        var session = createSession();
        var before = session.AdvanceTo(1000000, [new InputEvent(1000000, 0, true)]);
        Assert.Throws<ArgumentException>(() => session.Reconstruct(2000000, [new InputEvent(1000000, 100, true)]));
        Assert.That(session.Current.Score, Is.EqualTo(before.Score));
        Assert.That(session.Current.Generation, Is.EqualTo(before.Generation));
        Assert.That(session.Current.Time, Is.EqualTo(before.Time));
    }

    [Test]
    public void RestartAndCloneDoNotSharePlaybackState()
    {
        var session = createSession();
        var copy = session.Clone();
        session.AdvanceTo(2000000, [new InputEvent(1000000, 0, true)]);
        copy.AdvanceTo(2000000);
        Assert.That(session.Current.Score.Score, Is.EqualTo(1000000));
        Assert.That(copy.Current.Score.Score, Is.Zero);
        var restarted = session.Restart();
        Assert.That(restarted.IsSnapshot, Is.True);
        Assert.That(restarted.Time, Is.Null);
        Assert.That(restarted.Score.Score, Is.Zero);
        Assert.That(copy.Current.Time, Is.EqualTo(2000000));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void NativeHoldProfilesCloneAndResetIndependentTailState(bool o2Jam)
    {
        var profile = o2Jam
            ? O2Jam338Profile.Create(1, [new O2JamTickNote(0, 0, 192, 288)],
                new O2JamClock([new O2JamClockPoint(0, 0), new O2JamClockPoint(4000, 384)]))
            : MalodyProfile.Create(new KeyChart(1, [new KeyNote(0, 0, 2000000, 3000000, KeyNoteKind.Hold)]),
                new MalodyOptions(Client: MalodyClient.VPro, JudgeAtEnd: true));
        var session = profile.CreateRecordingSession();
        session.AdvanceTo(2500000, [new InputEvent(2000000, 0, true)]);
        var clone = session.Clone();
        var prefix = session.GetEventsSince(0);
        session.AdvanceTo(3500000, [new InputEvent(3000000, 0, false)]);
        clone.AdvanceTo(3500000);
        Assert.That(session.GetEventsSince(0).Single(e => e.Part.Value == "tail").Result.Value, Is.EqualTo(o2Jam ? "cool" : "best"));
        Assert.That(clone.GetEventsSince(0).Single(e => e.Part.Value == "tail").Result.Value, Is.EqualTo("miss"));
        Assert.That(session.Score.Score, Is.GreaterThan(clone.Score.Score));
        Assert.That(prefix, Is.EqualTo(session.GetEventsSince(0).Take(prefix.Length)));
        var events = session.GetEventsSince(0);
        var score = session.Score.Score;
        session.Reset();
        session.AdvanceTo(3500000, [new InputEvent(2000000, 0, true), new InputEvent(3000000, 0, false)]);
        Assert.That(session.GetEventsSince(0), Is.EqualTo(events));
        Assert.That(session.Score.Score, Is.EqualTo(score));
        Assert.That(session.Completed && clone.Completed, Is.True);
    }

    private static IGameplaySession createSession()
    {
        var profile = ManiaProfiles.CreateLazer(new KeyChart(1, [new KeyNote(10, 0, 1000000, 1000000)]));
        return new GameplaySession(profile.Chart, profile.Configuration);
    }
}
