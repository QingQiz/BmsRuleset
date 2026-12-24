using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Animations;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.Textures;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Localisation;
using osu.Framework.Testing;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.IO;
using osu.Game.Overlays;
using osu.Game.Overlays.Settings;
using osu.Game.Overlays.SkinEditor;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay.Components;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay.Drawables;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay.Drawables.Objects;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay.Drawables.Objects.LnHelper;
using osu.Game.Rulesets.BmsRuleset.UI.HudComponents;
using osu.Game.Rulesets.BmsRuleset.UI.Settings.Components;
using osu.Game.Rulesets.BmsRuleset.UI.Skinning.Components;
using osu.Game.Rulesets.BmsRuleset.UI.Skinning.Configuration;
using osu.Game.Rulesets.BmsRuleset.UI.Skinning.Legacy;
using osu.Game.Rulesets.BmsRuleset.UI.Skinning.NoteTextures;
using osu.Game.Rulesets.BmsRuleset.UI.Skinning.Runtime;
using osu.Game.Screens.Edit;
using osu.Game.Skinning;
using osu.Game.Tests.Visual;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;
using SixLabors.ImageSharp;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Visualize;

[TestFixture]
public partial class TestSceneBmsSkins : BmsPlayerTestScene
{
    [Cached]
    private OverlayColourProvider colourProvider = new(OverlayColourScheme.Purple);

    private BmsTestSkins.SkinKind skinKind;

    protected override TestPlayer CreatePlayer(Ruleset ruleset)
        => CreateBmsPlayer(BmsTestReplays.CreateReplayFrames, skinKind);

    protected override IBeatmap CreateBeatmap(RulesetInfo ruleset)
    {
        var beatmap = BmsTestBeatmaps.CreateBeatmap();
        BmsTestBeatmaps.SetupBeatmapInfo(beatmap, ruleset);
        return beatmap;
    }

    private void createSkinScene(BmsTestSkins.SkinKind kind)
    {
        this.AddSetupStep($"use {kind} skin", () => skinKind = kind);
        this.AddSetupStep("load player", LoadPlayer);
        this.AddSetupUntilStep("player loaded", () => Player.IsLoaded && Player.Alpha == 1);
        this.AddSetupAssert("beatmap loaded", () => Player.LoadedBeatmapSuccessfully);
        this.AddSetupAssert("loaded bms drawable ruleset", () => Player.DrawableRuleset, Is.TypeOf<BmsDrawableRuleset>());
        this.AddSetupAssert("loaded bms playfield", () => Player.DrawableRuleset.Playfield, Is.TypeOf<BmsPlayfield>());
        this.AddSetupUntilStep("gameplay hud loaded", () => Player.HUDOverlay.IsLoaded);
        this.AddSetupUntilStep("hud skin components loaded", () => Player.HUDOverlay.ChildrenOfType<SkinnableContainer>().All(c => c.ComponentsLoaded));
        this.AddSetupUntilStep("bms stage loaded", () => Playfield.Stage.IsLoaded);
        if (kind == BmsTestSkins.SkinKind.Legacy)
            addLegacySkinRuntimeCoverageAssertions();

        this.AddSetupUntilStep("all hit results produced",
            () => BmsRuleset.STATIC_VALID_HIT_RESULTS.All(result => Player.ScoreProcessor.Statistics.GetValueOrDefault(result) > 0));
        this.AddSetupUntilStep("judgement hud active", () =>
        {
            var display = Player.HUDOverlay.ChildrenOfType<BmsJudgementDisplay>().SingleOrDefault();
            return display?.ChildrenOfType<BmsJudgementDrawable>().Any(d => d.Parent?.Alpha > 0 && d.Alpha > 0 && d.DrawWidth > 0 && d.DrawHeight > 0) == true;
        });
        this.AddSetupAssert("score changed", () => Player.ScoreProcessor.TotalScore.Value, Is.GreaterThan(0));
        AddStep("skin scene complete", () => { });
    }

    private void addLegacySkinRuntimeCoverageAssertions()
    {
        const int animated_body_column = 1;
        const int animated_tail_column = 7;
        Sprite[] bodySpritesBeforeReload = null;

        this.AddSetupUntilStep("stage HUD uses skin.ini width", () =>
            Player.HUDOverlay.ChildrenOfType<BmsStageHud>().SingleOrDefault() is { Width: > 0 }
            && Precision.AlmostEquals(Playfield.Stage.Scale.X, 1));

        this.AddSetupUntilStep("legacy LN skin coverage held", () =>
            Player.GameplayClockContainer.CurrentTime >= BmsTestBeatmaps.LN_SKIN_COVERAGE_START_TIME + 95);
        this.AddSetupAssert("held LN body uses normal tint", () =>
            longNoteBodyOf(liveSkinCoverageLongNote(animated_body_column)) is { } body
            && body.Colour == Color4.White
            && body.ChildrenOfType<Sprite>().Any(s => s.Alpha > 0 && s.Texture != null));
        this.AddSetupAssert("animated LN body uses one stretched sprite", () =>
            longNoteBodyOf(liveSkinCoverageLongNote(animated_body_column)) is { Masking: false } body
            && body.ChildrenOfType<Sprite>().Count(sprite => sprite.Alpha > 0 && sprite.Texture != null) == 1);
        this.AddSetupUntilStep("animated LN body advances frames while held", () =>
            bodyAnimationFrameCount(longNoteBodyOf(liveSkinCoverageLongNote(animated_body_column))) == 2
            && currentBodyAnimationFrame(longNoteBodyOf(liveSkinCoverageLongNote(animated_body_column))) == 1);
        this.AddSetupAssert("pausing body animation preserves its frame during geometry updates", () =>
        {
            var body = longNoteBodyOf(liveSkinCoverageLongNote(animated_body_column));
            var frame = currentBodyAnimationFrame(body);
            body.UpdateAnimation(false);
            body.UpdateBody(Math.Max(1, body.DrawHeight), false, false);
            return currentBodyAnimationFrame(body) == frame;
        });
        this.AddSetupAssert("animated LN tail renders multi-frame drawable", () =>
            liveSkinCoverageLongNote(animated_tail_column)?.ChildrenOfType<BmsResolvedTextureAnimation>().Any() == true);
        this.AddSetupStep("capture LN body sprites", () =>
            bodySpritesBeforeReload = longNoteBodyOf(liveSkinCoverageLongNote(animated_body_column)).ChildrenOfType<Sprite>().ToArray());
        this.AddSetupStep("reload skin source", () =>
            typeof(SkinProvidingContainer).GetMethod("TriggerSourceChanged", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(((BmsTestSkins.SkinnedTestPlayer)Player).SkinSource, null));
        this.AddSetupUntilStep("stage HUD survives skin reload", () =>
            Player.HUDOverlay.ChildrenOfType<BmsStageHud>().Count() == 1
            && Playfield.Stage.HasHudTransform
            && Precision.AlmostEquals(Playfield.Stage.Scale.X, 1));
        this.AddSetupUntilStep("LN body reloads after skin change", () =>
            longNoteBodyOf(liveSkinCoverageLongNote(animated_body_column)).ChildrenOfType<Sprite>()
                .Any(sprite => sprite.Alpha > 0 && !bodySpritesBeforeReload.Contains(sprite)));
    }

    private void assertLegacySkinConfigResolves()
    {
        ISkinSource skin() => ((BmsTestSkins.SkinnedTestPlayer)Player).SkinSource;

        AddAssert("per-column background colours resolve", () =>
                Enumerable.Range(0, BmsTestLegacySkin.COLUMN_COUNT)
                    .Select(c => getConfig<Color4>(LegacyManiaSkinConfigurationLookups.ColumnBackgroundColour, BmsSkinComponents.ColumnBackground, c, skin()).GetValueOrDefault())
                    .ToArray(),
            () => Is.EqualTo(Enumerable.Range(0, BmsTestLegacySkin.COLUMN_COUNT).Select(BmsTestLegacySkin.ExpectedColumnBackgroundColour).ToArray()));

        AddAssert("per-column light colours resolve", () =>
                Enumerable.Range(0, BmsTestLegacySkin.COLUMN_COUNT)
                    .Select(c => getConfig<Color4>(LegacyManiaSkinConfigurationLookups.ColumnLightColour, BmsSkinComponents.ColumnBackground, c, skin()).GetValueOrDefault())
                    .ToArray(),
            () => Is.EqualTo(Enumerable.Range(0, BmsTestLegacySkin.COLUMN_COUNT).Select(BmsTestLegacySkin.ExpectedColumnLightColour).ToArray()));

        AddAssert("per-column key images resolve", () =>
                Enumerable.Range(0, BmsTestLegacySkin.COLUMN_COUNT)
                    .Select(c => getConfigString(LegacyManiaSkinConfigurationLookups.KeyImage, BmsSkinComponents.KeyArea, c, skin()))
                    .ToArray(),
            () => Is.EqualTo(Enumerable.Range(0, BmsTestLegacySkin.COLUMN_COUNT).Select(BmsTestLegacySkin.KeyImage).ToArray()));

        AddAssert("per-column key-down images resolve", () =>
                Enumerable.Range(0, BmsTestLegacySkin.COLUMN_COUNT)
                    .Select(c => getConfigString(LegacyManiaSkinConfigurationLookups.KeyImageDown, BmsSkinComponents.KeyArea, c, skin()))
                    .ToArray(),
            () => Is.EqualTo(Enumerable.Range(0, BmsTestLegacySkin.COLUMN_COUNT).Select(BmsTestLegacySkin.KeyImageDown).ToArray()));

        AddAssert("per-column note images resolve", () =>
                Enumerable.Range(0, BmsTestLegacySkin.COLUMN_COUNT)
                    .Select(c => getConfigString(LegacyManiaSkinConfigurationLookups.NoteImage, BmsSkinComponents.Note, c, skin()))
                    .ToArray(),
            () => Is.EqualTo(Enumerable.Range(0, BmsTestLegacySkin.COLUMN_COUNT).Select(BmsTestLegacySkin.NoteImage).ToArray()));

        AddAssert("hold note body image resolves",
            () => getConfigString(LegacyManiaSkinConfigurationLookups.HoldNoteBodyImage, BmsSkinComponents.HoldNoteBody, 0, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.HOLD_NOTE_BODY_IMAGE));
        AddAssert("animated hold note body images resolve per column",
            () => BmsTestLegacySkin.ANIMATED_HOLD_BODY_COLUMNS
                .Select(c => getConfigString(LegacyManiaSkinConfigurationLookups.HoldNoteBodyImage, BmsSkinComponents.HoldNoteBody, c, skin()))
                .ToArray(),
            () => Is.EqualTo(BmsTestLegacySkin.ANIMATED_HOLD_BODY_COLUMNS.Select(BmsTestLegacySkin.HoldNoteBodyImage).ToArray()));
        AddAssert("hold note tail image resolves",
            () => getConfigString(LegacyManiaSkinConfigurationLookups.HoldNoteTailImage, BmsSkinComponents.HoldNoteTail, 1, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.HOLD_NOTE_TAIL_IMAGE));
        AddAssert("animated hold note tail images resolve per column",
            () => BmsTestLegacySkin.ANIMATED_HOLD_TAIL_COLUMNS
                .Select(c => getConfigString(LegacyManiaSkinConfigurationLookups.HoldNoteTailImage, BmsSkinComponents.HoldNoteTail, c, skin()))
                .ToArray(),
            () => Is.EqualTo(BmsTestLegacySkin.ANIMATED_HOLD_TAIL_COLUMNS.Select(BmsTestLegacySkin.HoldNoteTailImage).ToArray()));
        AddAssert("mine image resolves",
            () => getConfigString(LegacyManiaSkinConfigurationLookups.Hit100, BmsSkinComponents.Mine, 1, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.MINE_IMAGE));
        AddAssert("explosion image resolves",
            () => getConfigString(LegacyManiaSkinConfigurationLookups.ExplosionImage, BmsSkinComponents.HitExplosion, 1, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.EXPLOSION_IMAGE));
        AddAssert("hold note light image resolves",
            () => getConfigString(LegacyManiaSkinConfigurationLookups.HoldNoteLightImage, BmsSkinComponents.HitExplosion, 1, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.HOLD_NOTE_LIGHT_IMAGE));
        AddAssert("hit target image resolves",
            () => getConfigString(LegacyManiaSkinConfigurationLookups.HitTargetImage, BmsSkinComponents.HitTarget, null, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.HIT_TARGET_IMAGE));
        AddAssert("left stage image resolves",
            () => getConfigString(LegacyManiaSkinConfigurationLookups.LeftStageImage, BmsSkinComponents.StageBackground, null, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.LEFT_STAGE_IMAGE));
        AddAssert("right stage image resolves",
            () => getConfigString(LegacyManiaSkinConfigurationLookups.RightStageImage, BmsSkinComponents.StageBackground, null, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.RIGHT_STAGE_IMAGE));
        AddAssert("bottom stage image resolves",
            () => getConfigString(LegacyManiaSkinConfigurationLookups.BottomStageImage, BmsSkinComponents.StageForeground, null, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.BOTTOM_STAGE_IMAGE));
        AddAssert("stage light image resolves",
            () => getConfigString(LegacyManiaSkinConfigurationLookups.LightImage, BmsSkinComponents.StageBackground, null, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.LIGHT_IMAGE));

        AddAssert("hit position resolves",
            () => getConfig<float>(LegacyManiaSkinConfigurationLookups.HitPosition, BmsSkinComponents.HitTarget, null, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.ExpectedHitPosition));
        AddAssert("light position resolves",
            () => getConfig<float>(LegacyManiaSkinConfigurationLookups.LightPosition, BmsSkinComponents.HitTarget, null, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.ExpectedLightPosition));
        AddAssert("score position resolves",
            () => getConfig<float>(LegacyManiaSkinConfigurationLookups.ScorePosition, BmsSkinComponents.HitTarget, null, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.ExpectedScorePosition));
        AddAssert("combo position resolves",
            () => getConfig<float>(LegacyManiaSkinConfigurationLookups.ComboPosition, BmsSkinComponents.HitTarget, null, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.ExpectedComboPosition));
        AddAssert("show judgement line resolves",
            () => getConfig<bool>(LegacyManiaSkinConfigurationLookups.ShowJudgementLine, BmsSkinComponents.HitTarget, null, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.ExpectedShowJudgementLine));

        AddAssert("bar line colour resolves",
            () => getConfig<Color4>(LegacyManiaSkinConfigurationLookups.BarLineColour, BmsSkinComponents.BarLine, null, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.ExpectedBarLineColour));
        AddAssert("column line colour resolves",
            () => getConfig<Color4>(LegacyManiaSkinConfigurationLookups.ColumnLineColour, BmsSkinComponents.ColumnBackground, null, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.ExpectedColumnLineColour));
        AddAssert("judgement line colour resolves",
            () => getConfig<Color4>(LegacyManiaSkinConfigurationLookups.JudgementLineColour, BmsSkinComponents.HitTarget, null, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.ExpectedJudgementLineColour));
        AddAssert("combo break colour resolves",
            () => getConfig<Color4>(LegacyManiaSkinConfigurationLookups.ComboBreakColour, BmsSkinComponents.BarLine, null, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.ExpectedComboBreakColour));

        AddAssert("barline height resolves",
            () => getConfig<float>(LegacyManiaSkinConfigurationLookups.BarLineHeight, BmsSkinComponents.BarLine, null, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.ExpectedBarlineHeight));
        AddAssert("width-for-note-height-scale resolves",
            () => getConfig<float>(LegacyManiaSkinConfigurationLookups.WidthForNoteHeightScale, BmsSkinComponents.Note, 1, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.ExpectedWidthForNoteHeightScale));
        AddAssert("per-column width resolves", () =>
                Enumerable.Range(0, BmsTestLegacySkin.COLUMN_COUNT)
                    .Select(c => getConfig<float>(LegacyManiaSkinConfigurationLookups.ColumnWidth, BmsSkinComponents.ColumnBackground, c, skin()).GetValueOrDefault())
                    .ToArray(),
            () => Is.EqualTo(Enumerable.Range(0, BmsTestLegacySkin.COLUMN_COUNT).Select(BmsTestLegacySkin.ExpectedColumnWidth).ToArray()));
        AddAssert("per-column left line width resolves", () =>
                Enumerable.Range(0, BmsTestLegacySkin.COLUMN_COUNT)
                    .Select(c => getConfig<float>(LegacyManiaSkinConfigurationLookups.LeftLineWidth, BmsSkinComponents.ColumnBackground, c, skin()).GetValueOrDefault())
                    .ToArray(),
            () => Is.EqualTo(Enumerable.Range(0, BmsTestLegacySkin.COLUMN_COUNT).Select(BmsTestLegacySkin.ExpectedLeftLineWidth).ToArray()));
        AddAssert("per-column right line width resolves", () =>
                Enumerable.Range(0, BmsTestLegacySkin.COLUMN_COUNT)
                    .Select(c => getConfig<float>(LegacyManiaSkinConfigurationLookups.RightLineWidth, BmsSkinComponents.ColumnBackground, c, skin()).GetValueOrDefault())
                    .ToArray(),
            () => Is.EqualTo(Enumerable.Range(0, BmsTestLegacySkin.COLUMN_COUNT).Select(BmsTestLegacySkin.ExpectedRightLineWidth).ToArray()));
        AddAssert("per-column right spacing resolves", () =>
                Enumerable.Range(0, BmsTestLegacySkin.COLUMN_COUNT - 1)
                    .Select(c => getConfig<float>(LegacyManiaSkinConfigurationLookups.RightColumnSpacing, BmsSkinComponents.ColumnBackground, c, skin()).GetValueOrDefault())
                    .ToArray(),
            () => Is.EqualTo(Enumerable.Range(0, BmsTestLegacySkin.COLUMN_COUNT - 1).Select(BmsTestLegacySkin.ExpectedRightColumnSpacing).ToArray()));
        AddAssert("rightmost column has no outer spacing",
            () => getConfig<float>(LegacyManiaSkinConfigurationLookups.RightColumnSpacing, BmsSkinComponents.ColumnBackground, BmsTestLegacySkin.COLUMN_COUNT - 1, skin()),
            () => Is.Null);
        // Left spacing is null for the leftmost column (no gap to its left), so assert columns 1..7 only.
        AddAssert("per-column left spacing resolves", () =>
                Enumerable.Range(1, BmsTestLegacySkin.COLUMN_COUNT - 1)
                    .Select(c => getConfig<float>(LegacyManiaSkinConfigurationLookups.LeftColumnSpacing, BmsSkinComponents.ColumnBackground, c, skin()).GetValueOrDefault())
                    .ToArray(),
            () => Is.EqualTo(Enumerable.Range(1, BmsTestLegacySkin.COLUMN_COUNT - 1).Select(BmsTestLegacySkin.ExpectedLeftColumnSpacing).ToArray()));
        AddAssert("minimum column width resolves",
            () => getConfig<float>(LegacyManiaSkinConfigurationLookups.MinimumColumnWidth, BmsSkinComponents.ColumnBackground, null, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.ExpectedMinimumColumnWidth));
        AddAssert("keys under notes resolves",
            () => getConfig<bool>(LegacyManiaSkinConfigurationLookups.KeysUnderNotes, BmsSkinComponents.ColumnBackground, null, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.ExpectedKeysUnderNotes()));
        AddAssert("light frame per second resolves",
            () => getConfig<int>(LegacyManiaSkinConfigurationLookups.LightFramePerSecond, BmsSkinComponents.StageBackground, null, skin()),
            () => Is.EqualTo(BmsTestLegacySkin.ExpectedLightFramePerSecond));

        AddAssert("judgement images resolve", () => new[]
        {
            getConfigString(LegacyManiaSkinConfigurationLookups.Hit300g, BmsSkinComponents.HitTarget, null, skin()),
            getConfigString(LegacyManiaSkinConfigurationLookups.Hit300, BmsSkinComponents.HitTarget, null, skin()),
            getConfigString(LegacyManiaSkinConfigurationLookups.Hit200, BmsSkinComponents.HitTarget, null, skin()),
            getConfigString(LegacyManiaSkinConfigurationLookups.Hit50, BmsSkinComponents.HitTarget, null, skin()),
            getConfigString(LegacyManiaSkinConfigurationLookups.Hit0, BmsSkinComponents.HitTarget, null, skin()),
        }, () => Is.EqualTo([
            BmsTestLegacySkin.JUDGEMENT_PGREAT_IMAGE,
            BmsTestLegacySkin.JUDGEMENT_GREAT_IMAGE,
            BmsTestLegacySkin.JUDGEMENT_GOOD_IMAGE,
            BmsTestLegacySkin.JUDGEMENT_BAD_IMAGE,
            BmsTestLegacySkin.JUDGEMENT_POOR_IMAGE,
        ]));
    }

    private void assertLegacySkinRenders()
    {
        IBmsGameplaySkinDrawableSource factorySource()
            => ((BmsTestSkins.SkinnedTestPlayer)Player).SkinSource.AllSources.OfType<BmsLegacySkinTransformer>().FirstOrDefault();

        ISkinSource skinSource()
            => ((BmsTestSkins.SkinnedTestPlayer)Player).SkinSource;

        AddAssert("static note factory produces a direct sprite",
            () => factorySource()?.GetDrawableFactory(new BmsSkinComponentLookup(BmsSkinComponents.Note, BmsLayoutVariant.Bme7K, 2))?.Create(),
            Is.TypeOf<BmsResolvedNoteSprite>);
        AddAssert("animated note factories produce multi-frame animations",
            () => BmsTestLegacySkin.ANIMATED_NOTE_COLUMNS.All(c =>
                (factorySource()?.GetDrawableFactory(new BmsSkinComponentLookup(BmsSkinComponents.Note, BmsLayoutVariant.Bme7K, c))?.Create() as BmsResolvedNotePiece)
                ?.ChildrenOfType<BmsResolvedTextureAnimation>().Count() == 1));
        AddAssert("animated hold body textures resolve as animation frames",
            () =>
            {
                using var cache = new BmsLongNoteBodySource.BmsLongNoteBodyTextureCache();

                return BmsTestLegacySkin.ANIMATED_HOLD_BODY_COLUMNS.All(c =>
                {
                    var textures = BmsLongNoteBodySource.Resolve(
                        skinSource(),
                        new BmsSkinComponentLookup(BmsSkinComponents.HoldNoteBody, BmsLayoutVariant.Bme7K, c),
                        ((IStorageResourceProvider)this).Renderer,
                        cache);

                    return textures?.Kind == BmsLongNoteBodyTextureKind.AnimationFrames && textures.Value.Textures.Length == 2;
                });
            });
        AddAssert("1x1 hold tail factories resolve per column",
            () => BmsTestLegacySkin.ONE_PIXEL_TAIL_COLUMNS.All(c =>
            {
                var drawable = factorySource()?.GetDrawableFactory(new BmsSkinComponentLookup(BmsSkinComponents.HoldNoteTail, BmsLayoutVariant.Bme7K, c))?.Create();
                var sprite = drawable as Sprite ?? drawable?.ChildrenOfType<Sprite>().SingleOrDefault();
                return sprite?.Texture?.DisplayWidth == 1 && sprite.Texture.DisplayHeight == 1;
            }));
        AddAssert("animated hold tail factories produce multi-frame animations",
            () => BmsTestLegacySkin.ANIMATED_HOLD_TAIL_COLUMNS.All(c =>
                (factorySource()?.GetDrawableFactory(new BmsSkinComponentLookup(BmsSkinComponents.HoldNoteTail, BmsLayoutVariant.Bme7K, c))?.Create() as BmsResolvedNotePiece)
                ?.ChildrenOfType<BmsResolvedTextureAnimation>().Count() == 1));
        AddAssert("explosion factory produces resolved explosion",
            () => factorySource()?.GetDrawableFactory(new BmsSkinComponentLookup(BmsSkinComponents.HitExplosion, BmsLayoutVariant.Bme7K, 1))?.Create(),
            Is.TypeOf<LegacyBmsHitExplosion>);
        AddAssert("hold light factory shares textures between independent pulses", () =>
        {
            var factory = factorySource()!.GetDrawableFactory(new BmsSkinComponentLookup(BmsSkinComponents.HitExplosion, BmsLayoutVariant.Bme7K, 1, true))!;
            using var first = factory.Create()!;
            using var second = factory.Create()!;
            var firstSprite = first.ChildrenOfType<Sprite>().Single();
            var secondSprite = second.ChildrenOfType<Sprite>().Single();
            return !ReferenceEquals(firstSprite, secondSprite) && ReferenceEquals(firstSprite.Texture, secondSprite.Texture);
        });
        AddAssert("key area factory produces legacy key area",
            () => factorySource()?.GetDrawableFactory(new BmsSkinComponentLookup(BmsSkinComponents.KeyArea, BmsLayoutVariant.Bme7K, 1))?.Create(),
            Is.TypeOf<LegacyBmsKeyArea>);
        AddAssert("column background factory produces legacy background",
            () => factorySource()?.GetDrawableFactory(new BmsSkinComponentLookup(BmsSkinComponents.ColumnBackground, BmsLayoutVariant.Bme7K, 1))?.Create(),
            Is.TypeOf<LegacyBmsColumnBackground>);
        AddAssert("column light factory produces legacy light",
            () => factorySource()?.GetDrawableFactory(new BmsSkinComponentLookup(BmsSkinComponents.ColumnLight, BmsLayoutVariant.Bme7K, 1))?.Create(),
            Is.TypeOf<LegacyBmsColumnLight>);
        AddAssert("stage hit target factory produces legacy hit target",
            () => factorySource()?.GetDrawableFactory(new BmsSkinComponentLookup(BmsSkinComponents.HitTarget))?.Create(),
            Is.TypeOf<LegacyBmsHitTarget>);
        AddAssert("column hit target factory is not provided",
            () => factorySource()?.GetDrawableFactory(new BmsSkinComponentLookup(BmsSkinComponents.HitTarget, BmsLayoutVariant.Bme7K, 1)) == null);

        // N-suffix frame animations: the explosion (lightingN-0/1/2) and column light (stage-light-0/1)
        // are provided as multi-frame textures; verify the runtime picks them up as animations.
        AddAssert("explosion is a multi-frame animation",
            () => (factorySource()?.GetDrawableFactory(new BmsSkinComponentLookup(BmsSkinComponents.HitExplosion, BmsLayoutVariant.Bme7K, 1))?.Create() as LegacyBmsHitExplosion)
                ?.ChildrenOfType<TextureAnimation>().SingleOrDefault()?.FrameCount,
            () => Is.EqualTo(3));
        AddAssert("column light is a multi-frame animation",
            () => Playfield.ChildrenOfType<LegacyBmsColumnLight>()
                .Select(c => c.ChildrenOfType<TextureAnimation>().SingleOrDefault()?.FrameCount ?? 0)
                .ToArray(),
            () => Is.EqualTo(Enumerable.Repeat(2, BmsTestLegacySkin.COLUMN_COUNT).ToArray()));

        AddAssert("gameplay layers render in legacy mania order", () =>
        {
            var stage = (CompositeDrawable)Playfield.Stage;
            var children = aliveInternalChildren(stage);
            var backgroundIndex = childIndexContaining<LegacyBmsColumnBackground>(stage);
            var hitTargetIndex = childIndexContaining<LegacyBmsHitTarget>(stage);
            var columnLightIndex = childIndexContaining<LegacyBmsColumnLight>(stage);
            var measureLineIndex = children.Select((child, index) => (child, index)).Single(pair => pair.child == Playfield.Stage.MeasureLineArea).index;
            var noteColumnIndex = childIndexContaining<BmsColumn>(stage);

            return backgroundIndex < hitTargetIndex
                   && hitTargetIndex < columnLightIndex
                   && columnLightIndex < measureLineIndex
                   && measureLineIndex < noteColumnIndex;
        });

        AddAssert("legacy column backgrounds render per column",
            () => Playfield.ChildrenOfType<LegacyBmsColumnBackground>().Count(c => c.IsLoaded && c.DrawWidth > 0),
            () => Is.EqualTo(BmsTestLegacySkin.COLUMN_COUNT));
        AddAssert("column gaps contain only configured spacing", () =>
            Enumerable.Range(0, BmsTestLegacySkin.COLUMN_COUNT - 1).All(c =>
                Precision.AlmostEquals(
                    ((Drawable)Playfield.Stage.Columns[c]).Margin.Right + ((Drawable)Playfield.Stage.Columns[c + 1]).Margin.Left,
                    BmsTestLegacySkin.ExpectedRightColumnSpacing(c) * 2)));
        AddAssert("legacy key areas render per column",
            () => Playfield.ChildrenOfType<LegacyBmsKeyArea>().Count(c => c.IsLoaded && c.DrawWidth > 0),
            () => Is.EqualTo(BmsTestLegacySkin.COLUMN_COUNT));
        AddAssert("legacy hit target renders once",
            () => Playfield.ChildrenOfType<LegacyBmsHitTarget>().Count(c => c.IsLoaded && c.DrawWidth > 0),
            () => Is.EqualTo(1));
        AddAssert("hit target texture spans the stage", () =>
        {
            var stageQuad = Playfield.Stage.ScreenSpaceDrawQuad;
            var targetQuad = Playfield.ChildrenOfType<LegacyBmsHitTarget>()
                .Single(c => c.IsAlive && c.IsLoaded && c.DrawWidth > 0)
                .Target.ScreenSpaceDrawQuad;

            return new[]
            {
                targetQuad.TopLeft.X - stageQuad.TopLeft.X,
                targetQuad.TopRight.X - stageQuad.TopRight.X,
            };
        }, () => Is.All.InRange(-1f, 1f));

        // The down-state key image (mania-keyND / KeyImageDown) must exist alongside the up-state,
        // and key presses during the autoplay replay must actually drive it (PressCount > 0).
        AddAssert("key area has up and down key sprites", () =>
            Playfield.ChildrenOfType<LegacyBmsKeyArea>()
                .All(c => c.ChildrenOfType<Sprite>().Count(s => s.DrawHeight > 0) >= 2));
    }

    private T? getConfig<T>(LegacyManiaSkinConfigurationLookups lookup, BmsSkinComponents component, int? column, ISkinSource source)
        where T : struct
    {
        var skinLookup = column.HasValue
            ? new BmsSkinConfigurationLookup(lookup, new BmsSkinComponentLookup(component, BmsLayoutVariant.Bme7K, column.Value))
            : new BmsSkinConfigurationLookup(lookup);

        return source.GetConfig<BmsSkinConfigurationLookup, T>(skinLookup)?.Value;
    }

    private string getConfigString(LegacyManiaSkinConfigurationLookups lookup, BmsSkinComponents component, int? column, ISkinSource source)
    {
        var skinLookup = column.HasValue
            ? new BmsSkinConfigurationLookup(lookup, new BmsSkinComponentLookup(component, BmsLayoutVariant.Bme7K, column.Value))
            : new BmsSkinConfigurationLookup(lookup);

        return source.GetConfig<BmsSkinConfigurationLookup, string>(skinLookup)?.Value;
    }

    private DrawableBmsHitObject liveSkinCoverageLongNote(int column)
    {
        var hitObject = ((BmsBeatmap)Player.GameplayState.Beatmap).HitObjects.OfType<BmsLongNote>().Single(h =>
            h.Column == column && h.StartTime == BmsTestBeatmaps.LN_SKIN_COVERAGE_START_TIME);

        return Playfield.GetAliveObjectAtTime(hitObject.StartTime);
    }

    private static BmsSegmentedLongNoteBody longNoteBodyOf(DrawableBmsHitObject longNote)
    {
        if (longNote == null)
            return null;

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        return (BmsSegmentedLongNoteBody)longNote.GetType().GetField("longNoteBody", flags)!.GetValue(longNote)!;
    }

    private static int bodyAnimationFrameCount(BmsSegmentedLongNoteBody body)
    {
        if (body == null)
            return 0;

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        return ((Array)body.GetType().GetField("bodyFrames", flags)!.GetValue(body)!).Length;
    }

    private static int currentBodyAnimationFrame(BmsSegmentedLongNoteBody body)
    {
        if (body == null)
            return -1;

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        return (int)body.GetType().GetField("currentFrameIndex", flags)!.GetValue(body)!;
    }

    private static IReadOnlyList<Drawable> aliveInternalChildren(CompositeDrawable drawable)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        return (IReadOnlyList<Drawable>)typeof(CompositeDrawable).GetProperty("AliveInternalChildren", flags)!.GetValue(drawable)!;
    }

    private static int childIndexContaining<T>(CompositeDrawable drawable)
        where T : Drawable
    {
        var match = aliveInternalChildren(drawable).Select((child, index) => (child, index)).SingleOrDefault(pair => pair.child.ChildrenOfType<T>().Any());
        return match.child == null ? -1 : match.index;
    }

    [Test]
    public void TestStageHudHideScratchPreservesColumnWidthsAndCentre()
    {
        SerialisedDrawableInfo saved = null!;
        (Vector2 Centre, float ColumnWidth, float StageWidth, float Scale) normal = default;

        BmsStageHud stageHud() => Player.HUDOverlay.ChildrenOfType<BmsStageHud>().Single();

        (Vector2 Centre, float ColumnWidth, float StageWidth, float Scale) geometry()
        {
            var stage = Playfield.Stage;
            var column = (Drawable)stage.Columns.First(c => !c.IsScratch);
            var quad = column.ToSpaceOfOtherDrawable(column.DrawRectangle, Playfield);
            return (stage.ToSpaceOfOtherDrawable(stage.DrawRectangle, Playfield).Centre,
                Vector2.Distance(quad.TopLeft, quad.TopRight), stage.DrawWidth, stage.Scale.X);
        }

        AddStep("load preview with scratch", () =>
        {
            skinKind = BmsTestSkins.SkinKind.Legacy;
            LoadPlayer();
        });
        AddUntilStep("stage HUD ready", () => Player is { IsLoaded: true } && Playfield.Stage.HasHudTransform);
        AddStep("configure the Stage", () =>
        {
            var hud = stageHud();
            hud.X = 35;
            hud.Width *= 0.8f;
            hud.JudgementLineOffset.Value = 16;
        });
        AddStep("save the Stage and record its geometry", () =>
        {
            saved = stageHud().CreateSerialisedInfo();
            normal = geometry();
        });
        AddStep("load the same layout with Hide Scratch", () => LoadPlayer([new BmsModHideScratch()]));
        AddUntilStep("stage HUD ready with scratch hidden", () => Player is { IsLoaded: true } && Playfield.Stage.HasHudTransform
            && Playfield.Stage.Columns.Any(c => c.IsScratch && c.Hidden));
        AddStep("restore the saved Stage", () => stageHud().ApplySerialisedInfo(saved));
        AddStep("verify the narrower Stage retains the same centre and column width", () =>
        {
            var current = geometry();
            Assert.Multiple(() =>
            {
                Assert.That(current.StageWidth, Is.LessThan(normal.StageWidth));
                Assert.That(Vector2.Distance(current.Centre, normal.Centre), Is.LessThan(0.01f));
                Assert.That(current.ColumnWidth, Is.EqualTo(normal.ColumnWidth).Within(0.01f));
                Assert.That(current.Scale, Is.EqualTo(normal.Scale).Within(0.001f));
                Assert.That(Playfield.Stage.HitTargetPositionOffset, Is.EqualTo(16));
            });
        });
    }

    [Test]
    public void TestStageEditorStyleIsSavedWithTheSkinAndAppliedToGameplay()
    {
        const BmsLayoutVariant layout_variant = BmsLayoutVariant.Bme7K2P;
        const string note_image = "stage-editor-note.png";
        const string embedded_note = "mania-note1@2x.png";
        const string animation_name = "mania-hit300g";
        const string animation_key = "animation:" + animation_name;
        const string note_key = "file:" + note_image;
        const string embedded_key = "file:" + embedded_note;
        const string animation_first_frame = animation_name + "-0@2x.png";
        const string animation_second_frame = animation_name + "-1@2x.png";
        var barColour = Colour4.FromHex("B44FC57F");
        var separatorColour = Colour4.FromHex("5290CE80");
        BmsStageEditorSetting stageEditor = null!;
        OsuScrollContainer settingsScroll = null!;
        LegacyBmsHitTarget hitTarget = null!;
        BmsStageHud removedStage = null!;
        var defaultStageWidth = 0f;

        AddStep("import an image into the editable skin", () =>
        {
            var skins = Dependencies.Get<SkinManager>();
            skins.EnsureMutableSkin();
            skins.CurrentSkinInfo.Value.PerformWrite(skin =>
            {
                using var image = new SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>(8, 8);
                using var png = new System.IO.MemoryStream();
                image.SaveAsPng(png);
                png.Position = 0;
                skins.AddFile(skin, png, note_image);
            });
        });
        AddStep("load a 2P stage", () =>
        {
            skinKind = BmsTestSkins.SkinKind.Legacy;
            LoadPlayer([new BmsModSecondPlayer()]);
        });
        AddUntilStep("stage HUD and right scratch are ready", () => Player.IsLoaded
            && Player.HUDOverlay.ChildrenOfType<BmsStageHud>().SingleOrDefault() is { IsLoaded: true, Width: > 0 }
            && Playfield.Stage.HasHudTransform && Playfield.Stage.Columns[0].IsScratch);
        AddStep("open Stage settings in the skin editor", () =>
        {
            var hud = Player.HUDOverlay.ChildrenOfType<BmsStageHud>().Single();
            defaultStageWidth = hud.Width;
            hud.StageStyles.Value = new Dictionary<int, BmsStageStyle>
            {
                [(int)layout_variant] = new() { Images = { [$"HitTarget:{BmsStageStyle.STAGE_WIDE_KEY}"] = BmsTestLegacySkin.LEFT_STAGE_IMAGE } },
            };
            stageEditor = hud.CreateSettingsControls().OfType<BmsStageEditorSetting>().Single();
            Add(settingsScroll = new OsuScrollContainer { RelativeSizeAxes = Axes.Both, Child = stageEditor });
        });
        AddUntilStep("skin editor settings load", () => stageEditor.IsLoaded
            && stageEditor.ChildrenOfType<OsuTabControl<int>>().Count() == 2);
        AddStep("choose the scratch lane and adjacent columns", () =>
        {
            var original = stageEditor.Current.Value;
            Assert.That(Playfield.LayoutVariant, Is.EqualTo(layout_variant));
            Assert.That(stageEditor.ChildrenOfType<SettingsDropdown<int>>(), Is.Empty);
            columnTabs().Current.Value = 7;
            var boundaries = boundaryTabs();
            Assert.That(boundaries.Items, Is.EqualTo(Enumerable.Range(0, 7)));
            boundaries.Current.Value = 6;
            Assert.That(stageEditor.Current.Value, Is.SameAs(original));
        });
        AddStep("select the skin's left stage image", () =>
            stageEditor.ChildrenOfType<FormDropdown<string>>()
                .Single(dropdown => dropdown.Caption.Equals(BmsStrings.StageHitTarget)).Current.Value = BmsTestLegacySkin.LEFT_STAGE_IMAGE);
        AddUntilStep("selected lane controls are ready", () => stageEditor.ChildrenOfType<FormSliderBar<float>>()
            .Any(control => control.IsLoaded && control.Caption.Equals(BmsStrings.StageColumnWidth)));
        AddStep("read unset values from skin.ini", () => Assert.Multiple(() =>
        {
            Assert.That(slider(BmsStrings.StageColumnWidth).Current.Value, Is.EqualTo(BmsTestLegacySkin.ExpectedColumnWidth(0)));
            Assert.That(slider(BmsStrings.StageNoteWidthForHeightScale).Current.Value, Is.EqualTo(BmsTestLegacySkin.ExpectedWidthForNoteHeightScale));
            Assert.That(slider(BmsStrings.StageHitLightScale).Current.Value,
                Is.EqualTo(BmsTestLegacySkin.ExpectedColumnWidth(0) / LegacyManiaSkinConfiguration.DEFAULT_COLUMN_SIZE));
            Assert.That(slider(BmsStrings.StageGap).Current.Value, Is.EqualTo(2 * BmsTestLegacySkin.ExpectedRightColumnSpacing(0)));
            Assert.That(slider(BmsStrings.StageSeparator).Current.Value, Is.EqualTo(BmsTestLegacySkin.ExpectedLeftLineWidth(1)));
            Assert.That(slider(BmsStrings.StageBarHeight).Current.Value, Is.EqualTo(BmsTestLegacySkin.ExpectedBarlineHeight));
            Assert.That(colour(BmsStrings.StageSeparatorColour).Current.Value, Is.EqualTo((Colour4)BmsTestLegacySkin.ExpectedColumnLineColour));
            Assert.That(colour(BmsStrings.StageBarColour).Current.Value, Is.EqualTo((Colour4)BmsTestLegacySkin.ExpectedBarLineColour));
        }));
        AddStep("adjust the lane and bar lines in the sidebar", () =>
        {
            slider(BmsStrings.StageColumnWidth).Current.Value = 76;
            slider(BmsStrings.StageNoteWidthForHeightScale).Current.Value = 42;
            slider(BmsStrings.StageHitLightScale).Current.Value = 1.2f;
            slider(BmsStrings.StageHoldLightScale).Current.Value = 1.4f;
            slider(BmsStrings.StageHitTargetHeight).Current.Value = 1.5f;
            slider(BmsStrings.JudgementLineOffset).Current.Value = 16;
            stageEditor.ChildrenOfType<FormCheckBox>()
                .Single(control => control.Caption.Equals(BmsStrings.StageShowMeasureLines)).Current.Value = false;
            slider(BmsStrings.StageGap).Current.Value = 10;
            slider(BmsStrings.StageSeparator).Current.Value = 12;
            slider(BmsStrings.StageBarHeight).Current.Value = 5;
            colour(BmsStrings.StageSeparatorColour).Current.Value = separatorColour;
            colour(BmsStrings.StageBarColour).Current.Value = barColour;
            Assert.That(Playfield.Stage.Columns[0].Width, Is.EqualTo(76));
            hitTarget = Playfield.Stage.ChildrenOfType<LegacyBmsHitTarget>().Single();
        });
        AddStep("custom width, image, and lines are live", () => Assert.Multiple(() =>
        {
            Assert.That(Playfield.Stage.Columns[0].Width, Is.EqualTo(76));
            Assert.That(hitTarget.Target, Is.TypeOf<Sprite>());
            Assert.That(Playfield.Stage.BarLineHeight, Is.EqualTo(5));
        }));
        AddStep("verify per-skin saved values, serialization, and 2P geometry", () =>
        {
            var hud = Player.HUDOverlay.ChildrenOfType<BmsStageHud>().Single();
            var stage = Playfield.Stage;
            var scratch = stage.Columns[0];
            var firstKey = stage.Columns[1];
            var saved = hud.StageStyles.Value[(int)layout_variant];
            var restoredHud = new BmsStageHud();
            restoredHud.ApplySerialisedInfo(hud.CreateSerialisedInfo());
            Assert.Multiple(() =>
            {
                Assert.That(saved.Widths[0], Is.EqualTo(76));
                Assert.That(saved.NoteWidthForHeightScales[0], Is.EqualTo(42));
                Assert.That(saved.HitLightScales[0], Is.EqualTo(1.2f));
                Assert.That(saved.HoldLightScales[0], Is.EqualTo(1.4f));
                Assert.That(saved.HitTargetHeightScale, Is.EqualTo(1.5f));
                Assert.That(saved.ShowMeasureLines, Is.False);
                Assert.That(stage.MeasureLineArea.Alpha, Is.Zero);
                Assert.That(saved.Gaps[6], Is.EqualTo(10));
                Assert.That(saved.SeparatorWidths, Is.EqualTo(new Dictionary<int, float> { [6] = 12 }));
                Assert.That(restoredHud.StageStyles.Value[(int)layout_variant].SeparatorWidths[6], Is.EqualTo(12));
                Assert.That(restoredHud.StageStyles.Value[(int)layout_variant].GetSeparatorColour(), Is.EqualTo(separatorColour));
                Assert.That(saved.GetImage(BmsStageImage.HitTarget, null), Is.EqualTo(BmsTestLegacySkin.LEFT_STAGE_IMAGE));
                Assert.That(restoredHud.StageStyles.Value[(int)layout_variant].Widths[0], Is.EqualTo(76));
                Assert.That(stage.Columns[0].IsScratch, Is.True);
                Assert.That(scratch.X, Is.GreaterThan(firstKey.X));
                Assert.That(scratch.Width, Is.EqualTo(76));
                Assert.That(scratch.Margin.Left, Is.EqualTo(5));
                Assert.That(scratch.Margin.Right, Is.Zero);
                Assert.That(firstKey.Margin.Left, Is.Zero);
                Assert.That(firstKey.Margin.Right, Is.Not.EqualTo(scratch.Margin.Left));
                Assert.That(stage.HitTargetPositionOffset, Is.EqualTo(16));
                Assert.That(restoredHud.JudgementLineOffset.Value, Is.EqualTo(16));
                Assert.That(stage.BarLineHeight, Is.EqualTo(5));
                Assert.That(stage.BarLineColour, Is.EqualTo((Color4)barColour));
            });
        });

        AddStep("apply only the selected width and gap to all lanes and boundaries", () =>
        {
            applyToAll(slider(BmsStrings.StageColumnWidth)).TriggerClick();
            applyToAll(slider(BmsStrings.StageGap)).TriggerClick();
            var saved = stageEditor.Current.Value[(int)layout_variant];
            Assert.Multiple(() =>
            {
                Assert.That(saved.Widths.Keys, Is.EquivalentTo(Enumerable.Range(0, 8)));
                Assert.That(saved.Widths.Values, Is.All.EqualTo(76));
                Assert.That(saved.Gaps.Keys, Is.EquivalentTo(Enumerable.Range(0, 7)));
                Assert.That(saved.Gaps.Values, Is.All.EqualTo(10));
                Assert.That(saved.NoteWidthForHeightScales, Has.Count.EqualTo(1));
                Assert.That(saved.SeparatorWidths, Is.EqualTo(new Dictionary<int, float> { [6] = 12 }));
                Assert.That(Playfield.Stage.Columns.Select(c => c.Width), Is.All.EqualTo(76));
            });
        });
        AddUntilStep("the customised width and colour are visible on the Stage", () =>
        {
            var backgrounds = Playfield.Stage.ChildrenOfType<LegacyBmsColumnBackground>().ToArray();
            return backgrounds.Any(background => background.LeftSeparator.Width == 12)
                   && backgrounds.All(background => background.LeftSeparator.Colour.AverageColour.SRGB == (Color4)separatorColour
                                                    && background.RightSeparator.Colour.AverageColour.SRGB == (Color4)separatorColour);
        });
        AddStep("select another boundary and hide its divider", () =>
        {
            boundaryTabs().Current.Value = 0;
            var separator = slider(BmsStrings.StageSeparator);
            Assert.That(separator.Current.Value, Is.EqualTo(BmsTestLegacySkin.ExpectedLeftLineWidth(2)));
            separator.Current.Value = 0;
            Assert.That(stageEditor.Current.Value[(int)layout_variant].SeparatorWidths,
                Is.EqualTo(new Dictionary<int, float> { [6] = 12, [0] = 0 }));
        });
        AddUntilStep("only the edited divider is hidden", () =>
            Playfield.Stage.ChildrenOfType<LegacyBmsColumnBackground>().Any(background => background.LeftSeparator.Width == 0 && background.LeftSeparator.Alpha == 0));
        AddStep("restore that boundary and return to the scratch divider", () =>
        {
            var separator = slider(BmsStrings.StageSeparator);
            reset(separator).TriggerClick();
            Assert.That(stageEditor.Current.Value[(int)layout_variant].SeparatorWidths,
                Is.EqualTo(new Dictionary<int, float> { [6] = 12 }));
            boundaryTabs().Current.Value = 6;
        });
        AddUntilStep("scratch divider controls are loaded", () => slider(BmsStrings.StageSeparator).IsLoaded);
        AddStep("apply the scratch divider width to every boundary", () =>
        {
            applyToAll(slider(BmsStrings.StageSeparator)).TriggerClick();
            var widths = stageEditor.Current.Value[(int)layout_variant].SeparatorWidths;
            Assert.That(widths.Keys, Is.EquivalentTo(Enumerable.Range(0, 7)));
            Assert.That(widths.Values, Is.All.EqualTo(12));
        });
        AddStep("choose an animation from the judgement line picker", () =>
        {
            var picker = stageEditor.ChildrenOfType<FormDropdown<string>>().Single(control => control.Caption.Equals(BmsStrings.StageHitTarget));
            Assert.That(picker.Items, Does.Contain(animation_key));
            Assert.That(picker.Items, Does.Not.Contain("file:" + animation_first_frame));
            Assert.That(picker.Items, Does.Not.Contain("file:" + animation_second_frame));
            picker.Current.Value = animation_key;
        });
        AddUntilStep("the chosen judgement line plays both frames", () =>
            Playfield.Stage.ChildrenOfType<LegacyBmsHitTarget>().Single().Target is TextureAnimation { FrameCount: 2 });
        AddStep("restore the earlier judgement line choice", () =>
            stageEditor.ChildrenOfType<FormDropdown<string>>()
                .Single(control => control.Caption.Equals(BmsStrings.StageHitTarget)).Current.Value = BmsTestLegacySkin.LEFT_STAGE_IMAGE);
        AddStep("open lane images without changing the layout", () =>
        {
            var original = stageEditor.Current.Value;
            stageEditor.ChildrenOfType<OsuTabControl<bool>>().Single().Current.Value = true;
            Assert.That(stageEditor.Current.Value, Is.SameAs(original));
        });
        AddUntilStep("lane image pickers are ready", () => stageEditor.ChildrenOfType<FormDropdown<string>>()
            .Any(control => control.IsLoaded && control.Caption.Equals(BmsStrings.StageNote)));
        AddStep("select a lane image and scroll to its picker", () =>
        {
            var note = notePicker();
            Assert.That(note.Items, Does.Contain(note_key));
            Assert.That(note.Items, Does.Contain(embedded_key));
            note.Current.Value = embedded_key;
            var skin = Playfield.GameplaySkin;
            var lookup = new BmsSkinComponentLookup(BmsSkinComponents.Note, layout_variant, 0);
            using var drawable = ((IBmsGameplaySkinDrawableSource)skin).GetDrawableFactory(lookup)!.Create();
            Assert.That(((Sprite)drawable!).Texture, Is.SameAs(skin.GetTexture(embedded_note, WrapMode.ClampToEdge, WrapMode.ClampToEdge)));
            note.Current.Value = note_key;
            settingsScroll.ScrollTo(note, false);
        });
        AddStep("click apply on the lane image", () => click(applyToAll(notePicker())));
        AddUntilStep("all lanes use the chosen image", () =>
            Enumerable.Range(0, 8).All(i => stageEditor.Current.Value[(int)layout_variant].GetImage(BmsStageImage.Note, i) == note_key));
        AddStep("open the lane image menu from the chevron", () => click(notePicker().ChildrenOfType<SpriteIcon>()
            .Single(icon => icon.Icon.Equals(FontAwesome.Solid.ChevronDown))));
        AddUntilStep("the image menu opens", () => noteMenu().State == MenuState.Open);
        AddStep("click the lane image reset", () => click(reset(notePicker())));
        AddUntilStep("the picker restores the default and apply moves into the freed space", () =>
        {
            var note = notePicker();
            return noteMenu().State == MenuState.Closed && note.Current.IsDefault && !reset(note).IsPresent && applyToAll(note).X == 0;
        });
        AddStep("click apply to restore the default image for all lanes", () =>
        {
            var saved = stageEditor.Current.Value[(int)layout_variant];
            Assert.That(saved.GetImage(BmsStageImage.Note, 0), Is.Null);
            Assert.That(saved.GetImage(BmsStageImage.Note, 1), Is.EqualTo(note_key));
            Assert.That(saved.GetImage(BmsStageImage.Key, 0), Is.Null);
            click(applyToAll(notePicker()));
        });
        AddUntilStep("all lanes are back to skin artwork", () =>
            Enumerable.Range(0, 8).All(i => stageEditor.Current.Value[(int)layout_variant].GetImage(BmsStageImage.Note, i) == null));
        AddAssert("the stage-wide judgement image is unchanged", () =>
            stageEditor.Current.Value[(int)layout_variant].GetImage(BmsStageImage.HitTarget, null) == BmsTestLegacySkin.LEFT_STAGE_IMAGE);

        AddStep("return to lane geometry", () => stageEditor.ChildrenOfType<OsuTabControl<bool>>().Single().Current.Value = false);
        AddUntilStep("restored geometry controls are ready", () => stageEditor.ChildrenOfType<FormSliderBar<float>>()
            .Any(control => control.IsLoaded && control.Caption.Equals(BmsStrings.StageColumnWidth)));
        AddStep("return to the gap beside scratch", () => boundaryTabs().Current.Value = 6);
        AddUntilStep("scratch gap controls are loaded", () => slider(BmsStrings.StageGap).IsLoaded);
        AddStep("restore the original skin values", () =>
        {
            foreach (var label in new[] { BmsStrings.StageColumnWidth, BmsStrings.StageNoteWidthForHeightScale, BmsStrings.StageHitLightScale,
                         BmsStrings.StageHoldLightScale, BmsStrings.StageGap, BmsStrings.StageSeparator, BmsStrings.StageBarHeight })
                reset(slider(label)).TriggerClick();
            colour(BmsStrings.StageSeparatorColour).ApplyDefault();
            colour(BmsStrings.StageBarColour).ApplyDefault();

            var saved = stageEditor.Current.Value[(int)layout_variant];
            Assert.Multiple(() =>
            {
                Assert.That(saved.Widths.ContainsKey(0), Is.False);
                Assert.That(saved.Widths[1], Is.EqualTo(76));
                Assert.That(saved.NoteWidthForHeightScales, Is.Empty);
                Assert.That(saved.HitLightScales, Is.Empty);
                Assert.That(saved.HoldLightScales, Is.Empty);
                Assert.That(saved.Gaps.ContainsKey(6), Is.False);
                Assert.That(saved.Gaps[0], Is.EqualTo(10));
                Assert.That(saved.SeparatorWidths.ContainsKey(6), Is.False);
                Assert.That(saved.SeparatorWidths[0], Is.EqualTo(12));
                Assert.That(saved.SeparatorColour, Is.Null);
                Assert.That(saved.BarHeight, Is.Null);
                Assert.That(saved.BarColour, Is.Null);
                Assert.That(Playfield.Stage.Columns[0].Width, Is.EqualTo(BmsTestLegacySkin.ExpectedColumnWidth(0)));
                Assert.That(Playfield.Stage.BarLineHeight, Is.EqualTo(BmsTestLegacySkin.ExpectedBarlineHeight));
                Assert.That(Playfield.Stage.BarLineColour, Is.EqualTo(BmsTestLegacySkin.ExpectedBarLineColour));
            });
        });

        AddUntilStep("the preview restores the skin divider colour without resetting other widths", () =>
            Playfield.Stage.ChildrenOfType<LegacyBmsColumnBackground>().Any(background =>
                background.LeftSeparator.Width == 12 && background.LeftSeparator.Colour.AverageColour.SRGB == BmsTestLegacySkin.ExpectedColumnLineColour));

        AddStep("delete the customised Stage", () =>
        {
            slider(BmsStrings.NoteHeightScale).Current.Value = 1.5f;
            stageEditor.ChildrenOfType<FormCheckBox>()
                .Single(control => control.Caption.Equals(BmsStrings.StageKeepTotalWidth)).Current.Value = false;
            removedStage = Player.HUDOverlay.ChildrenOfType<BmsStageHud>().Single();
            removedStage.Width *= 0.8f;
            removedStage.FindClosestParent<ISerialisableDrawableContainer>()!.Remove(removedStage, true);
        });
        AddUntilStep("the replacement Stage is ready", () =>
            Player.HUDOverlay.ChildrenOfType<BmsStageHud>().SingleOrDefault() is { IsLoaded: true } replacement && replacement != removedStage);
        AddStep("reopen the replacement Stage settings", () =>
        {
            settingsScroll.Remove(stageEditor, true);
            var replacement = Player.HUDOverlay.ChildrenOfType<BmsStageHud>().Single();
            stageEditor = replacement.CreateSettingsControls().OfType<BmsStageEditorSetting>().Single();
            settingsScroll.Add(stageEditor);
        });
        AddUntilStep("replacement settings are ready", () => stageEditor.IsLoaded && stageEditor.ChildrenOfType<FormCheckBox>().Count() == 2);
        AddStep("the replacement uses the skin defaults", () => Assert.Multiple(() =>
        {
            var stage = Playfield.Stage;
            Assert.That(stageEditor.Current.Value, Is.Empty);
            Assert.That(Player.HUDOverlay.ChildrenOfType<BmsStageHud>().Single().Width, Is.EqualTo(defaultStageWidth).Within(0.01f));
            Assert.That(stageEditor.ChildrenOfType<FormCheckBox>().Select(control => control.Current.Value), Is.All.True);
            Assert.That(slider(BmsStrings.NoteHeightScale).Current.Value, Is.EqualTo(1));
            Assert.That(stage.HitTargetPositionOffset, Is.Zero);
            Assert.That(stage.Columns.Select(column => column.Width),
                Is.EqualTo(Enumerable.Range(0, 8).Select(BmsTestLegacySkin.ExpectedColumnWidth)));
        }));

        SettingsColour colour(LocalisableString label) => stageEditor.ChildrenOfType<SettingsColour>().Single(control => control.LabelText.Equals(label));

        OsuTabControl<int> columnTabs() => stageEditor.ChildrenOfType<OsuTabControl<int>>().Single(control => control.Items.Count == 8);
        OsuTabControl<int> boundaryTabs() => stageEditor.ChildrenOfType<OsuTabControl<int>>().Single(control => control.Items.Count == 7);

        FormDropdown<string> notePicker() => stageEditor.ChildrenOfType<FormDropdown<string>>().Single(control => control.Caption.Equals(BmsStrings.StageNote));

        Dropdown<string>.DropdownMenu noteMenu() => notePicker().ChildrenOfType<Dropdown<string>.DropdownMenu>().Single();

        void click(Drawable drawable)
        {
            InputManager.MoveMouseTo(drawable);
            InputManager.Click(MouseButton.Left);
        }

        FormSliderBar<float> slider(LocalisableString caption) => stageEditor.ChildrenOfType<FormSliderBar<float>>()
            .Single(control => control.Caption.Equals(caption));
    }

    [Test]
    public void TestStageEditorCanUnlockTotalWidth()
    {
        BmsStageEditorSetting stageEditor = null!;
        SkinEditorChangeHandler changes = null!;
        var lockedWidth = 0f;
        var unlockedWidth = 0f;
        var unlockedScale = 0f;
        var batchWidth = 0f;
        var gap = 0f;

        AddStep("load Stage preview", () =>
        {
            skinKind = BmsTestSkins.SkinKind.Legacy;
            LoadPlayer();
        });
        AddUntilStep("Stage geometry ready", () => Player is { IsLoaded: true } && Playfield.Stage.HasHudTransform);
        AddStep("open Stage settings with undo tracking", () =>
        {
            hud().Width *= 0.8f;
            changes = new SkinEditorChangeHandler((Drawable)hud().FindClosestParent<ISerialisableDrawableContainer>()!);
            stageEditor = hud().CreateSettingsControls().OfType<BmsStageEditorSetting>().Single();
            stageEditor.SettingChanged += changes.SaveState;
            Add(new StageSettingsHost(changes) { Child = stageEditor });
        });
        AddUntilStep("Stage settings ready", () => stageEditor.IsLoaded && slider(BmsStrings.StageColumnWidth).IsLoaded && keepWidth().IsLoaded);
        AddStep("change a lane width with the lock enabled by default", () =>
        {
            Assert.That(keepWidth().Current.Value, Is.True);
            lockedWidth = displayWidth();
            slider(BmsStrings.StageColumnWidth).Current.Value += 10;
        });
        AddUntilStep("the locked Stage lays out the wider lane at the original width", () =>
            stageLayoutMatchesHud() && Precision.AlmostEquals(displayWidth(), lockedWidth, 0.01f));
        AddStep("unlock the width", () => keepWidth().Current.Value = false);
        AddUntilStep("unlocking leaves the Stage at its current size", () =>
            stageLayoutMatchesHud() && Precision.AlmostEquals(displayWidth(), lockedWidth, 0.01f));
        AddStep("widen one gap", () =>
        {
            unlockedScale = Playfield.Stage.Scale.X;
            var spacing = slider(BmsStrings.StageGap);
            gap = spacing.Current.Value;
            spacing.Current.Value += 12;
        });
        // Lane geometry and the HUD transform are applied in separate updates.
        AddUntilStep("the Stage applies the new gap and HUD width", stageLayoutMatchesHud);
        AddStep("the unlocked Stage grows at the existing horizontal scale", () =>
        {
            unlockedWidth = displayWidth();
            Assert.That(unlockedWidth, Is.EqualTo(lockedWidth + 12 * unlockedScale).Within(0.01f));
            Assert.That(Playfield.Stage.Scale.X, Is.EqualTo(unlockedScale).Within(0.001f));
        });
        AddStep("undo the gap edit", () => changes.RestoreState(-1));
        AddUntilStep("undo restores the gap and Stage width", () =>
            slider(BmsStrings.StageGap).Current.Value == gap && Precision.AlmostEquals(displayWidth(), lockedWidth, 0.01f));
        AddStep("redo the gap edit", () => changes.RestoreState(1));
        AddUntilStep("redo restores the gap and Stage width", () =>
            slider(BmsStrings.StageGap).Current.Value == gap + 12 && Precision.AlmostEquals(displayWidth(), unlockedWidth, 0.01f));
        AddStep("reset the gap to its skin value", () => reset(slider(BmsStrings.StageGap)).TriggerClick());
        AddUntilStep("reset shrinks the Stage back to its previous width", () => Precision.AlmostEquals(displayWidth(), lockedWidth, 0.01f));
        AddStep("apply the selected width to all lanes", () =>
        {
            var width = slider(BmsStrings.StageColumnWidth);
            var widthChange = Playfield.Stage.Columns.Sum(column => width.Current.Value - ((Drawable)column).DrawWidth);
            batchWidth = lockedWidth + widthChange * unlockedScale;
            applyToAll(width).TriggerClick();
        });
        AddUntilStep("the unlocked Stage fits the batch width change", () => Precision.AlmostEquals(displayWidth(), batchWidth, 0.01f));
        AddStep("restore the width lock and edit a lane", () =>
        {
            reset(keepWidth()).TriggerClick();
            reset(slider(BmsStrings.StageColumnWidth)).TriggerClick();
        });
        AddUntilStep("the locked Stage retains its new width", () => Precision.AlmostEquals(displayWidth(), batchWidth, 0.01f));

        BmsStageHud hud() => Player.HUDOverlay.ChildrenOfType<BmsStageHud>().Single();
        float displayWidth() => Playfield.Stage.DrawWidth * Playfield.Stage.Scale.X;

        bool stageLayoutMatchesHud()
        {
            var playfield = Playfield;
            var stage = playfield.Stage;
            var quad = hud().ScreenSpaceDrawQuad;
            var hudWidth = Vector2.Distance(playfield.ToLocalSpace(quad.TopLeft), playfield.ToLocalSpace(quad.TopRight));
            return Precision.AlmostEquals(stage.DrawWidth, stage.Columns.Sum(column => ((Drawable)column).LayoutSize.X), 0.01f)
                   && Precision.AlmostEquals(displayWidth(), hudWidth, 0.01f);
        }

        FormCheckBox keepWidth() => stageEditor.ChildrenOfType<FormCheckBox>().Single(control => control.Caption.Equals(BmsStrings.StageKeepTotalWidth));
        FormSliderBar<float> slider(LocalisableString label) => stageEditor.ChildrenOfType<FormSliderBar<float>>().Single(control => control.Caption.Equals(label));
    }

    private static IconButton applyToAll(Drawable control) => control.ChildrenOfType<FormFieldCaption>().Single()
        .ChildrenOfType<IconButton>().Single(button => button.Icon.Equals(FontAwesome.Regular.Clone));

    private static IconButton reset(Drawable control) => control.ChildrenOfType<FormFieldCaption>().Single()
        .ChildrenOfType<IconButton>().Single(button => button.Icon.Equals(FontAwesome.Solid.Undo));

    private sealed partial class StageSettingsHost(SkinEditorChangeHandler changes) : Container
    {
        protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
        {
            var dependencies = new DependencyContainer(base.CreateChildDependencies(parent));
            dependencies.CacheAs<IEditorChangeHandler>(changes);
            return dependencies;
        }
    }

    [Test]
    public void TestArgonSkin() => createSkinScene(BmsTestSkins.SkinKind.Argon);

    [Test]
    public void TestClassicSkin()
    {
        createSkinScene(BmsTestSkins.SkinKind.Classic);
        // The Classic skin has no mania-key of its own; the embedded fallback must render it
        // (textures load asynchronously from DLL resources, so wait rather than assert immediately).
        AddUntilStep("legacy key area container renders per column", () =>
            Playfield.ChildrenOfType<LegacyBmsKeyArea>().Count(c => c.IsLoaded && c.DrawWidth > 0) == BmsTestLegacySkin.COLUMN_COUNT);
        AddUntilStep("classic mania-key texture is loaded and visible", () =>
            Playfield.ChildrenOfType<LegacyBmsKeyArea>().All(c =>
                c.ChildrenOfType<Sprite>().Any(s => s.Alpha > 0 && s.DrawHeight > 0)));
        // The down-state (mania-keyND) must load too, and key presses during autoplay must drive it.
        AddUntilStep("classic key area has up and down key sprites", () =>
            Playfield.ChildrenOfType<LegacyBmsKeyArea>()
                .All(c => c.ChildrenOfType<Sprite>().Count(s => s.DrawHeight > 0) >= 2));
    }

    /// <summary>
    /// Loads a synthetic legacy skin whose <c>skin.ini</c> sets every BMS-supported key to a
    /// distinct value, then asserts that the runtime both resolves those values via
    /// <see cref="BmsSkinConfigurationLookup"/> and renders the legacy gameplay drawables
    /// (columns, keys, hit target, explosion, notes) from them — covering the full skin.ini
    /// surface that the Argon/Classic tests leave unexercised.
    /// </summary>
    [Test]
    public void TestLegacySkin()
    {
        createSkinScene(BmsTestSkins.SkinKind.Legacy);
        assertLegacySkinConfigResolves();
        assertLegacySkinRenders();
    }

    [Test]
    public void TestLegacySkinKeysUnderNotes()
    {
        createSkinScene(BmsTestSkins.SkinKind.LegacyKeysUnderNotes);

        AddAssert("keys under notes config resolves",
            () => getConfig<bool>(LegacyManiaSkinConfigurationLookups.KeysUnderNotes, BmsSkinComponents.ColumnBackground, null, ((BmsTestSkins.SkinnedTestPlayer)Player).SkinSource),
            () => Is.EqualTo(BmsTestLegacySkin.ExpectedKeysUnderNotes(keysUnderNotes: true)));

        AddAssert("key areas render below notes", () =>
            Playfield.Stage.Columns.All(column =>
            {
                var drawable = (CompositeDrawable)column;
                var children = aliveInternalChildren(drawable);
                var keyAreaIndex = childIndexContaining<LegacyBmsKeyArea>(drawable);
                var hitObjectIndex = children.Select((child, index) => (child, index)).Single(pair => pair.child == column.HitObjectContainer).index;

                return keyAreaIndex < hitObjectIndex;
            }));
    }

    [Test]
    public void TestLegacySkinFallsBackColumnLightTexture()
    {
        createSkinScene(BmsTestSkins.SkinKind.LegacyMissingColumnLightTexture);

        AddAssert("column lights use embedded fallback texture", () =>
            Playfield.ChildrenOfType<LegacyBmsColumnLight>().All(light =>
                light.ChildrenOfType<Sprite>().Any(sprite => sprite.Texture != null && sprite.DrawHeight > 0)));
    }

}
