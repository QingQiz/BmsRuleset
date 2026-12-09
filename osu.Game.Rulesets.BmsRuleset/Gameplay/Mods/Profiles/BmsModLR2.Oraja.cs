using RhythmEngine.Profiles.Bms;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;

public partial class BmsModLr2
{
    private sealed class Lr2OrajaGameplayProfile(BmsJudgementModifiers modifiers)
        : BmsGameplayProfile(modifiers)
    {
        protected override BmsJudgementModifiers TimingModifiers => JudgementModifiers | BmsJudgementModifiers.Lr2oraja;

        internal override BmsGameplayProfile WithJudgementModifier(BmsJudgementModifiers modifier)
            => new Lr2OrajaGameplayProfile(JudgementModifiers | modifier);

        internal override BmsGaugeProfile CreateGaugeProfile(BmsGaugeType type, BmsGaugeProfileFamily family)
            => BmsGaugeProfiles.CreateLr2Oraja(BmsGaugeProfileFactory.ToEngineGauge(type));
    }
}
