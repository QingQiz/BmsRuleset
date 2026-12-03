using System;
using System.Collections.Generic;
using System.Linq;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Bms;
using RhythmEngine.Profiles.Common;
using RhythmEngine.Profiles.Patterns;
using osu.Framework.Bindables;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Framework;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Skinning;
using osu.Game.Rulesets.BmsRuleset.UI;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay.Drawables;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;

internal partial class BmsGameplayProfile : GameplayProfile
{
    internal static readonly BmsGameplayProfile INSTANCE = new();

    internal BmsJudgementModifiers JudgementModifiers { get; }

    protected virtual BmsJudgementModifiers TimingModifiers => JudgementModifiers;

    internal BmsGameplayProfile(BmsJudgementModifiers modifiers = BmsJudgementModifiers.None)
    {
        JudgementModifiers = modifiers;
    }

    internal virtual BmsGameplayProfile WithJudgementModifier(BmsJudgementModifiers modifier) => new(JudgementModifiers | modifier);

    internal override GameplayHealth CreateHealthModel(BindableDouble health) => new BmsGaugeController(health, this);

    internal virtual bool SupportsGauge(BmsGaugeType type) => true;

    internal virtual BmsGaugeProfile CreateGaugeProfile(BmsGaugeType type, BmsGaugeProfileFamily family)
        => BmsGaugeProfileFactory.Create(type, family);

    internal BmsGaugeCalculator CreateGaugeCalculator(BmsGaugeProfile profile, double? total, int count, BmsGaugeProfileFamily family,
                                                      int? fullCount = null)
        => new(profile, NormalizeGaugeTotal(total), count, family, fullCount);

    protected virtual double? NormalizeGaugeTotal(double? total) => total;

    internal override double RatingWindowFor(BmsBeatmap beatmap)
    {
        // Result constraints must not remove the rating model's base GREAT tolerance.
        var ratingModifiers = TimingModifiers & ~(BmsJudgementModifiers.NoBad | BmsJudgementModifiers.NoGood | BmsJudgementModifiers.NoGreat);
        var rate = BmsEngineRules.ForLayout(beatmap.LayoutVariant, ratingModifiers).ResolveRate(beatmap.Rank, beatmap.ExRank);
        var column = BmsLayout.IsScratchColumn(0, beatmap.LayoutVariant) ? 1 : 0;
        return BmsEngineRules.GetTiming(beatmap.LayoutVariant, column, rate, false, ratingModifiers).FrameworkWindowFor(HitResult.Great);
    }

    internal override bool ShowHitEffect(HitResult result) => result != HitResult.Meh && result.IsHit();

    internal override Color4 JudgementColour(HitResult result) => BmsHitResultColours.ForHitResult(result);

    internal override BmsJudgementDrawable CreateJudgementDrawable(HitResult result, Bindable<string> image)
        => new(new SkinComponentLookup<HitResult>(result), image, result is HitResult.Meh or HitResult.Miss);

    internal override GameplayEventKind EventKind(JudgementEvent result) => result switch
    {
        { Part: var part } when part == NoteParts.EMPTY => result.Result == BmsResults.BAD ? GameplayEventKind.NonConsumingHit : GameplayEventKind.EmptyInput,
        { Result: var id } when id == BmsResults.MINE_HIT => GameplayEventKind.MineHit,
        { Result: var id } when id == BmsResults.MINE_AVOIDED => GameplayEventKind.MineAvoided,
        _ => base.EventKind(result),
    };

    internal override bool IncludeHeadOnly(NotePartState tail) => tail.Reason == HoldReasons.MISSED_HEAD || tail.Reason == HoldReasons.HEAD;

    internal override ResultTimingKind TimingKindFor(HitResult result) => result switch
    {
        HitResult.Meh => ResultTimingKind.Untimed,
        HitResult.Miss => ResultTimingKind.EmptyInput,
        _ => base.TimingKindFor(result),
    };

    // Historical BMS fast/slow totals include POOR's direction, although averages exclude it.
    internal override bool CountsForFastSlow(HitResult result) => result.IsHit();

    internal override (Chart Chart, SessionConfiguration Configuration, HoldPresentationMapping HoldPresentation) Compile(BmsHitObject[] objects, KeyChart source, BmsBeatmap beatmap,
                                                                                Func<IEnumerable<KeySoundMarker>> collectKeySoundMarkers)
    {
        var chart = new Chart(source.LaneCount, source.Notes.Select(note => new ChartNote(note.Id, note.Lane, note.StartTime, note.EndTime,
                BmsEngineRules.ForBeatmap(objects[note.Id].Beatmap, TimingModifiers).GetProfile(BmsEngineRules.RateFor(objects[note.Id], TimingModifiers)).CreateRule(note))),
            source.Notes.SelectMany(note => BmsProfiles.CreateScoringOpportunities(note.Id, note.Kind)));
        var rules = objects.Length == 0 ? BmsJudgementRules.For(BmsJudgementMode.SevenKey, TimingModifiers) : BmsEngineRules.ForBeatmap(objects[0].Beatmap, TimingModifiers);
        return (chart, new SessionConfiguration("bms-ruleset-v1", BmsProfiles.CreateScore(rules.EmptyPoorBreaksCombo),
            BmsEngineGauge.CreateDefault(objects, chart.ScorePlan, this), context => BmsProfiles.SelectCandidates(context, chart, rules.SelectionOverride ?? BmsSelection.Combo),
            BmsProfiles.CreateCompletion(source, objects.Select(note => BmsEngineRules.GetTiming(note, false, TimingModifiers).PassiveDeadline)))
        {
            KeySounds = CreateKeySoundPolicy(chart, collectKeySoundMarkers),
        }, HoldPresentation);
    }

    protected virtual HoldPresentationMapping HoldPresentation => BmsProfiles.BeatorajaHoldPresentation;

    protected virtual KeySoundPolicy CreateKeySoundPolicy(Chart chart, Func<IEnumerable<KeySoundMarker>> collectKeySoundMarkers)
        => KeySoundPolicies.Beatoraja(chart, collectKeySoundMarkers());

    internal override SessionConfiguration ConfigureSession(BmsEngineChart compiled, BmsJudgementAlgorithm? algorithm, HealthConfiguration health)
    {
        var rules = compiled.Objects.Length == 0 ? BmsJudgementRules.For(BmsJudgementMode.SevenKey, TimingModifiers) : BmsEngineRules.ForBeatmap(compiled.Objects[0].Beatmap, TimingModifiers);
        var selection = rules.SelectionOverride ?? algorithm switch
        {
            BmsJudgementAlgorithm.Duration => BmsSelection.Nearest,
            BmsJudgementAlgorithm.Lowest => BmsSelection.Oldest,
            BmsJudgementAlgorithm.Score => BmsSelection.Score,
            _ => BmsSelection.Combo,
        };
        return compiled.Configuration with { Health = health, SelectCandidates = context => BmsProfiles.SelectCandidates(context, compiled.Chart, selection) };
    }

    internal static ResultId ResultIdFor(HitResult result) => result switch
    {
        HitResult.Perfect => BmsResults.PGREAT, HitResult.Great => BmsResults.GREAT, HitResult.Good => BmsResults.GOOD,
        HitResult.Ok => BmsResults.BAD, HitResult.Meh => BmsResults.POOR, HitResult.Miss => BmsResults.EMPTY_POOR,
        _ => throw new ArgumentOutOfRangeException(nameof(result)),
    };

    internal override HitResult HitResultFor(ResultId? result) => result switch
    {
        null => HitResult.None,
        var id when id == BmsResults.PGREAT => HitResult.Perfect,
        var id when id == BmsResults.GREAT => HitResult.Great,
        var id when id == BmsResults.GOOD => HitResult.Good,
        var id when id == BmsResults.BAD => HitResult.Ok,
        var id when id == BmsResults.POOR || id == BmsResults.MINE_HIT => HitResult.Meh,
        var id when id == BmsResults.EMPTY_POOR => HitResult.Miss,
        var id when id == BmsResults.MINE_AVOIDED || id == BmsResults.SUSTAIN_GAIN || id == BmsResults.SUSTAIN_LOSS => HitResult.None,
        _ => throw new ArgumentOutOfRangeException(nameof(result), result, @"Undefined BMS result."),
    };

    // Stored BMS endpoint offsets have always used the source head's framework clamp.
    // Actual release judgement still uses the engine's tail windows.
    internal override HitWindows CreateHitWindows(BmsHitObject source, NoteTiming timing, PartId part)
    {
        var head = BmsEngineRules.GetTiming(source, false, TimingModifiers);
        return new BmsHitWindows(head.Windows, head.PassiveDeadline, this);
    }

    // BMS historically exposes its passive deadline for BAD/POOR/empty POOR to framework consumers.
    internal override double FrameworkWindowFor(TimingWindows windows, long deadline, HitResult result)
        => result is HitResult.Ok or HitResult.Meh or HitResult.Miss
            ? Time.ToMilliseconds(deadline)
            : base.FrameworkWindowFor(windows, deadline, result);

    internal override int AccuracyValue(HitResult result)
        => result is HitResult.Perfect or HitResult.Great or HitResult.Good or HitResult.Ok or HitResult.Meh
            ? (int)BmsProfiles.GetResultValue(ResultIdFor(result)).Accuracy
            : 0;

    internal override int AccuracyJudgementCount(ScoreState score)
        => score.JudgedOpportunities + score.ResultCounts.GetValueOrDefault(BmsResults.MINE_HIT);

    internal override ScoreRank RankFromScore(double accuracy, IReadOnlyDictionary<HitResult, int> results)
        => ToRank(BmsProfiles.GradeFor(accuracy, results.Where(pair => pair.Key is HitResult.Perfect or HitResult.Great or HitResult.Good or HitResult.Ok or HitResult.Meh or HitResult.Miss)
            .ToDictionary(pair => ResultIdFor(pair.Key), pair => pair.Value)));

    internal override double AccuracyCutoffFromRank(ScoreRank rank) => BmsProfiles.Grades.CutoffFor(ToGrade(rank));
}
