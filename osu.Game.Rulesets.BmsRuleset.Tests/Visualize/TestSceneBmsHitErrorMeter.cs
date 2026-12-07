using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Testing;
using osu.Framework.Timing;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.IO.Input;
using osu.Game.Rulesets.BmsRuleset.UI.HudComponents;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Tests.Visual;
using RhythmEngine.Profiles.Common;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Visualize;

[HeadlessTest]
public partial class TestSceneBmsHitErrorMeter : BmsPlayerTestScene
{
    private BmsHitErrorMeter meter => Player.HUDOverlay.ChildrenOfType<BmsHitErrorMeter>().Single();
    private BmsScoreProcessor score => (BmsScoreProcessor)Player.ScoreProcessor;
    private Container colourBar => meter.ChildrenOfType<Container>().Single(child => child.Name == "judgement windows");

    /// <summary>Whether the replay presses a hold head. Null selects a tap-only chart. False adds a later hold.</summary>
    private bool? pressHoldHead;

    /// <summary>Song time in milliseconds when the replay releases the later hold.</summary>
    private double releaseTime;

    protected override TestPlayer CreatePlayer(Ruleset ruleset)
        => CreateBmsPlayer(_ =>
        [
            new BmsReplayFrame(0), new BmsReplayFrame(850, BmsAction.Key1), new BmsReplayFrame(860),
            new BmsReplayFrame(3000, BmsAction.Key1), new BmsReplayFrame(releaseTime),
        ]);

    protected override IBeatmap CreateBeatmap(RulesetInfo ruleset)
    {
        var beatmap = new BmsBeatmap
        {
            LayoutVariant = BmsLayoutVariant.Bme7K,
            TotalColumns = 8,
            HitObjects =
            [
                pressHoldHead == true
                    ? new BmsLongNote { StartTime = 1000, Duration = 500, Column = 1, Kind = KeyNoteKind.Hold }
                    : new BmsNote { StartTime = 1000, Column = 1 },
                new BmsNote { StartTime = 2000, Column = 1 },
                new BmsNote { StartTime = 10000, Column = 1 },
            ],
        };
        if (pressHoldHead == false)
            beatmap.HitObjects.Add(new BmsLongNote { StartTime = 3000, Duration = 500, Column = 1, Kind = KeyNoteKind.Hold });

        BmsTestBeatmaps.SetupBeatmapInfo(beatmap, ruleset, endPadding: 3000);
        return beatmap;
    }

    [TestCase(true)]
    [TestCase(false)]
    public void EarlyMissKeepsItsTimingOffset(bool lazer)
    {
        load(lazer);
        AddStep("play early miss", () => SeekReplayInFrames(850));
        AddUntilStep("early miss reaches meter", () => meter.Judgements.Lines.Count > 0);
        AddAssert("miss stays at the press offset", () =>
        {
            var line = meter.Judgements.Lines.Single();
            var domain = BmsHitErrorMeter.CreateDomain(BmsHitErrorMeter.CreateWindows(score.EngineChart));
            Assert.That(score.JudgementEvents.Single().Result, Is.EqualTo(HitResult.Miss));
            Assert.That(line.X, Is.EqualTo(domain.RelativePosition(-150)).Within(0.00001));
            Assert.That(line.BoundaryIsFast, Is.Null);
            Assert.That(meter.ChildrenOfType<Triangle>().Single().X, Is.EqualTo(0.5f));
            return true;
        });
        AddStep("hide empty inputs", () => meter.ShowEmptyPoor.Value = false);
        AddAssert("fast miss keeps its position after boundary update", () =>
            meter.Judgements.Lines.Single().X == BmsHitErrorMeter.CreateDomain(BmsHitErrorMeter.CreateWindows(score.EngineChart)).RelativePosition(-150));
        AddStep("clear and play passive miss", () =>
        {
            meter.Clear();
            SeekReplayInFrames(2200);
        });
        AddUntilStep("passive miss reaches meter", () => meter.Judgements.Lines.Count == 1);
        AddAssert("passive miss stays on the late boundary", () =>
        {
            var windows = BmsHitErrorMeter.CreateWindows(score.EngineChart);
            var domain = BmsHitErrorMeter.CreateDomain(windows);
            var (_, slow) = BmsHitErrorMeter.GetUntimedDisplayOffsets(windows, false);
            Assert.That(meter.Judgements.Lines.Single().X, Is.EqualTo(domain.RelativePosition(slow)));
            Assert.That(meter.Judgements.Lines.Single().BoundaryIsFast, Is.False);
            return true;
        });
        AddStep("rewind and hide misses", () =>
        {
            Player.GameplayClockContainer.Seek(700);
            meter.ShowPoor.Value = false;
        });
        AddUntilStep("rewind clears timing lines", () => meter.Judgements.Lines.Count == 0 && score.JudgementEvents.Count == 0);
        AddStep("replay hidden fast miss", () => SeekReplayInFrames(850));
        AddUntilStep("fast miss judged again", () => score.JudgementEvents.Count == 1);
        AddAssert("miss visibility setting is respected", () => meter.Judgements.Lines.Count == 0);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void EarlyPressMissMatchesTheVisibleMissRegionOnAChartWithHolds(bool holdHead)
    {
        load(lazer: true, holdHead: holdHead);
        AddStep("play early miss", () => SeekReplayInFrames(850));
        AddUntilStep("early miss reaches meter", () => meter.Judgements.Lines.Count == 1);
        AddAssert("the default single row fills the axis and keeps the press offset", () =>
        {
            var line = meter.Judgements.Lines.Single();
            var domain = BmsHitErrorMeter.CreateDomain(BmsHitErrorMeter.CreateWindows(score.EngineChart));
            Assert.That(meter.SplitPressRelease.Value, Is.False);
            Assert.That(colourBar.Children.OfType<Container>(), Is.Empty);
            Assert.That(line.X, Is.EqualTo(domain.RelativePosition(-150)));
            var mergedWindows = BmsHitErrorMeter.CreateWindows(score.EngineChart);
            var windows = colourBar.Children.OfType<Box>().ToArray();
            Assert.That(windows.Min(box => box.X), Is.EqualTo(domain.RelativePosition(mergedWindows.Min(window => window.FastOffset))).Within(0.00001));
            Assert.That(windows.Max(box => box.X + box.Width), Is.EqualTo(domain.RelativePosition(mergedWindows.Max(window => window.SlowOffset))).Within(0.00001));
            return true;
        });
        AddStep("enable separate press and release rows", () => meter.SplitPressRelease.Value = true);
        AddAssert("the judgement line crosses the displayed press MISS region at its actual offset", () =>
        {
            var line = meter.Judgements.Lines.Single();
            var domain = BmsHitErrorMeter.CreateDomain(BmsHitErrorMeter.CreateWindows(score.EngineChart));
            var visibleWindow = windowAt(row("press windows"), line.X);
            Assert.That(line.IsRelease, Is.False);
            Assert.That(line.X, Is.EqualTo(domain.RelativePosition(-150)));
            Assert.That(visibleWindow.Name, Is.EqualTo($"{HitResult.Miss} window"));
            Assert.That(line.Colour, Is.EqualTo(visibleWindow.Colour));
            Assert.That(score.JudgementEvents.Single().TimingObservations.Single().TimeOffset, Is.EqualTo(-150));
            return true;
        });

        if (!holdHead)
        {
            AddStep("release the later hold 150 ms early", () => SeekReplayInFrames(3350));
            AddUntilStep("hold release reaches its own row", () => meter.Judgements.Lines.Any(line => line.IsRelease));
            AddAssert("the release at the same offset crosses its own judgement window", () =>
            {
                var line = meter.Judgements.Lines.Single(marker => marker.IsRelease);
                var domain = BmsHitErrorMeter.CreateDomain(BmsHitErrorMeter.CreateWindows(score.EngineChart));
                var visibleWindow = windowAt(row("release windows"), line.X);
                Assert.That(line.X, Is.EqualTo(domain.RelativePosition(-150)));
                Assert.That(visibleWindow.Name, Is.EqualTo($"{HitResult.Ok} window"));
                Assert.That(line.Colour, Is.EqualTo(visibleWindow.Colour));
                return true;
            });
        }

        AddStep("disable separate rows", () => meter.SplitPressRelease.Value = false);
        AddAssert("the single row fills the axis after disabling separate rows", () =>
        {
            var domain = BmsHitErrorMeter.CreateDomain(BmsHitErrorMeter.CreateWindows(score.EngineChart));
            var mergedWindows = BmsHitErrorMeter.CreateWindows(score.EngineChart);
            Assert.That(colourBar.Children.OfType<Container>(), Is.Empty);
            var windows = colourBar.Children.OfType<Box>().ToArray();
            Assert.That(windows.Min(box => box.X), Is.EqualTo(domain.RelativePosition(mergedWindows.Min(window => window.FastOffset))).Within(0.00001));
            Assert.That(windows.Max(box => box.X + box.Width), Is.EqualTo(domain.RelativePosition(mergedWindows.Max(window => window.SlowOffset))).Within(0.00001));
            Assert.That(meter.Judgements.Lines.Any(line => !line.IsRelease && line.X == domain.RelativePosition(-150)), Is.True);
            return true;
        });

        Container row(string name) => colourBar.Children.OfType<Container>().Single(child => child.Name == name);
        Box windowAt(Container bar, float x) => bar.Children.OfType<Box>().Last(box => box.X <= x && box.X + box.Width >= x);
    }

    [TestCase("BMS", true)]
    [TestCase("LR2", true)]
    [TestCase("LR2 beta 3", true)]
    [TestCase("OM Stable", true)]
    [TestCase("Malody", false)]
    public void SeparateRowsUseTheActiveProfilesReleaseWindows(string profile, bool hasReleaseJudgement)
    {
        AddStep($"load {profile} hold replay", () =>
        {
            pressHoldHead = false;
            releaseTime = 3490;
            Mod[] mods = profile switch
            {
                "LR2" => [new BmsModLr2()],
                "LR2 beta 3" => [new BmsModLr2 { UseOriginal = { Value = true } }],
                "OM Stable" => [new BmsModManiaProfile { UseLazer = { Value = false } }],
                "Malody" => [new BmsModMalodyProfile()],
                _ => [],
            };
            LoadPlayer(mods);
        });
        freezeBeforeInput();
        AddStep("enable separate press and release rows", () => meter.SplitPressRelease.Value = true);
        AddAssert("release row reflects the available release windows", () =>
        {
            var row = colourBar.Children.OfType<Container>().SingleOrDefault(child => child.Name == "release windows");
            if (hasReleaseJudgement)
                Assert.That(row?.Children, Is.Not.Empty);
            else
                Assert.That(row, Is.Null);
            return true;
        });

        if (hasReleaseJudgement)
        {
            AddStep("play the hold and release it 10 ms early", () => SeekReplayInFrames(3500));
            AddUntilStep("release marker keeps its actual offset", () =>
            {
                var domain = BmsHitErrorMeter.CreateDomain(BmsHitErrorMeter.CreateWindows(score.EngineChart));
                return meter.Judgements.Lines.Any(line => line.IsRelease && line.X == domain.RelativePosition(-10));
            });
        }
    }

    [Test]
    public void SeparateRowsStaySingleWhenChartHasNoLongNotes()
    {
        AddStep("load tap-only BMS chart", () =>
        {
            pressHoldHead = null;
            LoadPlayer([]);
        });
        freezeBeforeInput();
        AddStep("enable separate press and release rows", () => meter.SplitPressRelease.Value = true);
        AddAssert("no release row is created without long notes", () =>
        {
            Assert.That(Playfield.Beatmap.HitObjects.OfType<BmsLongNote>(), Is.Empty);
            Assert.That(colourBar.Children.OfType<Container>(), Is.Empty);
            return true;
        });
    }

    private void load(bool lazer, bool? holdHead = null)
    {
        AddStep("load Mania replay", () =>
        {
            pressHoldHead = holdHead;
            releaseTime = 3350;
            LoadPlayer([new BmsModManiaProfile { OverallDifficulty = { Value = 8 }, UseLazer = { Value = lazer } }]);
        });
        freezeBeforeInput();
    }

    private void freezeBeforeInput()
    {
        AddUntilStep("player loaded", () => Player.IsLoaded && Player.Alpha == 1 && meter.IsLoaded);
        AddStep("stop before first input", () => Player.GameplayClockContainer.Seek(700));
        AddStep("freeze playback", () => Player.GameplayClockContainer.Stop());
    }
}
