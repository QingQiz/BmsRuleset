using System;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Difficulty;

internal static class BmsHitLeniency
{
    public static double FromGreatWindow(double greatWindowMs)
    {
        var x = 0.3 * Math.Sqrt(greatWindowMs / 500.0);
        return Math.Min(x, 0.6 * (x - 0.09) + 0.09);
    }
}
