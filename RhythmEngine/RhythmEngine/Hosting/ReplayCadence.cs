namespace RhythmEngine.Hosting;

/// <param name="StartTime">First possible judgement step on the replay clock, in milliseconds.</param>
/// <param name="Interval">Interval between idle judgement steps, in milliseconds.</param>
public readonly record struct ReplayCadence(double StartTime, double Interval)
{
    public static ReplayCadence? Create(double? interval, double gameplayStart, double firstInput)
        => interval is { } step ? new ReplayCadence(Math.Min(gameplayStart, firstInput), step) : null;

    /// <summary>Returns the next idle step strictly after the supplied replay time, in milliseconds.</summary>
    public double NextIdleTimeAfter(double time)
    {
        if (time < StartTime)
            return StartTime;

        var index = Math.Floor((time - StartTime) / Interval) + 1;
        var next = StartTime + index * Interval;
        return next > time ? next : StartTime + (index + 1) * Interval;
    }

    /// <summary>Input frames and idle steps advance judgement. Intermediate clock steps update only presentation.</summary>
    public static bool IsJudgementFrame(double time, double nextIdleTime, bool inputFrameChanged)
        => time == nextIdleTime || inputFrameChanged;
}
