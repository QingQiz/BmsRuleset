using System;
using System.Collections.Generic;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;

internal sealed class BmsScoreMultiplierCalculator : ScoreMultiplierCalculator
{
    internal BmsScoreMultiplierCalculator(ScoreMultiplierContext context, IEnumerable<IApplicableToGameplayProfile> profiles)
        : base(context)
    {
        foreach (var profile in profiles)
            profile.ConfigureScoreMultipliers(this);

        Single<BmsModDoubleTime>(2);
        Single<BmsModHalfTime>(0.5);
    }

    internal void RegisterCombination<TProfile, TMod>(Func<TProfile, TMod, double> multiplier)
        where TProfile : Mod, IApplicableToGameplayProfile
        where TMod : Mod
        => Combination(multiplier);
}
