using System.Collections.Generic;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;

internal interface IApplicableToGameplayProfile : IApplicableMod
{
    GameplayProfile ApplyToGameplayProfile(GameplayProfile profile, IEnumerable<Mod> mods);

    void ConfigureScoreMultipliers(BmsScoreMultiplierCalculator calculator)
    {
    }
}

/// <summary>A selectable ruleset profile, distinct from modifiers of the current judgement windows.</summary>
internal interface IGameplayProfileMod : IApplicableToGameplayProfile, IMod
{
    /// <summary>Rule variant and chart-dependent settings shown alongside a simulation target.</summary>
    LocalisableString GetProfileSummary(IBeatmapInfo beatmapInfo);
}
