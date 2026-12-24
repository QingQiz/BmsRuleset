#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using NUnit.Framework;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input;
using osu.Framework.Input.StateChanges;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Course;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.LongNoteMode;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.IO.Input;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay.Components;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay.Drawables;
using osu.Game.Rulesets.BmsRuleset.UI.HudComponents;
using osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;
using osu.Game.Rulesets.BmsRuleset.UI.SongSelect;
using osu.Game.Rulesets.BmsRuleset.UI.SongSelect.Components;
using osu.Game.Rulesets.BmsRuleset.UI.SongSelect.Course;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens;
using osu.Game.Screens.Play;
using osu.Game.Screens.Ranking.Expanded.Statistics;
using osuTK.Input;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Visualize;

public partial class TestSceneBmsAutoScratchInput
{
    [Test]
    [Category("ManiaProfile")]
    public void ManiaProfileAutoScratchUsesCompiledTailAndRecordsItsInputs()
    {
        load(BmsLongNoteMode.HellChargeNote, additionalMods: [new BmsModManiaProfile { OverallDifficulty = { Value = 5 }, DrainRate = { Value = 5 } }]);
        seek(3000);
        seek(3200);
        AddAssert("Mania hold is held", () => Playfield.Judgements.GetPressedDirections(0), () => Is.EqualTo(1));
        seek(3800);
        seek(3810);
        AddStep("Mania head and tail score through generated inputs", () =>
        {
            Assert.That(observations().Select(observation => observation.ExpectedTime), Is.EqualTo((double[])[3000, 3200, 3800]));
            Assert.That(observations().All(observation => observation.Result == HitResult.Perfect), Is.True);
            Assert.That(Playfield.Judgements.GetPressedDirections(0), Is.Zero);
            Assert.That(Player.Score.Replay.Frames.OfType<BmsReplayFrame>().Any(frame => frame.Actions.Contains(BmsAction.ScratchReverse)), Is.False);
        });
    }
}

public partial class TestSceneBmsCourseSelect
{
    [TestCase(null)]
    [TestCase("no_good")]
    [TestCase("no_great")]
    [Category("ManiaProfile")]
    public void TestCourseProfileModsAreDisabledAndRestored(string? constraint)
    {
        Mod original = constraint == "no_good" ? new BmsModNoGreat() : new BmsModManiaProfile { OverallDifficulty = { Value = 5 }, DrainRate = { Value = 5 } };
        TestParentScreen parentScreen = null!;
        AddStep("load parent screen", () => Stack.Push(parentScreen = new TestParentScreen()));
        AddUntilStep("parent screen loaded", () => Stack.CurrentScreen == parentScreen && parentScreen.IsLoaded);
        AddStep("configure course", () =>
        {
            var bmsRuleset = rulesets.AvailableRulesets.Single(ruleset => ruleset.ShortName == Constant.SHORT_NAME);
            var imported = beatmaps.Import(createBeatmapSet(bmsRuleset));
            Assert.That(imported, Is.Not.Null);
            var beatmap = imported!.Value.Beatmaps.First();

            BmsRulesetRuntime.CourseCatalog.Replace(
            [
                new BmsCourseDefinition(
                    "constraint-test",
                    "Constraint Table",
                    "Course",
                    [new BmsCourseStage("Stage", "1", BeatmapHash: beatmap.Hash)],
                    constraint == null ? [] : [constraint]),
            ]);
        });
        AddStep("load real song select", () => parentScreen.Push(songSelect = new BmsSoloSongSelect()));
        AddUntilStep("wait for song select load", () => Stack.CurrentScreen == songSelect && songSelect.IsLoaded);
        AddUntilStep("wait for filtering", () => !carousel.IsFiltering);
        AddStep("select single-song profile", () => songSelect.Mods.Value = [original]);
        AddStep("show course mode", () => controller.ToggleMode());
        AddUntilStep("course song select loaded", () => Stack.CurrentScreen is BmsSoloSongSelect current
                                                        && current != songSelect && current.IsLoaded
                                                        && current.ChildrenOfType<BmsCourseSongSelectController>().SingleOrDefault()?.IsCourseMode == true);
        AddStep("capture course song select", () => songSelect = (BmsSoloSongSelect)Stack.CurrentScreen);
        AddUntilStep("course carousel filtered", () => controller.CourseCarousel.GetCarouselItems() != null
                                                       && !controller.CourseCarousel.IsFiltering);
        AddAssert("course owns judgement modifiers", hasCourseJudgement);

        foreach (var mod in new Mod[] { new BmsModManiaProfile { OverallDifficulty = { Value = 5 }, DrainRate = { Value = 5 } }, new BmsModLr2(), new BmsModNoBad(), new BmsModNoGood(), new BmsModNoGreat() })
        {
            AddAssert($"{mod.Acronym} disabled in mod overlay", () => !songSelect.ModSelectOverlay.IsValidMod(mod));
            AddStep($"apply {mod.Acronym} through selection", () => songSelect.Mods.Value = [mod, new BmsModMirror()]);
            AddAssert("course judgement remains authoritative", hasCourseJudgement);
            AddAssert("allowed mirror retained", () => songSelect.Mods.Value.Any(selected => selected is BmsModMirror));
        }

        AddStep("clear course mods", () => songSelect.Mods.Value = []);
        AddAssert("required judgement survives clearing", hasCourseJudgement);
        AddStep("filter out all courses", () => controller.SearchTerm.Value = "no-matching-course");
        AddUntilStep("no course selected", () => !controller.CourseCarousel.IsFiltering && controller.SelectedCourse == null);
        AddAssert("profile remains disabled without a course", () => !songSelect.ModSelectOverlay.IsValidMod(original));
        AddStep("apply profile without a course", () => songSelect.Mods.Value = [new BmsModManiaProfile { OverallDifficulty = { Value = 5 }, DrainRate = { Value = 5 } }]);
        AddAssert("empty course selection still forbids profile changes", () => !songSelect.Mods.Value.OfType<IApplicableToGameplayProfile>().Any());
        AddStep("return to single songs", () => controller.ToggleMode());
        AddUntilStep("single song select restored", () => Stack.CurrentScreen is BmsSoloSongSelect current
                                                          && current != songSelect && current.IsLoaded
                                                          && current.ChildrenOfType<BmsCourseSongSelectController>().SingleOrDefault()?.IsCourseMode == false);
        AddStep("capture restored song select", () => songSelect = (BmsSoloSongSelect)Stack.CurrentScreen);
        AddUntilStep("restored carousel presented", () => songSelect.CarouselItemsPresented && !songSelect.IsFiltering);
        AddAssert("original profile selection restored", () => songSelect.Mods.Value.Select(mod => mod.GetType()),
            () => Is.EqualTo((Type[])[original.GetType()]));
        AddAssert("profile mod enabled for single songs", () => songSelect.ModSelectOverlay.IsValidMod(original));

        bool hasCourseJudgement()
        {
            var modifiers = songSelect.Mods.Value.OfType<IApplicableToGameplayProfile>().ToArray();
            return constraint switch
            {
                "no_good" => modifiers is [BmsModNoGood],
                "no_great" => modifiers is [BmsModNoGreat],
                _ => modifiers.Length == 0,
            };
        }
    }
}

public partial class TestSceneBmsLandmineKeyboardInput
{
    [Test]
    [Category("ManiaProfile")]
    public void LiveRewindRestoresTheSelectedProfile([Values] bool mania, [Values] bool explicitSeek)
    {
        var snapshots = new Dictionary<double, string>();
        AddStep("load live profile", () => LoadPlayer(mania ? [new BmsModManiaProfile { OverallDifficulty = { Value = 5 }, DrainRate = { Value = 5 } }] : [new BmsModChargeNote()]));
        AddUntilStep("player loaded", () => Player.IsLoaded && Player.Alpha == 1);
        AddStep("attach keyboard", () =>
        {
            Player.DrawableRuleset.SetRecordTarget(Player.Score);
            typeof(GameplayClockContainer).GetMethod("StopGameplayClock", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(Player.GameplayClockContainer, null);
            inputManager = Player.DrawableRuleset.ChildrenOfType<BmsInputManager>().Single(i => i.ChildrenOfType<BmsColumn>().Any());
            inputManager.UseParentInput = false;
            var keyboard = new ScheduledKeyboard(() => Player.DrawableRuleset.FrameStableClock.CurrentTime,
            [
                (3000, new KeyboardKeyInput([new(Key.Z, true)])), (3300, new KeyboardKeyInput([new(Key.Z, false)])),
                (3500, new KeyboardKeyInput([new(Key.Z, true)])), (5000, new KeyboardKeyInput([new(Key.Z, false)])),
                (5600, new KeyboardKeyInput([new(Key.Z, true)])),
            ]);
            typeof(CustomInputManager).GetMethod("AddHandler", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(inputManager, [keyboard]);
        });

        foreach (var time in new[] { 0d, 3000, 3200, 3300, 3500, 4000, 5000, 5500 })
        {
            moveTo(time);
            AddStep("capture live state", () => snapshots[time] = state());
        }

        AddAssert("input recorder contains actual key transitions", () => Player.Score.Replay.Frames.Count > 4);

        foreach (var time in new[] { 4000d, 3200d })
        {
            moveTo(time);
            AddAssert("rewind restores score, health and profile counters", state, () => Is.EqualTo(snapshots[time]));
            AddStep("no replay handler is attached", assertNoReplay);
        }

        // The keyboard has already sent its releases. A restored hold should follow it once the clock resumes.
        moveTo(3400);
        AddAssert("resuming follows the actual released key", () => Playfield.Judgements.GetPressedDirections(1), () => Is.Zero);
        moveTo(0);
        AddAssert("returning before the press resets state", state, () => Is.EqualTo(snapshots[0]));
        moveTo(5500);
        AddStep("abandoned presses stay out of the archive", assertArchivedResults);
        moveTo(5600);
        moveTo(2999);
        moveTo(3000);
        AddAssert("resuming follows the still-held key", () => Playfield.Judgements.GetPressedDirections(1), () => Is.EqualTo(1));
        moveTo(5000);
        AddStep("release after replaying the hold", () => new KeyboardKeyInput(Key.Z, false).Apply(inputManager.CurrentState, inputManager));
        moveTo(5500);
        AddStep("archive includes the resumed hold", assertArchivedResults);

        void assertArchivedResults()
        {
            var archived = BmsTestReplayArchive.RoundTrip(Player.Score);
            var replayed = BmsReplaySimulation.Run(Playfield.Beatmap, archived.Replay, archived.ScoreInfo);
            var live = (BmsScoreProcessor)Player.ScoreProcessor;
            Assert.That(replayed.Judgements.Select(e => e.Result), Is.EqualTo(live.JudgementEvents.Select(e => e.Result)));
        }

        void moveTo(double time)
        {
            AddStep("move live clock " + time, () =>
            {
                if (explicitSeek)
                    Player.GameplayClockContainer.Seek(time);
                else
                    AdvanceReplayClock(time);
            });
            AddUntilStep("clock reached target", () => Math.Abs(Player.DrawableRuleset.FrameStableClock.CurrentTime - time) < .001);
        }

        string state()
        {
            var score = (BmsScoreProcessor)Player.ScoreProcessor;
            var health = (BmsHealthProcessor)Player.HealthProcessor;
            return JsonSerializer.Serialize(new
            {
                score.EngineScore.Score, score.EngineScore.AccuracyPoints, score.EngineScore.AccuracyMaximum,
                score.EngineScore.Combo, score.EngineScore.MaximumCombo, score.EngineScore.JudgedOpportunities,
                score.EngineScore.Bonus, Counters = score.EngineScore.Counters.OrderBy(pair => pair.Key).ToArray(),
                Results = score.EngineScore.ResultCounts.OrderBy(pair => pair.Key.Value).ToArray(),
                Health = health.CurrentHealth, health.HasFailed, score.JudgementEvents,
            });
        }
    }
}

public partial class TestSceneBmsLeaderboardRank
{
    [Test]
    [Category("ManiaProfile")]
    public void TestManiaLeaderboardAndTooltipUseProfileScoreAndLabels()
    {
        BmsLeaderboardScore row = null!;
        AddStep("load Mania score", () =>
        {
            var score = createScore(ScoreRank.S, "Mania");
            score.Mods = [new BmsModManiaProfile { OverallDifficulty = { Value = 5 }, DrainRate = { Value = 5 } }];
            score.TotalScoreWithoutMods = 735812;
            Child = new Container
            {
                Width = 720,
                Height = BmsLeaderboardScore.HEIGHT,
                Child = row = new BmsLeaderboardScore(score, false),
            };
        });
        AddUntilStep("score loaded", () => row.IsLoaded);
        AddAssert("grade uses Mania lettering", () => row.ChildrenOfType<OsuSpriteText>()
            .Single(text => text.Name == "Leaderboard grade").Text.ToString(), () => Is.EqualTo("S"));
        AddAssert("native score shown", () => row.ChildrenOfType<FillFlowContainer>()
            .Single(container => container.Name == "Statistics container").ChildrenOfType<OsuSpriteText>()
            .Any(text => text.Text.ToString() == "735812"));
        AddStep("hover score", () => InputManager.MoveMouseTo(row));
        AddUntilStep("tooltip appears", () => this.ChildrenOfType<BmsLeaderboardScoreTooltip>().SingleOrDefault()?.IsPresent == true);
        AddAssert("tooltip uses selected profile", () =>
        {
            var texts = this.ChildrenOfType<BmsLeaderboardScoreTooltip>().Single().ChildrenOfType<OsuSpriteText>()
                .Select(text => text.Text.ToString()).ToArray();
            return texts.Contains("735812") && texts.Contains("S") && texts.Contains("MISS")
                   && !texts.Contains("E-POOR") && !texts.Contains("EXSCORE") && !texts.Contains("AAA");
        });
    }
}

public partial class TestSceneBmsReplayRebuild
{
    [Test]
    [Category("ManiaProfile")]
    public void ManiaProfileSurvivesRebuild()
    {
        AddStep("load mania profile replay", () =>
        {
            layout = BmsLayoutVariant.Bme7K;
            scratchReplay = false;
            disableFailure = false;
            LoadPlayer([new BmsModManiaProfile { OverallDifficulty = { Value = 5 }, DrainRate = { Value = 5 } }]);
        });
        verifyRebuilds([0, 1000, 1500, 1600, 3010, 4100]);
        AddAssert("mania configuration remains selected", () => ((BmsScoreProcessor)Player.ScoreProcessor).EngineChart.Configuration.ProfileId,
            () => Is.EqualTo("osu-lazer-mania-standardised"));
        AddAssert("playfield uses the processor's compiled timing", () =>
        {
            var chart = ((BmsScoreProcessor)Player.ScoreProcessor).EngineChart;
            var note = chart.Objects.OfType<BmsNote>().First();
            var timing = chart.TimingFor(note);
            return ReferenceEquals(timing.HeadWindows, chart.TimingFor(note).HeadWindows) && timing.HeadDeadline == 136500;
        });
        AddAssert("single profile health remains selected", () => ((BmsHealthProcessor)Player.HealthProcessor).CurrentHealth.Layers.IsEmpty);
        AddUntilStep("Mania score reaches the HUD as a number", () =>
        {
            var graph = Player.ChildrenOfType<BmsScoreGraph>().Single();
            var score = (BmsScoreProcessor)Player.ScoreProcessor;
            var expected = score.EngineScore.Score.ToString("0000", CultureInfo.InvariantCulture);
            return graph.ChildrenOfType<OsuSpriteText>().Any(text => text.Text.ToString() == expected
                && text.Parent is Container row && row.Children.OfType<OsuSpriteText>().Any(label => label.Text.Equals(BmsStrings.ScoreGraphCurrent)));
        });
        AddAssert("HUD uses Mania judgement labels without a target", () =>
        {
            var texts = Player.ChildrenOfType<BmsScoreGraph>().Single().ChildrenOfType<OsuSpriteText>()
                .Select(text => text.Text.ToString()).ToArray();
            return texts.Contains("MISS") && !texts.Contains("E-POOR")
                && Player.ChildrenOfType<BmsScoreGraph>().Single().ChildrenOfType<Drawable>()
                    .Where(drawable => drawable.Name is "Target score bar" or "Target score row").All(drawable => !drawable.IsPresent);
        });
        AddAssert("judgement display uses skin images", () =>
        {
            var drawables = Player.ChildrenOfType<BmsJudgementDisplay>().Single().ChildrenOfType<BmsJudgementDrawable>().ToArray();
            return drawables.Length == 6 && drawables.All(drawable => drawable.Drawable is BmsJudgementPiece
                && drawable.Drawable.ChildrenOfType<Sprite>().Any());
        });
        seek(2990);
        AddStep("hide empty inputs and untimed misses", () =>
        {
            var meter = Player.ChildrenOfType<BmsHitErrorMeter>().Single();
            meter.SplitPressRelease.Value = true;
            meter.ShowPoor.Value = meter.ShowEmptyPoor.Value = false;
            Player.ChildrenOfType<BmsJudgementDisplay>().Single().ShowEmptyPoor.Value = false;
        });
        AddAssert("profile miss windows stay visible", () => Player.ChildrenOfType<BmsHitErrorMeter>().Single()
            .ChildrenOfType<Box>().Where(box => box.Name == $"{HitResult.Miss} window").Select(box => box.Alpha),
            () => Is.EqualTo(new[] { 1f, 1f }));
        AddStep("play through the broken hold release", () => Player.GameplayClockContainer.Start());
        AddUntilStep("timed Mania MEH reaches the meter", () => Player.ChildrenOfType<BmsHitErrorMeter>().Single().Judgements.Lines
            .Any(line => line.Colour == ((BmsScoreProcessor)Player.ScoreProcessor).EngineChart.Profile.JudgementColour(HitResult.Meh) && line.BoundaryIsFast == null));
        AddStep("stop after the release", () => Player.GameplayClockContainer.Stop());
        seek(2990);
        AddAssert("rebuild clears timing markers", () => Player.ChildrenOfType<BmsHitErrorMeter>().Single().Judgements.Lines.Count == 0);
    }

    [Test]
    [Category("ManiaProfile")]
    public void ManiaMissDisplayRemainsVisibleWhenEmptyInputsAreHidden()
    {
        AddStep("load silent Mania replay", () =>
        {
            layout = BmsLayoutVariant.Bme7K;
            scratchReplay = false;
            disableFailure = false;
            emptyReplay = true;
            LoadPlayer([new BmsModManiaProfile { OverallDifficulty = { Value = 5 }, DrainRate = { Value = 5 } }]);
        });
        AddUntilStep("player loaded", () => Player.IsLoaded && Player.LoadedBeatmapSuccessfully && Player.Alpha == 1);
        seek(1000);
        AddStep("hide empty inputs and play through head deadline", () =>
        {
            Player.ChildrenOfType<BmsJudgementDisplay>().Single().ShowEmptyPoor.Value = false;
            Player.GameplayClockContainer.Start();
        });
        AddUntilStep("consuming miss is displayed", () =>
        {
            var pieces = Player.ChildrenOfType<BmsJudgementDisplay>().Single().ChildrenOfType<BmsJudgementPiece>();
            return pieces.Any(piece => piece.Parent?.Alpha > 0 && piece.Alpha > 0 && piece.ChildrenOfType<Sprite>().Any());
        });
        AddStep("stop playback", () => Player.GameplayClockContainer.Stop());
    }
}

public partial class TestSceneBmsReplayVisualizer
{
    [TestCase(false)]
    [TestCase(true)]
    [Category("ManiaProfile")]
    public void TestManiaLongNoteAndMissKeepProfileResultsAcrossSeek(bool cached)
    {
        AddStep("load Mania replay", () =>
        {
            layout = BmsLayoutVariant.Bme7K;
            useReplay = true;
            LoadPlayer([new BmsModManiaProfile { OverallDifficulty = { Value = 5 }, DrainRate = { Value = 5 } }]);
        });
        AddUntilStep("player loaded", () => Player.IsLoaded && Player.Alpha == 1);
        AddStep("add visualizer", () => Player.HUDOverlay.Add(visualizer = new BmsReplayVisualizer
        {
            Colour = cached ? Colour4.White : ColourInfo.GradientHorizontal(Colour4.Cyan, Colour4.White),
        }));
        AddUntilStep("visualizer loaded", () => visualizer.IsLoaded);
        seek(2500);
        AddUntilStep("held note shows Mania GOOD", () => noteHasColour(2, HitResult.Good));
        seek(4500);
        AddUntilStep("missed note retains Mania MISS", () => noteHasColour(3, HitResult.Miss));
        seek(2500);
        AddUntilStep("rewound hold retains Mania GOOD", () => noteHasColour(2, HitResult.Good));

        bool noteHasColour(int column, HitResult result)
        {
            var width = visualizer.DrawWidth / BmsLayout.GetTotalColumns(layout);

            if (cached)
            {
                return cachedRectangles().Where(rectangle => rectangle.Kind is BmsReplayVisualizer.TimelineKind.Note or BmsReplayVisualizer.TimelineKind.LongNote)
                    .Where(rectangle => rectangle.X >= column * width && rectangle.X + rectangle.Width <= (column + 1) * width)
                    .Any(rectangle => rectangle.Colour == (Colour4)((BmsScoreProcessor)Player.ScoreProcessor).EngineChart.Profile.JudgementColour(result));
            }

            return primitives().Where(rectangle => rectangle.Kind == BmsReplayVisualizer.PlotElementKind.Note)
                .Where(rectangle => rectangle.Bounds.X >= column * width && rectangle.Bounds.Right <= (column + 1) * width)
                .Any(rectangle => rectangle.Colour == (Colour4)((BmsScoreProcessor)Player.ScoreProcessor).EngineChart.Profile.JudgementColour(result));
        }
    }
}

public partial class TestSceneBmsResultScreenStatistics
{
    [TestCase(false)]
    [TestCase(true)]
    [Category("ManiaProfile")]
    public void TestResultStatisticsUseProfileScore(bool mania)
    {
        TestBmsSoloResultsScreen screen = null!;

        AddStep("load results screen", () =>
        {
            OsuScreenStack stack;
            Child = stack = new OsuScreenStack { RelativeSizeAxes = Axes.Both };
            var score = createScore();

            if (mania)
            {
                score.Mods = [new BmsModManiaProfile { OverallDifficulty = { Value = 5 }, DrainRate = { Value = 5 } }];
                score.TotalScoreWithoutMods = 812345;
            }

            stack.Push(screen = new TestBmsSoloResultsScreen(score));
        });

        AddUntilStep("results screen loaded", () => screen.IsLoaded);
        AddUntilStep("statistics shown automatically", () => this.ChildrenOfType<BmsStatisticsPanel>().Single().State.Value == Visibility.Visible);
        AddAssert("performance statistic is absent", () => !this.ChildrenOfType<PerformanceStatistic>().Any());
        AddUntilStep("new overview loaded", () => screen.ChildrenOfType<BmsResultOverview>().SingleOrDefault()?.IsLoaded == true);
        AddAssert("score uses selected profile", () => screen.ChildrenOfType<BmsResultTextGroup>()
            .Single(group => group.Name == "Score value").ChildrenOfType<SpriteText>().First().Text.ToString(), () => Is.EqualTo(mania ? "812345" : "1542"));
        AddAssert("score bar uses the profile's full scale", () => screen.ChildrenOfType<GridContainer>().Single(grid => grid.Name == "Result score")
            .ChildrenOfType<BmsResultBar>().Single().Proportion, () => Is.EqualTo(mania ? 0.812345 : 1542d / 1970));
        AddAssert("accuracy uses the recorded ratio", () => screen.ChildrenOfType<BmsResultBar>()
            .Single(bar => bar.Name == "Result accuracy progress").Proportion, () => Is.EqualTo(screen.Score!.Accuracy));
        AddAssert("judgement labels use selected profile", () => screen.ChildrenOfType<BmsResultJudgementRow>()
            .Last().ChildrenOfType<SpriteText>().First().Text.ToString() == (mania ? "MISS" : "E-POOR"));
        AddAssert("six judgement rows display the score counts", () => screen.ChildrenOfType<BmsResultJudgementRow>()
            .Select(row => row.ChildrenOfType<SpriteText>().Last().Text.ToString()), () => Is.EqualTo(new[] { "621", "300", "41", "12", "8", "3" }));
        AddAssert("judgement bar uses count proportion", () => screen.ChildrenOfType<BmsResultJudgementRow>()
                .First().ChildrenOfType<BmsResultBar>().Single().Proportion,
            () => Is.EqualTo(621.0 / 985).Within(0.0001));
        AddAssert("combo bar uses maximum achievable combo", () => screen.ChildrenOfType<BmsResultBar>()
                .Single(bar => bar.Name == "Result combo progress").Proportion,
            () => Is.EqualTo(653.0 / 985).Within(0.0001));
    }

    [Test]
    [Category("ManiaProfile")]
    public void TestManiaSummaryScoreBar()
    {
        BmsResultOverview overview = null!;
        ScoreInfo first = null!;
        ScoreInfo summary = null!;

        AddStep("show two completed attempts", () =>
        {
            first = createScore();
            var second = createScore();
            first.Mods = [new BmsModManiaProfile()];
            second.Mods = [new BmsModManiaProfile()];
            first.TotalScoreWithoutMods = first.TotalScore = 800000;
            second.TotalScoreWithoutMods = second.TotalScore = 600000;
            var scores = new[] { first, second };
            summary = BmsScoreAggregation.CreateScore(scores, first.BeatmapInfo!, first.Mods, true);
            Child = overview = new BmsResultOverview(summary, () => new Container(), plays: scores);
        });
        AddUntilStep("overview loaded", () => overview.IsLoaded);
        AddAssert("summary uses both maxima", progress, () => Is.EqualTo(0.7));
        AddStep("select first attempt", () => overview.SetScore(first));
        AddAssert("one attempt uses one maximum", progress, () => Is.EqualTo(0.8));
        AddStep("return to summary", () => overview.SetScore(summary));
        AddAssert("combined maximum restored", progress, () => Is.EqualTo(0.7));

        double progress() => overview.ChildrenOfType<GridContainer>().Single(grid => grid.Name == "Result score")
            .ChildrenOfType<BmsResultBar>().Single().Proportion;
    }

    [Test]
    [Category("ManiaProfile")]
    public void TestManiaPerfectRankPreservesAccuracyProgress()
    {
        const double mania_accuracy = 300d / 305;
        TestBmsSoloResultsScreen screen = null!;

        AddStep("load Mania results", () =>
        {
            var stack = new OsuScreenStack
            {
                RelativeSizeAxes = Axes.Both,
            };

            Child = stack;
            var score = createScore();
            score.Accuracy = mania_accuracy;
            score.TotalScore = 946049;
            score.TotalScoreWithoutMods = 946049;
            score.MaxCombo = 305;
            score.Mods = [new BmsModManiaProfile { OverallDifficulty = { Value = 5 }, DrainRate = { Value = 5 } }];
            score.Statistics = new Dictionary<HitResult, int>
            {
                [HitResult.Great] = 305,
            };
            score.MaximumStatistics.Clear();
            score.MaximumStatistics[HitResult.Perfect] = 305;
            score.HitEvents = Enumerable.Range(0, 305).Select(index => new HitEvent(30, index % 7, HitResult.Great, new BmsNote
            {
                Column = index % 7,
                StartTime = index * 100,
            }, null, null)).ToList();
            score.Rank = GameplayProfile.FromMods(score.Mods).RankFromScore(mania_accuracy, score.Statistics);
            stack.Push(screen = new TestBmsSoloResultsScreen(score));
        });

        AddUntilStep("Mania results screen loaded", () => screen.IsLoaded);
        AddStep("finish rating animation", () => screen.ChildrenOfType<BmsAccuracyCircle>().Single().FinishTransforms(true));
        AddAssert("perfect Mania rank preserves non-perfect accuracy", () => screen.ChildrenOfType<BmsAccuracyCircle>().Single()
                .ChildrenOfType<CircularProgress>().Single(circle => circle.Name == "Accuracy circle").Progress,
            () => Is.EqualTo(mania_accuracy - 0.001).Within(0.0001));
    }
}
