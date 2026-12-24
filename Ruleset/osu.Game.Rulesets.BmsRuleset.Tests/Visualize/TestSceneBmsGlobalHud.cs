using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input;
using osu.Framework.Input.Events;
using osu.Framework.Input.States;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay;
using osu.Game.Rulesets.BmsRuleset.UI.HudComponents;
using osu.Game.Screens.Edit;
using osu.Game.Skinning;
using osu.Game.Tests.Visual;
using osuTK;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Visualize;

[TestFixture]
public partial class TestSceneBmsGlobalHud : BmsPlayerTestScene
{
    [Cached]
    private readonly SkinEditorOverlay skinEditor = new(new ScalingContainer());

    [Cached]
    private readonly EditorClipboard clipboard = new();

    private ArgonSkin skin = null!;

    protected override TestPlayer CreatePlayer(Ruleset ruleset)
    {
        skin = new ArgonSkin(this);
        return new BmsTestSkins.SkinnedTestPlayer(new SkinProvidingContainer(skin), null);
    }

    protected override IBeatmap CreateBeatmap(RulesetInfo ruleset)
    {
        var beatmap = BmsTestBeatmaps.CreateBeatmap();
        BmsTestBeatmaps.SetupBeatmapInfo(beatmap, ruleset);
        return beatmap;
    }

    [Test]
    public void TestPlayfieldHudPositionsSurviveLayoutReload()
    {
        SkinnableContainer playfieldHud() => Player.HUDOverlay.ChildrenOfType<SkinnableContainer>()
            .Single(container => container.Lookup.Lookup == GlobalSkinnableContainers.Playfield);
        BmsJudgementDisplay judgementDisplay() => playfieldHud().Components.OfType<BmsJudgementDisplay>().Single();
        BmsComboCounter comboCounter() => playfieldHud().Components.OfType<BmsComboCounter>().Single();
        var judgementPosition = new Vector2(30, 0);
        var comboPosition = new Vector2(-40, -60);

        AddStep("load player", LoadPlayer);
        AddUntilStep("playfield HUD loaded", () => Player.IsLoaded && playfieldHud().ComponentsLoaded);
        AddAssert("default judgement position comes from the embedded skin", () => judgementDisplay().Y,
            () => Is.EqualTo(250 * LegacySkin.STABLE_MAGIC_SCALE_FACTOR));
        AddAssert("default combo position is applied", () => comboCounter().Y, () => Is.EqualTo(300));
        AddStep("move playfield components and save layout", () =>
        {
            var display = judgementDisplay();
            display.Anchor = Anchor.Centre;
            display.Origin = Anchor.Centre;
            display.Position = judgementPosition;

            var combo = comboCounter();
            combo.Anchor = Anchor.BottomRight;
            combo.Origin = Anchor.BottomRight;
            combo.Position = comboPosition;
            skin.UpdateDrawableTarget(playfieldHud());
        });
        AddStep("reload saved layout", () => playfieldHud().Reload());
        AddUntilStep("saved playfield HUD loaded", () => playfieldHud().ComponentsLoaded);
        AddAssert("saved judgement anchor is restored", () => judgementDisplay().Anchor, () => Is.EqualTo(Anchor.Centre));
        AddAssert("saved judgement position is restored", () => judgementDisplay().Position, () => Is.EqualTo(judgementPosition));
        AddAssert("saved combo anchor and origin are restored", () => (comboCounter().Anchor, comboCounter().Origin),
            () => Is.EqualTo((Anchor.BottomRight, Anchor.BottomRight)));
        AddAssert("saved combo position is restored", () => comboCounter().Position, () => Is.EqualTo(comboPosition));
    }

    [Test]
    public void TestBgaUndoRestoresFixedSizeFromFullScreen()
    {
        SkinnableContainer rulesetHud() => Player.HUDOverlay.ChildrenOfType<SkinnableContainer>()
            .Single(container => container.Lookup is { Lookup: GlobalSkinnableContainers.MainHUDComponents, Ruleset: not null });
        BmsBgaDisplay display() => rulesetHud().Components.OfType<BmsBgaDisplay>().Single();
        var size = new Vector2(320, 240);
        var position = new Vector2(20, 40);
        SkinEditor editor = null!;

        AddStep("load player", LoadPlayer);
        AddUntilStep("ruleset HUD loaded", () => Player.IsLoaded && rulesetHud().ComponentsLoaded);
        AddStep("set a fixed BGA layout", () =>
        {
            display().FillScreen.Value = false;
            display().Size = size;
            display().Position = position;
        });
        AddStep("open BGA settings in the skin editor", () =>
        {
            Add(editor = new SkinEditor(rulesetHud()));
            editor.Show();
        });
        AddUntilStep("skin editor is ready", () => editor.IsLoaded && editor.Alpha == 1);
        AddStep("select the BGA display", () => editor.SelectedComponents.Add(display()));
        waitForFullScreenSwitch();
        AddStep("enable full screen", () => fullScreen().ChildrenOfType<SwitchButton>().Single().TriggerClick());
        AddAssert("BGA fills the screen", () => display().FillScreen.Value);
        AddStep("undo full screen", () => editor.OnPressed(new KeyBindingPressEvent<PlatformAction>(new InputState(), PlatformAction.Undo)));
        AddAssert("fixed BGA layout restored", () => (display().RelativeSizeAxes, display().Size, display().Position),
            () => Is.EqualTo((Axes.None, size, position)));
        AddStep("redo full screen", () => editor.OnPressed(new KeyBindingPressEvent<PlatformAction>(new InputState(), PlatformAction.Redo)));
        AddAssert("full-screen BGA layout restored", () => (display().RelativeSizeAxes, display().Size, display().Position),
            () => Is.EqualTo((Axes.Both, Vector2.One, Vector2.Zero)));
        AddStep("reselect the BGA display after redo", () => editor.SelectedComponents.Add(display()));
        waitForFullScreenSwitch();
        AddStep("restore the full-screen default", () => fullScreen().ChildrenOfType<IconButton>()
            .Single(button => button.Icon.Equals(FontAwesome.Solid.Undo)).TriggerClick());
        AddAssert("the full-screen switch and component are back to default", () => fullScreen().Current.IsDefault && display().FillScreen.IsDefault);

        return;

        FormCheckBox fullScreen() => editor.ChildrenOfType<FormCheckBox>().Single(control => control.Caption.Equals(BmsStrings.BgaFillScreen));

        void waitForFullScreenSwitch() => AddUntilStep("full-screen switch is ready", () => editor.ChildrenOfType<FormCheckBox>()
            .Any(control => control.Caption.Equals(BmsStrings.BgaFillScreen) && control.IsLoaded));
    }

    [TestCase(Anchor.TopLeft, Anchor.TopLeft)]
    [TestCase(Anchor.TopRight, Anchor.BottomLeft)]
    [TestCase(Anchor.BottomCentre, Anchor.CentreRight)]
    public void TestRehostedBgaTracksLayoutAndDimming(Anchor anchor, Anchor origin)
    {
        BmsBgaDisplay shell() => Player.HUDOverlay.ChildrenOfType<BmsBgaDisplay>().Single();
        BmsBgaDisplay renderer() => Playfield.ChildrenOfType<BmsBgaDisplay>().Single();
        Container layers(BmsBgaDisplay display) => display.ChildrenOfType<Container>().First();
        var previousPlayfield = default(Quad);
        var previousShell = default(Quad);

        AddStep("load player", LoadPlayer);
        AddUntilStep("BGA renderer loaded and player entry complete", () => Player.IsLoaded && Player.Scale == Vector2.One
            && Playfield.ChildrenOfType<BmsBgaDisplay>().SingleOrDefault()?.IsLoaded == true);
        AddStep("move and rotate the BGA in the HUD", () =>
        {
            Playfield.RelativeSizeAxes = Axes.None;
            Playfield.Anchor = Playfield.Origin = Anchor.TopLeft;
            Playfield.Size = new Vector2(1280, 720);
            Playfield.Scale = Vector2.One;

            var display = shell();
            display.FillScreen.Value = false;
            display.Anchor = anchor;
            display.Origin = origin;
            display.Position = new Vector2(23, 37);
            display.Size = new Vector2(320, 240);
            display.Rotation = 17;
        });
        AddAssert("the renderer follows all four corners", matchesShell);
        AddStep("change playfield coordinates while preserving its on-screen quad", () =>
        {
            previousPlayfield = Playfield.ScreenSpaceDrawQuad;
            previousShell = shell().ScreenSpaceDrawQuad;
            Playfield.Size *= 0.5f;
            Playfield.Scale *= 2;
        });
        AddStep("check the unchanged on-screen bounds", () =>
        {
            var currentPlayfield = Playfield.ScreenSpaceDrawQuad;
            var currentShell = shell().ScreenSpaceDrawQuad;
            Assert.Multiple(() =>
            {
                Assert.That(quadsMatch(previousPlayfield, currentPlayfield), Is.True, $"Playfield: {previousPlayfield} -> {currentPlayfield}");
                Assert.That(quadsMatch(previousShell, currentShell), Is.True, $"Shell: {previousShell} -> {currentShell}");
            });
        });
        AddAssert("the renderer still matches the HUD geometry", matchesShell);
        AddAssert("the renderer remains behind the stage", () => renderer().Depth == float.MaxValue);

        foreach (var (dim, brightness, alpha) in new[] { (0d, 1f, 1f), (0.7, 0.3f, 1f), (1, 0f, 0f) })
        {
            AddStep($"set BGA dim to {dim}", () => ((BmsDrawableRuleset)Player.DrawableRuleset).BgaDim.Value = dim);
            AddAssert("the rendered BGA uses the selected brightness", () =>
            {
                var layer = layers(renderer());
                var colour = layer.Colour.TopLeft.SRGB;
                return layers(shell()).Alpha == 0 && layer.Alpha == alpha
                       && System.Math.Abs(colour.R - brightness) < 0.0001f
                       && System.Math.Abs(colour.G - brightness) < 0.0001f
                       && System.Math.Abs(colour.B - brightness) < 0.0001f;
            });
        }

        bool matchesShell() => quadsMatch(shell().ScreenSpaceDrawQuad, renderer().ScreenSpaceDrawQuad);

        static bool quadsMatch(Quad expected, Quad actual) =>
            (actual.TopLeft - expected.TopLeft).Length < 0.01f
            && (actual.TopRight - expected.TopRight).Length < 0.01f
            && (actual.BottomLeft - expected.BottomLeft).Length < 0.01f
            && (actual.BottomRight - expected.BottomRight).Length < 0.01f;
    }

    [Test]
    public void TestGlobalHudSurvivesEditingAndReload()
    {
        SkinnableContainer globalHud() => Player.HUDOverlay.ChildrenOfType<SkinnableContainer>()
            .Single(container => container.Lookup is { Lookup: GlobalSkinnableContainers.MainHUDComponents, Ruleset: null });
        Drawable globalContent() => ((Drawable)globalHud().Components.First()).Parent!;
        SerialisedDrawableInfo[] serialiseGlobalHud() => ((ISerialisableDrawableContainer)globalHud()).CreateSerialisedInfo().ToArray();

        AddStep("load player", LoadPlayer);
        AddUntilStep("player loaded", () => Player.IsLoaded && Player.Alpha == 1);
        AddUntilStep("global HUD loaded", () => globalHud().ComponentsLoaded);
        AddStep("stop clock", () => Player.GameplayClockContainer.Stop());
        AddAssert("native components retained", () => globalHud().Components.Count > 0);
        AddAssert("global HUD visible during BMS play", () => globalContent().Alpha == 1);

        AddStep("enter skin editing", () => skinEditor.State.Value = Visibility.Visible);
        AddUntilStep("global HUD visible in editor", () => globalContent().Alpha == 1);
        AddStep("save shared HUD layer", () => skin.UpdateDrawableTarget(globalHud()));
        AddAssert("saved layout contains all native components", () =>
            skin.LayoutInfos[GlobalSkinnableContainers.MainHUDComponents].TryGetDrawableInfo(null, out var components)
            && components.Length == globalHud().Components.Count);

        AddStep("leave skin editing", () => skinEditor.State.Value = Visibility.Hidden);
        AddAssert("global HUD stays visible after editing", () => globalContent().Alpha == 1);
        AddAssert("editing preserves saved component properties", () =>
            Newtonsoft.Json.JsonConvert.SerializeObject(serialiseGlobalHud()) ==
            Newtonsoft.Json.JsonConvert.SerializeObject(skin.LayoutInfos[GlobalSkinnableContainers.MainHUDComponents].DrawableInfo["global"]));

        AddStep("reload saved HUD", () => globalHud().Reload());
        AddUntilStep("saved HUD loaded", () => globalHud().ComponentsLoaded);
        AddAssert("saved HUD remains visible during play", () => globalContent().Alpha == 1);
        AddStep("reopen skin editing", () => skinEditor.State.Value = Visibility.Visible);
        AddUntilStep("saved HUD visible in editor", () => globalContent().Alpha == 1);
        AddAssert("native components survive reload", () => globalHud().Components.Count > 0);
        AddStep("close skin editing", () => skinEditor.State.Value = Visibility.Hidden);
    }
}
