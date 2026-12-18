using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Common;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Colour;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.BmsRuleset.UI.Gameplay.Drawables;
using osu.Game.Rulesets.BmsRuleset.UI.SongSelect.Lamp;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Framework;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Skinning;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;

/// <summary>The host boundary for a complete engine profile and its osu! result representation.</summary>
internal abstract class GameplayProfile(ResultRules results, HitResultMap judgements)
{
    private static readonly OsuColour result_colours = new();

    /// <summary>Rules shared by chart compilation and result decoding before a chart is loaded.</summary>
    protected ResultRules Results { get; } = results;

    internal virtual GameplayHealth CreateHealthModel(BindableDouble health) => new(health);

    internal static GameplayProfile FromMods(IEnumerable<Mod> mods)
        => mods.OfType<IApplicableToGameplayProfile>().Aggregate((GameplayProfile)BmsGameplayProfile.INSTANCE,
            (profile, mod) => mod.ApplyToGameplayProfile(profile, mods));

    internal static Func<IEnumerable<Mod>, bool> CreateModMatcher(IEnumerable<Mod> selectedMods)
    {
        var profiles = selectedMods.Where(mod => mod is IApplicableToGameplayProfile).ToHashSet();
        return scoreMods => profiles.SetEquals(scoreMods.Where(mod => mod is IApplicableToGameplayProfile));
    }

    internal static IReadOnlyList<Mod> ResolveModConflicts(IReadOnlyList<Mod> mods)
    {
        // A profile setting can change in place without the mod selector rechecking compatibility.
        var profiles = mods.Where(mod => mod is IApplicableToGameplayProfile)
                           .Select(mod => (Mod: mod, Incompatible: mod.IncompatibleMods)).ToArray();
        return mods.Any(isIncompatible) ? mods.Where(mod => !isIncompatible(mod)).ToArray() : mods;

        bool isIncompatible(Mod mod) => profiles.Any(profile => profile.Mod != mod && profile.Incompatible.Any(type => type.IsInstanceOfType(mod)));
    }

    internal virtual (long Start, long End) EngineNoteTimes(KeyNoteKind kind, long start, long end) => (start, end);

    internal abstract CompiledProfile Compile(BmsHitObject[] objects, KeyChart source, BmsBeatmap beatmap,
                                              Func<IEnumerable<KeySoundMarker>> collectKeySoundMarkers);

    internal virtual SessionConfiguration ConfigureSession(BmsEngineChart compiled, BmsJudgementAlgorithm? algorithm, HealthConfiguration health)
        => compiled.Configuration with { Health = health };

    internal virtual void AdjustDisplayDifficulty(IBeatmapInfo beatmapInfo, BeatmapDifficulty difficulty)
    {
    }

    internal abstract IEnumerable<RulesetBeatmapAttribute> BeatmapAttributes(IBeatmapInfo beatmapInfo, IReadOnlyCollection<Mod> mods, BeatmapDifficulty adjustedDifficulty);

    internal abstract double RatingWindowFor(BmsBeatmap beatmap);

    internal HitResult HitResultFor(ResultId? result) => judgements.SlotFor(result);

    internal bool HasJudgement(HitResult result) => judgements.Stored.ContainsKey(result);

    /// <summary>Supported basic grades in display order, excluding auxiliary results such as hold ticks.</summary>
    internal IEnumerable<HitResult> DisplayJudgements => BmsRuleset.STATIC_VALID_HIT_RESULTS.Where(HasJudgement);

    // HitEvent stores a framework grade and an offset, including for passive results.
    // Interpret that historical representation using the profile that produced it.
    internal virtual ResultTimingKind TimingKindFor(HitResult result)
        => result.IsHit() ? ResultTimingKind.Timed : ResultTimingKind.Untimed;

    internal virtual bool CountsForFastSlow(HitResult result) => TimingKindFor(result) == ResultTimingKind.Timed;

    internal bool IsTimingEvent(HitEvent hit)
        => hit.Result.IsBasic() && hit.HitObject is not BmsLandmine
                                && (hit.HitObject is BmsHitObject || TimingKindFor(hit.Result) == ResultTimingKind.EmptyInput);

    internal virtual HitWindows CreateHitWindows(BmsHitObject source, NoteTiming timing, PartId part)
        => part == NoteParts.TAIL
            ? new BmsHitWindows(timing.TailWindows!, timing.TailDeadline, this)
            : new BmsHitWindows(timing.HeadWindows, timing.HeadDeadline, this);

    internal virtual double FrameworkWindowFor(TimingWindows windows, long deadline, HitResult result)
    {
        if (result == HitResult.Miss)
            return deadline / 1000.0;

        foreach (var window in windows.Entries)
        {
            if (HitResultFor(window.Result) == result)
                return Math.Max(0, Math.Min(-window.Early, window.Late)) / 1000.0;
        }

        return 0;
    }

    internal ResultValue? ValueFor(HitResult result)
        => judgements.Stored.TryGetValue(result, out var id) ? Results.Values.GetValueOrDefault(id) : null;

    internal virtual int AccuracyJudgementCount(ScoreState score) => score.JudgedOpportunities;

    internal ScoreRank RankFromScore(double accuracy, IReadOnlyDictionary<HitResult, int> statistics)
        => RankFromScore(accuracy, Results.Grades.IsPerfect == null || statistics.Count == 0
            ? ImmutableDictionary<ResultId, int>.Empty
            : judgements.ReadCounts(statistics));

    internal ScoreRank RankFromScore(double accuracy, IReadOnlyDictionary<ResultId, int> counts)
        => toRank(Results.Grades.GradeFor(accuracy, counts));

    internal double AccuracyCutoffFromRank(ScoreRank rank) => Results.Grades.CutoffFor(toGrade(rank));

    internal virtual LocalisableString ScoreLabel => BmsStrings.ResultScore;

    internal virtual double DisplayScore(double score, double engineMaximum) => score;

    internal virtual double? StoredScore(ScoreInfo score, double? knownMaximum = null) => score.TotalScoreWithoutMods;

    // Aggregates sum several standardised scores and do not store the sum of their maxima.
    internal virtual double? StoredMaximumScore(ScoreInfo score) => null;

    // A grade based on accuracy need not have a corresponding total-score threshold.
    internal virtual double? ScoreForRank(ScoreRank rank, double maximum) => null;

    internal virtual LocalisableString RankLabel(ScoreRank rank) => BmsStrings.RankLetter(rank switch
    {
        ScoreRank.X or ScoreRank.XH => "ss",
        ScoreRank.S or ScoreRank.SH => "s",
        ScoreRank.A => "a",
        ScoreRank.B => "b",
        ScoreRank.C => "c",
        ScoreRank.D => "d",
        _ => "f",
    });

    internal abstract LocalisableString JudgementLabel(HitResult result);

    internal virtual Color4 JudgementColour(HitResult result) => result_colours.ForHitResult(result);

    internal virtual ColourInfo JudgementLabelColour(HitResult result) => ColourInfo.SingleColour(JudgementColour(result));

    internal virtual HitResult CustomJudgementImageSlot(HitResult result) => result;

    internal LegacyManiaSkinConfigurationLookups JudgementImage(HitResult result) => result switch
    {
        HitResult.Perfect => LegacyManiaSkinConfigurationLookups.Hit300g,
        HitResult.Great => LegacyManiaSkinConfigurationLookups.Hit300,
        HitResult.Good => LegacyManiaSkinConfigurationLookups.Hit200,
        HitResult.Ok => LegacyManiaSkinConfigurationLookups.Hit100,
        HitResult.Meh => LegacyManiaSkinConfigurationLookups.Hit50,
        _ => LegacyManiaSkinConfigurationLookups.Hit0,
    };

    internal virtual bool ShowHitEffect(HitResult result) => result.IsHit();

    internal virtual BmsJudgementDrawable CreateJudgementDrawable(HitResult result, Bindable<string> image)
        => new(new SkinComponentLookup<LegacyManiaSkinConfigurationLookups>(JudgementImage(result)), image, !result.IsHit(), () => new OsuSpriteText
        {
            Text = JudgementLabel(result),
            Font = OsuFont.Default.With(size: 32, weight: FontWeight.Bold),
            Colour = JudgementColour(result),
        });

    internal BmsLamp LampFor(ScoreInfo score)
    {
        if (score.Rank == ScoreRank.F)
            return BmsLamp.Failed;

        var play = new ClearStatistics(judgements.ReadCounts(score.Statistics), score.MaxCombo, score.GetMaximumAchievableCombo());
        return Results.AchievementFor(play) switch
        {
            ClearAchievement.Max => BmsLamp.Max,
            ClearAchievement.Perfect => BmsLamp.Perfect,
            ClearAchievement.FullCombo => BmsLamp.FullCombo,
            _ => ClearLampFor(score),
        };
    }

    protected virtual BmsLamp ClearLampFor(ScoreInfo score) => BmsLamp.Clear;

    private static ScoreRank toRank(ScoreGrade grade) => grade switch
    {
        ScoreGrade.Perfect => ScoreRank.X,
        ScoreGrade.S => ScoreRank.S,
        ScoreGrade.A => ScoreRank.A,
        ScoreGrade.B => ScoreRank.B,
        ScoreGrade.C => ScoreRank.C,
        ScoreGrade.D => ScoreRank.D,
        _ => throw new ArgumentOutOfRangeException(nameof(grade)),
    };

    private static ScoreGrade toGrade(ScoreRank rank) => rank switch
    {
        ScoreRank.X or ScoreRank.XH => ScoreGrade.Perfect,
        ScoreRank.S or ScoreRank.SH => ScoreGrade.S,
        ScoreRank.A => ScoreGrade.A,
        ScoreRank.B => ScoreGrade.B,
        ScoreRank.C => ScoreGrade.C,
        ScoreRank.D => ScoreGrade.D,
        _ => throw new ArgumentOutOfRangeException(nameof(rank)),
    };
}

internal enum ResultTimingKind
{
    Timed,
    Untimed,
    EmptyInput,
}
