using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Rendering.Dummy;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Models;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Overlays;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Gauge;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.Icons;
using osu.Game.Rulesets.BmsRuleset.UI.Ranking;
using osu.Game.Rulesets.BmsRuleset.UI.Result;
using osu.Game.Rulesets.BmsRuleset.UI.Result.Course;
using osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens;
using osu.Game.Screens.Footer;
using osu.Game.Screens.Play.HUD;
using osu.Game.Screens.Ranking;
using osu.Game.Tests.Visual;
using osuTK;
using osuTK.Input;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Visualize;

[TestFixture]
public partial class TestSceneBmsResultScreenStatistics : OsuManualInputManagerTestScene
{
    private float? originalUIScale;

    [TearDownSteps]
    public void RestoreUIScale() => AddStep("restore UI scale", () =>
    {
        if (originalUIScale is not { } scale)
            return;

        Dependencies.Get<OsuConfigManager>().SetValue(OsuSetting.UIScale, scale);
        originalUIScale = null;
    });

    [TestCase(1280, 720, 0.8f, false)]
    [TestCase(1024, 768, 1f, true)]
    [TestCase(2560, 1080, 1.6f, false)]
    public void TestResultsIgnoreUIScale(int width, int height, float initialScale, bool keyboardBack)
    {
        TestBmsSoloResultsScreen screen = null!;
        OsuScreenStack stack = null!;
        ScreenStackFooter footer = null!;
        BmsCourseResultButton backButton = null!;
        ScalingContainer.ScalingDrawSizePreservingFillContainer scaling = null!;
        Container viewport = null!;
        Dictionary<Drawable, Quad> originalBounds = null!;
        OsuConfigManager config = null!;

        AddStep("load results with UI scaling", () =>
        {
            config = Dependencies.Get<OsuConfigManager>();
            originalUIScale = config.Get<float>(OsuSetting.UIScale);
            config.SetValue(OsuSetting.UIScale, initialScale);
            InputManager.MoveMouseTo(new Vector2(-100));
            stack = new OsuScreenStack { RelativeSizeAxes = Axes.Both };
            var backReceptor = new ScreenFooter.BackReceptor();
            Child = viewport = new Container
            {
                Size = new Vector2(width, height),
                Scale = new Vector2(Math.Min(Content.DrawWidth / width, Content.DrawHeight / height)),
                Child = scaling = new ScalingContainer.ScalingDrawSizePreservingFillContainer(true)
                {
                    Children =
                    [
                        backReceptor,
                        stack,
                        new PopoverContainer
                        {
                            RelativeSizeAxes = Axes.Both,
                            Child = footer = new ScreenStackFooter(stack, backReceptor)
                            {
                                BackButtonPressed = () =>
                                {
                                    if (!((OsuScreen)stack.CurrentScreen).OnBackButton())
                                        stack.Exit();
                                },
                            },
                        },
                    ],
                },
            };
            stack.Push(screen = new TestBmsSoloResultsScreen(createScore()));
        });
        AddUntilStep("charts loaded", () => screen.IsLoaded && ChartsFitViewport(screen));
        AddAssert("global back button hidden", () => screen.FooterContent.Value.Mode == ScreenFooterContent.FooterMode.None && footer.BackButton.State.Value == Visibility.Hidden);
        AddStep("find local back button", () => backButton = screen.BottomPanel.ChildrenOfType<BmsCourseResultButton>().Single());
        AddAssert("return to song select label shown", () => backButton.ChildrenOfType<OsuSpriteText>().Single().Text.ToString(),
            () => Is.EqualTo("Return to song select"));
        AddUntilStep("return label fits text segment", () => backButton.ChildrenOfType<OsuSpriteText>().Single().DrawWidth + 24 <= backButton.TextLayer.DrawWidth);
        AddUntilStep("initial UI scale applied", () => Math.Abs(scaling.Scale.X - initialScale) < 0.0001f);
        AddUntilStep("controls retain the 0.8x design height", () =>
        {
            var game = Dependencies.Get<OsuGame>();
            var target = game?.ScalingContainerTargetDrawSize ?? new Vector2(1024, 768);
            var expectedHeight = TwoLayerButton.SIZE_EXTENDED.Y * 0.8f * Math.Min(width / target.X, height / target.Y);
            var expectedBounds = viewport.ToScreenSpace(new RectangleF(0, height - expectedHeight, width, expectedHeight));
            return screen.BottomPanel.ScreenSpaceDrawQuad.AlmostEquals(expectedBounds);
        });
        AddStep("record result layout", () => originalBounds = screen.ChildrenOfType<Drawable>()
            .Where(drawable => drawable is BmsResultOverview or BmsResultProfileSelector or BmsGaugeHistoryGraph or BmsTimelineStatistic
                or BmsHitScatterStatistic or BmsHitOffsetStatistic || drawable == screen.BottomPanel || drawable == backButton)
            .ToDictionary(drawable => drawable, drawable => drawable.ScreenSpaceDrawQuad));

        foreach (var scale in new[] { 0.8f, 1f, 1.6f, 0.8f })
        {
            AddStep($"set UI scale to {scale}", () => config.SetValue(OsuSetting.UIScale, scale));
            AddUntilStep("layout stays fixed during scaling", () =>
            {
                Assert.That(originalBounds.Where(pair => !pair.Key.ScreenSpaceDrawQuad.AlmostEquals(pair.Value))
                    .Select(pair => $"{pair.Key.GetType().Name}: expected {pair.Value}, actual {pair.Key.ScreenSpaceDrawQuad}").ToArray(), Is.Empty);
                return Math.Abs(scaling.Scale.X - scale) < 0.0001f;
            });
            AddAssert("charts still fit", () => ChartsFitViewport(screen));
            AddStep("hover local back button", () => InputManager.MoveMouseTo(backButton));
            AddUntilStep("back button reaches hover width", () => Math.Abs(backButton.Width - BmsCourseResultButton.ExpandedWidth) < 0.05f);
            AddAssert("back button does not overlap actions", () => screen.BottomPanel.ChildrenOfType<ReplayDownloadButton>()
                .Cast<Drawable>().Concat(screen.BottomPanel.ChildrenOfType<CollectionButton>()).Concat(screen.BottomPanel.ChildrenOfType<FavouriteButton>())
                .All(button => button.ScreenSpaceDrawQuad.AABBFloat.Left > backButton.ScreenSpaceDrawQuad.AABBFloat.Right));
            AddStep("leave local back button", () => InputManager.MoveMouseTo(new Vector2(-100)));
            AddUntilStep("back button returns to resting size", () => backButton.ScreenSpaceDrawQuad.AlmostEquals(originalBounds[backButton]));
            AddAssert("result leaves global scale unchanged", () => config.Get<float>(OsuSetting.UIScale), () => Is.EqualTo(scale));
            AddStep("expand offset by pointer", () =>
            {
                InputManager.MoveMouseTo(originalBounds[screen.ChildrenOfType<BmsHitOffsetStatistic>().Single()].Centre);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("offset expanded", () => screen.ChildrenOfType<BmsHitOffsetStatistic>().Single()
                .ChildrenOfType<SpriteText>().Any(text => text.Text.ToString() == "Scratch"));
            AddStep("collapse offset by pointer", () =>
            {
                InputManager.MoveMouseTo(originalBounds[screen.ChildrenOfType<BmsHitOffsetStatistic>().Single()].Centre);
                InputManager.Click(MouseButton.Left);
            });
            AddUntilStep("layout restored after collapse", () => originalBounds.All(pair => pair.Key.ScreenSpaceDrawQuad.AlmostEquals(pair.Value)));
        }

        AddStep(keyboardBack ? "return with escape" : "return with local back button", () =>
        {
            if (keyboardBack)
                InputManager.Key(Key.Escape);
            else
            {
                InputManager.MoveMouseTo(backButton);
                InputManager.Click(MouseButton.Left);
            }
        });
        AddUntilStep("results exited", () => stack.CurrentScreen != screen);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TestNativeEntryReplacedBeforeLoading(bool gameplayRequest)
    {
        ResultsScreen original = null!;
        BmsResultsScreen screen = null!;
        ScoreInfo score = null!;
        var hitCount = 0;

        AddStep("push through native entry", () =>
        {
            score = createScore();
            hitCount = score.HitEvents.Count;
            var stack = new OsuScreenStack { RelativeSizeAxes = Axes.Both };
            Child = stack;
            original = gameplayRequest
                ? new BmsResultsScreenRequest(new BmsResultsScreen(score) { AllowWatchingReplay = false })
                : new SoloResultsScreen(score) { AllowWatchingReplay = false };
            stack.Push(original);
            screen = (BmsResultsScreen)stack.CurrentScreen;
        });
        AddUntilStep("owned result has loaded charts", () => screen.IsLoaded && screen.ChildrenOfType<BmsHitOffsetStatistic>().Any());
        AddAssert("native screen never loaded", () => !original.IsLoaded);
        AddAssert("native score list never created", () => screen.ChildrenOfType<ScorePanelList>(), () => Is.Empty);
        AddAssert("score and hit events survive replacement", () => ReferenceEquals(screen.Score, score) && score.HitEvents.Count == hitCount);
        AddStep("exit result", () => screen.Exit());
        AddUntilStep("hit events released on exit", () => score.HitEvents, () => Is.Empty);
    }

    [Test]
    public void TestOriginalManiaInBmsPreview()
    {
        PopoverContainer popovers = null!;
        BmsResultProfileSelector selector = null!;
        AddStep("preview BMS from an osu!mania score", () =>
        {
            var saved = createScore();
            saved.Mods = [new BmsModNoMine(), new BmsModManiaProfile { OverallDifficulty = { Value = 6.3f } }];
            var preview = new ScoreInfo(saved.BeatmapInfo, saved.Ruleset) { Mods = [new BmsModNoMine()] };
            selector = new BmsResultProfileSelector(saved, preview);
            Child = popovers = new PopoverContainer
            {
                RelativeSizeAxes = Axes.Both,
                Child = new BmsResultModDisplay(preview, selector: selector)
                {
                    Anchor = Anchor.Centre, Origin = Anchor.Centre, RelativeSizeAxes = Axes.None, Size = new Vector2(340, 24),
                },
            };
        });
        AddUntilStep("short caption fits tightly beside the mods", () =>
        {
            var label = selector.ChildrenOfType<OsuSpriteText>().Single();
            var mods = popovers.ChildrenOfType<ModDisplay>().Single().ScreenSpaceDrawQuad.AABBFloat;
            var button = selector.ScreenSpaceDrawQuad.AABBFloat;
            return label.Text.ToString() == BmsStrings.ResultSimulatedProfile(BmsStrings.ResultProfileBms).ToString()
                   && selector.DrawWidth - label.DrawWidth < 60
                   && button.Left > mods.Right && button.Left - mods.Right < button.Height;
        });
        AddStep("open selector", () =>
        {
            InputManager.MoveMouseTo(selector);
            InputManager.Click(MouseButton.Left);
        });
        AddUntilStep("original has only its name and original score marker", () =>
        {
            var original = popovers.CurrentPopover?.ChildrenOfType<OsuAnimatedButton>()
                .SingleOrDefault(row => row.ChildrenOfType<SpriteText>().Any(t => t.Text.Equals(BmsStrings.ResultOriginal)));
            return original != null && string.IsNullOrEmpty(original.TooltipText.ToString())
                                    && original.ChildrenOfType<SpriteText>().Select(t => t.Text.ToString())
                                        .SequenceEqual([BmsStrings.ModManiaProfileName.ToString(), BmsStrings.ResultOriginal.ToString()]);
        });
    }

    [TestCase(1280, 720)]
    [TestCase(1024, 600)]
    [TestCase(1600, 900)]
    public void TestStatisticsFitViewportAndStayOpen(int width, int height)
    {
        TestBmsSoloResultsScreen screen = null!;
        Dictionary<MarqueeContainer, float> metadataPositions = null!;
        AddStep("load sized results screen", () =>
        {
            var stack = new OsuScreenStack
            {
                RelativeSizeAxes = Axes.None,
                Size = new Vector2(width, height),
                Scale = new Vector2(Math.Min(Content.DrawWidth / width, Content.DrawHeight / height)),
            };
            Child = stack;
            var score = createScore();
            score.Mods =
            [
                .. score.Mods, new BmsModNoMine(), new BmsModMirror(), new BmsModConstant(), new BmsModBackgroundKeysound(),
            ];
            stack.Push(screen = new TestBmsSoloResultsScreen(score));
        });
        AddUntilStep("all charts loaded automatically", () => screen.IsLoaded
                                                              && screen.ChildrenOfType<BmsHitOffsetStatistic>().Any()
                                                              && screen.ChildrenOfType<BmsStatisticsPanel>().Single().State.Value == Visibility.Visible);
        AddUntilStep("all charts fit viewport", () => ChartsFitViewport(screen));
        AddUntilStep("result overview fills left column", () => OverviewFitsViewport(screen));
        AddAssert("native score list absent", () => screen.ChildrenOfType<ScorePanelList>(), () => Is.Empty);
        AddAssert("solo header uses the local difficulty icon", () => screen.ChildrenOfType<BmsResultModDisplay>().Single()
            .ChildrenOfType<BmsResultDifficultyIcon>().Single(icon => icon.ShowTooltip).ChildrenOfType<BmsRulesetIcon>().Any());
        AddAssert("long mod list leaves room for the profile button", () =>
        {
            var overview = screen.ChildrenOfType<BmsResultOverview>().Single();
            var mods = overview.ChildrenOfType<ModDisplay>().Single().ScreenSpaceDrawQuad.AABBFloat;
            var button = overview.ChildrenOfType<BmsResultProfileSelector>().Single().ScreenSpaceDrawQuad.AABBFloat;
            var bounds = overview.ScreenSpaceDrawQuad.AABBFloat;
            return mods.Right < button.Left && button.Right <= bounds.Right && Math.Abs(button.Centre.Y - mods.Centre.Y) < 1
                   && button.Height >= 20 * bounds.Width / overview.DrawWidth;
        });
        AddAssert("rank text fits inside rating circle", () =>
        {
            var circle = screen.ChildrenOfType<BmsResultOverview>().Single().ChildrenOfType<BmsAccuracyCircle>().Single();
            var text = circle.ChildrenOfType<GlowingSpriteText>().Single().ScreenSpaceDrawQuad.AABBFloat;
            var bounds = circle.ScreenSpaceDrawQuad.AABBFloat;
            return text.Width < bounds.Width * 0.8f && text.Height < bounds.Height * 0.8f;
        });
        AddAssert("rank composition fills the narrowed column", () =>
        {
            var overview = screen.ChildrenOfType<BmsResultOverview>().Single();
            var circle = overview.ChildrenOfType<BmsAccuracyCircle>().Single().ScreenSpaceDrawQuad.AABBFloat;
            return circle.Width >= overview.ScreenSpaceDrawQuad.AABBFloat.Width * 0.6f;
        });
        AddStep("record metadata positions", () => metadataPositions = screen.ChildrenOfType<BmsResultOverview>().Single()
            .ChildrenOfType<MarqueeContainer>().ToDictionary(row => row, row => row.ChildrenOfType<FillFlowContainer>().Single().X));
        AddAssert("banner contains title artist and difficulty only", () => metadataPositions.Keys
            .Select(row => row.ChildrenOfType<SpriteText>().First().Text.ToString()),
            () => Is.EqualTo(new[] { "BMS Result Showcase", "visual-test artist", "[7K Hyper]" }));
        AddUntilStep("short metadata centres and long metadata scrolls", () => metadataPositions.All(pair =>
        {
            var row = pair.Key;
            var text = row.ChildrenOfType<SpriteText>().First();
            if (text.DrawWidth > row.DrawWidth)
                return !text.Truncate && Math.Abs(row.ChildrenOfType<FillFlowContainer>().Single().X - pair.Value) > 1;

            return Math.Abs(text.ScreenSpaceDrawQuad.AABBFloat.Centre.X - row.ScreenSpaceDrawQuad.AABBFloat.Centre.X) < 1;
        }));
        AddAssert("overview text stays within its cells", () => screen.ChildrenOfType<CompositeDrawable>()
            .Where(cell => cell is BmsResultFittedText or BmsResultTextGroup).All(cell =>
            {
                var bounds = cell.ScreenSpaceDrawQuad.AABBFloat;
                return cell.ChildrenOfType<SpriteText>().All(text =>
                {
                    var textBounds = text.ScreenSpaceDrawQuad.AABBFloat;
                    return textBounds.Left >= bounds.Left - 1 && textBounds.Right <= bounds.Right + 1
                                                              && textBounds.Top >= bounds.Top - 1 && textBounds.Bottom <= bounds.Bottom + 1;
                });
            }));
        AddAssert("judgement counts have a gap after the bars", () => screen.ChildrenOfType<BmsResultJudgementRow>().All(row =>
        {
            var bar = row.ChildrenOfType<BmsResultBar>().Single();
            var count = row.ChildrenOfType<SpriteText>().Last();
            var gap = count.ScreenSpaceDrawQuad.AABBFloat.Left - bar.ScreenSpaceDrawQuad.AABBFloat.Right;
            return gap >= 12 * row.ScreenSpaceDrawQuad.AABBFloat.Width / row.DrawWidth;
        }));
        AddAssert("judgement bars stay inside their rows", () => screen.ChildrenOfType<BmsResultJudgementRow>().All(row =>
        {
            var bar = row.ChildrenOfType<BmsResultBar>().Single().ScreenSpaceDrawQuad.AABBFloat;
            var bounds = row.ScreenSpaceDrawQuad.AABBFloat;
            return bar.Top > bounds.Top && bar.Bottom < bounds.Bottom;
        }));
        AddAssert("fast slow sits between combo and judgements", () =>
        {
            var balance = screen.ChildrenOfType<BmsResultFastSlow>().Single().ScreenSpaceDrawQuad.AABBFloat;
            var combo = screen.ChildrenOfType<GridContainer>().Single(container => container.Name == "Result combo").ScreenSpaceDrawQuad.AABBFloat;
            var judgements = screen.ChildrenOfType<BmsResultJudgementRow>().First().ScreenSpaceDrawQuad.AABBFloat;
            return balance.Top > combo.Bottom && balance.Bottom < judgements.Top;
        });
        AddAssert("fast slow marker stays at the bar midpoint", () =>
        {
            var balance = screen.ChildrenOfType<BmsResultFastSlow>().Single();
            var bar = balance.ChildrenOfType<CircularContainer>().Single().ScreenSpaceDrawQuad.AABBFloat;
            var marker = balance.ChildrenOfType<Box>().Single(box => box.Name == "Fast slow midpoint").ScreenSpaceDrawQuad.AABBFloat;
            return Math.Abs(marker.Centre.X - bar.Centre.X) < 1 && marker.Top < bar.Top && marker.Bottom > bar.Bottom;
        });
        AddAssert("fast slow numbers align with the bar centre", () =>
        {
            var balance = screen.ChildrenOfType<BmsResultFastSlow>().Single();
            var bar = balance.ChildrenOfType<CircularContainer>().Single().ScreenSpaceDrawQuad.AABBFloat;
            return balance.ChildrenOfType<BmsResultFittedText>().Where(text => text.Name is "Fast count" or "Slow count")
                .All(text => Math.Abs(text.ChildrenOfType<SpriteText>().Single().ScreenSpaceDrawQuad.AABBFloat.Centre.Y - bar.Centre.Y) < 1);
        });
        AddAssert("gauge and timeline share a row", () =>
        {
            var gauge = screen.ChildrenOfType<BmsGaugeHistoryGraph>().Single().ScreenSpaceDrawQuad.AABBFloat;
            var timeline = screen.ChildrenOfType<BmsTimelineStatistic>().Single().ScreenSpaceDrawQuad.AABBFloat;
            return Math.Abs(gauge.Top - timeline.Top) < 1 && gauge.Right < timeline.Left;
        });
        AddAssert("scatter and offset each occupy a full row", () => ChartsUseExpectedRows(screen));
        AddAssert("timing filters align with the chart titles at the right edge", () =>
        {
            var grid = screen.ChildrenOfType<BmsResultStatisticsGrid>().Single();
            var titles = grid.ChildrenOfType<SpriteText>().Where(text => text.Text.Equals(BmsStrings.HitScatter) || text.Text.Equals(BmsStrings.HitOffset))
                .Select(text => text.ScreenSpaceDrawQuad.AABBFloat).OrderBy(bounds => bounds.Top).ToArray();
            var filters = grid.ChildrenOfType<BmsResultTimingFilter>().Select(filter => filter.ScreenSpaceDrawQuad.AABBFloat)
                .OrderBy(bounds => bounds.Top).ToArray();
            var charts = new Drawable[] { grid.ChildrenOfType<BmsHitScatterStatistic>().Single(), grid.ChildrenOfType<BmsHitOffsetStatistic>().Single() };
            if (titles.Length != 2 || filters.Length != 2)
                return false;

            return charts.Select((chart, index) =>
            {
                var bounds = chart.ScreenSpaceDrawQuad.AABBFloat;
                var title = titles[index];
                var filter = filters[index];
                return Math.Abs(title.Centre.Y - filter.Centre.Y) < 1 && title.Right < filter.Left
                                                      && Math.Abs(title.Left - bounds.Left) < 1 && Math.Abs(filter.Right - bounds.Right) < 1;
            }).All(aligned => aligned);
        });
        AddAssert("both timing types start visible and both buttons are lit", () =>
        {
            var filters = screen.ChildrenOfType<BmsResultTimingFilter>().ToArray();
            return filters.Length == 2 && filters.All(filter => filter.ShowPresses && filter.ShowReleases
                                                                       && filter.Children.All(button => button.IconColour.A == 1));
        });
        AddStep("hide press timing on both charts", () =>
        {
            foreach (var filter in screen.ChildrenOfType<BmsResultTimingFilterButton>().Where(button => button.Name == "Press timing filter"))
            {
                InputManager.MoveMouseTo(filter);
                InputManager.Click(MouseButton.Left);
            }
        });
        AddUntilStep("both charts display the selected subset without expanding", () =>
        {
            var filters = screen.ChildrenOfType<BmsResultTimingFilter>();
            var scatterLabels = screen.ChildrenOfType<BmsHitScatterStatistic>().Single().ChildrenOfType<SpriteText>();
            var offsetLabels = screen.ChildrenOfType<BmsHitOffsetStatistic>().Single().ChildrenOfType<SpriteText>();
            return ChartsFitViewport(screen) && filters.All(filter => filter.ShowReleases && !filter.ShowPresses)
                                 && scatterLabels.Any(text => text.Text.Equals(BmsStrings.HitCount(0)))
                                 && offsetLabels.Any(text => text.Text.Equals(BmsStrings.HitCount(0)));
        });
        AddAssert("native tags absent", () => screen.ChildrenOfType<UserTagControl>(), () => Is.Empty);
        AddAssert("chart labels fit their cells", () => screen.ChildrenOfType<BmsResultStatisticsGrid>().Single()
            .ChildrenOfType<SpriteText>().Where(text =>
            {
                var cell = text.Parent;
                while (cell != null && cell is not IBmsResultStatistic)
                    cell = cell.Parent;
                if (cell == null)
                    return false;

                var textBounds = text.ScreenSpaceDrawQuad.AABBFloat;
                var cellBounds = cell.ScreenSpaceDrawQuad.AABBFloat;
                return textBounds.Left < cellBounds.Left - 1 || textBounds.Right > cellBounds.Right + 1
                                                           || textBounds.Top < cellBounds.Top - 1 || textBounds.Bottom > cellBounds.Bottom + 1;
            }).Select(text => text.Text.ToString()).ToArray(), () => Is.Empty);
        AddAssert("offset tick labels do not overlap", () =>
        {
            var labels = screen.ChildrenOfType<Container>().Single(container => container.Name == "Hit offset axis")
                .ChildrenOfType<SpriteText>().Where(text => text.IsPresent)
                .Select(text => text.ScreenSpaceDrawQuad.AABBFloat).OrderBy(bounds => bounds.Left).ToArray();
            return labels.Zip(labels.Skip(1)).All(pair => pair.First.Right < pair.Second.Left);
        });
        AddStep("click result overview", () =>
        {
            InputManager.MoveMouseTo(screen.ChildrenOfType<BmsResultOverview>().Single());
            InputManager.Click(MouseButton.Left);
        });
        AddAssert("score click keeps statistics open", () => screen.ChildrenOfType<BmsStatisticsPanel>().Single().State.Value == Visibility.Visible);
        AddStep("press enter", () => InputManager.Key(Key.Enter));
        AddAssert("enter keeps statistics open", () => screen.ChildrenOfType<BmsStatisticsPanel>().Single().State.Value == Visibility.Visible);
        AddAssert("back does not consume a statistics collapse", () => screen.OnBackButton(), () => Is.False);
        AddStep("expand per-key offset charts", () =>
        {
            var offset = screen.ChildrenOfType<BmsHitOffsetStatistic>().Single();
            InputManager.MoveMouseTo(offset);
            InputManager.Click(MouseButton.Left);
        });
        AddUntilStep("per-key rows expanded", () => screen.ChildrenOfType<BmsHitOffsetStatistic>().Single().ChildrenOfType<SpriteText>().Any(text => text.Text.ToString() == "Scratch"));
        AddUntilStep("expanded charts can scroll", () => screen.ChildrenOfType<BmsResultStatisticsGrid>().Single()
            .ChildrenOfType<OsuScrollContainer>().Single().ScrollableExtent > 0);
    }

    internal static bool ChartsFitViewport(Drawable screen)
    {
        var grid = screen.ChildrenOfType<BmsResultStatisticsGrid>().SingleOrDefault(drawable => drawable.IsPresent && drawable.FindClosestParent<BmsStatisticsPanel>()!.State.Value == Visibility.Visible);
        if (grid == null)
            return false;

        var bounds = grid.ScreenSpaceDrawQuad.AABBFloat;
        var charts = grid.ChildrenOfType<Drawable>().Where(drawable => drawable is BmsGaugeHistoryGraph or BmsTimelineStatistic or BmsHitScatterStatistic or BmsHitOffsetStatistic).ToArray();
        return charts.Length == 4 && charts.All(chart =>
        {
            var chartBounds = chart.ScreenSpaceDrawQuad.AABBFloat;
            return chartBounds.Top >= bounds.Top && chartBounds.Bottom <= bounds.Bottom + 1
                                                 && chartBounds.Left >= bounds.Left && chartBounds.Right <= bounds.Right + 1
                                                 && chartBounds.Height > (chart is BmsHitOffsetStatistic ? 50 : 80);
        }) && grid.ChildrenOfType<OsuScrollContainer>().Single().ScrollableExtent < 1;
    }

    internal static bool OverviewFitsViewport(BmsResultsScreen screen)
    {
        var overview = screen.ChildrenOfType<BmsResultOverview>().SingleOrDefault();
        var grid = screen.ChildrenOfType<BmsResultStatisticsGrid>().SingleOrDefault();
        if (overview == null || grid == null || overview.DrawColourInfo.Colour.TopLeft.Alpha < 0.99f)
            return false;

        var bounds = overview.ScreenSpaceDrawQuad.AABBFloat;
        var screenBounds = screen.ScreenSpaceDrawQuad.AABBFloat;
        var chartBounds = grid.ScreenSpaceDrawQuad.AABBFloat;
        return bounds.Left >= screenBounds.Left && bounds.Right <= chartBounds.Left
                                                && chartBounds.Left - bounds.Right < 10
                                                && Math.Abs(bounds.Top - chartBounds.Top) < 1 && Math.Abs(bounds.Bottom - chartBounds.Bottom) < 1
                                                && bounds.Top >= screenBounds.Top && bounds.Bottom <= screenBounds.Bottom;
    }

    internal static bool ChartsUseExpectedRows(Drawable screen)
    {
        var grid = screen.ChildrenOfType<BmsResultStatisticsGrid>().Single(drawable => drawable.IsPresent
                                                                                       && drawable.FindClosestParent<BmsStatisticsPanel>()!.State.Value == Visibility.Visible);
        var gauge = grid.ChildrenOfType<BmsGaugeHistoryGraph>().Single().ScreenSpaceDrawQuad.AABBFloat;
        var timeline = grid.ChildrenOfType<BmsTimelineStatistic>().Single().ScreenSpaceDrawQuad.AABBFloat;
        var scatter = grid.ChildrenOfType<BmsHitScatterStatistic>().Single().ScreenSpaceDrawQuad.AABBFloat;
        var offset = grid.ChildrenOfType<BmsHitOffsetStatistic>().Single().ScreenSpaceDrawQuad.AABBFloat;

        return Math.Abs(gauge.Top - timeline.Top) < 1 && gauge.Right < timeline.Left
                                                      && scatter.Top > Math.Max(gauge.Bottom, timeline.Bottom) && offset.Top > scatter.Bottom
                                                      && Math.Abs(scatter.Left - gauge.Left) < 1 && Math.Abs(scatter.Right - timeline.Right) < 1
                                                      && Math.Abs(offset.Left - scatter.Left) < 1 && Math.Abs(offset.Right - scatter.Right) < 1
                                                      && scatter.Height > offset.Height;
    }

    [Test]
    public void TestFastSlowMatchesTimelineTimingEvents()
    {
        BmsResultFastSlow balance = null!;
        var hitEvents = new List<HitEvent>
        {
            new(-15, 1, HitResult.Perfect, new BmsNote(), null, null),
            new(-70, 1, HitResult.Good, new BmsNote(), null, null),
            new(35, 1, HitResult.Great, new BmsNote(), null, null),
            new(0, 1, HitResult.Perfect, new BmsNote(), null, null),
            new(-200, 1, HitResult.Miss, new BmsNote(), null, null),
            new(200, 1, HitResult.Miss, new BmsNote(), null, null),
            new(12, 1, HitResult.LargeBonus, new BmsNote(), null, null),
            new(-5, 1, HitResult.Perfect, new BmsLandmine(), null, null),
            new(12, 1, HitResult.Great, new HitObject(), null, null),
        };
        AddStep("load timing balance", () => Child = new Container
        {
            Size = new Vector2(320, 40),
            Child = balance = new BmsResultFastSlow(BmsGameplayProfile.INSTANCE, hitEvents),
        });
        AddUntilStep("timing balance loaded", () => balance.IsLoaded);
        AddAssert("only directional BMS hits are counted", () => (balance.FastCount, balance.SlowCount), () => Is.EqualTo((2, 1)));
        AddAssert("ratio uses fast and slow hits", () => balance.FastProportion, () => Is.EqualTo(2.0 / 3));
        AddAssert("counts match timeline categories", () =>
        {
            var timeline = BmsTimelineStatistic.CreateData(BmsGameplayProfile.INSTANCE, new BmsBeatmap(), hitEvents, hitEvents).FastSlow;
            return timeline.Categories.Single(category => category.Label == BmsStrings.Fast).Buckets.Sum() == balance.FastCount
                && timeline.Categories.Single(category => category.Label == BmsStrings.Slow).Buckets.Sum() == balance.SlowCount;
        });
    }

    [TestCase(0, 0)]
    [TestCase(7, 0)]
    [TestCase(0, 7)]
    public void TestFastSlowEmptyAndOneSidedScores(int fast, int slow)
    {
        BmsResultFastSlow balance = null!;
        AddStep("load timing balance", () => Child = new Container
        {
            Size = new Vector2(320, 40),
            Child = balance = new BmsResultFastSlow(BmsGameplayProfile.INSTANCE, Enumerable.Repeat(-10, fast).Concat(Enumerable.Repeat(10, slow))
                .Select(offset => new HitEvent(offset, 1, HitResult.Perfect, new BmsNote(), null, null)).ToArray()),
        });
        AddUntilStep("timing balance loaded", () => balance.IsLoaded);
        AddAssert("counts remain exact", () => (balance.FastCount, balance.SlowCount), () => Is.EqualTo((fast, slow)));
        AddAssert("ratio remains valid", () => balance.FastProportion, () => Is.EqualTo(fast > 0 ? 1 : 0));
        AddAssert("empty scores have no coloured fill", () => fast + slow > 0 || balance.ChildrenOfType<CircularContainer>().Single()
            .ChildrenOfType<Box>().Where(box => box.Alpha == 1).All(box => box.DrawWidth == 0));
    }

    [Test]
    public void TestSmallResultBarFillKeepsTrackCurvature()
    {
        BmsResultBar bar = null!;
        AddStep("load a small nonzero bar", () => Child = bar = new BmsResultBar(0.01, osuTK.Graphics.Color4.Cyan)
        {
            RelativeSizeAxes = Axes.None,
            Size = new Vector2(200, 16),
        });
        AddUntilStep("small fill retains a full round cap", () => bar.IsLoaded
            && bar.ChildrenOfType<CircularContainer>().Single(container => container.Name == "Bar fill shape").DrawWidth == 16);
        AddAssert("only the proportional part of the cap is revealed", () =>
            bar.ChildrenOfType<Container>().Single(container => container.Name == "Bar fill reveal").DrawWidth,
            () => Is.EqualTo(2));
        AddStep("resize the bar", () => bar.Size = new Vector2(400, 24));
        AddUntilStep("cap follows the new track height", () =>
            bar.ChildrenOfType<CircularContainer>().Single(container => container.Name == "Bar fill shape").DrawWidth == 24);
        AddAssert("reveal follows the new proportional width", () =>
            bar.ChildrenOfType<Container>().Single(container => container.Name == "Bar fill reveal").DrawWidth,
            () => Is.EqualTo(4));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TestOverviewWithoutReplay(bool empty)
    {
        BmsResultsScreen screen = null!;
        AddStep("load result without replay events", () =>
        {
            var score = createScore();
            score.HitEvents.Clear();
            if (empty)
            {
                score.Statistics.Clear();
                score.MaximumStatistics.Clear();
                score.Accuracy = 0;
            }

            var stack = new OsuScreenStack { RelativeSizeAxes = Axes.Both };
            Child = stack;
            stack.Push(screen = new BmsResultsScreen(score));
        });
        AddUntilStep("summary visible without replay", () => screen.ChildrenOfType<BmsResultJudgementRow>().Count() == 6);
        AddUntilStep("statistics replaced with replay prompt", () => screen.ChildrenOfType<BmsStatisticsPanel>().Single()
            .ChildrenOfType<ReplayDownloadButton>().Any());
        AddAssert("simulation requires a replay", () =>
        {
            var selector = screen.ChildrenOfType<BmsResultProfileSelector>().Single();
            return !selector.Enabled.Value && selector.TooltipText.Equals(BmsStrings.ResultSimulationRequiresReplay);
        });
        AddAssert("all progress bars remain valid", () => screen.ChildrenOfType<BmsResultBar>().All(bar => double.IsFinite(bar.Proportion)
                                                                                                           && bar.Proportion >= 0 && bar.Proportion <= 1));
        AddAssert("empty score bars stay empty", () => !empty || screen.ChildrenOfType<BmsResultBar>().All(bar => bar.Proportion == 0));
    }

    private ScoreInfo createScore()
    {
        var beatmap = Beatmap.Value.BeatmapInfo;
        var ruleset = new BmsRuleset().RulesetInfo;

        beatmap.Ruleset = ruleset;
        beatmap.DifficultyName = "[7K Hyper]";
        beatmap.StarRating = 7.42;
        beatmap.Hash = "bms-result-showcase";
        var metadata = new BeatmapMetadata(new RealmUser { Username = "mapper" })
        {
            Title = "BMS Result Showcase",
            TitleUnicode = "BMS Result Showcase",
            Artist = "visual-test artist",
            ArtistUnicode = "visual-test artist",
        };

        beatmap.Metadata = metadata;

        beatmap.BeatmapSet = null;

        var score = new ScoreInfo
        {
            User = new APIUser
            {
                Id = 2,
                Username = "bms-test",
            },
            BeatmapInfo = beatmap,
            BeatmapHash = beatmap.Hash,
            Ruleset = ruleset,
            Rank = ScoreRank.A,
            TotalScore = 813197,
            TotalScoreWithoutMods = 813197,
            Accuracy = 0.813197,
            MaxCombo = 653,
            Mods =
            [
                new BmsModAutoGauge(),
                new BmsModHardGauge(),
            ],
            HitEvents = createGaugeHitEvents(),
            Statistics = new Dictionary<HitResult, int>
            {
                [HitResult.Perfect] = 621,
                [HitResult.Great] = 300,
                [HitResult.Good] = 41,
                [HitResult.Ok] = 12,
                [HitResult.Meh] = 8,
                [HitResult.Miss] = 3,
            },
            MaximumStatistics =
            {
                [HitResult.Perfect] = 985,
            },
        };

        return score;
    }

    private List<HitEvent> createGaugeHitEvents()
    {
        // 1000 hit events with normally-distributed offsets (mean 0, std 50ms) — a natural bell
        // that fills the hit-offset histogram. Result severity tracks offset magnitude (Perfect
        // near the centre, Meh in the tails). The RNG is seeded so the visual is reproducible across runs.
        var rng = new Random(42991);
        var offsets = new double[1000];

        for (var i = 0; i < 1000; i++)
            offsets[i] = nextGaussian(rng, 0, 50);

        offsets[0] = 200;

        return offsets.Select((offset, i) => new HitEvent(offset, 1, resultFor(offset), new BmsNote
        {
            Column = i % 2,
            StartTime = i * 100,
        }, null, null)).ToList();

        static double nextGaussian(Random rng, double mean, double std)
        {
            double u1;
            do u1 = rng.NextDouble();
            while (u1 == 0);

            var u2 = rng.NextDouble();
            return mean + std * Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
        }

        static HitResult resultFor(double offset)
        {
            var magnitude = Math.Abs(offset);

            if (magnitude < 15) return HitResult.Perfect;
            if (magnitude < 35) return HitResult.Great;
            if (magnitude < 70) return HitResult.Good;
            if (magnitude > 150) return HitResult.Miss;
            if (magnitude < 115) return HitResult.Ok;

            return HitResult.Meh;
        }
    }

    private void assertText(string text) =>
        AddUntilStep($"{text} shown", () => this.ChildrenOfType<SpriteText>().Any(t => t.Text.ToString() == text));

    private void assertHitOffsetText(string text) =>
        AddUntilStep($"hit offset {text} shown", () => hitOffsetStatisticContainsText(text));

    private void assertNoHitOffsetText(string text) =>
        AddUntilStep($"hit offset {text} hidden", () => !hitOffsetStatisticContainsText(text));

    private bool hitOffsetStatisticContainsText(string text) =>
        this.ChildrenOfType<BmsHitOffsetStatistic>().Single().ChildrenOfType<SpriteText>().Any(t => t.Text.ToString() == text);

    private void assertHitScatterText(string text) =>
        AddUntilStep($"hit scatter {text} shown", () => hitScatterStatisticContainsText(text));

    private void assertNoHitScatterText(string text) =>
        AddUntilStep($"hit scatter {text} hidden", () => !hitScatterStatisticContainsText(text));

    private bool hitScatterStatisticContainsText(string text) =>
        this.ChildrenOfType<BmsHitScatterStatistic>().Single().ChildrenOfType<SpriteText>().Any(t => t.Text.ToString() == text);

    private static Box plotBackgroundFor(Drawable statistic) =>
        statistic.ChildrenOfType<Box>()
            .Where(b => Math.Abs(b.Alpha - 0.18f) < 0.001f && b.DrawWidth > 100 && b.DrawHeight > 80)
            .OrderByDescending(b => b.DrawWidth * b.DrawHeight)
            .First();

    private static Box gaugePlotBackgroundFor(Drawable statistic) =>
        statistic.ChildrenOfType<Box>()
            .Where(b => Math.Abs(b.Alpha - 0.22f) < 0.001f && b.DrawWidth > 100 && b.DrawHeight > 80)
            .OrderByDescending(b => b.DrawWidth * b.DrawHeight)
            .First();

    private static Container gaugePlotFor(Drawable statistic) =>
        (Container)gaugePlotBackgroundFor(statistic).Parent!;

    private static BmsGaugeHistoryGraph.GaugePath gaugePathFor(Drawable statistic) =>
        statistic.ChildrenOfType<BmsGaugeHistoryGraph.GaugePath>().Single(p => p.Name?.Contains("gauge history") == true);

    private static Container failureMarkerFor(Drawable statistic) =>
        statistic.ChildrenOfType<Container>()
            .Single(c => Math.Abs(c.DrawWidth - BmsGaugeHistoryGraph.FAILURE_MARKER_SIZE) < 0.5f
                         && Math.Abs(c.DrawHeight - BmsGaugeHistoryGraph.FAILURE_MARKER_SIZE) < 0.5f
                         && c.ChildrenOfType<Box>().Count(b => Math.Abs(Math.Abs(b.Rotation) - 45) < 0.001f) == 4);

    private static bool gaugePathExtendsBelowBottomEdge(Drawable statistic)
    {
        var plot = gaugePlotBackgroundFor(statistic).ScreenSpaceDrawQuad.AABBFloat;
        var path = gaugePathFor(statistic);
        var pathBounds = path.ScreenSpaceDrawQuad.AABBFloat;

        return pathBounds.Bottom >= plot.Bottom + path.PathRadius - 0.5f;
    }

    private static bool gaugePathEndsAtFailurePoint(BmsGaugeHistoryGraph graph, BmsGaugeHistoryGraph.GaugePoint failurePoint)
    {
        var path = gaugePathFor(graph);
        var pathEnd = path.ToScreenSpace(path.Vertices[^1]);
        var plot = gaugePlotBackgroundFor(graph).ScreenSpaceDrawQuad.AABBFloat;
        var expectedX = plot.Left + failurePoint.Time * plot.Width;
        var expectedY = plot.Top + (1 - failurePoint.Health) * plot.Height;

        return Math.Abs(pathEnd.X - expectedX) < 0.5f
               && Math.Abs(pathEnd.Y - expectedY) < 0.5f;
    }

    private static bool failureMarkerCentreAlignsWithFailurePoint(BmsGaugeHistoryGraph graph, BmsGaugeHistoryGraph.GaugePoint failurePoint)
    {
        var plot = gaugePlotBackgroundFor(graph).ScreenSpaceDrawQuad.AABBFloat;
        var marker = failureMarkerFor(graph).ScreenSpaceDrawQuad.AABBFloat;
        var markerCentreX = (marker.Left + marker.Right) / 2;
        var markerCentreY = (marker.Top + marker.Bottom) / 2;
        var expectedX = plot.Left + failurePoint.Time * plot.Width;
        var expectedY = plot.Top + (1 - failurePoint.Health) * plot.Height;

        return Math.Abs(markerCentreX - expectedX) < 0.5f
               && Math.Abs(markerCentreY - expectedY) < 0.5f;
    }

    private partial class TestBmsSoloResultsScreen(ScoreInfo score) : BmsResultsScreen(score)
    {
        protected override BmsStatisticsPanel CreateStatisticsPanel() => new TestStatisticsPanel(AllowWatchingReplay);
    }

    private partial class TestStatisticsPanel(bool allowSimulation) : BmsStatisticsPanel(allowSimulation: allowSimulation)
    {
        protected override Task<BmsResultStatisticsData> LoadStatisticsAsync(ScoreInfo score, CancellationToken cancellationToken)
        {
            var beatmap = new BmsBeatmap
            {
                LayoutVariant = BmsLayoutVariant.Bme7K,
                HitObjects = score.HitEvents.Select(hit => hit.HitObject).OfType<BmsHitObject>().ToList(),
            };
            return Task.FromResult(BmsResultStatisticsData.Create(score, beatmap,
            [
                BmsTestHealth.History(0, BmsModAutoGauge.AUTO_GAUGE_CHAIN.Select(type =>
                    new BmsGaugeStateSnapshot(type, type is BmsGaugeType.Hazard or BmsGaugeType.ExHard or BmsGaugeType.Hard ? 1 : 0.2, false)).ToArray()),
                BmsTestHealth.History(beatmap.HitObjects.Select(note => note.StartTime).DefaultIfEmpty().Max(),
                [
                    new BmsGaugeStateSnapshot(BmsGaugeType.Hazard, 0, true),
                    new BmsGaugeStateSnapshot(BmsGaugeType.ExHard, 0, true),
                    new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 0.6, false),
                    new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.8, false),
                    new BmsGaugeStateSnapshot(BmsGaugeType.Easy, 0.9, false),
                    new BmsGaugeStateSnapshot(BmsGaugeType.AssistEasy, 1, false),
                ]),
            ]));
        }
    }

    [Test]
    public void TestAutoGaugeHistory()
    {
        TestBmsSoloResultsScreen screen = null!;

        AddStep("load results screen", () =>
        {
            var score = createScore();

            OsuScreenStack stack;

            Child = stack = new OsuScreenStack
            {
                RelativeSizeAxes = Axes.Both,
            };

            stack.Push(screen = new TestBmsSoloResultsScreen(score));
        });

        AddUntilStep("results screen loaded", () => screen.IsLoaded);

        AddUntilStep("statistics shown automatically", () => this.ChildrenOfType<BmsStatisticsPanel>().Single().State.Value == Visibility.Visible);

        assertText("BMS Result Showcase");
        assertText("visual-test artist");
        assertText("[7K Hyper]");
        AddAssert("overview omits mapper", () => screen.ChildrenOfType<BmsResultOverview>().Single()
            .ChildrenOfType<SpriteText>().Any(text => text.Text.ToString() == "mapper"), () => Is.False);
        assertText("Gauge History");
        assertText("Hazard");
        assertText("ExHard");
        assertText("Hard");
        assertText("Normal");
        assertText("Easy");
        assertText("Assist Easy");
        AddAssert("final gauge path drawn last", () => screen.ChildrenOfType<BmsGaugeHistoryGraph.GaugePath>().Last().Name,
            () => Is.EqualTo("Hard gauge history"));
        AddAssert("final gauge and marker draw above secondary gauges", () => screen.ChildrenOfType<Container>()
            .Single(container => container.Name == "Gauge data").Children.Select(child => child.Alpha), () => Is.Ordered.Ascending);
        assertText("Timeline");
        assertText("Hit Offset");
        assertNoHitOffsetText("Scratch");
        assertNoHitOffsetText("Key 1");
        assertHitOffsetText("-150");
        assertHitOffsetText("0");
        assertHitOffsetText("+150");
        assertText("Hit Scatter");
        assertText("E-POOR");
        assertHitScatterText("+150 ms");
    }

    [Test]
    public void TestGaugeFailureMarkerCentresAlignWithFailurePoints()
    {
        BmsGaugeHistoryGraph normalGraph = null!;
        BmsGaugeHistoryGraph hardGraph = null!;
        BmsGaugeHistoryGraph.GaugePoint normalFailure = default;
        BmsGaugeHistoryGraph.GaugePoint hardFailure = default;

        AddStep("load gauge failure graphs", () =>
        {
            var beatmap = new BmsBeatmap
            {
                HitObjects = [new BmsNote { StartTime = 1000 }, new BmsNote { StartTime = 2000 }],
            };
            var normalSeries = BmsGaugeHistoryGraph.CreateSeries(beatmap,
            [
                BmsTestHealth.History(0, [new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.2, false)]),
                BmsTestHealth.History(1000, [new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.4, false)]),
            ]);
            var hardSeries = BmsGaugeHistoryGraph.CreateSeries(beatmap,
            [
                BmsTestHealth.History(0, [new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 1, false)]),
                BmsTestHealth.History(1000, [new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 0, true)]),
            ]);
            normalFailure = normalSeries.Single().FailurePoint!.Value;
            hardFailure = hardSeries.Single().FailurePoint!.Value;

            Child = new FillFlowContainer
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Width = 720,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 24),
                Children =
                [
                    normalGraph = new BmsGaugeHistoryGraph(normalSeries, []),
                    hardGraph = new BmsGaugeHistoryGraph(hardSeries, []),
                ],
            };
        });

        AddUntilStep("gauge graphs loaded", () => normalGraph.IsLoaded && normalGraph.DrawHeight > 0 && hardGraph.IsLoaded && hardGraph.DrawHeight > 0);
        AddUntilStep("gauge plots allow overflow", () => !gaugePlotFor(normalGraph).Masking && !gaugePlotFor(hardGraph).Masking);
        AddUntilStep("hard line has room below bottom", () => gaugePathExtendsBelowBottomEdge(hardGraph));
        AddUntilStep("hard line stops at failure point", () => gaugePathEndsAtFailurePoint(hardGraph, hardFailure));
        AddUntilStep("normal failure marker centre aligns", () => failureMarkerCentreAlignsWithFailurePoint(normalGraph, normalFailure));
        AddUntilStep("hard failure marker centre aligns", () => failureMarkerCentreAlignsWithFailurePoint(hardGraph, hardFailure));
    }

    [Test]
    public void TestGaugeFailureMarkerRepositionsWhenParentWidthChanges()
    {
        Container markerContainer = null!;
        BmsGaugeHistoryGraph.GaugeFailureMarker marker = null!;

        AddStep("load failure marker", () =>
        {
            var failurePoint = new BmsGaugeHistoryGraph.GaugePoint(0.5f, 0f);

            Child = markerContainer = new Container
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Width = 720,
                Height = 180,
                Child = marker = new BmsGaugeHistoryGraph.GaugeFailureMarker(failurePoint),
            };
        });

        AddUntilStep("marker loaded", () => marker.IsLoaded && marker.Position.X > 0);
        AddUntilStep("initial marker position matches parent width", () =>
            Math.Abs(marker.Position.X - 0.5f * markerContainer.DrawWidth) < 0.5f);

        AddStep("shrink parent", () => markerContainer.Width = 360);

        AddUntilStep("marker follows shrunken parent width", () =>
            Math.Abs(marker.Position.X - 0.5f * markerContainer.DrawWidth) < 0.5f);
    }

    [Test]
    public void TestGaugePathUpdatesWhenParentWidthChanges()
    {
        Container pathContainer = null!;
        BmsGaugeHistoryGraph.GaugePath path = null!;

        AddStep("load gauge path", () =>
        {
            Child = pathContainer = new Container
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Width = 720,
                Height = 180,
                Child = path = new BmsGaugeHistoryGraph.GaugePath(
                [
                    new BmsGaugeHistoryGraph.GaugePoint(0, 0.5f),
                    new BmsGaugeHistoryGraph.GaugePoint(1, 0.5f),
                ], 0)
                {
                    PathRadius = 1.2f,
                },
            };
        });

        AddUntilStep("path loaded", () => path.IsLoaded && path.Vertices.Count > 0);
        AddUntilStep("initial path matches parent width", () => Math.Abs(path.Vertices[^1].X - (pathContainer.DrawWidth + path.PathRadius)) < 0.5f);

        AddStep("shrink parent", () => pathContainer.Width = 360);

        AddUntilStep("path follows shrunken parent width", () => Math.Abs(path.Vertices[^1].X - (pathContainer.DrawWidth + path.PathRadius)) < 0.5f);
    }

    [Test]
    public void TestHitOffsetStatisticTogglesKeyChartsOnClick()
    {
        BmsHitOffsetStatistic hitOffsetStatistic = null!;

        AddStep("load hit offset statistic", () =>
        {
            var beatmap = new BmsBeatmap
            {
                LayoutVariant = BmsLayoutVariant.Bms5K,
            };

            Child = new Container
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Width = 720,
                AutoSizeAxes = Axes.Y,
                Child = hitOffsetStatistic = new BmsHitOffsetStatistic(BmsResultTimingStatistics.Create(BmsGameplayProfile.INSTANCE, beatmap, createGaugeHitEvents()).Offset, BmsGameplayProfile.INSTANCE),
            };
        });

        AddUntilStep("hit offset statistic loaded", () => hitOffsetStatistic.IsLoaded && hitOffsetStatistic.DrawHeight > 0);
        assertNoHitOffsetText("Scratch");
        assertNoHitOffsetText("Key 1");

        AddStep("expand from component body", () =>
        {
            InputManager.MoveMouseTo(hitOffsetStatistic);
            InputManager.Click(MouseButton.Left);
        });

        assertHitOffsetText("Scratch");
        assertHitOffsetText("Key 1");

        AddStep("collapse from component body", () =>
        {
            InputManager.MoveMouseTo(hitOffsetStatistic);
            InputManager.Click(MouseButton.Left);
        });

        assertNoHitOffsetText("Scratch");
        assertNoHitOffsetText("Key 1");
    }

    [Test]
    public void TestHitOffsetStatisticUsesManiaTimingDistributionStyle()
    {
        BmsHitOffsetStatistic hitOffsetStatistic = null!;

        AddStep("load hit offset statistic", () =>
        {
            var beatmap = new BmsBeatmap
            {
                LayoutVariant = BmsLayoutVariant.Bms5K,
            };

            Child = new Container
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Width = 720,
                AutoSizeAxes = Axes.Y,
                Child = hitOffsetStatistic = new BmsHitOffsetStatistic(BmsResultTimingStatistics.Create(BmsGameplayProfile.INSTANCE, beatmap, createGaugeHitEvents()).Offset, BmsGameplayProfile.INSTANCE),
            };
        });

        AddUntilStep("hit offset statistic loaded", () => hitOffsetStatistic.IsLoaded);
        AddUntilStep("rounded timing bars shown", () => hitOffsetStatistic.ChildrenOfType<Circle>().Count() >= 101);
        AddUntilStep("old plot background removed", () => !hitOffsetStatistic.ChildrenOfType<Box>().Any(b => Math.Abs(b.Alpha - 0.18f) < 0.001f));
        AddUntilStep("standard deviation shown", () => hitOffsetStatistic.ChildrenOfType<SpriteText>().Any(t => t.Text.ToString().StartsWith("SD ", StringComparison.Ordinal)));
        assertHitOffsetText("-150");
        assertHitOffsetText("0");
        assertHitOffsetText("+150");
    }

    [Test]
    public void TestHitScatterAxisAndDirectionLabelsAvoidPlotContent()
    {
        BmsHitScatterStatistic hitScatterStatistic = null!;

        AddStep("load hit scatter statistic", () =>
        {
            var beatmap = new BmsBeatmap
            {
                LayoutVariant = BmsLayoutVariant.Bms5K,
            };

            Child = new Container
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Width = 720,
                AutoSizeAxes = Axes.Y,
                Child = hitScatterStatistic = new BmsHitScatterStatistic(
                    BmsResultTimingStatistics.Create(BmsGameplayProfile.INSTANCE, beatmap, createGaugeHitEvents()).Scatter, BmsGameplayProfile.INSTANCE),
            };
        });

        AddUntilStep("hit scatter statistic loaded", () => hitScatterStatistic.IsLoaded && hitScatterStatistic.DrawHeight > 0);
        AddUntilStep("axis labels stay outside plot", () =>
        {
            var plot = plotBackgroundFor(hitScatterStatistic).ScreenSpaceDrawQuad.AABBFloat;

            return hitScatterStatistic.ChildrenOfType<SpriteText>()
                .Where(t => t.Text.ToString() is "-150 ms" or "-75 ms" or "0 ms" or "+75 ms" or "+150 ms")
                .All(t => t.ScreenSpaceDrawQuad.AABBFloat.Right < plot.Left);
        });

        AddUntilStep("scatter points stay inside plot", () =>
        {
            var plot = plotBackgroundFor(hitScatterStatistic).ScreenSpaceDrawQuad.AABBFloat;
            var points = hitScatterStatistic.ChildrenOfType<Circle>()
                .Where(c => Math.Abs(c.DrawWidth - 4.4f) < 0.01f || Math.Abs(c.DrawWidth - 5.2f) < 0.01f)
                .Select(c => c.ScreenSpaceDrawQuad.AABBFloat)
                .ToArray();

            return points.Length > 0
                   && points.All(point => point.Left >= plot.Left
                                          && point.Right <= plot.Right
                                          && point.Top >= plot.Top
                                          && point.Bottom <= plot.Bottom);
        });

        AddUntilStep("direction labels stay at plot edges", () =>
        {
            var plot = plotBackgroundFor(hitScatterStatistic).ScreenSpaceDrawQuad.AABBFloat;
            var slow = hitScatterStatistic.ChildrenOfType<SpriteText>().Single(t => t.Text.ToString() == "slow").ScreenSpaceDrawQuad.AABBFloat;
            var fast = hitScatterStatistic.ChildrenOfType<SpriteText>().Single(t => t.Text.ToString() == "fast").ScreenSpaceDrawQuad.AABBFloat;

            return fast.Top >= plot.Top
                   && fast.Bottom <= plot.Top + 28
                   && slow.Bottom <= plot.Bottom
                   && slow.Top >= plot.Bottom - 28;
        });

        AddUntilStep("axis marks touch plot", () =>
        {
            var plot = plotBackgroundFor(hitScatterStatistic).ScreenSpaceDrawQuad.AABBFloat;

            return hitScatterStatistic.ChildrenOfType<Box>()
                .Where(b => Math.Abs(b.Alpha - 0.45f) < 0.001f || Math.Abs(b.Alpha - 0.25f) < 0.001f)
                .All(b => Math.Abs(b.ScreenSpaceDrawQuad.AABBFloat.Right - plot.Left) < 0.5f);
        });
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(IRenderer.MAX_QUADS + 1)]
    [TestCase(IRenderer.MAX_QUADS + 2)]
    [TestCase(IRenderer.MAX_QUADS * 2 + 2)]
    public void TestHitScatterRendersAcrossBatchBoundaries(int pointCount)
    {
        BmsHitScatterStatistic hitScatterStatistic = null!;

        AddStep("load hit scatter statistic", () =>
        {
            var beatmap = new BmsBeatmap
            {
                LayoutVariant = BmsLayoutVariant.Bms5K,
            };
            var hitEvents = Enumerable.Range(0, pointCount)
                .Select(i => new HitEvent(i % 301 - 150, 1, HitResult.Great, new BmsNote { Column = 0, StartTime = i }, null, null))
                .ToArray();

            Child = new Container
            {
                Width = 720,
                AutoSizeAxes = Axes.Y,
                Child = hitScatterStatistic = new BmsHitScatterStatistic(
                    BmsResultTimingStatistics.Create(BmsGameplayProfile.INSTANCE, beatmap, hitEvents).Scatter, BmsGameplayProfile.INSTANCE),
            };
        });

        AddUntilStep("hit scatter statistic loaded", () => hitScatterStatistic.IsLoaded && hitScatterStatistic.DrawHeight > 0);
        AddWaitStep("render overall scatter", 5);
        AddStep("validate overall batch rendering", () => drawScatterBatches(1));

        AddStep("expand key charts", () =>
        {
            InputManager.MoveMouseTo(hitScatterStatistic);
            InputManager.Click(MouseButton.Left);
        });

        assertHitScatterText("Scratch");
        AddWaitStep("render per-key scatter", 5);
        AddStep("validate per-key batch rendering", () => drawScatterBatches(7));

        void drawScatterBatches(int expectedPlotCount)
        {
            var plots = hitScatterStatistic.ChildrenOfType<Container>().Where(c => c.Name == "Hit scatter data").ToArray();
            Assert.That(plots, Has.Length.EqualTo(expectedPlotCount));

            // Headless tests skip drawing, so invoke the batch draw nodes to exercise the renderer's size validation.
            if (Dependencies.Get<IRenderer>() is not DummyRenderer renderer)
                return;

            var createDrawNode = typeof(Drawable).GetMethod("CreateDrawNode", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var draw = typeof(DrawNode).GetMethod("Draw", BindingFlags.Instance | BindingFlags.NonPublic)!;

            foreach (var batch in plots.SelectMany(plot => plot.Children).Where(child => child is not Circle))
            {
                using var node = createDrawNode.CreateDelegate<Func<DrawNode>>(batch)();
                node.ApplyState();
                draw.CreateDelegate<Action<IRenderer>>(node)(renderer);
            }
        }
    }

    [Test]
    public void TestHitScatterStatisticTogglesKeyChartsOnClick()
    {
        BmsHitScatterStatistic hitScatterStatistic = null!;

        AddStep("load hit scatter statistic", () =>
        {
            var beatmap = new BmsBeatmap
            {
                LayoutVariant = BmsLayoutVariant.Bms5K,
            };

            Child = new Container
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Width = 720,
                AutoSizeAxes = Axes.Y,
                Child = hitScatterStatistic = new BmsHitScatterStatistic(
                    BmsResultTimingStatistics.Create(BmsGameplayProfile.INSTANCE, beatmap, createGaugeHitEvents()).Scatter, BmsGameplayProfile.INSTANCE),
            };
        });

        AddUntilStep("hit scatter statistic loaded", () => hitScatterStatistic.IsLoaded && hitScatterStatistic.DrawHeight > 0);
        assertNoHitScatterText("Scratch");
        assertNoHitScatterText("Key 1");

        AddStep("expand from component body", () =>
        {
            InputManager.MoveMouseTo(hitScatterStatistic);
            InputManager.Click(MouseButton.Left);
        });

        assertHitScatterText("Scratch");
        assertHitScatterText("Key 1");

        AddStep("collapse from component body", () =>
        {
            InputManager.MoveMouseTo(hitScatterStatistic);
            InputManager.Click(MouseButton.Left);
        });

        assertNoHitScatterText("Scratch");
        assertNoHitScatterText("Key 1");
    }

    [TestCase(0.813197)]
    [TestCase(0.95)]
    public void TestResultUsesOwnedRankComponents(double accuracy)
    {
        TestBmsSoloResultsScreen screen = null!;

        AddStep("load results screen", () =>
        {
            var stack = new OsuScreenStack
            {
                RelativeSizeAxes = Axes.Both,
            };

            Child = stack;
            var score = createScore();
            score.Accuracy = accuracy;
            stack.Push(screen = new TestBmsSoloResultsScreen(score));
        });

        AddUntilStep("results screen loaded", () => screen.IsLoaded);
        AddUntilStep("owned rank text loaded", () => screen.ChildrenOfType<BmsRankText>().Any());
        AddAssert("rank text shows BMS lettering", () => screen.ChildrenOfType<BmsRankText>().Single()
            .ChildrenOfType<GlowingSpriteText>().Single().Text.ToString(), () => Is.EqualTo("AA"));
        AddAssert("rank badges show all BMS thresholds", () => screen.ChildrenOfType<BmsRankBadge>()
            .Select(badge => badge.ChildrenOfType<BmsDrawableRank>().Single().ChildrenOfType<SpriteText>().Single().Text.ToString()),
            () => Is.EqualTo(new[] { "C", "B", "A", "AA", "AAA", "S" }));
        AddAssert("badge thresholds use EX score ratios", () => screen.ChildrenOfType<BmsRankBadge>().Select(badge => badge.Accuracy),
            () => Is.EqualTo(new[] { 0, 5.0 / 9, 6.0 / 9, 7.0 / 9, 8.0 / 9, 1 }));
        AddStep("finish rating animation", () => screen.ChildrenOfType<BmsAccuracyCircle>().Single().FinishTransforms(true));
        AddAssert("stored rank does not lower accuracy progress", () => screen.ChildrenOfType<BmsAccuracyCircle>().Single()
                .ChildrenOfType<CircularProgress>().Single(circle => circle.Name == "Accuracy circle").Progress,
            () => Is.EqualTo(accuracy - 0.001).Within(0.0001));
        AddAssert("native score panels absent", () => screen.ChildrenOfType<ScorePanel>(), () => Is.Empty);
    }
}
