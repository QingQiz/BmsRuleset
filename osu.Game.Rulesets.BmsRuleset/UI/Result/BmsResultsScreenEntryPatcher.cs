using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using osu.Framework.Bindables;
using osu.Framework.Screens;
using osu.Game.Scoring;
using osu.Game.Screens;
using osu.Game.Screens.OnlinePlay.DailyChallenge;
using osu.Game.Screens.Ranking;
using osu.Game.Screens.RankingV2;
using NativeSongSelect = osu.Game.Screens.Select.SongSelect;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result;

internal static class BmsResultsScreenEntryPatcher
{
    private const string harmony_id = "osu.Game.Rulesets.BmsRuleset.ResultsScreenEntry";
    private static bool disabled;

    internal static bool IsInstalled { get; private set; }

    internal static void InstallOnce()
    {
        if (IsInstalled || disabled)
            return;

        var harmony = new Harmony(harmony_id);
        try
        {
            // All solo result entry points converge here before the native screen starts loading.
            var target = AccessTools.Method(typeof(ScreenStack), "Push", [typeof(IScreen), typeof(IScreen)]);
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(BmsResultsScreenEntryPatcher), nameof(pushPrefix)));

            var performFromScreen = AccessTools.Method(typeof(OsuGame), nameof(OsuGame.PerformFromScreen), [typeof(Action<IScreen>), typeof(IEnumerable<Type>)]);
            harmony.Patch(performFromScreen, prefix: new HarmonyMethod(typeof(BmsResultsScreenEntryPatcher), nameof(performFromScreenPrefix)));
            IsInstalled = true;
        }
        catch (Exception exception)
        {
            harmony.UnpatchAll(harmony_id);
            disabled = true;
            BmsLogger.Error(exception, "Failed to install the BMS results screen entry.");
        }
    }

    private static void pushPrefix(ref IScreen newScreen)
    {
        if (GetReplacement(newScreen) is not { } replacement)
            return;

        var original = (OsuScreen)newScreen;
        newScreen = replacement;
        original.Dispose();
    }

    // ReSharper disable InconsistentNaming
    private static void performFromScreenPrefix(OsuGame __instance, ref IEnumerable<Type>? validScreens)
    {
        if (ShouldUseResultAsReplayOrigin(__instance.ScreenStack.CurrentScreen, validScreens))
            validScreens = validScreens!.Append(typeof(BmsResultsScreen)).ToArray();
    }
    // ReSharper restore InconsistentNaming

    internal static bool ShouldUseResultAsReplayOrigin(IScreen? currentScreen, IEnumerable<Type>? validScreens)
        => currentScreen is BmsResultsScreen
           && validScreens is not null
           && validScreens.Contains(typeof(NativeSongSelect))
           && validScreens.Contains(typeof(DailyChallenge));

    internal static BmsResultsScreen? GetReplacement(IScreen screen)
    {
        // BMS uses solo results; specialised online screens have separate navigation and score ownership.
        return screen switch
        {
            SoloResultsScreen results when screen.GetType() == typeof(SoloResultsScreen)
                => create(results.Score, results.AllowRetry, results.AllowWatchingReplay),
            SoloResultsScreenV2 results when screen.GetType() == typeof(SoloResultsScreenV2)
                => create(getScore(results).Value as ScoreInfo, results.CanRetry, results.AllowWatchingReplay),
            _ => null,
        };

        static BmsResultsScreen? create(ScoreInfo? score, bool retry, bool replay)
            => score?.Ruleset.ShortName == Constant.SHORT_NAME
                ? new BmsResultsScreen(score) { AllowRetry = retry, AllowWatchingReplay = replay }
                : null;
    }

    // V2 only exposes the score to its children after loading. Intercept it before the native UI takes ownership.
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "score")]
    private static extern ref Bindable<IScoreInfo> getScore(SoloResultsScreenV2 screen);
}
