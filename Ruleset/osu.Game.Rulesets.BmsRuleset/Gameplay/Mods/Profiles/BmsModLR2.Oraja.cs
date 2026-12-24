using RhythmEngine.Core;
using RhythmEngine.Profiles.Bms;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;

public partial class BmsModLr2
{
    private sealed class Lr2OrajaGameplayProfile(BmsJudgementModifiers modifiers)
        : BmsGameplayProfile(modifiers)
    {
        protected override BmsJudgementModifiers TimingModifiers => JudgementModifiers | BmsJudgementModifiers.Lr2oraja;

        // A short LN can expire before the fixed offset clamp used by stored LR2oraja results.
        internal override double FrameworkWindowFor(TimingWindows windows, long deadline, HitResult result)
            => base.FrameworkWindowFor(windows, BmsJudgementRules.LR2_ORAJA_PASSIVE_DEADLINE, result);

        internal override BmsGameplayProfile WithJudgementModifier(BmsJudgementModifiers modifier)
            => new Lr2OrajaGameplayProfile(JudgementModifiers | modifier);

        internal override BmsGaugeProfile CreateGaugeProfile(BmsGaugeType type, BmsGaugeProfileFamily family)
            => BmsGaugeProfiles.CreateLr2Oraja((BmsGauge)type);
    }
}
