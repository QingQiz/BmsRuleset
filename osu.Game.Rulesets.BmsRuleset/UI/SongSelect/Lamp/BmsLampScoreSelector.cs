using System.Collections.Generic;
using System.Linq;
using System;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Course;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.UI.SongSelect.Lamp;

/// <summary>
/// Central score selection for BMS song-select and course displays.
/// </summary>
public static class BmsLampScoreSelector
{
    internal static (ScoreInfo? Score, ScoreRank? Rank) SelectPanelResult(IEnumerable<ScoreInfo> scores, IReadOnlyList<Mod> selectedMods)
    {
        ScoreInfo? best = null;
        ScoreRank? rank = null;
        (int Lamp, long Score, long Date) bestKey = default;
        foreach (var score in scores)
        {
            if (!MatchesSelectedMods(score, selectedMods))
                continue;

            // The strongest lamp and the highest rank can belong to different attempts.
            if (rank == null || score.Rank > rank)
                rank = score.Rank;

            var key = (lampPriority(BmsLampCalculator.Calculate(score)), score.TotalScore, -score.Date.UtcDateTime.Ticks);
            if (best == null || key.CompareTo(bestKey) > 0)
            {
                best = score;
                bestKey = key;
            }
        }

        return (best, rank);
    }

    public static ScoreInfo? SelectBest(IEnumerable<ScoreInfo> scores, IReadOnlyList<Mod> selectedMods, double? maximumScore) =>
        scores.Where(score => MatchesSelectedMods(score, selectedMods))
            .MaxBy(score => (GameplayProfile.FromMods(score.Mods).StoredScore(score, maximumScore), -score.Date.UtcDateTime.Ticks));

    internal static (BmsLamp Lamp, ScoreRank? Rank) SelectBestCourse(IReadOnlyList<BmsCourseResult> results, IReadOnlyList<Mod> selectedMods)
    {
        var ruleset = new BmsRuleset();
        var lamp = BmsLamp.NoPlay;
        ScoreRank? rank = null;
        foreach (var result in results)
        {
            if (result.Attempt is not { Stages.Length: > 0 } attempt || !attempt.Stages.Any(stage => stage.ScoreId is { } id && id != Guid.Empty))
                continue;

            var mods = attempt.ModAcronyms.Select(resolveMod).OfType<Mod>().ToArray();
            if (!mods.All(mod => mod.UserPlayable) || !matchesSelectedMods(mods, selectedMods))
                continue;

            if (lampPriority(result.Lamp) > lampPriority(lamp))
                lamp = result.Lamp;
            if (rank == null || result.Rank > rank)
                rank = result.Rank;
        }

        return (lamp, rank);

        // Class-tier gauge mods never appear in song select and are irrelevant to matching.
        Mod? resolveMod(string acronym) => acronym.ToUpperInvariant() is "C1" or "C2" or "C3"
            ? null
            : ruleset.CreateModFromAcronym(acronym);
    }

    internal static bool MatchesSelectedMods(ScoreInfo score, IReadOnlyList<Mod> selectedMods) =>
        matchesSelectedMods(score.Mods, selectedMods);

    private static bool matchesSelectedMods(IReadOnlyList<Mod> scoreMods, IReadOnlyList<Mod> selectedMods) =>
        scoreMods.Concat(selectedMods)
            .Select(mod => mod is ModRateAdjust ? BmsRateScoreSelection.INSTANCE : (mod as IApplicableToScoreSelection)?.ScoreSelectionRule)
            .OfType<IScoreSelectionRule>()
            .Distinct<IScoreSelectionRule>(ReferenceEqualityComparer.Instance)
            .All(rule => rule.IsScoreEligible(scoreMods, selectedMods));

    private static int lampPriority(BmsLamp lamp) => lamp switch
    {
        BmsLamp.NoPlay => 0,
        BmsLamp.Failed => 1,
        BmsLamp.AssistClear => 2,
        BmsLamp.LightAssistClear => 3,
        BmsLamp.EasyClear => 4,
        BmsLamp.Clear => 5,
        BmsLamp.HardClear => 6,
        BmsLamp.ExHardClear => 7,
        BmsLamp.FullCombo => 8,
        BmsLamp.Perfect => 9,
        BmsLamp.Max => 10,
        _ => throw new ArgumentOutOfRangeException(nameof(lamp), lamp, null),
    };
}
