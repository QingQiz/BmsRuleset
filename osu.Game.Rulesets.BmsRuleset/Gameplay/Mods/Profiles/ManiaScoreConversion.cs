using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.IO.Input;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Replays.Types;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Profiles;

/// <summary>Adapts native mania records without changing their identity or enabling foreign gameplay mods.</summary>
internal static class ManiaScoreConversion
{
    /// <summary>Concrete types provided by this ruleset. Acronyms alone can collide across rulesets.</summary>
    private static readonly FrozenSet<Type> playable_types = new BmsRuleset().AllMods.Select(mod => mod.GetType()).ToFrozenSet();

    internal static ScoreInfo ForDisplay(ScoreInfo native)
    {
        // File actions still target the original mania record, including for detached scores.
        var display = native.IsManaged ? native.Detach() : native.DeepClone();
        display.Mods = BmsModManiaProfile.FromNativeScore(native.Mods);
        return display;
    }

    internal static IEnumerable<Mod> PlayableMods(Mod[] mods) => mods.Where(mod => playable_types.Contains(mod.GetType()));

    internal static ScoreInfo ForPlayback(ScoreInfo displayed, RulesetInfo ruleset)
    {
        var mods = displayed.Mods;
        if (!mods.Any(mod => mod is BmsModManiaProfile))
            return displayed;

        var playback = PlayableMods(mods).Select(mod => mod.DeepClone()).ToArray();
        // CL affects only playback; copying the displayed selection keeps the normal windows.
        playback.OfType<BmsModManiaProfile>().Single().ClassicHitWindows.Value = mods.Any(mod => mod is ModClassic);
        var result = displayed.DeepClone();
        result.Ruleset = ruleset;
        result.Mods = playback;
        return result;
    }

    internal static bool SupportsReplay(ScoreInfo native) => !native.Mods.Any(mod =>
        mod.Acronym is "HO" or "NR" or "EZ" or "HR" || mod is ModRandom { Seed.Value: null });

    internal static Score? ConvertReplay(Score native, ScoreInfo requested, IBeatmap beatmap)
    {
        var converted = new Score { ScoreInfo = requested.DeepClone() };
        converted.Replay.HasReceivedAllFrames = native.Replay.HasReceivedAllFrames;
        foreach (var frame in native.Replay.Frames)
        {
            // mania exposes its lane mask through the shared legacy interface. Bit zero is Key1, not scratch.
            if (frame is not IConvertibleReplayFrame mania || mania.ToLegacy(beatmap).MouseX is not { } mask || mask is < 0 or > 127)
                return null;

            var input = new BmsReplayFrame(frame.Time);
            for (var lane = 0; lane < 7; lane++)
            {
                if (((int)mask & (1 << lane)) != 0)
                    input.Actions.Add(BmsAction.Key1 + lane);
            }

            converted.Replay.Frames.Add(input);
        }

        return converted;
    }
}
