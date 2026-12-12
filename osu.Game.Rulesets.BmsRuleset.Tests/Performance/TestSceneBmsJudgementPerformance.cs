using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using RhythmEngine.Profiles.Common;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.Tests.Visualize;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay.Components;
using osu.Game.Screens.Play;
using osu.Game.Tests.Visual;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Performance;

[HeadlessTest, NonParallelizable, Explicit("Opt-in loaded-column measurements; select with a FullyQualifiedName filter."), Category("Performance")]
public partial class TestSceneBmsJudgementPerformance : BmsPlayerTestScene
{
    private int futureNotes;

    protected override TestPlayer CreatePlayer(Ruleset ruleset)
        => CreateBmsPlayer(_ => [new BmsReplayFrame(0), new BmsReplayFrame(11000)]);

    protected override IBeatmap CreateBeatmap(RulesetInfo ruleset)
    {
        var beatmap = new BmsBeatmap
        {
            LayoutVariant = BmsLayoutVariant.Bme7K, Rank = 2,
            LockedLongNoteMode = BmsLongNoteMode.HellChargeNote,
            HitObjects = [new BmsLongNote { Kind = KeyNoteKind.SustainHold, StartTime = 3000, Duration = 1000, Column = 1 },
                new BmsLandmine { StartTime = 3201, Column = 1, LandmineDamagePercent = 10 }],
        };
        for (var i = 0; i < futureNotes; i++)
            beatmap.HitObjects.Add(i % 2 == 0
                ? new BmsLongNote { Kind = KeyNoteKind.SustainHold, StartTime = 5000 + i * .01, Duration = 500, Column = 1 }
                : new BmsNote { StartTime = 5000 + i * .01, Column = 1 });
        beatmap.HitObjects.Add(new BmsNote { StartTime = 10000, Column = 2 });
        BmsTestBeatmaps.SetupBeatmapInfo(beatmap, ruleset);
        return beatmap;
    }

    [TestCase(64)]
    [TestCase(2048)]
    public void LoadedColumnPhases(int count)
    {
        AddStep("load column", () => { futureNotes = count; LoadPlayer(); });
        AddUntilStep("loaded", () => Player.IsLoaded && Player.LoadedBeatmapSuccessfully);
        AddStep("activate future candidates", () =>
        {
            Playfield.ScrollController.SetConfiguredScrollSpeed(1);
            Playfield.RefreshAllLifetimes();
            Player.GameplayClockContainer.Stop();
            Player.GameplayClockContainer.Seek(3000);
        });
        AddUntilStep("reached measurement time", () => Math.Abs(Player.DrawableRuleset.FrameStableClock.CurrentTime - 3000) < .001);
        AddStep("measure empty hold lookup and judgement phases", () =>
        {
            var container = (BmsColumnHitObjectContainer)Playfield.Stage.Columns[1].HitObjectContainer;
            Assert.That(container.AliveEntries.Count, Is.EqualTo(count + 2));
            const int operations = 20000;
            var frame = currentFrame(container);
            var engine = Playfield.Judgements;
            var hold = Playfield.EngineChart.Objects.OfType<BmsLongNote>().First();
            BmsJudgementPerformanceTest.Measure("Press-empty-" + count, operations, () =>
            {
                var found = 0;
                return new BmsJudgementPerformanceTest.Measurement(() =>
                {
                    for (var i = 0; i < operations; i++)
                    {
                        engine.QueueInput(frame.SimulationTime, 2, true, false);
                        engine.QueueInput(frame.SimulationTime, 2, false, false);
                        engine.ProcessFrame(frame, 0);
                        if (engine.GetNote(hold).Parts[0].Resolved)
                            found++;
                    }
                }, () => { Assert.That(found, Is.Zero); return new { Found = found, Alive = container.AliveEntries.Count }; });
            });
            measurePhases(container, count, "idle", operations);
            measureFrame(count, "idle", operations);
            engine.QueueInput(frame.SimulationTime, hold.Column, true, false);
            engine.ProcessFrame(frame, 0);
            Assert.That(engine.GetNote(hold).Parts[0].Resolved, Is.True);
            measurePhases(container, count, "active", operations);
            measureFrame(count, "active", operations);
        });
    }

    [TestCase(64)]
    [TestCase(2048)]
    public void LoadedColumnVisualLayout(int count)
    {
        AddStep("load column visuals", () => { futureNotes = count; LoadPlayer(); });
        AddUntilStep("loaded", () => Player.IsLoaded && Player.LoadedBeatmapSuccessfully);
        AddStep("activate future candidates", () =>
        {
            Playfield.ScrollController.SetConfiguredScrollSpeed(1);
            Playfield.RefreshAllLifetimes();
            Player.GameplayClockContainer.Stop();
            Player.GameplayClockContainer.Seek(3000);
        });
        AddUntilStep("reached measurement time", () => Math.Abs(Player.DrawableRuleset.FrameStableClock.CurrentTime - 3000) < .001);
        AddStep("measure column visual layout", () =>
        {
            var container = (BmsColumnHitObjectContainer)Playfield.Stage.Columns[1].HitObjectContainer;
            Assert.That(container.AliveEntries.Count, Is.EqualTo(count + 2));
            var update = typeof(BmsColumnHitObjectContainer).GetMethod("UpdateAfterChildrenLife", BindingFlags.Instance | BindingFlags.NonPublic)!
                .CreateDelegate<Action>(container);
            const int operations = 2000;
            BmsJudgementPerformanceTest.Measure("VisualLayout-" + count, operations, () =>
            {
                return new BmsJudgementPerformanceTest.Measurement(() =>
                {
                    for (var i = 0; i < operations; i++)
                        update();
                }, () =>
                {
                    Assert.That(container.AliveEntries.Count, Is.EqualTo(count + 2));
                    return new { Alive = container.AliveEntries.Count, Height = container.DrawHeight };
                });
            });
        });
    }

    private void measureFrame(int count, string state, int operations)
    {
        // Resolve the unchanged playfield boundary outside measurement so the same harness
        // compares the old scheduler and the engine without reflection in the timed loop.
        var processFrame = typeof(BmsPlayfield).GetMethod("processJudgementFrame", BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<Action<bool>>(Playfield);
        var score = Player.ScoreProcessor.TotalScore.Value;
        var health = Player.HealthProcessor.Health.Value;
        BmsJudgementPerformanceTest.Measure("Frame-" + state + "-" + count, operations, () =>
            new BmsJudgementPerformanceTest.Measurement(() =>
            {
                for (var i = 0; i < operations; i++)
                    processFrame(false);
            }, () =>
            {
                Assert.That(Player.ScoreProcessor.TotalScore.Value, Is.EqualTo(score));
                Assert.That(Player.HealthProcessor.Health.Value, Is.EqualTo(health));
                return new { Columns = Playfield.TotalColumns, Score = score, Health = health };
            }));
    }

    private void measurePhases(BmsColumnHitObjectContainer container, int count, string state, int operations)
        => BmsJudgementPerformanceTest.Measure("Mine-HCN-" + state + "-" + count, operations, () =>
            new BmsJudgementPerformanceTest.Measurement(() =>
            {
                for (var i = 0; i < operations; i++)
                {
                    Playfield.Judgements.ProcessFrame(currentFrame(container), container.Time.Elapsed);
                }
            }, () => new { Alive = container.AliveEntries.Count, Active = container.AliveEntries.Values.Count(d => d.HitObject.StartTime == 3000 && d.Judged) }));

    private static BmsFrameContext currentFrame(BmsColumnHitObjectContainer container)
        => new(container.Time.Current, (container.Clock as IGameplayClock)?.GetTrueGameplayRate() ?? container.Clock.Rate);
}
