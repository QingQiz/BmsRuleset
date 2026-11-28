using System;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;

internal readonly record struct BmsReplayCadence(double StartTime, double Interval)
{
    internal double NextIdleTimeAfter(double time)
    {
        if (time < StartTime)
            return StartTime;

        var index = Math.Floor((time - StartTime) / Interval) + 1;
        var next = StartTime + index * Interval;
        return next > time ? next : StartTime + (index + 1) * Interval;
    }
}
