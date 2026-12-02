using System.Collections.Generic;
using System.Linq;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;

internal static class BmsBranchReplayState
{
    internal static BmsModBranchReplay? CreateMod(IReadOnlyList<BmsBranchDecision> branchDecisions)
        => branchDecisions.Count == 0 ? null : new BmsModBranchReplay
        {
            Decisions = { Value = BmsChartParser.SerialiseBranchDecisions(branchDecisions) },
        };

    internal static void EnsureBranchReplayMod(Score score, IReadOnlyList<BmsBranchDecision> branchDecisions)
    {
        if (score.ScoreInfo.Mods.OfType<BmsModBranchReplay>().Any())
            return;

        if (CreateMod(branchDecisions) is { } branchReplayMod)
            score.ScoreInfo.Mods = [.. score.ScoreInfo.Mods, branchReplayMod];
    }
}
