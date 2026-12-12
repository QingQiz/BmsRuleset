using System.Collections.Generic;
using System.Linq;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;

public sealed class BmsModTypeScoreSelectionRule<TMod> : IScoreSelectionRule
    where TMod : Mod
{
    public static readonly BmsModTypeScoreSelectionRule<TMod> REDUCTION = new();

    private BmsModTypeScoreSelectionRule()
    {
    }

    public bool IsScoreEligible(IReadOnlyList<Mod> scoreMods, IReadOnlyList<Mod> selectedMods)
    {
        // Compare exact types so an unrelated mod with the same acronym cannot satisfy the rule.
        return !scoreMods.Any(mod => mod.GetType() == typeof(TMod)) || selectedMods.Any(mod => mod.GetType() == typeof(TMod));
    }
}
