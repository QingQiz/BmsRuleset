using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement.Profiles;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;

internal static class BmsScoreAggregation
{
    internal static ScoreInfo CreateScore(IReadOnlyList<ScoreInfo> scores, BeatmapInfo fallbackBeatmap, IReadOnlyList<Mod> mods, bool passed)
    {
        var first = scores.FirstOrDefault();
        var beatmap = first?.BeatmapInfo ?? fallbackBeatmap;
        var totalWeight = 0;
        var weightedAccuracy = 0d;
        var hasAllMaxima = true;
        foreach (var score in scores)
        {
            var maximum = score.MaximumStatistics.Values.Sum();
            var weight = maximum > 0 ? maximum : score.Statistics.Values.Sum();
            totalWeight += weight;
            weightedAccuracy += score.Accuracy * weight;
            hasAllMaxima &= maximum > 0;
        }

        var accuracy = totalWeight == 0 ? 0 : weightedAccuracy / totalWeight;
        var statistics = sumStatistics(scores.Select(score => score.Statistics));

        return new ScoreInfo
        {
            User = first?.User ?? new APIUser(),
            BeatmapInfo = beatmap,
            BeatmapHash = beatmap.Hash,
            Ruleset = beatmap.Ruleset,
            Passed = passed,
            Rank = scores.Count == 0 ? ScoreRank.F : GameplayProfile.FromMods(mods).RankFromScore(accuracy, statistics),
            TotalScore = scores.Sum(score => score.TotalScore),
            TotalScoreWithoutMods = scores.Sum(score => score.TotalScoreWithoutMods),
            Accuracy = accuracy,
            MaxCombo = scores.Select(score => score.MaxCombo).DefaultIfEmpty().Max(),
            PP = scores.All(score => score.PP.HasValue) ? scores.Sum(score => score.PP!.Value) : null,
            Mods = mods.Select(mod => mod.DeepClone()).ToArray(),
            Statistics = statistics,
            // A partial maximum would put the sum of all earned points over the limit of only some plays.
            MaximumStatistics = hasAllMaxima ? sumStatistics(scores.Select(score => score.MaximumStatistics)) : [],
            Date = scores.Select(score => score.Date).DefaultIfEmpty().Max(),
        };
    }

    private static Dictionary<HitResult, int> sumStatistics(IEnumerable<IReadOnlyDictionary<HitResult, int>> statistics) => statistics
        .SelectMany(values => values)
        .GroupBy(value => value.Key)
        .ToDictionary(group => group.Key, group => group.Sum(value => value.Value));
}
