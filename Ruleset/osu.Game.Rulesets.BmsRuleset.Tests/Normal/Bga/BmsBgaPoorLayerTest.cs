using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using RhythmEngine.Profiles.Common;
using osu.Framework.Graphics.Containers;
using osu.Framework.Timing;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Framework;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.Tests.Normal.BeatmapTest.Decoding;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay;
using osu.Game.Rulesets.BmsRuleset.UI.HudComponents;
using osu.Game.Rulesets.Scoring;
using osu.Game.Rulesets.UI;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Bga;

[TestFixture]
public partial class BmsBgaPoorLayerTest
{
    private BmsBeatmap beatmap;
    private TestDrawableRuleset ruleset;
    private BmsScoreProcessor scoreProcessor;
    private BmsBgaDisplay display;

    [SetUp]
    public void SetUp()
    {
        beatmap = new BmsBeatmap
        {
            LayoutVariant = BmsLayoutVariant.Bme7K,
            HitObjects =
            {
                new BmsNote { StartTime = 1000, Column = 1 },
                new BmsNote { StartTime = 2000, Column = 1 },
            },
            Bga = new BmsBgaTimeline(new Dictionary<int, string> { [0] = "poor.png" },
                new Dictionary<int, BmsBgaDefinition>(), [], [], BmsPoorBgaMode.Replace),
        };
        foreach (var note in beatmap.HitObjects)
            note.Beatmap = beatmap;

        ruleset = new TestDrawableRuleset(beatmap);
        scoreProcessor = new BmsScoreProcessor { Clock = ruleset.FrameStableClock };
        scoreProcessor.ApplyBeatmap(beatmap);
        display = new BmsBgaDisplay
        {
            Clock = ruleset.FrameStableClock,
            RenderOutsideHudVisibility = false,
        };
        setDisplayProperty("drawableRuleset", ruleset);
        setDisplayProperty("resolvedScoreProcessor", scoreProcessor);
        setTimeline(beatmap.Bga);
        invokeDisplay("LoadComplete");
        invokeDisplay("applyLayerVisibility");
        advanceTo(1000);
    }

    [TearDown]
    public void TearDown()
    {
        display.Dispose();
        scoreProcessor.Dispose();
        ruleset.TestClock.Dispose();
        ruleset.Dispose();
    }

    [Test]
    public void TestBmsonStaticEventReplacesTriggeredAnimation()
    {
        var bytes = BmsonParserTest.Chart(events: """
                                                  ,"bga":{"bga_header":[{"id":1,"name":"layer.png"}],
                                                  "layer_events":[{"y":0,"id":1,"condition":"play"},{"y":720,"id":1}]}
                                                  """);
        setTimeline(BmsonParser.Parse(bytes).Bga);
        advanceTo(0);
        advanceTo(1000);
        applyResult(0, HitResult.Perfect);
        Assert.That(getDisplayField<Dictionary<BmsBgaLayer, BmsBgaAnimationPlayback>>("animations"), Has.Count.EqualTo(1));
        advanceTo(1500);
        Assert.That(getDisplayField<Dictionary<BmsBgaLayer, BmsBgaAnimationPlayback>>("animations"), Is.Empty);
        advanceTo(1000);
        Assert.That(getDisplayField<Dictionary<BmsBgaLayer, BmsBgaAnimationPlayback>>("animations"), Has.Count.EqualTo(1));
        Assert.That(layer(BmsBgaLayer.Poor).Alpha, Is.Zero);
    }

    [Test]
    public void TestBmsonPoorSequenceKeepsItsDurationAndClearsOnSeek()
    {
        var bytes = BmsonParserTest.Chart(events: """
                                                  ,"bga":{"bga_header":[{"id":1,"name":"poor.png"}],
                                                  "bga_sequence":[{"id":2,"sequence":[{"time":0,"id":1},{"time":900}]}],
                                                  "poor_events":[{"y":0,"id":2}]}
                                                  """);
        setTimeline(BmsonParser.Parse(bytes).Bga);
        advanceTo(0);
        advanceTo(1000);
        applyResult(0, HitResult.Meh);
        advanceTo(1501);
        Assert.That(layer(BmsBgaLayer.Poor).Alpha, Is.EqualTo(1));
        advanceTo(1901);
        Assert.That(layer(BmsBgaLayer.Poor).Alpha, Is.Zero);
        advanceTo(1200);
        Assert.That(layer(BmsBgaLayer.Poor).Alpha, Is.Zero);
    }

    [TestCase(HitResult.Perfect, false, false)]
    [TestCase(HitResult.Perfect, false, true)]
    [TestCase(HitResult.Great, false, false)]
    [TestCase(HitResult.Great, false, true)]
    [TestCase(HitResult.Good, false, false)]
    [TestCase(HitResult.Good, false, true)]
    [TestCase(HitResult.Ok, true, false)]
    [TestCase(HitResult.Ok, true, true)]
    [TestCase(HitResult.Meh, true, false)]
    [TestCase(HitResult.Meh, true, true)]
    public void TestJudgementUsesComboAfterScoring(HitResult result, bool expectedVisible, bool hasCombo)
    {
        if (hasCombo)
            applyResult(0, HitResult.Perfect);

        // Column display events arrive before the host applies the score result.
        ruleset.GameplayEvents.RaiseJudgementDisplayed(new BmsDisplayedJudgement(result, 1, BmsTimingDirection.None));
        Assert.That(layer(BmsBgaLayer.Poor).Alpha, Is.Zero);

        applyResult(1, result);

        Assert.That(layer(BmsBgaLayer.Poor).Alpha, Is.EqualTo(expectedVisible ? 1 : 0));
    }

    [Test]
    public void TestEmptyPoorOnlyTriggersAtZeroCombo([Values] bool hasCombo)
    {
        if (hasCombo)
            applyResult(0, HitResult.Perfect);

        scoreProcessor.ApplyTestEmptyPoor(1000, 2000, 1);

        Assert.That(layer(BmsBgaLayer.Poor).Alpha, Is.EqualTo(hasCombo ? 0 : 1));
    }

    [TestCase(BmsPoorBgaMode.Replace, 1, 0)]
    [TestCase(BmsPoorBgaMode.Add, 1, 1)]
    [TestCase(BmsPoorBgaMode.Off, 0, 1)]
    public void TestPoorBgaMode(BmsPoorBgaMode mode, float poorAlpha, float normalAlpha)
    {
        setTimeline(beatmap.Bga with { PoorMode = mode });
        applyResult(0, HitResult.Ok);

        Assert.Multiple(() =>
        {
            Assert.That(layer(BmsBgaLayer.Poor).Alpha, Is.EqualTo(poorAlpha));
            Assert.That(layer(BmsBgaLayer.Base).Alpha, Is.EqualTo(normalAlpha));
            Assert.That(layer(BmsBgaLayer.Layer1).Alpha, Is.EqualTo(normalAlpha));
            Assert.That(layer(BmsBgaLayer.Layer2).Alpha, Is.EqualTo(normalAlpha));
        });
    }

    [Test]
    public void TestNoPoorResourceKeepsNormalLayersVisible()
    {
        setTimeline(beatmap.Bga with { BitmapDefinitions = new Dictionary<int, string>() });
        applyResult(0, HitResult.Meh);

        Assert.Multiple(() =>
        {
            Assert.That(layer(BmsBgaLayer.Poor).Alpha, Is.Zero);
            Assert.That(layer(BmsBgaLayer.Base).Alpha, Is.EqualTo(1));
        });
    }

    [Test]
    public void TestTimelinePoorEventTakesPrecedenceOverBitmapZero()
    {
        var poorEvent = new BmsBgaEvent(1000, default, 1, BmsBgaLayer.Poor, 1);
        var activeEvents = getDisplayField<Dictionary<BmsBgaLayer, BmsBgaEvent>>("activeEvents");
        activeEvents[BmsBgaLayer.Poor] = poorEvent;

        applyResult(0, HitResult.Meh);

        Assert.Multiple(() =>
        {
            Assert.That(layer(BmsBgaLayer.Poor).Alpha, Is.EqualTo(1));
            Assert.That(activeEvents[BmsBgaLayer.Poor], Is.SameAs(poorEvent));
        });
    }

    [Test]
    public void TestRepeatedEmptyPoorRefreshesDuration()
    {
        applyResult(0, HitResult.Ok);
        advanceTo(1400);
        scoreProcessor.ApplyTestEmptyPoor(1400, 2000, 1);
        advanceTo(1501);
        Assert.That(layer(BmsBgaLayer.Poor).Alpha, Is.EqualTo(1));

        advanceTo(1901);
        Assert.Multiple(() =>
        {
            Assert.That(layer(BmsBgaLayer.Poor).Alpha, Is.Zero);
            Assert.That(layer(BmsBgaLayer.Base).Alpha, Is.EqualTo(1));
        });
    }

    [Test]
    public void TestEmptyPoorWithComboDoesNotExtendVisiblePoorLayer()
    {
        applyResult(0, HitResult.Meh);
        advanceTo(1200);
        applyResult(1, HitResult.Perfect);
        advanceTo(1400);
        scoreProcessor.ApplyTestEmptyPoor(1400, 2000, 1);
        advanceTo(1501);

        Assert.That(layer(BmsBgaLayer.Poor).Alpha, Is.Zero);
    }

    [Test]
    public void TestSyntheticLongNotePoorTriggersLayer([Values] BmsLongNoteEndpointKind kind)
    {
        var longNote = new BmsLongNote { StartTime = 2000, Duration = 500, Column = 1, Beatmap = beatmap, Kind = KeyNoteKind.ReleaseHold };
        beatmap.HitObjects[1] = longNote;
        scoreProcessor.ApplyBeatmap(beatmap);
        applyResult(0, HitResult.Perfect);

        scoreProcessor.ApplyTestSyntheticEndpoint(new BmsLongNoteEndpointResult(longNote, kind, 2000, 1, HitResult.Meh));

        Assert.That(layer(BmsBgaLayer.Poor).Alpha, Is.EqualTo(1));
    }

    [Test]
    public void TestPmsNonConsumingBadAndSuppressedPoorDoNotExtendLayer()
    {
        beatmap.LayoutVariant = BmsLayoutVariant.Popn9K;
        scoreProcessor.ApplyBeatmap(beatmap);
        advanceTo(850);
        scoreProcessor.ApplyTestNonConsumingJudgement(HitResult.Ok, 850, 1000, 1);
        Assert.That(scoreProcessor.ScoringJudgementEventCount, Is.Zero);
        Assert.That(layer(BmsBgaLayer.Poor).Alpha, Is.EqualTo(1));
        advanceTo(1200);
        var note = beatmap.HitObjects[0];
        var suppressed = new BmsJudgementResult(note, note.CreateJudgement()) { Type = HitResult.Meh, SuppressPenalty = true };
        scoreProcessor.ApplyTestResult(suppressed);
        Assert.That(getDisplayField<double>("poorLayerUntil"), Is.EqualTo(1350));
        advanceTo(1350);
        Assert.That(layer(BmsBgaLayer.Poor).Alpha, Is.EqualTo(1));
        advanceTo(1351);
        Assert.That(layer(BmsBgaLayer.Poor).Alpha, Is.Zero);
        scoreProcessor.ResetReplayState();
        scoreProcessor.ApplyTestResult(suppressed);
        Assert.That(layer(BmsBgaLayer.Poor).Alpha, Is.Zero, "suppressed replay must not restart an expired poor layer");
        advanceTo(800);
        scoreProcessor.ResetReplayState();
        Assert.That(layer(BmsBgaLayer.Poor).Alpha, Is.Zero);
        advanceTo(850);
        scoreProcessor.ApplyTestNonConsumingJudgement(HitResult.Ok, 850, 1000, 1);
        Assert.That(layer(BmsBgaLayer.Poor).Alpha, Is.EqualTo(1));
        advanceTo(1000);
        applyResult(0, HitResult.Perfect);
        Assert.That(getDisplayField<double>("poorLayerUntil"), Is.EqualTo(1350), "successful rehit must not extend failure feedback");
        advanceTo(1351);
        Assert.That(layer(BmsBgaLayer.Poor).Alpha, Is.Zero);
    }

    [TestCase(1)]
    [TestCase(64)]
    [TestCase(65)]
    [TestCase(128)]
    public void TestForwardAdvanceRetainsIncrementalBudgetAndRewindState(int pendingCount)
    {
        var events = new BmsBgaEvent[130];
        var opacityEvents = new BmsBgaOpacityEvent[130];

        for (var i = 0; i < events.Length; i++)
        {
            events[i] = new BmsBgaEvent(1001 + i, BmsPosition.FromPulse(i), (ushort)(i + 1), BmsBgaLayer.Base, i);
            opacityEvents[i] = new BmsBgaOpacityEvent(1001 + i, BmsPosition.FromPulse(i), BmsBgaLayer.Base, (i + 1) / 130f, i);
        }

        typeof(BmsBgaDisplay).GetField("events", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(display, events);
        typeof(BmsBgaDisplay).GetField("opacityEvents", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(display, opacityEvents);

        advanceTo(1000 + pendingCount);
        Assert.Multiple(() =>
        {
            Assert.That(getDisplayField<int>("nextEventIndex"), Is.EqualTo(pendingCount));
            Assert.That(getDisplayField<int>("nextOpacityEventIndex"), Is.EqualTo(pendingCount));
            Assert.That(getDisplayField<Dictionary<BmsBgaLayer, BmsBgaEvent>>("activeEvents")[BmsBgaLayer.Base], Is.SameAs(events[pendingCount - 1]));
            Assert.That(layer(BmsBgaLayer.Base).Alpha, Is.EqualTo(opacityEvents[pendingCount - 1].Opacity));
            Assert.That(getDisplayField<Dictionary<BmsBgaLayer, int>>("layerGenerations")[BmsBgaLayer.Base], Is.EqualTo(pendingCount > 64 ? 0 : pendingCount - 1));
        });

        // The cursor is no longer zero: later batches must measure their backlog from the consumed prefix.
        advanceTo(1130);
        Assert.That(getDisplayField<int>("nextEventIndex"), Is.EqualTo(events.Length));
        Assert.That(layer(BmsBgaLayer.Base).Alpha, Is.EqualTo(1));
        advanceTo(1002);
        Assert.That(getDisplayField<Dictionary<BmsBgaLayer, BmsBgaEvent>>("activeEvents")[BmsBgaLayer.Base], Is.SameAs(events[1]));
        Assert.That(layer(BmsBgaLayer.Base).Alpha, Is.EqualTo(opacityEvents[1].Opacity));
        advanceTo(1000);
        Assert.That(getDisplayField<Dictionary<BmsBgaLayer, BmsBgaEvent>>("activeEvents"), Is.Empty);
        Assert.That(layer(BmsBgaLayer.Base).Alpha, Is.EqualTo(1));
    }

    private void applyResult(int index, HitResult type)
    {
        var note = beatmap.HitObjects[index];
        scoreProcessor.ApplyTestResult(new BmsJudgementResult(note, note.CreateJudgement()) { Type = type });
    }

    private Container layer(BmsBgaLayer layer) => getDisplayField<Dictionary<BmsBgaLayer, Container>>("layerHosts")[layer];

    private void setTimeline(BmsBgaTimeline timeline)
    {
        typeof(BmsBgaDisplay).GetField("bga", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(display, timeline);
        typeof(BmsBgaDisplay).GetField("events", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(display, timeline.Events);
        typeof(BmsBgaDisplay).GetField("opacityEvents", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(display, timeline.OpacityEvents);
    }

    private void setDisplayProperty(string name, object value) =>
        typeof(BmsBgaDisplay).GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(display, value);

    private T getDisplayField<T>(string name) =>
        (T)typeof(BmsBgaDisplay).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(display)!;

    private void invokeDisplay(string name) =>
        typeof(BmsBgaDisplay).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(display, []);

    private void advanceTo(double time)
    {
        var clockType = typeof(FrameStabilityContainer);
        var manualClock = (ManualClock)clockType.GetField("manualClock", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(ruleset.TestClock)!;
        var framedClock = (FramedClock)clockType.GetField("framedClock", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(ruleset.TestClock)!;
        manualClock.CurrentTime = time;
        framedClock.ProcessFrame();
        invokeDisplay("Update");
    }

    private sealed partial class TestDrawableRuleset(BmsBeatmap beatmap) : BmsDrawableRuleset(new BmsRuleset(), beatmap)
    {
        public FrameStabilityContainer TestClock { get; } = new();

        public override IFrameStableClock FrameStableClock => TestClock;
    }
}
