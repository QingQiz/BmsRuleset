using System;
using System.Collections.Generic;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Bms;
using RhythmEngine.Profiles.Common;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;

internal sealed class Lr2OrajaGameplayProfile(BmsJudgementModifiers modifiers)
    : BmsGameplayProfile(modifiers)
{
    protected override BmsJudgementModifiers TimingModifiers => JudgementModifiers | BmsJudgementModifiers.Lr2oraja;

    protected override HoldPresentationMapping HoldPresentation => BmsProfiles.Lr2HoldPresentation;

    internal override BmsGameplayProfile WithJudgementModifier(BmsJudgementModifiers modifier)
        => new Lr2OrajaGameplayProfile(JudgementModifiers | modifier);

    internal override BmsGaugeProfile CreateGaugeProfile(BmsGaugeType type, BmsGaugeProfileFamily family)
        => BmsGaugeProfiles.CreateLr2Oraja(BmsGaugeProfileFactory.ToEngineGauge(type));

    protected override KeySoundPolicy CreateKeySoundPolicy(Chart chart, Func<IEnumerable<KeySoundMarker>> collectKeySoundMarkers)
        => KeySoundPolicies.Lr2;
}
