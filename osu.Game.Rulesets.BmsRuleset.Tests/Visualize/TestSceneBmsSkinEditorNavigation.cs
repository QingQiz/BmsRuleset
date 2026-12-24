using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Input;
using osu.Framework.Input.Events;
using osu.Framework.Screens;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Database;
using osu.Game.Graphics.Containers;
using osu.Game.Localisation;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Overlays.Toolbar;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.IO.Import;
using osu.Game.Rulesets.BmsRuleset.IO.Input;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay;
using osu.Game.Rulesets.BmsRuleset.UI.HudComponents;
using osu.Game.Rulesets.BmsRuleset.UI.Result;
using osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;
using osu.Game.Rulesets.BmsRuleset.UI.Skinning;
using osu.Game.Rulesets.BmsRuleset.UI.SongSelect;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens;
using osu.Game.Screens.Edit.Compose.Components;
using osu.Game.Screens.Play;
using osu.Game.Screens.Play.HUD;
using osu.Game.Screens.RankingV2;
using osu.Game.Screens.RankingV2.Argon;
using osu.Game.Screens.RankingV2.Legacy;
using osu.Game.Skinning;
using osu.Game.Tests.Beatmaps;
using osu.Game.Tests.Visual;
using osuTK;
using osuTK.Input;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Visualize;

[TestFixture]
public partial class TestSceneBmsSkinEditorNavigation : OsuGameTestScene
{
    [TestCase(false, null)]
    [TestCase(true, null)]
    [TestCase(true, typeof(ArgonScoreRankDisplay))]
    [TestCase(true, typeof(LegacyRankingGrade))]
    public void TestResultsPreviewUsesCurrentRuleset(bool afterReplay, Type nativeGrade)
    {
        var directory = string.Empty;
        Task work = null!;
        SkinEditorOverlay overlay = null!;
        BmsSoloSongSelect select = null!;
        BmsResultsScreen currentScreen = null!;
        Score saved = null!;
        var maniaHash = new string('a', 64);

        AddStep("import preview chart", () =>
        {
            Game.Ruleset.Value = Game.Dependencies.Get<RulesetStore>().AvailableRulesets.Single(r => r.ShortName == Constant.SHORT_NAME).Clone();
            Game.LocalConfig.SetValue(OsuSetting.UseResultsV2, !afterReplay || nativeGrade != null);
            directory = Path.Combine(Game.Storage.GetFullPath(string.Empty), "preview");
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "preview.bms"), "#PLAYER 1\n#TITLE Preview\n#ARTIST Test\n#BPM 120\n#PLAYLEVEL 1\n#00111:01\n");
            work = new BmsFileImporter(Game.Realm, Game.Storage).Import(directory);
        });
        AddUntilStep("chart imported", () => work.IsCompleted);
        AddAssert("skin editor compatibility installed", () => BmsSkinEditorPatcher.IsInstalled);
        AddStep("select BMS with only a mania score in the library", () =>
        {
            work.GetAwaiter().GetResult();
            var chart = Game.Realm.Run(r => r.All<BeatmapInfo>().AsEnumerable().Single(b => b.Metadata.Source == directory).Detach());
            Game.Beatmap.Value = Game.BeatmapManager.GetWorkingBeatmap(chart);
            var mania = new TestManiaRuleset().RulesetInfo;
            mania.OnlineID = 3;
            var set = new BeatmapSetInfo();
            var map = new BeatmapInfo(mania, new BeatmapDifficulty { CircleSize = 7 }) { Hash = maniaHash, BeatmapSet = set };
            set.Beatmaps.Add(map);
            Game.Realm.Write(r => r.Add(new ScoreInfo(map, mania) { Hash = "mania-score", Date = DateTimeOffset.UtcNow }, update: true));
            Assert.That(BmsSkinEditorPatcher.FindPreviewScore(Game.Realm, Constant.SHORT_NAME, chart.Hash), Is.Null);
        });
        PushAndConfirm(() => select = new BmsSoloSongSelect());
        AddUntilStep("song select ready", () => select.CarouselItemsPresented);
        void openEditor()
        {
            DismissAnyNotifications();
            overlay = Game.ChildrenOfType<SkinEditorOverlay>().Single();
            overlay.Show();
        }

        if (!afterReplay)
        {
            AddStep("open editor", openEditor);
            AddUntilStep("editor ready", () => Game.ChildrenOfType<SkinBlueprintContainer>().Any());
            AddStep("request preview with no BMS score", () => overlay.PresentResults());
            AddWaitStep("allow navigation", 3);
            AddAssert("stay on current scene", () => Game.ScreenStack.CurrentScreen == select);
        }

        AddStep("save a BMS replay", () =>
        {
            var info = new ScoreInfo(Game.Beatmap.Value.BeatmapInfo, Game.Ruleset.Value)
            {
                User = API.LocalUser.Value, Rank = ScoreRank.X, TotalScore = 1_000_000, TotalScoreWithoutMods = 1_000_000,
                Date = DateTimeOffset.UtcNow.AddDays(-1), Accuracy = 1, MaxCombo = 1,
                Statistics = { [HitResult.Perfect] = 1 }, MaximumStatistics = { [HitResult.Perfect] = 1 },
            };
            saved = new Score
            {
                ScoreInfo = Game.ScoreManager.Import(info)!.Value.Detach(),
                Replay = { Frames = [new BmsReplayFrame(2000, BmsAction.Key1), new BmsReplayFrame(2100)] },
            };
            work = BmsReplayPatcher.AttachReplayAsync(Game.ScoreManager, Game.Realm, saved);
        });
        AddUntilStep("replay archived", () => work.IsCompleted);
        if (afterReplay)
        {
            if (nativeGrade != null)
            {
                AddStep("save mixed results skin", () =>
                {
                    var skins = Game.Dependencies.Get<SkinManager>();
                    skins.EnsureMutableSkin();
                    var layout = new SkinLayoutInfo();
                    using var beatmap = new ArgonBeatmapInfoPanel();
                    using var rating = new BmsResultRating();
                    using Drawable grade = nativeGrade == typeof(LegacyRankingGrade) ? new LegacyRankingGrade() : new ArgonScoreRankDisplay();
                    layout.Update(Game.Ruleset.Value, [beatmap.CreateSerialisedInfo(), rating.CreateSerialisedInfo(), grade.CreateSerialisedInfo()]);
                    skins.CurrentSkin.Value.LayoutInfos[GlobalSkinnableContainers.Results] = layout;
                });
            }

            AddStep("play replay", () =>
            {
                work.GetAwaiter().GetResult();
                Game.PresentScore(saved.ScoreInfo, ScorePresentType.Gameplay);
            });
            AddUntilStep("watching replay", () => Game.ScreenStack.CurrentScreen is ReplayPlayer);
            AddUntilStep("results above player", () => Game.ScreenStack.CurrentScreen is BmsResultsScreen results
                && results.GetParentScreen() is ReplayPlayer && results.ResultLayout.ComponentsLoaded);
            AddStep("get post-play results", () => currentScreen = (BmsResultsScreen)Game.ScreenStack.CurrentScreen!);
            AddAssert("post-play intro enabled", () => currentScreen.ShouldPlayFlair);
            AddUntilStep("applause source created", () => currentScreen.ChildrenOfType<SkinnableApplauseSample>().Count() == 1);
            AddUntilStep("rating reaches full size", () => currentScreen.ChildrenOfType<BmsAccuracyCircle>().Single().Scale.X == 1);
            AddAssert("applause samples loaded", () => currentScreen.ChildrenOfType<SkinnableApplauseSample>().Single().Any(s => s.Sample != null));
            AddUntilStep("one rating plays applause", () => currentScreen.ChildrenOfType<SkinnableApplauseSample>().SingleOrDefault()?.Any(s => s.Played) == true);
            AddAssert("only the chosen rating owns applause", () =>
            {
                var circle = currentScreen.ChildrenOfType<BmsAccuracyCircle>().Single();
                return circle.ChildrenOfType<SkinnableApplauseSample>().Any() == (nativeGrade == null)
                       && (nativeGrade == null || currentScreen.ResultLayout.Components.Any(c => c.GetType() == nativeGrade));
            });
            if (nativeGrade != null)
            {
                AddStep("reload mixed skin", () => currentScreen.ResultLayout.LoadLayout());
                AddUntilStep("reloaded grade stays silent", () => currentScreen.ResultLayout.ComponentsLoaded
                    && currentScreen.ChildrenOfType<SkinnableApplauseSample>().Single().All(s => !s.Played));
                return;
            }

            AddStep("open editor on post-play results", openEditor);
            AddUntilStep("results toolbox ready", () => Game.ChildrenOfType<SkinComponentToolbox>().Any(t => t.ChildrenOfType<ArgonScoreRankDisplay>().Any())
                && Game.ChildrenOfType<SkinComponentToolbox>().Any(t => t.ChildrenOfType<BmsResultScore>().Any()));
            AddAssert("no gameplay counters in results", () => !Game.ChildrenOfType<SkinComponentToolbox>()
                .Any(t => t.ChildrenOfType<ArgonComboCounter>().Any() || t.ChildrenOfType<BmsScoreCounter>().Any()));
            AddStep("close editor", () => overlay.Hide());
            return;
        }

        AddStep("preview from mixed library", () =>
        {
            work.GetAwaiter().GetResult();
            var chartHash = saved.ScoreInfo.BeatmapHash;
            Game.Realm.Write(r =>
            {
                var current = r.Find<ScoreInfo>(saved.ScoreInfo.ID)!;
                var converted = r.All<BeatmapInfo>().Single(b => b.Hash == maniaHash);
                r.Add(new ScoreInfo(current.BeatmapInfo, current.Ruleset) { Hash = "older", Date = current.Date.AddDays(-1) });
                r.Add(new ScoreInfo(converted, current.Ruleset) { Hash = "converted", Date = current.Date.AddHours(1) });
                r.Add(new ScoreInfo(current.BeatmapInfo, current.Ruleset) { Hash = "deleted", Date = current.Date.AddHours(2), DeletePending = true });
                r.Add(new ScoreInfo(current.BeatmapInfo, current.Ruleset) { Date = current.Date.AddHours(3) });
            });
            Assert.That(BmsSkinEditorPatcher.FindPreviewScore(Game.Realm, "mania", chartHash)?.Hash, Is.EqualTo("mania-score"));
            Assert.That(BmsSkinEditorPatcher.FindPreviewScore(Game.Realm, Constant.SHORT_NAME, "unplayed")?.Hash, Is.EqualTo("converted"));
            Assert.That(Game.Beatmap.Value.BeatmapInfo.Hash, Is.EqualTo(chartHash));
            overlay.PresentResults();
        });
        AddUntilStep("editor targets BMS score", () => Game.ScreenStack.CurrentScreen is BmsResultsScreen { IsLoaded: true } results
            && results.Score?.ID == saved.ScoreInfo.ID && results.ChildrenOfType<BmsResultLayout>().Single().ComponentsLoaded);
        AddAssert("BMS remains selected", () => Game.Ruleset.Value.ShortName, () => Is.EqualTo(Constant.SHORT_NAME));
        AddAssert("editor preview has no applause", () => !((BmsResultsScreen)Game.ScreenStack.CurrentScreen!).ChildrenOfType<SkinnableApplauseSample>().Any());
        AddStep("preview again", () =>
        {
            currentScreen = (BmsResultsScreen)Game.ScreenStack.CurrentScreen!;
            overlay.PresentResults();
        });
        AddWaitStep("allow navigation", 3);
        AddAssert("keep existing results", () => Game.ScreenStack.CurrentScreen == currentScreen);
        checkResultToolboxAndLayout();
    }

    private void checkResultToolboxAndLayout()
    {
        BmsResultLayout layout() => ((BmsResultsScreen)Game.ScreenStack.CurrentScreen!).ResultLayout;
        SkinEditor editor() => Game.ChildrenOfType<SkinEditor>().Single();
        void place<T>() where T : class, ISerialisableDrawable => editor().ChildrenOfType<SkinComponentToolbox.ToolboxComponentButton>()
            .Single(b => b.ChildrenOfType<T>().Any()).RequestPlacement!(typeof(T));

        BmsResultScore score() => layout().Components.OfType<BmsResultScore>().Single();
        var movedBy = new Vector2(16, 2);
        var editedSize = Vector2.Zero;
        Container placements() => (Container)score().Parent!;
        GridContainer scoreView() => score().ChildrenOfType<GridContainer>().Single(g => g.Name == "Result score");
        GridContainer originalScore = null!;
        var savedPositions = new Dictionary<Type, (Vector2 Centre, Vector2 Size)>();

        AddUntilStep("both toolboxes populated", () => editor().ChildrenOfType<BmsResultCard>().Count() == 8
            && editor().ChildrenOfType<ArgonScoreRankDisplay>().Any() && editor().ChildrenOfType<LegacyRankingGrade>().Any());
        AddUntilStep("live previews with singleton rating excluded", () => !editor().ChildrenOfType<BmsResultRating>().Any()
            && editor().ChildrenOfType<BmsResultScore>().Single().ChildrenOfType<GridContainer>().Any(g => g.Name == "Result score")
            && editor().ChildrenOfType<BmsResultGauge>().Single().ChildrenOfType<BmsGaugeHistoryGraph>().Any());
        AddAssert("preview leaves automatic layout alone", () => !layout().IsCustom);
        checkCardEditing();
        AddStep("try pasting a second rating", () =>
        {
            editor().SelectedComponents.Clear();
            editor().SelectedComponents.Add(layout().Components.OfType<BmsResultRating>().Single());
            press(PlatformAction.Copy);
            press(PlatformAction.Paste);
        });
        AddAssert("clipboard respects rating limit", () => layout().Components.OfType<BmsResultRating>().Count() == 1);
        AddStep("remove rating", () => editor().DeleteItems([layout().Components.OfType<BmsResultRating>().Single()]));
        AddUntilStep("rating preview available", () => editor().ChildrenOfType<BmsResultRating>().Any(r => r.ChildrenOfType<BmsAccuracyCircle>().Any()));
        AddStep("restore rating", place<BmsResultRating>);
        AddUntilStep("rating is unique", () => layout().Components.OfType<BmsResultRating>().Count() == 1
            && !editor().ChildrenOfType<BmsResultRating>().Any());
        AddStep("delete score card", () => editor().DeleteItems([score()]));
        AddUntilStep("card removed", () => layout().Components.Count == 8);
        AddStep("restore score from toolbox", place<BmsResultScore>);
        AddUntilStep("card returns to grid", () => score().DrawWidth > 100 && placements().Count == 9 && placements().Children.Last() == score());
        AddStep("track live score", () => originalScore = scoreView());
        AddStep("add native rank", place<ArgonScoreRankDisplay>);
        AddUntilStep("native rank loaded", () => layout().Components.OfType<ArgonScoreRankDisplay>().SingleOrDefault()?.IsLoaded == true);
        AddAssert("native rank above score", () => placements().Children.Last() is ArgonScoreRankDisplay);
        AddStep("bring score to front", () =>
        {
            editor().SelectedComponents.Clear();
            editor().SelectedComponents.Add(score());
            editor().BringSelectionToFront();
        });
        AddUntilStep("score drawn above native rank", () => placements().Children.Last() == score() && scoreView() == originalScore);
        AddStep("nudge score and save", () =>
        {
            editedSize = layout().DrawSize;
            score().Position += movedBy;
            editor().Save();
            Game.ChildrenOfType<SkinEditorOverlay>().Single().Hide();
        });
        AddWaitStep("finish editor viewport transition", 5);
        AddAssert("viewport changed", () => layout().DrawSize, () => Is.Not.EqualTo(editedSize));
        AddStep("reload edited layout", () => layout().Reload());
        AddUntilStep("both component types restored", () => layout().ComponentsLoaded && score().DrawWidth > 100
            && layout().Components.OfType<ArgonScoreRankDisplay>().SingleOrDefault()?.IsLoaded == true);
        AddUntilStep("draw order survives reload", () => placements().Count == 10 && placements().Children.Last() == score() && scoreView() == originalScore);
        AddStep("compare against unedited grid", () =>
        {
            foreach (var card in layout().Components.OfType<BmsResultCard>())
                savedPositions.Add(card.GetType(), (layout().ToLocalSpace(card.ScreenSpaceDrawQuad.Centre), card.DrawSize));
            Game.Dependencies.Get<SkinManager>().CurrentSkin.Value.ResetDrawableTarget(layout());
            layout().Reload();
        });
        AddUntilStep("default grid restored", () => layout().ComponentsLoaded && score().DrawWidth > 100);
        AddStep("only score has moved", () =>
        {
            Assert.That(layout().Components, Has.Count.EqualTo(9));
            foreach (var card in layout().Components.OfType<BmsResultCard>())
            {
                var (centre, size) = savedPositions[card.GetType()];
                var delta = centre - layout().ToLocalSpace(card.ScreenSpaceDrawQuad.Centre);
                Assert.That(Vector2.Distance(size, card.DrawSize), Is.LessThan(0.1f), card.GetType().Name);
                Assert.That(Vector2.Distance(delta, card is BmsResultScore ? movedBy : Vector2.Zero), Is.LessThan(0.1f), card.GetType().Name);
            }
        });

        void press(PlatformAction action) => editor().OnPressed(new KeyBindingPressEvent<PlatformAction>(InputManager.CurrentState, action));

        void checkCardEditing()
        {
            var initial = Vector2.Zero;
            var resized = Vector2.Zero;
            var centre = Vector2.Zero;
            var origin = Vector2.Zero;
            var scale = Vector2.One;
            BmsResultScore copy() => layout().Components.OfType<BmsResultScore>().Last();
            SkinSelectionHandler selection() => editor().ChildrenOfType<SkinSelectionHandler>().Single();
            BmsResultGauge gauge() => layout().Components.OfType<BmsResultGauge>().Single();
            OsuScrollContainer gaugeView() => layout().Parent!.ChildrenOfType<BmsGaugeHistoryGraph>().Single().FindClosestParent<OsuScrollContainer>()!;

            AddStep("select original gauge", () =>
            {
                initial = gauge().Size;
                centre = gauge().ScreenSpaceDrawQuad.Centre;
                editor().SelectedComponents.Add(gauge());
            });
            drag(Anchor.CentreRight, new Vector2(-22, 0));
            AddUntilStep("gauge viewport narrows only", () => gauge().Width < initial.X && gaugeView().DrawSize == gauge().Size
                && Math.Abs(gauge().Height - initial.Y) < 0.1f);
            AddStep("record narrower gauge", () => resized = gauge().Size);
            drag(Anchor.BottomCentre, new Vector2(0, -20));
            AddUntilStep("gauge viewport shortens only", () => gauge().Height < initial.Y && gauge().Width == resized.X
                && gaugeView().DrawSize == gauge().Size);
            AddStep("hover gauge", () => InputManager.MoveMouseTo(gauge()));
            AddStep("reset gauge position", () => selection().ContextMenuItems.Single(i => i.Text.Value.Equals(SkinEditorStrings.ResetPosition)).Action.Value!());
            AddStep("reset gauge size", () => selection().ContextMenuItems.Single(i => i.Text.Value.Equals(SkinEditorStrings.ResetScale)).Action.Value!());
            AddUntilStep("gauge restored to grid", () => Vector2.Distance(gaugeView().DrawSize, initial) < 0.1f
                && Vector2.Distance(gaugeView().ScreenSpaceDrawQuad.Centre, centre) < 0.1f);

            AddStep("record original score slot", () =>
            {
                initial = score().Size;
                centre = score().ScreenSpaceDrawQuad.Centre;
            });
            AddStep("place another score", place<BmsResultScore>);
            AddUntilStep("second score has its own content", () => layout().Components.OfType<BmsResultScore>().Count() == 2
                && editor().SelectedComponents.Single() == copy() && copy().ChildrenOfType<GridContainer>().Any(g => g.Name == "Result score"));
            drag(Anchor.CentreRight, new Vector2(24, 0));
            AddAssert("width only", () => copy().Width > initial.X && copy().Height == initial.Y);
            AddStep("remember width", () => resized = copy().Size);
            drag(Anchor.BottomCentre, new Vector2(0, 18));
            AddAssert("height only", () => copy().Width == resized.X && copy().Height > initial.Y);
            drag(Anchor.BottomRight, new Vector2(15, 15));
            AddAssert("corner scales both axes", () => copy().Scale.X > 1 && copy().Scale.X == copy().Scale.Y);
            AddStep("copy resized score and paste", () =>
            {
                resized = copy().Size;
                scale = copy().Scale;
                origin = copy().ScreenSpaceDrawQuad.Centre;
                press(PlatformAction.Copy);
                press(PlatformAction.Paste);
            });
            bool pastedAtSource() => layout().Components.OfType<BmsResultScore>().Count() == 3
                                     && Vector2.Distance(copy().Size, resized) < 0.1f && copy().Scale == scale
                                     && Vector2.Distance(copy().ScreenSpaceDrawQuad.Centre, origin) < 0.1f;
            AddUntilStep("paste retains bounds", pastedAtSource);
            AddStep("undo paste", () => press(PlatformAction.Undo));
            AddUntilStep("paste undone", () => layout().Components.OfType<BmsResultScore>().Count() == 2);
            AddStep("redo paste", () => press(PlatformAction.Redo));
            AddUntilStep("redo retains pasted bounds", pastedAtSource);
            AddStep("save independent dimensions", () =>
            {
                Assert.That(layout().Components.OfType<BmsResultScore>().First().Size, Is.EqualTo(initial));
                editor().Save();
                layout().Reload();
            });
            AddUntilStep("paste survives reload", () => layout().ComponentsLoaded && pastedAtSource()
                && copy().ChildrenOfType<GridContainer>().Any(g => g.Name == "Result score"));
            AddStep("remove paste", () => editor().DeleteItems([copy()]));
            AddAssert("source keeps independent dimensions", () => Vector2.Distance(copy().Size, resized) < 0.1f && copy().Scale == scale);
            AddStep("select the copy", () =>
            {
                editor().SelectedComponents.Clear();
                editor().SelectedComponents.Add(copy());
                InputManager.MoveMouseTo(copy());
            });
            AddUntilStep("context menu available", () => selection().ContextMenuItems.Any());
            AddStep("reset size", () => selection().ContextMenuItems.Single(i => i.Text.Value.Equals(SkinEditorStrings.ResetScale)).Action.Value!());
            AddUntilStep("width and height reset", () => Vector2.Distance(copy().Size, initial) < 0.1f && copy().Scale == Vector2.One);
            AddStep("hover resized copy", () => InputManager.MoveMouseTo(copy()));
            AddStep("reset position", () => selection().ContextMenuItems.Single(i => i.Text.Value.Equals(SkinEditorStrings.ResetPosition)).Action.Value!());
            AddUntilStep("back at original grid position", () => Vector2.Distance(copy().ScreenSpaceDrawQuad.Centre, centre) < 0.1f);
            AddStep("remove original score", () =>
            {
                var first = layout().Components.OfType<BmsResultScore>().First();
                originalScore = first.ChildrenOfType<GridContainer>().Single(g => g.Name == "Result score");
                editor().DeleteItems([first]);
            });
            AddUntilStep("remaining card takes over live score", () => scoreView() == originalScore);

            void drag(Anchor anchor, Vector2 delta)
            {
                AddStep($"hover {anchor} handle", () =>
                {
                    var handle = selection().ChildrenOfType<SelectionBoxScaleHandle>().Single(h => h.Anchor == anchor);
                    InputManager.MoveMouseTo(origin = handle.ScreenSpaceDrawQuad.Centre);
                });
                AddStep("press handle", () => InputManager.PressButton(MouseButton.Left));
                AddStep("drag handle", () => InputManager.MoveMouseTo(origin + delta));
                AddStep("release handle", () => InputManager.ReleaseButton(MouseButton.Left));
            }
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TestGameplayPreviewRetainsBmsSongSelect(bool converted)
    {
        BmsSoloSongSelect songSelect = null!;
        SkinEditorOverlay overlay = null!;
        SkinEditor editor = null!;
        Player player = null!;

        AddStep("select BMS", () => Game.Ruleset.Value = Game.Dependencies.Get<RulesetStore>().AvailableRulesets
            .Single(ruleset => ruleset.ShortName == Constant.SHORT_NAME).Clone());
        AddAssert("skin editor compatibility installed", () => BmsSkinEditorPatcher.IsInstalled);
        PushAndConfirm(() => songSelect = new BmsSoloSongSelect());
        AddStep("track ruleset changes", () => BmsSongSelectEntryPatcher.TrackRulesetChanges(songSelect));
        AddUntilStep("song select ready", () => songSelect.CarouselItemsPresented);
        AddStep("select preview beatmap", () =>
        {
            var native = BmsTestBeatmaps.CreateBeatmap();
            BmsTestBeatmaps.SetupBeatmapInfo(native, Game.Ruleset.Value.Clone());
            IBeatmap beatmap = native;

            if (converted)
            {
                var sourceRuleset = new TestManiaRuleset().RulesetInfo;
                sourceRuleset.OnlineID = 3;
                beatmap = new Beatmap
                {
                    BeatmapInfo = new BeatmapInfo(sourceRuleset, new BeatmapDifficulty { CircleSize = 7 }),
                    HitObjects = [new TestManiaNote { StartTime = 5000 }, new TestManiaNote { StartTime = 30000 }],
                };
            }

            var set = new BeatmapSetInfo();
            set.Beatmaps.Add(beatmap.BeatmapInfo);
            beatmap.BeatmapInfo.BeatmapSet = set;
            Game.Realm.Write(realm => realm.Add(set, update: true));
            beatmap.BeatmapInfo = beatmap.BeatmapInfo.Detach();
            Game.Beatmap.Value = new TestWorkingBeatmap(beatmap, audioManager: Game.Dependencies.Get<AudioManager>());
        });
        AddStep("open skin editor and gameplay preview", () =>
        {
            overlay = Game.ChildrenOfType<SkinEditorOverlay>().Single();
            Assert.That(Game.Beatmap.Value, Is.TypeOf<TestWorkingBeatmap>());
            Assert.That(overlay.IsLoaded, Is.True);
            // This test host doesn't load the official mania assembly or its toolbar samples.
            if (converted)
                Game.ChildrenOfType<ToolbarRulesetSelector>().Single().Current.UnbindBindings();
            overlay.Show();
            Assert.That(overlay.State.Value, Is.EqualTo(Visibility.Visible));
            Assert.That(Game.Ruleset.Value.CreateInstance().GetAutoplayMod(), Is.Not.Null);
            overlay.PresentGameplay();
        });
        AddUntilStep("BMS preview loaded", () =>
        {
            DismissAnyNotifications();
            return Game.ScreenStack.CurrentScreen is Player { IsLoaded: true } preview && preview.ChildrenOfType<BmsDrawableRuleset>().Any();
        });
        AddStep("capture preview", () => player = (Player)Game.ScreenStack.CurrentScreen);
        AddAssert("BMS remains selected", () => Game.Ruleset.Value.ShortName, () => Is.EqualTo(Constant.SHORT_NAME));
        AddAssert("preview returns to BMS song select", () => player.GetParentScreen(), () => Is.SameAs(songSelect));
        AddUntilStep("skin editor ready", () => (editor = Game.ChildrenOfType<SkinEditor>().SingleOrDefault()!)?.IsLoaded == true);
        AddUntilStep("HUD blueprints ready", () => editor.ChildrenOfType<SkinBlueprintContainer>().Any());
        AddStep("update preview target twice in one frame", () =>
        {
            editor.UpdateTargetScreen(player);
            editor.UpdateTargetScreen(player);
        });
        AddUntilStep("HUD blueprints restored", () => editor.ChildrenOfType<SkinBlueprintContainer>().Any());
        AddStep("return to song-select target twice", () =>
        {
            editor.UpdateTargetScreen(songSelect);
            editor.UpdateTargetScreen(songSelect);
        });
        AddUntilStep("song-select blueprints ready", () => editor.ChildrenOfType<SkinBlueprintContainer>().Any());
        Container emptyTarget = null!;
        AddStep("change to a target without skin layers", () => editor.UpdateTargetScreen(emptyTarget = new Container()));
        AddUntilStep("empty-target placeholder ready", () => editor.ChildrenOfType<NonSkinnableScreenPlaceholder>().Any());
        AddStep("restore gameplay target", () => editor.UpdateTargetScreen(player));
        AddUntilStep("gameplay blueprints restored", () => editor.ChildrenOfType<SkinBlueprintContainer>().Any());
        AddStep("dispose empty target", () => emptyTarget.Dispose());
        AddStep("close skin editor", () => overlay.Hide());
    }

    private class TestManiaNote : HitObject, IHasColumn, IHasXPosition
    {
        public int Column => 0;
        public float X { get; set; } = 32;
    }

    public class TestManiaRuleset : BmsRuleset
    {
        public override string ShortName => "mania";
    }
}
