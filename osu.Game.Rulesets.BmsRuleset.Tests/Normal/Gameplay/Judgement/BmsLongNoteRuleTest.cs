using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.Scoring;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Bms;
using RhythmEngine.Profiles.Common;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Gameplay.Judgement;

[TestFixture]
public class BmsLongNoteRuleTest
{
    [Test]
    public void TestRetirementPreservesExpiredBodies(
        [Values(BmsLongNoteMode.LongNote, BmsLongNoteMode.ChargeNote, BmsLongNoteMode.HellChargeNote)]
        BmsLongNoteMode mode,
        [Values] bool poorTail)
    {
        var run = new BmsLongNoteTestContext(mode);
        run.Press(1000);
        run.Release(poorTail ? 1100 : 1500);
        run.Frame(1601, 101, false);

        Assert.That(run.State.TailResult, Is.EqualTo(poorTail ? mode == BmsLongNoteMode.LongNote ? HitResult.Ok : HitResult.Meh : HitResult.Perfect));
        Assert.That(run.Presentation(time: 1601).Retired, Is.True);
        Assert.That(run.Presentation(time: 1601).ClearBodyOnRetire,
            Is.EqualTo(mode == BmsLongNoteMode.LongNote || (mode == BmsLongNoteMode.ChargeNote && !poorTail)));
    }

    [Test]
    public void TestNormalTailCannotImproveGreatHead()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.LongNote);
        run.Press(1040);
        run.Release(1500);
        Assert.That(run.Results, Is.EqualTo([HitResult.Great]));
    }

    [TestCase(BmsLongNoteMode.LongNote)]
    [TestCase(BmsLongNoteMode.ChargeNote)]
    public void TestPmsEarlyReleaseCanBeRescuedWithinMargin(BmsLongNoteMode mode)
    {
        var run = new BmsLongNoteTestContext(mode, 1000, 2000, layout: BmsLayoutVariant.Popn9K);
        run.Press(1000);
        run.Release(1500);
        run.Frame(1699, 199, false);
        Assert.That(run.State.TailJudged, Is.False);
        Assert.That(run.Repress(1699), Is.True);
        run.Frame(1701, 2, true);
        Assert.That(run.State.TailJudged, Is.False);
        run.Release(3000);
        Assert.That(run.State.TailJudged, Is.True);
        Assert.That(mode == BmsLongNoteMode.LongNote ? run.Results.Last() : run.Output.SyntheticEndpoints.Last().Result, Is.EqualTo(HitResult.Perfect));
    }

    [TestCase(BmsLongNoteMode.LongNote)]
    [TestCase(BmsLongNoteMode.ChargeNote)]
    [TestCase(BmsLongNoteMode.HellChargeNote)]
    public void TestPmsEarlyRegrabRestoresFeedbackByHoldType(BmsLongNoteMode mode)
    {
        var run = new BmsLongNoteTestContext(mode, 1000, 1000, layout: BmsLayoutVariant.Popn9K);
        run.Press(1000);
        run.Release(1500);
        run.Frame(1699, 199, false);
        Assert.That(run.State.TailJudged, Is.False);
        Assert.That(run.Presentation(false, 1699).ReleasedStyle, Is.True);

        Assert.That(run.Repress(1699), Is.True);
        run.Frame(1701, 2, true);

        var body = run.Engine.GetNote(run.Note).Parts.Single(part => part.Part == NoteParts.BODY);
        Assert.That(body.Active, Is.True);
        Assert.That(run.State.LongNoteStarted, Is.True);
        var presentation = run.Presentation(true, 1701);
        var canRecover = mode == BmsLongNoteMode.HellChargeNote;
        Assert.That(presentation.PinHead, Is.True);
        Assert.That(presentation.HoldLightActive && presentation.AnimateBody, Is.True);
        Assert.That(presentation.ReleasedStyle, Is.EqualTo(!canRecover));

        run.Rewind(1400);
        var beforeBreak = run.Presentation(true, 1400);
        Assert.That(beforeBreak.PinHead, Is.True);
        Assert.That(beforeBreak.ReleasedStyle, Is.False);
        run.Release(1500);
        run.Repress(1699);
        Assert.That(run.Presentation(true, 1699).PinHead, Is.True);
        Assert.That(run.Presentation(true, 1699).ReleasedStyle, Is.EqualTo(!canRecover));
    }

    [Test]
    public void TestPmsReleaseMarginRestoresAfterRewind()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.LongNote, 1000, 2000, layout: BmsLayoutVariant.Popn9K);
        run.Press(1000);
        run.Release(1500);
        run.Repress(1600);
        run.Rewind(1550);
        run.Frame(1700, 150, false);
        Assert.That(run.Results, Is.EqualTo([HitResult.Ok]));
    }

    [Test]
    public void TestHellChargeSuccessfulEarlyTailKeepsRecovering()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.HellChargeNote, 1000, 1000, rank: 3);
        run.Press(1000);
        run.Frame(1800, 800, true);
        run.Release(1890);
        Assert.That(run.Output.BodyTicks, Has.Count.EqualTo(4));
        run.Output.BodyTicks.Clear();
        run.Frame(1999, 199, false);
        Assert.That(run.Output.BodyTicks, Is.Empty);
        Assert.That(run.State.LongNoteStarted, Is.True);
        Assert.That(run.Presentation().Retired, Is.False);
    }

    [TestCase(-50, HitResult.Perfect, true)]
    [TestCase(-110, HitResult.Great, true)]
    [TestCase(-140, HitResult.Good, true)]
    [TestCase(-160, HitResult.Ok, false)]
    [TestCase(-400, HitResult.Meh, false)]
    public void TestHellChargeReleasedVisualFollowsTailResult(double offset, HitResult result, bool heldVisual)
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.HellChargeNote, 1000, 1000);
        run.Press(1000);
        run.Release(2000 + offset);

        Assert.That(run.Output.SyntheticEndpoints.Single().Result, Is.EqualTo(result));
        Assert.That(run.Presentation().PinHead, Is.EqualTo(heldVisual));
        Assert.That(run.Presentation(true).PinHead, Is.True, "Reholding a failed HCN must still pin its remaining body.");
    }

    [Test]
    public void TestHellChargeCompletedVisualEndsAtTailAcrossRewind()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.HellChargeNote, 1000, 1000);
        run.Press(1000);
        run.Release(1910);
        run.Frame(1999, 89, false);
        Assert.That(run.FinishedPublications, Is.Zero);
        Assert.That(run.Presentation().PinHead, Is.True);

        run.Frame(2000, 1, false);
        Assert.That(run.FinishedPublications, Is.EqualTo(1));
        Assert.That(run.Presentation().PinHead, Is.False);
        run.Frame(2050, 50, false);
        Assert.That(run.FinishedPublications, Is.EqualTo(1));

        run.Rewind(2000);
        Assert.That(run.State.LongNoteStarted, Is.False);
        run.Rewind(1999);
        Assert.That(run.Presentation().PinHead, Is.True);
        run.Frame(2000, 1, false);
        Assert.That(run.FinishedPublications, Is.EqualTo(1));

        run.Rewind(1900);
        Assert.That(run.State.TailJudged, Is.False);
        Assert.That(run.Presentation().PinHead, Is.False);
        Assert.That(run.Presentation(true).PinHead, Is.True);
    }

    [Test]
    public void TestHellChargeLateTailRemainsJudgeableAcrossRewind()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.HellChargeNote, 1000, 1000);
        run.Press(1000);
        run.Frame(2100, 100, true);
        Assert.That(run.State.TailJudged, Is.False);
        Assert.That(run.FinishedPublications, Is.Zero);
        Assert.That(run.Release(2140), Is.True);
        Assert.That(run.Output.SyntheticEndpoints.Last().Result, Is.EqualTo(HitResult.Good));
        run.Frame(2140, 40, false);
        Assert.That(run.FinishedPublications, Is.EqualTo(1));

        run.Rewind(2100);
        Assert.That(run.State.TailJudged, Is.False);
        Assert.That(run.Release(2110), Is.True);
        Assert.That(run.Output.SyntheticEndpoints.Last().Result, Is.EqualTo(HitResult.Great));
    }

    [TestCase(1699, false)]
    [TestCase(1700, true)]
    [TestCase(1701, true)]
    public void TestPmsReleaseExpiresAtExactlyTwoHundredMilliseconds(double time, bool expired)
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.LongNote, 1000, 2000, layout: BmsLayoutVariant.Popn9K);
        run.Press(1000);
        run.Release(1500);
        run.Frame(time, time - 1500, false);
        Assert.That(run.State.TailJudged, Is.EqualTo(expired));
        Assert.That(run.Results, Is.EqualTo(expired ? new[] { HitResult.Ok } : Array.Empty<HitResult>()));

        if (expired)
        {
            Assert.That(run.Repress(time), Is.False);
            run.Passive(3300);
            Assert.That(run.Results, Is.EqualTo(new[] { HitResult.Ok }), "expiry must judge only once");
        }
    }

    [TestCase(1683, false)]
    [TestCase(1683.001, true)]
    public void TestPmsChargeTailTimeoutUsesHeadWindow(double time, bool expired)
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.ChargeNote, layout: BmsLayoutVariant.Popn9K);
        run.Press(1000);
        run.Passive(time);
        Assert.That(run.State.TailJudged, Is.EqualTo(expired));
        Assert.That(run.Output.SyntheticEndpoints.Select(j => j.Result),
            Is.EqualTo(expired ? new[] { HitResult.Meh } : Array.Empty<HitResult>()));
    }

    [TestCase(BmsLongNoteMode.LongNote)]
    [TestCase(BmsLongNoteMode.ChargeNote)]
    [TestCase(BmsLongNoteMode.HellChargeNote)]
    public void ResultObserversSeeTheCommittedEngineSnapshot(BmsLongNoteMode mode)
    {
        var run = new BmsLongNoteTestContext(mode);
        var observed = new List<(string Event, bool Head, bool Tail)>();
        run.Output.StatePublished += (_, state, _) =>
        {
            Assert.That(state.HeadJudged, Is.EqualTo(run.State.HeadJudged));
            Assert.That(state.TailJudged, Is.EqualTo(run.State.TailJudged));
        };
        run.Output.ResultApplied += (_, _) => observed.Add(("main", run.State.HeadJudged, run.State.TailJudged));
        run.Output.SyntheticEndpoint += (endpoint, applied) =>
        {
            if (!applied) observed.Add(("synthetic " + endpoint.Kind, run.State.HeadJudged, run.State.TailJudged));
        };

        run.Press(1000);
        var headSnapshot = run.Engine.GetNote(run.Note);
        run.Release(1500);

        Assert.That(observed, Is.EqualTo(mode == BmsLongNoteMode.LongNote
            ? new[] { ("main", true, true) }
            : new[] { ("main", true, false), ("synthetic Tail", true, true) }));
        Assert.That(headSnapshot.Parts.Single(p => p.Part == NoteParts.TAIL).Resolved, Is.False);
        Assert.That(run.State.TailJudged, Is.True);
    }

    [Test]
    public void MissedHellChargeHeadPublishesBothEndpointsWithTheSameSnapshot()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.HellChargeNote, 1000, 1000);
        var observed = new List<(string Event, bool Head, bool Tail, bool Started)>();
        run.Output.ResultApplied += (_, _) => observed.Add(("main", run.State.HeadJudged, run.State.TailJudged, run.State.LongNoteStarted));
        run.Output.SyntheticEndpoint += (endpoint, applied) =>
        {
            if (!applied) observed.Add(("synthetic " + endpoint.Kind, run.State.HeadJudged, run.State.TailJudged, run.State.LongNoteStarted));
        };

        run.Passive(1600);

        Assert.That(observed, Is.EqualTo(new[] { ("main", true, true, true), ("synthetic Tail", true, true, true) }));
        Assert.That(run.Engine.GetNote(run.Note).Parts[1].Resolved, Is.False);
        Assert.That(run.MainEndpoints.Single().result, Is.EqualTo(HitResult.Meh));
        Assert.That(run.SyntheticEndpoints.Single().result, Is.EqualTo(HitResult.Meh));
        run.Frame(2000, 400, false);
        Assert.That(run.Engine.GetNote(run.Note).Parts[1].Resolved, Is.True);
    }

    [TestCase(BmsLongNoteMode.LongNote, false)]
    [TestCase(BmsLongNoteMode.ChargeNote, false)]
    [TestCase(BmsLongNoteMode.HellChargeNote, true)]
    public void TestFailedTailHeldVisualDependsOnMode(BmsLongNoteMode mode, bool expected)
    {
        var run = new BmsLongNoteTestContext(mode);
        run.Press(1000);

        run.Release(1100);

        Assert.That(run.State.TailJudged, Is.True);
        Assert.That(run.Presentation(true).PinHead, Is.EqualTo(expected));
    }

    [Test]
    public void TestAutomaticNormalTailDoesNotBecomePoorAfterEndTime()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.LongNote);
        run.Press(1000);

        // A delayed update must preserve beatoraja's stored head judgement instead of using
        // the elapsed time past the tail as a release offset.
        run.Passive(1500 + 600);

        Assert.That(run.Results, Is.EqualTo([HitResult.Perfect]));
        Assert.That(run.State.TailJudged, Is.True);
    }

    [Test]
    public void TestAutomaticNormalTailUsesHeadJudgementOffsetAndWindow()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.LongNote);
        run.Press(1080);

        run.Passive(2000);

        Assert.Multiple(() =>
        {
            Assert.That(run.Results, Is.EqualTo([HitResult.Good]));
            Assert.That(run.MainEndpoints.Last().endpointTime, Is.EqualTo(1500));
            Assert.That(run.MainEndpoints.Last().eventTime, Is.EqualTo(1580));
            Assert.That(run.MainEndpoints.Last().eventTime - run.MainEndpoints.Last().endpointTime, Is.EqualTo(80));
        });
    }

    [Test]
    public void TestChargeHeadAppliesHeadEndpoint()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.ChargeNote);

        run.Press(970);

        Assert.That(run.MainEndpoints, Is.EqualTo([(1000d, 970d, HitResult.Great)]));
    }

    [Test]
    public void TestChargeLifetimeEndUsesHeadBadWindow()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.ChargeNote, layout: BmsLayoutVariant.Popn9K);

        // PMS head BAD ends at 183ms, unlike the 283ms tail BAD window.
        Assert.That(run.Presentation().LifetimeEnd, Is.EqualTo(1783));
    }

    [Test]
    public void TestEndpointCapturesGameplayRateWhenJudged()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.ChargeNote);

        run.Press(987, 1.5);

        Assert.That(run.MainResults.Single().Endpoints.Single().GameplayRate, Is.EqualTo(1.5));
    }

    [Test]
    public void AggregateHoldKeepsTheHeadClockAcrossRebuild()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.LongNote);
        run.Press(987.00075, 1.5);
        run.Release(1490);
        var original = run.MainResults.Single().Endpoints;
        run.Rewind(1200);
        run.Release(1490);
        var rebuilt = run.MainResults.Single().Endpoints;
        Assert.That(rebuilt, Is.EqualTo(original));
        Assert.That(rebuilt[0].ApplicationTime, Is.EqualTo(987.00075));
        Assert.That(rebuilt[0].GameplayRate, Is.EqualTo(1.5));
        Assert.That(rebuilt[1].GameplayRate, Is.EqualTo(1));
    }

    [Test]
    public void DeferredPmsReleaseKeepsExactOffsetAndSeparateApplicationClock()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.ChargeNote, start: 1000.0004, layout: BmsLayoutVariant.Popn9K);
        run.Press(1000);
        run.Release(1250.1236);
        run.Passive(1470);
        var tail = run.Output.SyntheticEndpoints.Single();
        Assert.That(tail.TimeOffset, Is.EqualTo(-249.876));
        Assert.That(tail.ApplicationTime, Is.EqualTo(1450.124));
    }

    [Test]
    public void TestFastHeadBeforeStartIsNotTreatedAsRewind()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.LongNote);
        run.Press(987);

        run.Frame(990, 1, true);

        Assert.That(run.MainResults, Is.Empty);
        Assert.That(run.State.LongNoteStarted, Is.True);
    }

    [Test]
    public void TestFastReleaseBeforeTailWindowRecordsFastBadOffset()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.LongNote);
        run.Press(1000);

        run.Release(1200);

        var tailEndpoint = run.MainResults.Single().Endpoints.Last();

        Assert.Multiple(() =>
        {
            Assert.That(run.MainResults.Single().Result, Is.EqualTo(HitResult.Ok));
            Assert.That(tailEndpoint.Kind, Is.EqualTo(BmsLongNoteEndpointKind.Tail));
            Assert.That(tailEndpoint.TimeOffset, Is.EqualTo(-300));
        });
    }

    [Test]
    public void TestHcnHeadStartsBodyAndRegistersHeadScoringEvent()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.HellChargeNote);

        // The body remains alive after the independently scored head.
        var ok = run.Press(1000);

        Assert.That(ok, Is.True);
        Assert.That(run.State.LongNoteStarted, Is.True);
        Assert.That(run.Publications.Count(p => p.State.HeadJudged && !p.State.TailJudged), Is.EqualTo(1));
        Assert.That(run.Engine.GetNote(run.Note).Parts[0].Time / 1000.0, Is.EqualTo(1000));
        // lifetimeEnd extends past EndTime by the tail Ok slow window + margin.
        Assert.That(run.Presentation().LifetimeEnd, Is.GreaterThan(1500));
    }

    [Test]
    public void TestHellChargeTicksUseCurrentOutputObserver()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.HellChargeNote, 1000, 1000);
        var originalTicks = new List<ResultId>();
        var replacementTicks = new List<ResultId>();
        run.Output.BodyTick = frame => originalTicks.Add(frame.EngineResult!.Event.Result);
        run.Press(1000);
        run.Frame(1250, 250, true);
        run.Output.BodyTick = frame => replacementTicks.Add(frame.EngineResult!.Event.Result);

        run.Frame(1500, 250, true);

        Assert.That(originalTicks, Has.Count.EqualTo(1));
        Assert.That(replacementTicks.Single(), Is.EqualTo(BmsResults.SUSTAIN_GAIN));
    }

    [TestCase(BmsLongNoteMode.LongNote)]
    [TestCase(BmsLongNoteMode.ChargeNote)]
    [TestCase(BmsLongNoteMode.HellChargeNote)]
    public void TestRewindIntoBodyRetainsHeadAndReplaysTail(BmsLongNoteMode mode)
    {
        var run = new BmsLongNoteTestContext(mode, 1000, 1000);
        run.Press(987);
        run.Release(2000);
        run.Rewind(1500);

        Assert.That(run.State.LongNoteStarted, Is.True);
        Assert.That(run.State.TailJudged, Is.False);
        Assert.That(run.Press(1500), Is.False);
        Assert.That(run.Release(2000), Is.True);
        Assert.That(run.HeadPublications, Is.EqualTo(1));

        run.Rewind(980);
        Assert.That(run.State.LongNoteStarted, Is.False);
        Assert.That(run.Press(1000), Is.True);
    }

    [TestCase(BmsLongNoteMode.LongNote)]
    [TestCase(BmsLongNoteMode.ChargeNote)]
    [TestCase(BmsLongNoteMode.HellChargeNote)]
    public void TestEndSettlesActiveLongNote(BmsLongNoteMode mode)
    {
        var run = new BmsLongNoteTestContext(mode, 1000, 1000);
        run.Press(1000);

        run.End(1200);
        Assert.Multiple(() =>
        {
            Assert.That(run.State.TailJudged, Is.True);
            Assert.That(run.State.LongNoteStarted, Is.False);
            Assert.That(run.Release(2000), Is.False);
            Assert.That(mode == BmsLongNoteMode.LongNote ? run.MainResults.Count : run.Output.SyntheticEndpoints.Count,
                Is.EqualTo(1));

            if (mode == BmsLongNoteMode.HellChargeNote)
            {
                run.Output.BodyTicks.Clear();
                run.Frame(1400, 200, true);
                Assert.That(run.Output.BodyTicks, Is.Empty);
            }
        });
    }

    [Test]
    public void TestHcnTickAccruesWhileHoldingWithinBody()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.HellChargeNote);
        run.Press(1000); // start body

        // 250ms of holding inside [1000,1500]: tracker tick interval is 200ms -> one tick of scale 0.5.
        run.Frame(1250, 250, true);

        Assert.That(run.Output.BodyTicks, Has.Count.EqualTo(1));
        Assert.That(run.Output.BodyTicks[0].Holding, Is.True);
    }

    [Test]
    public void TestLongChargeHeadMissImmediatelyJudgesBothEndpoints()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.ChargeNote, 1000, 10_000);

        run.Passive(1281);

        Assert.That(run.MainEndpoints, Is.EqualTo([(1000d, 1210.001d, HitResult.Meh)]));
        Assert.That(run.SyntheticEndpoints.ToArray(), Is.EqualTo([(11_000d, 1210.001d, HitResult.Meh)]));

        run.Frame(11_281, 16, false);

        Assert.That(run.SyntheticEndpoints.ToArray(), Is.EqualTo([(11_000d, 1210.001d, HitResult.Meh)]));
    }

    [Test]
    public void TestNonPoorTailDoesNotPublishCompletionTwice()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.LongNote);
        run.Press(1000);
        run.Release(1500);

        var publications = run.Publications.Count;
        run.Frame(1601, 16, false);

        Assert.That(run.Publications, Has.Count.EqualTo(publications));
        Assert.That(run.Presentation(time: 1601).Retired, Is.True);
    }

    [Test]
    public void TestNonPoorTailReleaseStopsHoldImmediately()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.LongNote);
        run.Press(1000);

        run.Release(1500); // PERFECT tail

        Assert.That(run.State.LongNoteStarted, Is.False); // non-POOR tail stops the hold immediately
    }

    [Test]
    public void TestNormalHeadDefersEndpointUntilCompletion()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.LongNote);

        run.Press(1013);

        Assert.That(run.MainResults, Is.Empty);
    }

    [Test]
    public void TestNormalTailAppliesTailEndpoint()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.LongNote);
        run.Press(1004);

        run.Release(1518);

        Assert.Multiple(() =>
        {
            Assert.That(run.MainResults.Single().Endpoints.Select(e => e.Kind),
                Is.EqualTo([BmsLongNoteEndpointKind.Head, BmsLongNoteEndpointKind.Tail]));
            Assert.That(run.MainEndpoints.Last().endpointTime, Is.EqualTo(1500));
            Assert.That(run.MainEndpoints.Last().eventTime, Is.EqualTo(1504));
        });
    }

    [Test]
    public void TestPassiveChargeTailMissFiresSyntheticMeh()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.ChargeNote);
        run.Press(1000);

        run.Passive(1500 + 600);

        Assert.That(run.SyntheticEndpoints.ToArray(), Has.Length.EqualTo(1));
        Assert.That(run.SyntheticEndpoints.ToArray()[0].result, Is.EqualTo(HitResult.Meh));
        Assert.That(run.State.TailJudged, Is.True);
    }

    [Test]
    public void TestPassiveHeadMissAppliesMehAndMarksTailJudgedNormal()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.LongNote);

        // Past the head passive-poor offset (Bme7K rank-2 head Ok slow edge is +280ms).
        run.Passive(1000 + 600);

        Assert.That(run.Results, Is.EqualTo([HitResult.Meh]));
        Assert.That(run.State.TailJudged, Is.True);
        Assert.That(run.State.LongNoteStarted, Is.False);
    }

    [Test]
    public void TestPassiveHeadMissChargeJudgesTailImmediately()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.ChargeNote);

        run.Passive(1000 + 600);

        Assert.That(run.Results, Is.EqualTo([HitResult.Meh]));
        Assert.That(run.SyntheticEndpoints.ToArray(), Is.EqualTo([(1500d, 1210.001d, HitResult.Meh)]));
        Assert.That(run.State.TailJudged, Is.True);

        run.Frame(1500 + 600, 16, false);

        Assert.That(run.SyntheticEndpoints.ToArray(), Is.EqualTo([(1500d, 1210.001d, HitResult.Meh)]));
        Assert.That(run.State.TailJudged, Is.True);
    }

    [Test]
    public void TestPassiveHeadMissDoesNotFireBeforePoorWindow()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.LongNote);

        run.Passive(1000);

        Assert.That(run.Results, Is.Empty);
        Assert.That(run.State.TailJudged, Is.False);
    }

    [Test]
    public void TestPassiveNormalHeadPoorDoesNotInventTailEvent()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.LongNote);

        run.Passive(1600);

        Assert.That(run.MainEndpoints, Is.EqualTo([(1000d, 1210.001d, HitResult.Meh)]));
        Assert.That(run.SyntheticEndpoints.ToArray(), Is.Empty);
    }

    [Test]
    public void TestPoorTailReleaseKeepsHoldUntilRetire()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.ChargeNote);
        run.Press(1000);

        run.Release(1100); // POOR tail

        Assert.That(run.State.LongNoteStarted, Is.True); // body stays visible until retire
    }

    [Test]
    public void TestReplayAfterRewindCommitsOnlyReplayedHeadEndpoint()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.LongNote);
        run.Press(1013);
        run.Frame(1005, 1, false);

        run.Press(1017);
        run.Release(1510);

        Assert.That(run.MainResults.Single().Endpoints.Select(e => e.TimeOffset),
            Is.EqualTo([17, 17]));
    }

    [Test]
    public void TestInitialLongNoteStateHasUnjudgedEndpoints()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.LongNote);

        Assert.That(run.State.LongNoteStarted, Is.False);
        Assert.That(run.State.TailJudged, Is.False);
        Assert.That(run.State.HeadJudged, Is.False);
    }

    [Test]
    public void TestRetireFiresAfterTailGraceForPoorTail()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.ChargeNote);
        run.Press(1000);
        run.Release(1100);

        // EndTime=1500; grace=50; retire once past 1550 and tail judged.
        run.Frame(1601, 16, false);

        Assert.That(run.Presentation(time: 1601).Retired, Is.True);
        Assert.That(run.State.LongNoteStarted, Is.False);
    }

    [Test]
    public void TestRewindBeforeFastHeadDiscardsPendingEndpoint()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.LongNote);
        run.Press(987);

        run.Frame(986, 1, false);

        Assert.That(run.MainResults, Is.Empty);
        Assert.That(run.State.LongNoteStarted, Is.False);
    }

    [Test]
    public void TestRewindBeforeHeadDiscardsPendingEndpoint()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.LongNote);
        run.Press(1013);

        run.Frame(1005, 1, false);

        Assert.That(run.MainResults, Is.Empty);
        Assert.That(run.State.LongNoteStarted, Is.False);
    }

    [Test]
    public void TestTryHitChargeAppliesHeadResultImmediately()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.ChargeNote);

        var ok = run.Press(1000);

        Assert.That(ok, Is.True);
        Assert.That(run.Results, Is.EqualTo([HitResult.Perfect]));
        Assert.That(run.HeadPublications, Is.EqualTo(1));
    }

    [Test]
    public void TestTryHitNormalStartsHoldWithoutApplyingHeadResult()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.LongNote);

        var ok = run.Press(1000);

        Assert.That(ok, Is.True);
        Assert.That(run.State.LongNoteStarted, Is.True);
        Assert.That(run.State.TailJudged, Is.False);
        // Normal LN defers the head result to tail release; only pin+seed happened.
        Assert.That(run.Results, Is.Empty);
        Assert.That(run.HeadPublications, Is.EqualTo(1));
    }

    [Test]
    public void TestTryHitRejectsAfterHeadAlreadyJudged()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.LongNote);
        run.Press(1000);

        var ok = run.Press(1010);

        Assert.That(ok, Is.False);
        Assert.That(run.HeadPublications, Is.EqualTo(1));
    }

    [Test]
    public void TestTryReleaseChargeAppliesSyntheticTailEndpoint()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.ChargeNote);
        run.Press(1000);

        var ok = run.Release(1500);

        Assert.That(ok, Is.True);
        // CN tail is a synthetic scoring event, NOT a second ApplyResult on the drawable.
        Assert.That(run.Results, Is.EqualTo([HitResult.Perfect])); // head only
        Assert.That(run.SyntheticEndpoints.ToArray(), Has.Length.EqualTo(1));
        Assert.That(run.SyntheticEndpoints.ToArray()[0].endpointTime, Is.EqualTo(1500)); // ln.EndTime
        Assert.That(run.State.TailJudged, Is.True);
    }

    [Test]
    public void TestTryReleaseNormalAppliesTailResultAndClearsOnNonPoor()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.LongNote);
        run.Press(1000);

        var ok = run.Release(1500);

        Assert.That(ok, Is.True);
        Assert.That(run.Results, Is.EqualTo([HitResult.Perfect]));
        Assert.That(run.State.TailJudged, Is.True);
        // Non-POOR tail -> visuals cleared.
        Assert.That(run.Presentation(time: 1500).Retired, Is.True);
    }

    [Test]
    public void TestTryReleaseNormalPoorTailDoesNotClearVisuals()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.ChargeNote);
        run.Press(1000);

        run.Release(1100);

        // POOR tail -> visuals kept (the body stays for the miss animation).
        Assert.That(run.Presentation().Retired, Is.False);
        Assert.That(run.SyntheticEndpoints.Single().result, Is.EqualTo(HitResult.Meh));
    }

    [Test]
    public void TestTryReleaseRejectsBeforeHoldStarted()
    {
        var run = new BmsLongNoteTestContext(BmsLongNoteMode.LongNote);

        var ok = run.Release(1500);

        Assert.That(ok, Is.False);
    }
}
