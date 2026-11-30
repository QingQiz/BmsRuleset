using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Testing;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay.Drawables;
using osu.Game.Rulesets.BmsRuleset.UI.HudComponents;
using osu.Game.Rulesets.Scoring;
using osu.Game.Skinning;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Visualize;

public partial class TestSceneBmsJudgementImages : BmsPlayerTestScene
{
    [Cached]
    private readonly OverlayColourProvider colourProvider = new(OverlayColourScheme.Blue);

    protected override IBeatmap CreateBeatmap(RulesetInfo ruleset)
    {
        var beatmap = BmsTestBeatmaps.CreateBeatmap();
        BmsTestBeatmaps.SetupBeatmapInfo(beatmap, ruleset);
        return beatmap;
    }

    [TestCase(false, "j-good.png", 178, 50, 1)]
    [TestCase(false, "mania-hit300g-0@2x.png", 376, 182, 2)]
    [TestCase(true, "hit300@2x.png", 206, 120, 2)]
    public void TestJudgementImagesAreIndependentAndSurviveLayoutReload(bool classic, string builtInImage, int builtInWidth, int builtInHeight, float builtInScale)
    {
        const string image_name = "custom-judgement.png";
        const int image_width = 93;
        const int image_height = 19;
        FillFlowContainer settings = null!;

        AddStep("add an image to a copy of the built-in skin", () =>
        {
            skins().CurrentSkinInfo.Value = classic ? skins().DefaultClassicSkin.SkinInfo : skins().CurrentSkinInfo.Default;
            skins().EnsureMutableSkin();
            skins().CurrentSkinInfo.Value.PerformWrite(skin =>
            {
                using var image = new Image<Rgba32>(image_width, image_height, new Rgba32(255, 255, 255));
                using var png = new MemoryStream();
                image.SaveAsPng(png);
                png.Position = 0;
                skins().AddFile(skin, png, image_name);
            });
        });
        AddStep("load player", LoadPlayer);
        AddUntilStep("playfield HUD loaded", () => Player.IsLoaded && playfieldHud().ComponentsLoaded);
        AddStep("open judgement display settings", () =>
        {
            Add(settings = new FillFlowContainer
            {
                Anchor = Anchor.TopRight,
                Origin = Anchor.TopRight,
                Width = 250,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                ChildrenEnumerable = display().CreateSettingsControls()
            });
        });
        AddUntilStep("each grade offers default, imported, and built-in images", () =>
            controls().Count() == 6 && controls().All(control => control.IsLoaded
                && control.Items.Contains(string.Empty) && control.Items.Contains(image_name) && control.Items.Contains(builtInImage)));
        AddStep("choose the imported image only for E-POOR", () =>
            controls().Single(control => control.Caption.Equals(BmsStrings.JudgementDisplayMissImage)).Current.Value = image_name);
        AddAssert("POOR keeps its own default image", () => display().MissImage.Value == image_name && display().MehImage.IsDefault);
        AddAssert("only one grade uses the custom image", () => customJudgements().Count(), () => Is.EqualTo(1));
        var customJudgementWasVisible = false;
        AddStep("show an E-POOR judgement", () =>
        {
            Player.GameplayClockContainer.Stop();
            var customJudgement = customJudgements().Single();
            customJudgement.OnUpdate += observeJudgement;
            ((BmsDrawableRuleset)Player.DrawableRuleset).GameplayEvents.RaiseJudgementDisplayed(HitResult.Miss);

            void observeJudgement(Drawable drawable)
            {
                if (drawable.Parent?.Alpha > 0 && customJudgement.Drawable.Alpha > 0)
                {
                    customJudgementWasVisible = true;
                    drawable.OnUpdate -= observeJudgement;
                }
            }
        });
        AddUntilStep("the custom judgement is visible", () => customJudgementWasVisible);
        AddStep("choose a built-in image for PGREAT", () =>
            controls().Single(control => control.Caption.Equals(BmsStrings.JudgementDisplayPerfectImage)).Current.Value = builtInImage);
        AddAssert("the built-in image and its display scale are applied", selectedBuiltInImageIsReady);
        AddStep("save and reload the playfield layout", () =>
        {
            skins().CurrentSkin.Value.UpdateDrawableTarget(playfieldHud());
            playfieldHud().Reload();
        });
        AddUntilStep("both choices render after reload", () => playfieldHud().ComponentsLoaded && display().MissImage.Value == image_name
            && customJudgements().Count() == 1 && selectedBuiltInImageIsReady());
        AddStep("restore the grade's default image", () => display().MissImage.SetDefault());
        AddAssert("no grade uses the custom file", () => !customJudgements().Any());

        return;

        IEnumerable<FormDropdown<string>> controls() => settings.ChildrenOfType<FormDropdown<string>>();

        SkinManager skins() => Dependencies.Get<SkinManager>();

        bool selectedBuiltInImageIsReady() => display().PerfectImage.Value == builtInImage && display().ChildrenOfType<BmsJudgementDrawable>()
            .Select(d => d.Drawable).OfType<BmsJudgementPiece>().Any(piece => piece.ChildrenOfType<Sprite>()
                .Any(sprite => sprite.Texture is { } texture && texture.Width == builtInWidth && texture.Height == builtInHeight && texture.ScaleAdjust == builtInScale));

        IEnumerable<BmsJudgementDrawable> customJudgements() => display().ChildrenOfType<BmsJudgementDrawable>()
            .Where(d => d.Drawable.ChildrenOfType<Sprite>().Any(sprite => sprite.Texture is { Width: image_width, Height: image_height }));
    }

    [Test]
    public void TestMalodyMissUsesPoorImage()
    {
        AddStep("load Malody player", () => LoadPlayer([new BmsModMalodyProfile()]));
        AddUntilStep("playfield HUD loaded", () => Player.IsLoaded && playfieldHud().ComponentsLoaded);
        AddStep("set different POOR and E-POOR images", () =>
        {
            Player.GameplayClockContainer.Stop();
            display().MehImage.Value = "mania-hit300g-0@2x.png";
            display().MissImage.Value = "j-good.png";
            display().ShowEmptyPoor.Value = false;
            ((BmsDrawableRuleset)Player.DrawableRuleset).GameplayEvents.RaiseJudgementDisplayed(HitResult.Miss);
        });
        AddUntilStep("Malody MISS displays the POOR image", () => display().ChildrenOfType<BmsJudgementDrawable>()
            .Any(drawable => drawable.Parent?.Alpha > 0 && drawable.Drawable.Alpha > 0 && drawable.Drawable.ChildrenOfType<Sprite>()
                .Any(sprite => sprite.Texture is { Width: 376, Height: 182, ScaleAdjust: 2 })));
    }

    private SkinnableContainer playfieldHud() => Player.HUDOverlay.ChildrenOfType<SkinnableContainer>()
        .Single(container => container.Lookup.Lookup == GlobalSkinnableContainers.Playfield);

    private BmsJudgementDisplay display() => playfieldHud().Components.OfType<BmsJudgementDisplay>().Single();

    [TearDownSteps]
    public void RestoreDefaultSkin() => AddStep("restore default skin", () => Dependencies.Get<SkinManager>().CurrentSkinInfo.SetDefault());
}
