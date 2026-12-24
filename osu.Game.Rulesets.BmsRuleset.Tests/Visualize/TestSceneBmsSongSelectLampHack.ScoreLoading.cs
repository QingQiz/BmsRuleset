using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Framework.Timing;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Drawables;
using osu.Game.Database;
using osu.Game.Graphics.Cursor;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Online.Leaderboards;
using osu.Game.Overlays;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Gauge;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.IO.Import;
using osu.Game.Rulesets.BmsRuleset.IO.Input;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.Result;
using osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;
using osu.Game.Rulesets.BmsRuleset.UI.SongSelect;
using osu.Game.Rulesets.BmsRuleset.UI.SongSelect.Components;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Play;
using osu.Game.Screens.Play.HUD;
using osu.Game.Screens.Play.Leaderboards;
using osu.Game.Screens.Ranking;
using osu.Game.Screens.RankingV2.Argon;
using osu.Game.Screens.Select;
using osu.Game.Skinning.Components;
using osuTK;
using osuTK.Input;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Visualize;

public partial class TestSceneBmsSongSelectLampHack
{
    [Cached]
    private readonly OverlayColourProvider leaderboardColourProvider = new(OverlayColourScheme.Aquamarine);

    [Test]
    public void TestLeaderboardBackgroundPreviewInput()
    {
        BmsBeatmapLeaderboardWedge leaderboard = null!;
        double? clickTime = null;

        importLampBeatmapSet();
        loadSongSelect();

        AddStep("hold details tab", () =>
        {
            var selector = songSelect.ChildrenOfType<BmsBeatmapDetailsArea.WedgeSelector<BmsBeatmapDetailsArea.Header.Selection>>().Single();
            InputManager.MoveMouseTo(selector.ChildrenOfType<OsuSpriteText>().First());
            InputManager.PressButton(MouseButton.Left);
            clickTime = InputManager.Time.Current;
        });
        AddUntilStep("wait through preview delay", () => clickTime.HasValue
            && InputManager.Time.Current > clickTime.Value + 3 * BmsSongSelect.REVEAL_BACKGROUND_DELAY);
        AddAssert("details tab blocks background preview", () => !((IProvideCursor)songSelect).ProvidingUserCursor);
        AddStep("release details tab", () => InputManager.ReleaseButton(MouseButton.Left));

        AddStep("hold gap between title and details", () =>
        {
            var title = songSelect.TitleWedge.ScreenSpaceDrawQuad.AABBFloat;
            var details = songSelect.DetailsArea.ScreenSpaceDrawQuad.AABBFloat;
            InputManager.MoveMouseTo(new Vector2(title.Centre.X, (title.Bottom + details.Top) / 2));
            InputManager.PressButton(MouseButton.Left);
            clickTime = InputManager.Time.Current;
        });
        AddUntilStep("wait through preview delay", () => clickTime.HasValue
            && InputManager.Time.Current > clickTime.Value + 3 * BmsSongSelect.REVEAL_BACKGROUND_DELAY);
        AddAssert("gap blocks background preview", () => !((IProvideCursor)songSelect).ProvidingUserCursor);
        AddStep("release gap", () => InputManager.ReleaseButton(MouseButton.Left));

        AddStep("show local leaderboard", () =>
        {
            var selector = songSelect.ChildrenOfType<BmsBeatmapDetailsArea.WedgeSelector<BmsBeatmapDetailsArea.Header.Selection>>().Single();
            InputManager.MoveMouseTo(selector.ChildrenOfType<OsuSpriteText>().Last());
            InputManager.Click(MouseButton.Left);
            var header = songSelect.ChildrenOfType<BmsBeatmapDetailsArea.Header>().Single();
            header.Scope.BindTarget = new Bindable<BeatmapLeaderboardScope>(BeatmapLeaderboardScope.Local);
        });
        AddUntilStep("ranking tab selected", () => songSelect.ChildrenOfType<BmsBeatmapDetailsArea.Header>().Single().Type.Value == BmsBeatmapDetailsArea.Header.Selection.Ranking);
        AddUntilStep("local leaderboard created", () => songSelect.ChildrenOfType<BmsBeatmapLeaderboardWedge>().Any());
        AddStep("capture local leaderboard", () => leaderboard = songSelect.ChildrenOfType<BmsBeatmapLeaderboardWedge>().Single());
        AddUntilStep("empty local leaderboard ready", () => leaderboard.IsLoaded
            && leaderboard.ChildrenOfType<osu.Game.Graphics.UserInterface.LoadingLayer>().All(layer => layer.State.Value == Visibility.Hidden)
            && !leaderboard.ChildrenOfType<BmsLeaderboardScore>().Any());
        AddStep("hold empty leaderboard", () =>
        {
            InputManager.MoveMouseTo(leaderboard.ScreenSpaceDrawQuad.Centre);
            InputManager.PressButton(MouseButton.Left);
        });
        AddUntilStep("empty leaderboard reveals background", () => ((IProvideCursor)songSelect).ProvidingUserCursor);
        AddStep("release empty leaderboard", () => InputManager.ReleaseButton(MouseButton.Left));
        AddUntilStep("background preview restored", () => !((IProvideCursor)songSelect).ProvidingUserCursor);

        AddStep("add local score", () =>
        {
            scoreManager.Import(createScore(Beatmap.Value.BeatmapInfo, ScoreRank.A, stats((HitResult.Great, 1))));
        });
        AddUntilStep("local score displayed", () => leaderboard.ChildrenOfType<BmsLeaderboardScore>().Any());
        AddStep("hold empty space beside score", () =>
        {
            var score = leaderboard.ChildrenOfType<BmsLeaderboardScore>().First();
            InputManager.MoveMouseTo(new Vector2(score.ScreenSpaceDrawQuad.BottomLeft.X - 5, score.ScreenSpaceDrawQuad.Centre.Y));
            InputManager.PressButton(MouseButton.Left);
            clickTime = InputManager.Time.Current;
        });
        AddUntilStep("wait through preview delay", () => clickTime.HasValue
            && InputManager.Time.Current > clickTime.Value + 3 * BmsSongSelect.REVEAL_BACKGROUND_DELAY);
        AddAssert("space beside score blocks background preview", () => !((IProvideCursor)songSelect).ProvidingUserCursor);
        AddStep("release empty space beside score", () => InputManager.ReleaseButton(MouseButton.Left));
    }

    private void importReplayChart()
    {
        var directory = string.Empty;
        Task work = null!;

        AddStep("import solo chart", () =>
        {
            directory = Path.Combine(LocalStorage.GetFullPath(string.Empty), $"profile-{Guid.NewGuid():N}");
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "profile.bms"), """
                #PLAYER 1
                #TITLE Replay profile
                #ARTIST Test
                #BPM 120
                #PLAYLEVEL 1
                #00111:01
                #00251:0101
                """);
            work = new BmsFileImporter(Realm, LocalStorage).Import(directory);
        });
        AddUntilStep("chart imported", () => work.IsCompleted);
        AddStep("select imported chart", () =>
        {
            work.GetAwaiter().GetResult();
            var chart = Realm.Run(r => r.All<BeatmapInfo>().AsEnumerable().Single(b => b.Metadata.Source == directory).Detach());
            Beatmap.Value = beatmaps.GetWorkingBeatmap(chart);
        });
    }

    private Score createReplayScore(Mod mod)
    {
        var info = createScore(Beatmap.Value.BeatmapInfo, ScoreRank.X, stats((HitResult.Perfect, 2)), mod);
        info.MaxCombo = 2;
        info.MaximumStatistics[HitResult.Perfect] = 2;
        info.TotalScore = info.TotalScoreWithoutMods = 1_000_000;
        return new Score
        {
            ScoreInfo = scoreManager.Import(info)!.Value.Detach(),
            Replay =
            {
                Frames =
                [
                    new BmsReplayFrame(2000, BmsAction.Key1), new BmsReplayFrame(2100),
                    new BmsReplayFrame(4000, BmsAction.Key1), new BmsReplayFrame(5000), new BmsReplayFrame(6000),
                ],
            },
        };
    }

    [Test]
    public void TestReplayKeepsOutgoingFooterMods()
    {
        FooterButtonMods outgoing = null!;
        importReplayChart();
        AddStep("select double time", () =>
        {
            SelectedMods.Value = [new BmsModDoubleTime()];
            Stack.Push(songSelect = new BmsSoloSongSelect());
        });
        AddUntilStep("footer shows double time", () => songSelect.IsLoaded && songSelect.CarouselItemsPresented
            && ScreenFooter.ChildrenOfType<FooterButtonMods>().Any(button => button.Mods.Value.SingleOrDefault() is BmsModDoubleTime));
        AddStep("start a half time replay", () =>
        {
            outgoing = ScreenFooter.ChildrenOfType<FooterButtonMods>().Single();
            // Hold the outgoing button on screen even if the replay takes longer to load than its exit animation.
            outgoing.Clock = new FramedClock(new ManualClock { CurrentTime = outgoing.Time.Current });
            songSelect.Push(new ReplayPlayerLoader(createReplayScore(new BmsModHalfTime())));
        });
        AddUntilStep("replay applies half time", () => SelectedMods.Value.SingleOrDefault() is BmsModHalfTime);
        AddStep("check outgoing footer and return", () =>
        {
            Assert.That(outgoing.IsPresent, Is.True);
            Assert.That(outgoing.Mods.Value.Single(), Is.TypeOf<BmsModDoubleTime>());
            outgoing.ProcessCustomClock = false;
            outgoing.Clock = outgoing.Parent!.Clock;
            Stack.Exit();
        });
        AddUntilStep("song mods restored", () => Stack.CurrentScreen == songSelect && SelectedMods.Value.SingleOrDefault() is BmsModDoubleTime);
        AddStep("clear song mods", () => SelectedMods.Value = []);
        AddUntilStep("resumed footer follows selection", () => ScreenFooter.ChildrenOfType<FooterButtonMods>().Any(button =>
            button.State.Value == Visibility.Visible && button.Mods.Value.Count == 0));
    }

    [Test]
    public void TestNativeResultPanelUsesScoreDifficulty()
    {
        BmsResultsScreen screen = null!;
        ArgonBeatmapInfoPanel panel = null!;
        Task<StarDifficulty?> expected = null!;
        var directory = string.Empty;
        Task import = null!;
        AddStep("import chart with rate-sensitive difficulty", () =>
        {
            directory = Path.Combine(LocalStorage.GetFullPath(string.Empty), $"result-stars-{Guid.NewGuid():N}");
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "stars.bms"), """
                #PLAYER 1
                #TITLE Result stars
                #ARTIST Test
                #BPM 150
                #PLAYLEVEL 1
                #00111:0101010101010101
                #00212:0101010101010101
                #00311:0101010101010101
                #00412:0101010101010101
                """);
            import = new BmsFileImporter(Realm, LocalStorage).Import(directory);
        });
        AddUntilStep("chart imported", () => import.IsCompleted);
        AddStep("open half time result with double time selected", () =>
        {
            import.GetAwaiter().GetResult();
            var chart = Realm.Run(r => r.All<BeatmapInfo>().AsEnumerable().Single(b => b.Metadata.Source == directory).Detach());
            Beatmap.Value = beatmaps.GetWorkingBeatmap(chart);
            SelectedMods.Value = [new BmsModDoubleTime()];
            var score = createScore(chart, ScoreRank.X, stats((HitResult.Perfect, 32)), new BmsModHalfTime());
            score.MaximumStatistics[HitResult.Perfect] = score.MaxCombo = 32;
            expected = Dependencies.Get<BeatmapDifficultyCache>().GetDifficultyAsync(chart, score.Ruleset, score.Mods);
            Stack.Push(screen = new BmsResultsScreen(score));
        });
        AddUntilStep("skin and difficulty ready", () => screen.ResultLayout.ComponentsLoaded && expected.IsCompleted);
        AddStep("add native beatmap panel", () =>
        {
            Assert.That(expected.Result!.Value.Stars, Is.Not.EqualTo(screen.Score!.BeatmapInfo!.StarRating));
            screen.ResultLayout.Add(panel = new ArgonBeatmapInfoPanel());
        });
        AddUntilStep("both panels show half time stars", () =>
            panel.ChildrenOfType<StarRatingDisplay>().Single().Current.Value.Stars == expected.Result!.Value.Stars
            && screen.ChildrenOfType<BmsResultModDisplay>().Single().ChildrenOfType<StarRatingDisplay>().Single().Current.Value.Stars == expected.Result.Value.Stars);
        AddAssert("selection still uses double time", () => SelectedMods.Value.Single() is BmsModDoubleTime);
    }

    [Test]
    public void TestReplayProfilePreview()
    {
        ScoreAttributeText combo = null!;
        SkinnableModDisplay mods = null!;
        Task work = null!;
        Score saved = null!;
        BmsResultsScreen screen = null!;
        PopoverContainer popovers = null!;

        importReplayChart();
        AddStep("archive a hard gauge play", () =>
        {
            saved = createReplayScore(new BmsModHardGauge());
            work = BmsReplayPatcher.AttachReplayAsync(scoreManager, Realm, saved);
        });
        AddUntilStep("replay saved", () => work.IsCompleted);
        AddStep("open saved result", () =>
        {
            work.GetAwaiter().GetResult();
            Stack.Push(screen = new BmsResultsScreen(saved.ScoreInfo));
        });
        AddUntilStep("complete input enables selector", () => screen.ChildrenOfType<BmsResultProfileSelector>().SingleOrDefault()?.Enabled.Value == true);
        AddUntilStep("skin ready", () => screen.ResultLayout.ComponentsLoaded);
        AddStep("add native score and mod components", () =>
        {
            screen.ResultLayout.Add(combo = new ScoreAttributeText { Template = { Value = "{MaxCombo}" } });
            screen.ResultLayout.Add(mods = new SkinnableModDisplay());
        });
        AddAssert("native components show saved result", nativeMatchesOverview);
        AddStep("hide original press timings", () =>
        {
            popovers = screen.ChildrenOfType<PopoverContainer>().Single();
            click(visibleColumns().ChildrenOfType<BmsResultTimingFilterButton>().First(b => b.TooltipText.Equals(BmsStrings.ResultTimingPress)));
        });
        AddUntilStep("saved chart filtered", () => visibleColumns().ChildrenOfType<BmsResultTimingFilter>().Any(f => !f.ShowPresses));
        var mania = BmsStrings.ModManiaProfileName;
        selectProfile(mania);
        AddUntilStep("mania replay scores both endpoints", () =>
        {
            var preview = visibleColumns().ChildrenOfType<BmsResultOverview>().Single().Score;
            return preview.Mods.Any(m => m is BmsModManiaProfile)
                   && preview.Statistics[HitResult.Perfect] == 3 && preview.HitEvents.Count == 3
                   && preview.GetMaximumAchievableCombo() == 3 && preview.MaxCombo == 3
                   && preview.Accuracy == 1 && preview.TotalScoreWithoutMods == 1_000_000 && preview.Rank == ScoreRank.X;
        });
        AddAssert("native components show simulated result", nativeMatchesOverview);
        AddAssert("preview keeps the score label and identifies the simulation in the selector", () =>
        {
            var preview = visibleColumns();
            var headline = preview.ChildrenOfType<GridContainer>().Single(grid => grid.Name == "Result score");
            return headline.ChildrenOfType<BmsResultFittedText>().Single().ChildrenOfType<SpriteText>().Single().Text.Equals(BmsStrings.ResultScore)
                   && preview.ChildrenOfType<BmsResultProfileSelector>().Single().ChildrenOfType<SpriteText>()
                       .Any(t => t.Text.ToString() == BmsStrings.ResultSimulatedProfile(mania).ToString());
        });
        AddAssert("preview has its own charts and no comparison", () =>
        {
            var preview = visibleColumns();
            return preview.ChildrenOfType<BmsGaugeHistoryGraph.GaugePath>().Any()
                   && preview.ChildrenOfType<BmsResultTimingFilter>().All(f => f.ShowPresses)
                   && !preview.ChildrenOfType<BmsResultComparisonButton>().Any();
        });
        AddAssert("replay button targets saved score", () => screen.BottomPanel.ChildrenOfType<ReplayDownloadButton>().Single().Score.Value?.ID,
            () => Is.EqualTo(saved.ScoreInfo.ID));
        selectProfile(BmsStrings.ModMalodyProfileName);
        AddUntilStep("Malody preview loaded", () => visibleColumns().ChildrenOfType<BmsResultOverview>().Single().Score.Mods.Any(m => m is BmsModMalodyProfile));
        AddStep("Malody counts hold ticks", () =>
        {
            var columns = visibleColumns();
            var preview = columns.ChildrenOfType<BmsResultOverview>().Single().Score;
            Assert.That(preview.Mods.Any(m => m is BmsModHardGauge), Is.False);
            Assert.That(preview.Statistics[HitResult.Perfect], Is.EqualTo(2));
            // Classic processes the release at 5000 ms before the simultaneous tenth tick.
            Assert.That(preview.Statistics[HitResult.LargeTickHit], Is.EqualTo(9));
            Assert.That(preview.MaxCombo, Is.EqualTo(11));
            Assert.That(preview.GetMaximumAchievableCombo(), Is.EqualTo(12));
            var scoreCard = columns.ChildrenOfType<GridContainer>().Single(grid => grid.Name == "Result score");
            Assert.That(scoreCard.ChildrenOfType<BmsResultBar>().Single().Proportion, Is.EqualTo(preview.TotalScoreWithoutMods / ScoreProcessor.MAX_SCORE));
            Assert.That(columns.ChildrenOfType<BmsResultJudgementRow>().Select(row => row.ChildrenOfType<SpriteText>().First().Text),
                Is.EqualTo(new[] { BmsStrings.MalodyBest, BmsStrings.MalodyCool, BmsStrings.MalodyGood, BmsStrings.MalodyMiss }));
            Assert.That(columns.ChildrenOfType<SpriteText>().Any(t => t.Text.Equals(BmsStrings.MalodyUnscored)), Is.False);
        });
        selectProfile(BmsStrings.ModLr2Name);
        AddUntilStep("LR2 reuses original compatible gauge", () =>
        {
            var preview = visibleColumns().ChildrenOfType<BmsResultOverview>().Single().Score;
            return preview.Mods.Any(m => m is BmsModLr2)
                   && preview.Mods.Any(m => m is BmsModHardGauge)
                   && preview.GetMaximumAchievableCombo() == 2;
        });
        selectProfile(BmsStrings.ResultProfileBms);
        AddUntilStep("original entry restores saved result and filter", savedResultVisible);
        AddAssert("native components restore saved result", nativeMatchesOverview);
        selectProfile(mania);
        AddUntilStep("restore button available", () => visibleColumns().ChildrenOfType<IconButton>().Any(b => b.TooltipText.Equals(BmsStrings.ResultRestore)));
        AddStep("restore with cross", () => click(visibleColumns().ChildrenOfType<IconButton>().Single(b => b.TooltipText.Equals(BmsStrings.ResultRestore))));
        AddUntilStep("cross restores saved result and filter", savedResultVisible);
        AddAssert("one unchanged saved score", () =>
            saved.ScoreInfo.Mods.Single() is BmsModHardGauge
            && saved.ScoreInfo.Statistics[HitResult.Perfect] == 2 && saved.ScoreInfo.MaxCombo == 2
            && Realm.Run(r => r.All<ScoreInfo>().Count(s => !s.DeletePending)) == 1);
        selectProfile(mania, exitImmediately: true);
        AddUntilStep("can exit during preview load", () => Stack.CurrentScreen != screen);

        BmsResultColumns visibleColumns() => screen.ChildrenOfType<BmsResultColumns>().Single(c => c.IsPresent);

        bool nativeMatchesOverview()
        {
            var score = visibleColumns().ChildrenOfType<BmsResultOverview>().Single().Score;
            var stars = visibleColumns().ChildrenOfType<BmsResultModDisplay>().Single().ChildrenOfType<StarRatingDisplay>().Single();
            return combo.ChildrenOfType<OsuSpriteText>().Single().Text.ToString() == $"{score.MaxCombo}x"
                   && screen.ResultLayout.Dependencies.Get<IBindable<StarDifficulty>>().Value == stars.Current.Value
                   && mods.ChildrenOfType<ModDisplay>().Single().Current.Value.SequenceEqual(score.Mods)
                   && score.User.Id == saved.ScoreInfo.User.Id && score.Date == saved.ScoreInfo.Date;
        }

        bool savedResultVisible()
        {
            var columns = visibleColumns();
            var score = columns.ChildrenOfType<BmsResultOverview>().Single().Score;
            return score.ID == saved.ScoreInfo.ID && score.MaxCombo == 2
                   && columns.ChildrenOfType<BmsResultProfileSelector>().Single().Enabled.Value
                   && columns.ChildrenOfType<BmsResultComparisonButton>().Any()
                   && columns.ChildrenOfType<BmsResultTimingFilter>().Any(f => !f.ShowPresses);
        }

        void click(Drawable target)
        {
            InputManager.MoveMouseTo(target);
            InputManager.Click(MouseButton.Left);
        }

        void selectProfile(LocalisableString name, bool exitImmediately = false)
        {
            AddStep("open profile choices", () => click(visibleColumns().ChildrenOfType<BmsResultProfileSelector>().Single()));
            AddUntilStep($"{name} is available", () => popovers.CurrentPopover?.ChildrenOfType<SpriteText>().Any(t => t.Text.ToString() == name.ToString()) == true);
            AddStep($"choose {name}", () =>
            {
                var menu = popovers.CurrentPopover!;
                var option = menu.ChildrenOfType<SpriteText>().Single(t => t.Text.ToString() == name.ToString());
                if (name.Equals(mania))
                {
                    var detail = menu.ChildrenOfType<SpriteText>().Single(t => t.Text.ToString() == BmsStrings.ManiaProfileSummary(BmsStrings.ManiaLazer, 8).ToString());
                    Assert.That(detail.ScreenSpaceDrawQuad.AABBFloat.Left, Is.GreaterThan(option.ScreenSpaceDrawQuad.AABBFloat.Right));
                    Assert.That(detail.ScreenSpaceDrawQuad.Centre.Y, Is.EqualTo(option.ScreenSpaceDrawQuad.Centre.Y).Within(1));
                }

                click(option);
                if (exitImmediately)
                    screen.Exit();
            });
        }
    }

    [Test]
    public void TestReplayAttachmentOnBackgroundThread()
    {
        Score score = null!;
        Task attachment = null!;
        Task<Score> restored = null!;

        importLampBeatmapSet();
        AddStep("attach replay to imported score", () =>
        {
            var info = createScore(lampBeatmapSet.Beatmaps.First(), ScoreRank.A, stats((HitResult.Great, 1)));
            score = new Score { ScoreInfo = scoreManager.Import(info)!.Value.Detach() };
            score.Replay.Frames.Add(new BmsReplayFrame(1234, BmsAction.Key1));
            attachment = BmsReplayPatcher.AttachReplayAsync(scoreManager, Realm, score);
        });
        AddUntilStep("attachment completes", () => attachment.IsCompleted);
        AddStep("check background write", () => attachment.GetAwaiter().GetResult());
        AddAssert("detached score contains replay", () => score.ScoreInfo.Files.Single().Filename, () => Is.EqualTo(BmsReplayArchive.FILENAME));
        AddAssert("stored hash and file match detached score", () => Realm.Run(r =>
        {
            var stored = r.Find<ScoreInfo>(score.ScoreInfo.ID)!;
            return stored.Hash == score.ScoreInfo.Hash && stored.Files.Single().File.Hash == score.ScoreInfo.Files.Single().File.Hash;
        }));
        AddAssert("score hash matches archive", () => score.ScoreInfo.Hash, () => Is.EqualTo(BmsReplayArchive.ComputeHash(score)));
        AddStep("read stored replay", () => restored = Task.Run(() => scoreManager.GetScore(score.ScoreInfo)));
        AddUntilStep("replay read completes", () => restored.IsCompleted);
        AddAssert("replay and statistics survive attachment", () =>
        {
            var result = restored.GetAwaiter().GetResult();
            return result.Replay.Frames.Single().Time == 1234
                   && result.ScoreInfo.Statistics.GetValueOrDefault(HitResult.Great) == 1
                   && result.ScoreInfo.HitEvents.Count == 0;
        });
    }

    [Test]
    public void TestReplayRestoresMissingStoredBeatmapLink()
    {
        Score score = null!;
        ScoreInfo displayedScore = null!;
        Task attachment = null!;
        Task<Score> restored = null!;

        importLampBeatmapSet();
        AddStep("attach replay to local score", () =>
        {
            var info = createScore(lampBeatmapSet.Beatmaps.First(), ScoreRank.A, stats((HitResult.Great, 1)));
            score = new Score { ScoreInfo = scoreManager.Import(info)!.Value.Detach() };
            score.Replay.Frames.Add(new BmsReplayFrame(1234, BmsAction.Key1));
            attachment = BmsReplayPatcher.AttachReplayAsync(scoreManager, Realm, score);
        });
        AddUntilStep("attachment completes", () => attachment.IsCompleted);
        AddStep("remove stored beatmap link", () =>
        {
            attachment.GetAwaiter().GetResult();
            Realm.Write(r => r.Find<ScoreInfo>(score.ScoreInfo.ID)!.BeatmapInfo = null);
            var stored = scoreManager.Query(info => info.ID == score.ScoreInfo.ID)!;
            Assert.That(stored.BeatmapInfo, Is.Null);
            displayedScore = BmsLocalLeaderboardService.SelectScores([stored], stored.BeatmapHash, Constant.SHORT_NAME,
                null, LeaderboardSortMode.Score, lampBeatmapSet.Beatmaps.First()).Single();
            Assert.That(displayedScore.BeatmapInfo, Is.Not.Null);
        });
        AddStep("load replay through score manager", () => restored = Task.Run(() => scoreManager.GetScore(displayedScore)));
        AddUntilStep("replay read completes", () => restored.IsCompleted);
        AddStep("check resolved beatmap and input", () =>
        {
            var result = restored.GetAwaiter().GetResult();
            Assert.Multiple(() =>
            {
                Assert.That(BmsReplayPatcher.IsInstalled, Is.True);
                Assert.That(result, Is.Not.Null);
                Assert.That(result?.ScoreInfo.BeatmapInfo?.ID, Is.EqualTo(lampBeatmapSet.Beatmaps.First().ID));
                Assert.That(result?.Replay.Frames.Single().Time, Is.EqualTo(1234));
            });
        });
    }

    [Test]
    public void TestReplayLookupUsesRequestedScoreWhenInputsMatch()
    {
        Score first = null!;
        Score second = null!;
        Task attachment = null!;
        Task<Score> restored = null!;

        importLampBeatmapSet();
        AddStep("attach identical inputs to two scores", () =>
        {
            first = new Score
            {
                ScoreInfo = scoreManager.Import(createScore(lampBeatmapSet.Beatmaps[0], ScoreRank.A, stats((HitResult.Great, 1))))!.Value.Detach(),
            };
            second = new Score
            {
                ScoreInfo = scoreManager.Import(createScore(lampBeatmapSet.Beatmaps[1], ScoreRank.A, stats((HitResult.Great, 1))))!.Value.Detach(),
            };
            first.Replay.Frames.Add(new BmsReplayFrame(1234, BmsAction.Key1));
            second.Replay.Frames.Add(new BmsReplayFrame(1234, BmsAction.Key1));
            attachment = Task.WhenAll(BmsReplayPatcher.AttachReplayAsync(scoreManager, Realm, first),
                BmsReplayPatcher.AttachReplayAsync(scoreManager, Realm, second));
        });
        AddUntilStep("attachment completes", () => attachment.IsCompleted);
        AddStep("load the second score", () =>
        {
            attachment.GetAwaiter().GetResult();
            Assert.That(first.ScoreInfo.Hash, Is.EqualTo(second.ScoreInfo.Hash));
            restored = Task.Run(() => scoreManager.GetScore(second.ScoreInfo));
        });
        AddUntilStep("replay read completes", () => restored.IsCompleted);
        AddStep("check requested score identity", () =>
        {
            var result = restored.GetAwaiter().GetResult();
            Assert.Multiple(() =>
            {
                Assert.That(result?.ScoreInfo.ID, Is.EqualTo(second.ScoreInfo.ID));
                Assert.That(result?.ScoreInfo.BeatmapInfo?.ID, Is.EqualTo(second.ScoreInfo.BeatmapInfo!.ID));
            });
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TestReplayWithMissingBeatmapIsNotPresented(bool emptyHash)
    {
        Score score = null!;
        Task attachment = null!;
        Task<Score> restored = null!;

        importLampBeatmapSet();
        AddStep("attach replay to local score", () =>
        {
            var info = createScore(lampBeatmapSet.Beatmaps.First(), ScoreRank.A, stats((HitResult.Great, 1)));
            score = new Score { ScoreInfo = scoreManager.Import(info)!.Value.Detach() };
            score.Replay.Frames.Add(new BmsReplayFrame(1234, BmsAction.Key1));
            attachment = BmsReplayPatcher.AttachReplayAsync(scoreManager, Realm, score);
        });
        AddUntilStep("attachment completes", () => attachment.IsCompleted);
        AddStep("remove matching beatmap", () =>
        {
            attachment.GetAwaiter().GetResult();
            Realm.Write(r =>
            {
                var stored = r.Find<ScoreInfo>(score.ScoreInfo.ID)!;
                stored.BeatmapInfo = null;
                stored.BeatmapHash = emptyHash ? string.Empty : "unavailable-chart-hash";
            });
        });
        AddStep("load replay through score manager", () => restored = Task.Run(() => scoreManager.GetScore(score.ScoreInfo)));
        AddUntilStep("replay read completes", () => restored.IsCompleted);
        AddAssert("invalid score is not returned for presentation", () => restored.GetAwaiter().GetResult(), () => Is.Null);
    }

    [Test]
    public void TestRankUpdatesAfterImportAndDeletion()
    {
        ScoreInfo score = null!;
        BmsPanelLocalRankDisplay display = null!;

        importLampBeatmapSet();
        loadSongSelect();
        AddUntilStep("rank panel realised", () => rankDisplayFor(lampBeatmapSet.Beatmaps.First()) != null);
        AddStep("import new score", () =>
        {
            var beatmap = lampBeatmapSet.Beatmaps.First();
            display = rankDisplayFor(beatmap);
            score = scoreManager.Import(createScore(beatmap, ScoreRank.A, stats((HitResult.Perfect, 1), (HitResult.Ok, 1))))!.Value.Detach();
        });
        AddUntilStep("rank reflects new score", () => display.ChildrenOfType<UpdateableRank>().Single().Rank, () => Is.EqualTo(ScoreRank.A));
        AddAssert("rank layout sees the loaded rank", () => display.HasRank);
        AddStep("delete score", () => scoreManager.Delete([score]));
        AddUntilStep("rank clears after deletion", () => !display.HasRank);
        AddStep("release panel while query is pending", () =>
        {
            songSelect.Mods.Value = [new BmsModHideScratch()];
            display.Beatmap = null;
        });
        AddWaitStep("allow pending query to finish", 3);
        AddAssert("released panel stays clear", () => !display.HasRank);
    }

    [Test]
    public void TestLocalLeaderboardRefreshesStoredScores()
    {
        BmsBeatmapLeaderboardWedge leaderboard = null!;
        ScoreInfo score = null!;

        importLampBeatmapSet();
        loadSongSelect();
        AddStep("show local leaderboard", () =>
        {
            Add(leaderboard = new BmsBeatmapLeaderboardWedge
            {
                Scope = { BindTarget = new Bindable<BeatmapLeaderboardScope>(BeatmapLeaderboardScope.Local) },
            });
            leaderboard.Show();
        });
        AddUntilStep("empty leaderboard finishes loading", () => leaderboard.IsLoaded
            && leaderboard.ChildrenOfType<osu.Game.Graphics.UserInterface.LoadingLayer>().All(layer => layer.State.Value == osu.Framework.Graphics.Containers.Visibility.Hidden));
        AddStep("import score", () => score = scoreManager.Import(
            createScore(Beatmap.Value.BeatmapInfo, ScoreRank.A, stats((HitResult.Great, 1))))!.Value.Detach());
        AddUntilStep("new score appears", () => leaderboard.ChildrenOfType<BmsLeaderboardScore>().Any(row => row.Score.ID == score.ID));
        AddAssert("displayed score is detached", () => leaderboard.ChildrenOfType<BmsLeaderboardScore>().All(row => !row.Score.IsManaged));
        AddStep("suspend song select", () => songSelect.Push(new ResumeTestScreen()));
        AddUntilStep("child screen loaded", () => Stack.CurrentScreen is ResumeTestScreen { IsLoaded: true });
        AddStep("return to song select", () => Stack.Exit());
        AddUntilStep("score remains after selection reload", () => Stack.CurrentScreen == songSelect
            && leaderboard.ChildrenOfType<BmsLeaderboardScore>().Any(row => row.Score.ID == score.ID));
        AddStep("delete score", () => scoreManager.Delete([score]));
        AddUntilStep("deleted score disappears", () => !leaderboard.ChildrenOfType<BmsLeaderboardScore>().Any());
        AddStep("remove test leaderboard", () => Remove(leaderboard, true));
    }

    [Test]
    public void TestLocalScoresFollowAnInPlaceProfileChange()
    {
        var profile = new BmsModLr2();
        BmsBeatmapLeaderboardWedge leaderboard = null!;
        importLampBeatmapSet();
        loadSongSelect();
        AddStep("import scores for both presets and show filtered ranking", () =>
        {
            var beatmap = songSelect.Beatmap.Value.BeatmapInfo;
            var results = stats((HitResult.Perfect, 1), (HitResult.Ok, 1));
            Assert.That(scoreManager.Import(createScore(beatmap, ScoreRank.A, results, new BmsModLr2())), Is.Not.Null);
            Assert.That(scoreManager.Import(createScore(beatmap, ScoreRank.S, results, new BmsModLr2 { UseOriginal = { Value = true } })), Is.Not.Null);

            songSelect.Mods.Value = [profile];
            var header = songSelect.ChildrenOfType<BmsBeatmapDetailsArea.Header>().Single();
            header.Scope.BindTarget = new Bindable<BeatmapLeaderboardScope>(BeatmapLeaderboardScope.Local);
            header.FilterBySelectedMods.BindTarget = new BindableBool(true);
            header.Type.BindTarget = new Bindable<BmsBeatmapDetailsArea.Header.Selection>(BmsBeatmapDetailsArea.Header.Selection.Ranking);
        });
        AddUntilStep("ranking created", () => songSelect.ChildrenOfType<BmsBeatmapLeaderboardWedge>().Any());
        AddStep("capture ranking", () => leaderboard = songSelect.ChildrenOfType<BmsBeatmapLeaderboardWedge>().Single());
        AddUntilStep("compatibility score displayed", () => showsRank(ScoreRank.A));
        AddStep("switch preset without changing selected mods", () => ((BmsModLr2)songSelect.Mods.Value.Single()).UseOriginal.Value = true);
        AddUntilStep("original score displayed", () => showsRank(ScoreRank.S));

        bool showsRank(ScoreRank rank) => rankDisplayFor(songSelect.Beatmap.Value.BeatmapInfo)?.ChildrenOfType<UpdateableRank>().Single().Rank == rank
                                         && leaderboard.ChildrenOfType<BmsLeaderboardScore>().Select(row => row.Score.Rank).SequenceEqual([rank]);
    }

    [Test]
    public void TestLocalLeaderboardDiscardsStaleLoads()
    {
        ControlledLeaderboard leaderboard = null!;
        TaskCompletionSource<LeaderboardScores> oldRequest = null!;
        TaskCompletionSource<LeaderboardScores> newRequest = null!;
        ScoreInfo oldScore = null!;
        ScoreInfo newScore = null!;

        importLampBeatmapSet();
        loadSongSelect();
        AddStep("load leaderboard with delayed queries", () =>
        {
            oldScore = createScore(Beatmap.Value.BeatmapInfo, ScoreRank.A, stats((HitResult.Great, 1)));
            newScore = createScore(Beatmap.Value.BeatmapInfo, ScoreRank.S, stats((HitResult.Perfect, 1)), new BmsModHideScratch());
            Add(leaderboard = new ControlledLeaderboard
            {
                RelativeSizeAxes = Axes.Both,
                Scope = { BindTarget = new Bindable<BeatmapLeaderboardScope>(BeatmapLeaderboardScope.Local) },
                FilterBySelectedMods = { BindTarget = new BindableBool(true) },
            });
            leaderboard.Show();
        });
        AddUntilStep("first query pending without blocking updates", () => leaderboard.Requests.Count > 0);
        AddStep("change mods while query is pending", () =>
        {
            oldRequest = leaderboard.Requests.Last();
            SelectedMods.Value = [new BmsModHideScratch()];
        });
        AddUntilStep("new query pending", () => leaderboard.Requests.Last() != oldRequest);
        AddStep("complete current query", () =>
        {
            newRequest = leaderboard.Requests.Last();
            newRequest.SetResult(LeaderboardScores.Success([newScore], 1, 1, null));
        });
        AddUntilStep("current score shown", () => leaderboard.ChildrenOfType<BmsLeaderboardScore>().Any(row => row.Score.ID == newScore.ID));
        AddStep("complete obsolete query", () => oldRequest.SetResult(LeaderboardScores.Success([oldScore], 1, 1, null)));
        AddWaitStep("allow obsolete completion to run", 3);
        AddAssert("obsolete score is ignored", () => leaderboard.ChildrenOfType<BmsLeaderboardScore>().All(row => row.Score.ID == newScore.ID));
        AddStep("start another query", () => leaderboard.RefetchScores());
        AddUntilStep("another query pending", () => leaderboard.Requests.Last() != newRequest);
        AddStep("clear selection while query is pending", () =>
        {
            newRequest = leaderboard.Requests.Last();
            Beatmap.SetDefault();
            newRequest.SetResult(LeaderboardScores.Success([oldScore], 1, 1, null));
        });
        AddWaitStep("allow cleared query to finish", 3);
        AddAssert("empty selection stays empty", () => !leaderboard.ChildrenOfType<BmsLeaderboardScore>().Any());
        AddStep("remove test leaderboard", () => Remove(leaderboard, true));
    }

    private partial class ControlledLeaderboard : BmsBeatmapLeaderboardWedge
    {
        internal readonly List<TaskCompletionSource<LeaderboardScores>> Requests = [];

        protected override Task<LeaderboardScores> LoadLocalScoresAsync(LeaderboardCriteria criteria, CancellationToken token)
        {
            var request = new TaskCompletionSource<LeaderboardScores>(TaskCreationOptions.RunContinuationsAsynchronously);
            Requests.Add(request);
            return request.Task;
        }

        protected override void Dispose(bool isDisposing)
        {
            base.Dispose(isDisposing);
            foreach (var request in Requests)
                request.TrySetCanceled();
        }
    }
}
