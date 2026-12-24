using System;
using System.Collections.Generic;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Bms;
using RhythmEngine.Profiles.Common;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Colour;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Framework;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;
using osu.Game.Rulesets.Scoring;
using osu.Game.Skinning;
using osu.Game.Rulesets.BmsRuleset.UI;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay.Drawables;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;

internal partial class BmsGameplayProfile : GameplayProfile
{
    /// <summary>Persisted BMS grades; mines share the POOR slot and sustain changes are internal.</summary>
    private static readonly HitResultMap hit_results = new([
        (BmsResults.PGREAT, HitResult.Perfect), (BmsResults.GREAT, HitResult.Great), (BmsResults.GOOD, HitResult.Good),
        (BmsResults.BAD, HitResult.Ok), (BmsResults.POOR, HitResult.Meh), (BmsResults.EMPTY_POOR, HitResult.Miss),
    ], (BmsResults.MINE_HIT, HitResult.Meh), (BmsResults.MINE_AVOIDED, HitResult.None), (BmsResults.SUSTAIN_GAIN, HitResult.None), (BmsResults.SUSTAIN_LOSS, HitResult.None));

    /// <summary>Unmodified BMS adapter used when no profile Mod is selected.</summary>
    internal static readonly BmsGameplayProfile INSTANCE = new();

    /// <summary>Window constraints accumulated from compatible Mods.</summary>
    internal BmsJudgementModifiers JudgementModifiers { get; }

    /// <summary>Effective timing options, including any client variant selected by the adapter.</summary>
    protected virtual BmsJudgementModifiers TimingModifiers => JudgementModifiers;

    internal BmsGameplayProfile(BmsJudgementModifiers modifiers = BmsJudgementModifiers.None, ResultRules? scoring = null)
        : base(scoring ?? BmsProfiles.Results, hit_results)
    {
        JudgementModifiers = modifiers;
        scoreFormat = scoreFormatFor(Results);
    }

    internal virtual BmsGameplayProfile WithJudgementModifier(BmsJudgementModifiers modifier) => new(JudgementModifiers | modifier, Results);

    internal override GameplayHealth CreateHealthModel(BindableDouble health) => new BmsGaugeController(health, this);

    internal virtual bool SupportsGauge(BmsGaugeType type) => true;

    internal virtual BmsGaugeProfile CreateGaugeProfile(BmsGaugeType type, BmsGaugeProfileFamily family)
        => BmsGaugeProfileFactory.Create(type, family);

    protected virtual double? NormalizeGaugeTotal(double? total) => total;

    internal override double RatingWindowFor(BmsBeatmap beatmap)
        => RatingWindowFor(beatmap.LayoutVariant, beatmap.Rank, beatmap.ExRank);

    internal double RatingWindowFor(BmsLayoutVariant layout, int rank, double? exRank)
    {
        // Result constraints must not remove the rating model's base GREAT tolerance.
        var ratingModifiers = TimingModifiers & ~(BmsJudgementModifiers.NoBad | BmsJudgementModifiers.NoGood | BmsJudgementModifiers.NoGreat);
        var rules = BmsJudgementRules.For(BmsLayout.GetModes(layout).Judgement, ratingModifiers);
        return rules.GetProfile(rules.ResolveRate(rank, exRank)).GetTiming(false, false).FrameworkWindowFor(HitResult.Great);
    }

    internal override bool ShowHitEffect(HitResult result) => result != HitResult.Meh && result.IsHit();

    internal override Color4 JudgementColour(HitResult result) => BmsHitResultColours.ForHitResult(result);

    internal override ColourInfo JudgementLabelColour(HitResult result) => result == HitResult.Perfect
        ? ColourInfo.GradientVertical(new Color4(102, 255, 204, 255), new Color4(255, 154, 215, 255))
        : base.JudgementLabelColour(result);

    internal override BmsJudgementDrawable CreateJudgementDrawable(HitResult result, Bindable<string> image)
        => new(new SkinComponentLookup<HitResult>(result), image, result is HitResult.Meh or HitResult.Miss);

    internal override ResultTimingKind TimingKindFor(HitResult result) => result switch
    {
        HitResult.Meh => ResultTimingKind.Untimed,
        HitResult.Miss => ResultTimingKind.EmptyInput,
        _ => base.TimingKindFor(result),
    };

    // Historical BMS fast/slow totals include POOR's direction, although averages exclude it.
    internal override bool CountsForFastSlow(HitResult result) => result.IsHit();

    internal override CompiledProfile Compile(BmsHitObject[] objects, KeyChart source, BmsBeatmap beatmap,
                                              Func<IEnumerable<KeySoundMarker>> collectKeySoundMarkers)
    {
        var layout = beatmap.LayoutVariant;
        var (judgement, family) = BmsLayout.GetModes(layout);
        var rules = new BmsGameplayRules(BmsJudgementRules.For(judgement, TimingModifiers), Results,
            new BmsGaugeLayer(BmsGauge.Normal, CreateGaugeProfile(BmsGaugeType.Normal, family)), family);
        return rules.Compile(source, beatmap.Rank, beatmap.ExRank, beatmap.Total, beatmap.PracticeFullGaugeOpportunities,
            note => (objects[note.Id].ExRank, BmsLayout.IsScratchColumn(note.Lane, layout)), collectKeySoundMarkers);
    }

    internal override SessionConfiguration ConfigureSession(BmsEngineChart compiled, BmsJudgementAlgorithm? algorithm, HealthConfiguration health)
    {
        var selection = algorithm switch
        {
            BmsJudgementAlgorithm.Duration => BmsSelection.Nearest,
            BmsJudgementAlgorithm.Lowest => BmsSelection.Oldest,
            BmsJudgementAlgorithm.Score => BmsSelection.Score,
            _ => BmsSelection.Combo,
        };
        if (selection == BmsSelection.Combo)
            return base.ConfigureSession(compiled, algorithm, health);

        var rules = BmsJudgementRules.For(BmsLayout.GetModes(compiled.Layout).Judgement, TimingModifiers);
        return compiled.Configuration with { Health = health, SelectCandidates = rules.CreateCandidateSelector(compiled.Chart, selection) };
    }

    internal static ResultId ResultIdFor(HitResult result) => hit_results.Stored[result];

    // Stored BMS endpoint offsets have always used the source head's framework clamp.
    // Actual release judgement still uses the engine's tail windows.
    internal override HitWindows CreateHitWindows(BmsHitObject source, NoteTiming timing, PartId part)
    {
        // A mine's engine window is a point trigger, not the source chart's framework window.
        if (source is BmsLandmine)
        {
            var rules = BmsJudgementRules.For(BmsLayout.GetModes(source.Beatmap.LayoutVariant).Judgement, TimingModifiers);
            var rate = rules.ResolveRate(source.Beatmap.Rank, source.ExRank ?? source.Beatmap.ExRank);
            var head = rules.GetProfile(rate).GetTiming(BmsLayout.IsScratchColumn(source.Column, source.Beatmap.LayoutVariant), false);
            return new BmsHitWindows(head.Windows, head.PassiveDeadline, this);
        }

        return new BmsHitWindows(timing.HeadWindows, timing.HeadDeadline, this);
    }

    // BMS historically exposes its passive deadline for BAD/POOR/empty POOR to framework consumers.
    internal override double FrameworkWindowFor(TimingWindows windows, long deadline, HitResult result)
        => result is HitResult.Ok or HitResult.Meh or HitResult.Miss
            ? Time.ToMilliseconds(deadline)
            : base.FrameworkWindowFor(windows, deadline, result);

    internal override int AccuracyJudgementCount(ScoreState score)
        => score.JudgedOpportunities + score.ResultCounts.GetValueOrDefault(BmsResults.MINE_HIT);
}
