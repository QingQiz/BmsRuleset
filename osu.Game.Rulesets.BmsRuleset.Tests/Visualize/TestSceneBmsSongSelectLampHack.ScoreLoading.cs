using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Database;
using osu.Game.Graphics.Sprites;
using osu.Game.Online.Leaderboards;
using osu.Game.Overlays;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.IO.Input;
using osu.Game.Rulesets.BmsRuleset.UI.SongSelect;
using osu.Game.Rulesets.BmsRuleset.UI.SongSelect.Components;
using osu.Game.Graphics.Cursor;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Play.Leaderboards;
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
