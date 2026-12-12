using System;
using System.Collections.Generic;
using System.Linq;
using RhythmEngine.Profiles.Bms;
using RhythmEngine.Profiles.Common;
using osu.Framework.Localisation;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Gauge;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.SongSelect.Lamp;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;

internal partial class BmsGameplayProfile
{
    /// <summary>Score units and recoverability for both live and stored results of this profile.</summary>
    private readonly ScoreFormat scoreFormat;

    private enum ScoreFormat
    {
        /// <summary>Raw points proportional to accuracy, with score targets for grade bands.</summary>
        Proportional,

        /// <summary>Raw points recoverable from counts but not from accuracy alone.</summary>
        Raw,

        /// <summary>Use the saved framework score when grade counts cannot identify earned points.</summary>
        Standardised,
    }

    private static ScoreFormat scoreFormatFor(ResultRules scoring)
    {
        // Mines share POOR's slot, and PMS can record a non-consuming BAD. Neither awards points.
        var values = scoring.Values;
        if (values[BmsResults.POOR].Score != 0 || values[BmsResults.BAD].Score != 0)
            return ScoreFormat.Standardised;

        var best = values[BmsResults.PGREAT];
        return best.Score > 0 && best.Accuracy > 0 && values.Values.All(value => value.Score * best.Accuracy == value.Accuracy * best.Score)
            ? ScoreFormat.Proportional
            : ScoreFormat.Raw;
    }

    internal override LocalisableString ScoreLabel => scoreFormat == ScoreFormat.Standardised ? base.ScoreLabel : BmsStrings.ExScore;

    internal override double DisplayScore(double score, double engineMaximum)
        => scoreFormat == ScoreFormat.Standardised ? BmsScoreProcessor.StandardisedScore(score, engineMaximum) : score;

    internal override double? StoredScore(ScoreInfo score, double? knownMaximum = null)
    {
        if (scoreFormat == ScoreFormat.Standardised)
            return base.StoredScore(score, knownMaximum);

        if (score.Statistics.Count > 0)
            return storedExScore(score.Statistics);

        // Older stored scores may have only accuracy; recover EX only when a maximum is known.
        if (scoreFormat != ScoreFormat.Proportional)
            return null;

        var maximum = knownMaximum ?? StoredMaximumScore(score);
        return maximum.HasValue ? Math.Clamp(Math.Round(score.Accuracy * maximum.Value), 0, maximum.Value) : null;
    }

    private double storedExScore(IReadOnlyDictionary<HitResult, int> statistics)
        => statistics.Sum(pair => (ValueFor(pair.Key)?.Score ?? 0) * pair.Value);

    internal override double? StoredMaximumScore(ScoreInfo score)
        => scoreFormat != ScoreFormat.Standardised && score.MaximumStatistics.Count > 0 ? storedExScore(score.MaximumStatistics) : null;

    internal override double? ScoreForRank(ScoreRank rank, double maximum)
        => scoreFormat == ScoreFormat.Proportional ? Math.Ceiling(AccuracyCutoffFromRank(rank) * maximum) : null;

    internal override LocalisableString RankLabel(ScoreRank rank) => BmsStrings.RankLetter(rank switch
    {
        ScoreRank.X or ScoreRank.XH => "s",
        ScoreRank.S or ScoreRank.SH => "aaa",
        ScoreRank.A => "aa",
        ScoreRank.B => "a",
        ScoreRank.C => "b",
        ScoreRank.D => "c",
        _ => "f",
    });

    internal override LocalisableString JudgementLabel(HitResult result) => BmsStrings.ResultJudgement(result);

    protected override BmsLamp ClearLampFor(ScoreInfo score)
        => score.Mods.OfType<BmsModGauge>().FirstOrDefault()?.GaugeType switch
        {
            BmsGaugeType.AssistEasy => BmsLamp.LightAssistClear,
            BmsGaugeType.Easy => BmsLamp.EasyClear,
            BmsGaugeType.Hard => BmsLamp.HardClear,
            BmsGaugeType.ExHard => BmsLamp.ExHardClear,
            _ => BmsLamp.Clear,
        };
}
