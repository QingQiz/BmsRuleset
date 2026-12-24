using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Conversion;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;

internal static class BmsLocalScores
{
    internal static IEnumerable<ScoreInfo> ForRuleset(this IEnumerable<ScoreInfo> scores, string rulesetShortName, IBeatmapInfo? beatmap)
    {
        var includeMania = rulesetShortName == Constant.SHORT_NAME && beatmap != null && Mania7KBeatmapConverter.CanConvert(beatmap);
        foreach (var score in scores)
        {
            if (score.Ruleset.ShortName == rulesetShortName)
                yield return score;
            else if (includeMania && score.Ruleset.OnlineID == Mania7KBeatmapConverter.RULESET_ONLINE_ID)
                yield return ManiaScoreConversion.ForDisplay(score);
        }
    }

    internal static ScoreInfo ForPlayback(ScoreInfo displayed, RulesetInfo ruleset)
        => displayed.Ruleset.OnlineID == Mania7KBeatmapConverter.RULESET_ONLINE_ID && ruleset.ShortName == Constant.SHORT_NAME
            ? ManiaScoreConversion.ForPlayback(displayed, ruleset)
            : displayed;

    internal static Mod[] CopyableMods(ScoreInfo score)
    {
        var mods = score.Mods;
        var playable = score.Ruleset.OnlineID == Mania7KBeatmapConverter.RULESET_ONLINE_ID ? ManiaScoreConversion.PlayableMods(mods) : mods;
        return playable.Where(mod => mod.Type != ModType.System).ToArray();
    }
}
