using System;
using System.Collections.Generic;
using HarmonyLib;
using osu.Framework.Bindables;
using osu.Framework.Timing;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Objects;
using osu.Game.Seasonal;

namespace osu.Game.Rulesets.BmsRuleset.UI;

internal static class BmsSeasonalLightingPatcher
{
    internal static void InstallOnce()
    {
        try
        {
            var target = AccessTools.DeclaredMethod(typeof(MainMenuSeasonalLighting), "updateBeatmap");
            if (target != null)
                new Harmony("osu.Game.Rulesets.BmsRuleset.SeasonalLighting").Patch(target,
                    prefix: new HarmonyMethod(typeof(BmsSeasonalLightingPatcher), nameof(updateBeatmapPrefix)));
        }
        catch (Exception exception)
        {
            BmsLogger.Error(exception, "Failed to install the BMS seasonal lighting patch.");
        }
    }

    // ReSharper disable InconsistentNaming
    private static bool updateBeatmapPrefix(IBindable<WorkingBeatmap> ___working, ref InterpolatingFramedClock? ___beatmapClock, List<HitObject>? ___hitObjects)
    {
        if (___working.Value.BeatmapInfo.Ruleset.ShortName != Constant.SHORT_NAME)
            return true;

        // The lights require osu! coordinates. Drop the previous song's clock and objects until the next selection.
        ___beatmapClock = null;
        ___hitObjects?.Clear();
        return false;
    }
    // ReSharper restore InconsistentNaming
}
