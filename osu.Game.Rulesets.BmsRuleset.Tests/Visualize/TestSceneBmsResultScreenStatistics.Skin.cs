using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Game.Database;
using osu.Game.Graphics.Containers;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Rulesets.BmsRuleset.UI.Result;
using osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;
using osu.Game.Screens;
using osu.Game.Screens.Play.HUD;
using osu.Game.Skinning;
using osu.Game.Skinning.Components;
using osuTK;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Visualize;

public partial class TestSceneBmsResultScreenStatistics
{
    [Test]
    public void TestFixedAnchorAcrossResizeAndUndo()
    {
        TestBmsSoloResultsScreen screen = null!;
        BmsResultLayout layout = null!;
        SkinEditorChangeHandler changes = null!;
        OsuScreenStack stack = null!;
        var position = new Vector2(-360, -120);
        var size = Vector2.Zero;

        BmsResultTiming timing() => layout.Components.OfType<BmsResultTiming>().Single();
        bool aligned()
        {
            var view = screen.ChildrenOfType<BmsResultFastSlow>().Single().FindClosestParent<BmsResultSection>()!;
            var bounds = view.ScreenSpaceDrawQuad;
            var target = timing().ScreenSpaceDrawQuad;
            return Vector2.Distance(bounds.TopLeft, target.TopLeft) < 0.1f && Vector2.Distance(bounds.BottomRight, target.BottomRight) < 0.1f;
        }

        AddStep("open widescreen results", () =>
        {
            Child = stack = new OsuScreenStack { RelativeSizeAxes = Axes.None, Size = new Vector2(1280, 720) };
            stack.Push(screen = new TestBmsSoloResultsScreen(createScore()));
        });
        AddUntilStep("automatic layout ready", () => screen.IsLoaded && (layout = screen.ResultLayout).ComponentsLoaded
            && timing().DrawWidth > 100 && ChartsFitViewport(screen));
        AddStep("add native component only", () =>
        {
            changes = new SkinEditorChangeHandler(layout);
            changes.BeginChange();
            layout.Add(new BoxElement());
            changes.EndChange();
        });
        AddUntilStep("unmoved cards retain their rows", () => layout.IsCustom && aligned() && ChartsUseExpectedRows(screen));
        AddStep("fix timing to bottom right and rotate", () =>
        {
            changes.BeginChange();
            var card = timing();
            card.UsesFixedAnchor = true;
            card.Anchor = card.Origin = Anchor.BottomRight;
            card.Position = position;
            card.Rotation = 12;
            card.Scale = new Vector2(0.8f);
            size = card.Size;
            changes.EndChange();
        });
        AddUntilStep("rotated card aligned", aligned);
        AddStep("switch to 4:3", () => stack.Size = new Vector2(1024, 768));
        AddUntilStep("cards reflow", () => timing().Size != size && aligned());
        AddAssert("fixed offset preserved", () => timing().Position, () => Is.EqualTo(position));
        AddStep("undo at new aspect", () => changes.RestoreState(-1));
        AddUntilStep("native component retained and timing restored", () => layout.Components.OfType<BoxElement>().Any()
            && !timing().UsesFixedAnchor && timing().Rotation == 0 && aligned());
        AddStep("redo at new aspect", () => changes.RestoreState(1));
        AddUntilStep("fixed transform restored", () => timing().UsesFixedAnchor && timing().Position == position && timing().Rotation == 12 && aligned());
        AddStep("return to widescreen", () => stack.Size = new Vector2(1280, 720));
        AddUntilStep("no drift after round trip", () => Vector2.Distance(timing().Size, size) < 0.1f && timing().Position == position && aligned());
        AddStep("finish editing", () => changes.Dispose());
    }

    [Test]
    public void TestResultsLayoutIsolatedFromGlobalAndOtherSkins()
    {
        TestBmsSoloResultsScreen screen = null!;
        Live<SkinInfo> savedSkin = null!;
        SkinManager skins = null!;
        BmsResultLayout layout = null!;
        SkinnableContainer native = null!;
        Container root = null!;
        SkinEditorChangeHandler changes = null!;
        var savedPosition = Vector2.Zero;
        var savedWidth = 0f;
        const GlobalSkinnableContainers results = GlobalSkinnableContainers.Results;

        Skin skin() => skins.CurrentSkin.Value;
        SkinLayoutInfo layouts() => skin().LayoutInfos[results];
        BmsResultTiming timing() => layout.Components.OfType<BmsResultTiming>().Single();
        BmsResultSection timingView() => screen.ChildrenOfType<BmsResultFastSlow>().Single().FindClosestParent<BmsResultSection>()!;

        AddStep("prepare skin with global results", () =>
        {
            skins = Dependencies.Get<SkinManager>();
            skins.CurrentSkinInfo.SetDefault();
            skins.EnsureMutableSkin();
            savedSkin = skins.CurrentSkinInfo.Value;
            skin().LayoutInfos[results] = new SkinLayoutInfo();
            using var box = new BoxElement { X = 37 };
            layouts().Update(null, [box.CreateSerialisedInfo()]);
            var stack = new OsuScreenStack { RelativeSizeAxes = Axes.Both };
            Child = root = new Container { RelativeSizeAxes = Axes.Both, Child = stack };
            stack.Push(screen = new TestBmsSoloResultsScreen(createScore()));
        });
        AddUntilStep("default BMS cards fit", () => screen.IsLoaded && ChartsFitViewport(screen) && OverviewFitsViewport(screen)
            && (layout = screen.ChildrenOfType<BmsResultLayout>().Single()).ComponentsLoaded && timing().DrawHeight == timingView().DrawHeight);
        AddStep("save without editing", () =>
        {
            Assert.That(layout.Components, Has.Count.EqualTo(9));
            Assert.That(layout.IsCustom, Is.False);
            skin().UpdateDrawableTarget(layout);
            Assert.That(layouts().DrawableInfo.Keys, Is.EquivalentTo(new[] { "global" }));
        });
        AddStep("move and resize timing and remove gauge", () =>
        {
            changes = new SkinEditorChangeHandler(layout);
            changes.BeginChange();
            savedPosition = timing().Position += new Vector2(30, -15);
            savedWidth = timing().Width -= 25;
            layout.Remove(layout.Components.OfType<BmsResultGauge>().Single(), true);
            changes.EndChange();
        });
        AddUntilStep("timing follows the editor", () => layout.IsCustom && timingView().DrawWidth == savedWidth
            && Vector2.Distance(timingView().ScreenSpaceDrawQuad.Centre, timing().ScreenSpaceDrawQuad.Centre) < 0.1f);
        AddStep("save and undo first change", () =>
        {
            skin().UpdateDrawableTarget(layout);
            changes.RestoreState(-1);
        });
        AddUntilStep("undo restores automatic grid", () => !layout.IsCustom && layout.Components.Count == 9
            && timingView().RelativeSizeAxes == Axes.Both && ChartsFitViewport(screen));
        AddStep("autosave and redo", () =>
        {
            skin().UpdateDrawableTarget(layout);
            Assert.That(layouts().DrawableInfo.Keys, Is.EquivalentTo(new[] { "global" }));
            changes.RestoreState(1);
            changes.Dispose();
        });
        AddUntilStep("redo restores edit", () => layout.IsCustom && timing().Position == savedPosition && layout.Components.Count == 8);
        AddStep("save and switch to classic", () =>
        {
            skin().UpdateDrawableTarget(layout);
            Assert.That(layouts().DrawableInfo["global"].Single().Position.X, Is.EqualTo(37));
            skins.Save(skin());
            skins.CurrentSkinInfo.Value = skins.DefaultClassicSkin.SkinInfo;
        });
        AddUntilStep("classic has original grid", () => layout.ComponentsLoaded && !layout.IsCustom
            && layout.Components.Count == 9 && ChartsFitViewport(screen) && OverviewFitsViewport(screen));
        AddStep("reload saved skin", () => skins.CurrentSkinInfo.Value = savedSkin);
        AddUntilStep("custom layout restored", () => layout.IsCustom && layout.Components.Count == 8 && timingView().DrawWidth == savedWidth
            && timing().Position == savedPosition && !screen.ChildrenOfType<BmsGaugeHistoryGraph>().Single().FindClosestParent<OsuScrollContainer>()!.IsPresent
            && Vector2.Distance(timingView().ScreenSpaceDrawQuad.Centre, timing().ScreenSpaceDrawQuad.Centre) < 0.1f);
        AddStep("load global results", () => root.Add(native = new SkinnableContainer(new GlobalSkinnableContainerLookup(results))));
        AddUntilStep("native layout unchanged", () => native.ComponentsLoaded && native.Components.Single() is BoxElement { X: 37 });
        AddStep("edit and reset global results", () =>
        {
            ((BoxElement)native.Components.Single()).X = 53;
            skin().UpdateDrawableTarget(native);
            skin().ResetDrawableTarget(native);
            Assert.That(layouts().DrawableInfo.Keys, Is.EquivalentTo(new[] { Constant.SHORT_NAME }));
            var offset = layouts().DrawableInfo[Constant.SHORT_NAME].Single(info => info.Type == typeof(BmsResultTiming)).Position;
            Assert.That(Vector2.Distance(offset, new Vector2(30, -15)), Is.LessThan(0.01f));
            skin().UpdateDrawableTarget(native);
        });
        AddStep("load a skin containing an in-game counter", () =>
        {
            using var counter = new ArgonComboCounter();
            layouts().Update(layout.Lookup.Ruleset, [counter.CreateSerialisedInfo(), .. layouts().DrawableInfo[Constant.SHORT_NAME]]);
            layout.Reload();
        });
        AddUntilStep("incompatible counter skipped without losing edits", () => layout.ComponentsLoaded
            && layout.Components.Count == 8 && timing().Position == savedPosition && timingView().DrawWidth == savedWidth);
        AddStep("save and reload an intentionally empty layout", () =>
        {
            foreach (var card in layout.Components.ToArray())
                layout.Remove(card, true);
            skin().UpdateDrawableTarget(layout);
            layout.Reload();
        });
        AddUntilStep("empty layout stays empty", () => layout.IsCustom && layout.Components.Count == 0 && !timingView().IsPresent);
        AddStep("reset BMS only", () =>
        {
            skin().ResetDrawableTarget(layout);
            layout.Reload();
        });
        AddUntilStep("original responsive layout restored", () => layout.ComponentsLoaded && !layout.IsCustom
            && ChartsFitViewport(screen) && OverviewFitsViewport(screen) && timingView().RelativeSizeAxes == Axes.Both);
        AddStep("save reverted layout", () =>
        {
            skin().UpdateDrawableTarget(layout);
            Assert.That(layouts().DrawableInfo.Keys, Is.EquivalentTo(new[] { "global" }));
            Assert.That(layouts().DrawableInfo["global"].Single().Position.X, Is.EqualTo(53));
            root.Remove(native, true);
            skins.CurrentSkinInfo.SetDefault();
        });
    }
}
