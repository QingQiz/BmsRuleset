using System.Collections.Immutable;
using System.Runtime.InteropServices;
using RhythmEngine.Core;

namespace RhythmEngine.Hosting;

/// <summary>One recorded input batch. Empty batches still advance frame-based judgement.</summary>
/// <param name="Time">Unrounded song time in milliseconds; distinct recorded times can round to the same engine tick.</param>
/// <param name="Inputs">Normalised edges in dispatch order, timestamped in song-clock microseconds.</param>
public readonly record struct ReplayInputFrame(double Time, ImmutableArray<InputEvent> Inputs);

/// <summary>A segment of recorded input to simulate without a presentation clock.</summary>
/// <param name="frames">Undelivered batches in recording order, including empty and equal-time batches.</param>
/// <param name="startTime">Earliest song time in milliseconds when there is no profile cadence.</param>
/// <param name="cadence">Profile idle steps, or null to merge equal-time batches and advance directly to the target.</param>
/// <param name="complete">Whether the final batch marks the end of the recording, including aborted attempts.</param>
/// <param name="resumeTime">Previously delivered cursor in milliseconds, or null for a fresh attempt. A cursor's idle step has already run.</param>
public sealed class ReplaySimulation(IEnumerable<ReplayInputFrame> frames, double startTime, ReplayCadence? cadence, bool complete, double? resumeTime = null)
{
    /// <summary>
    /// Simulates through the target song time in milliseconds, including terminal settlement at the end of a recording.
    /// A null target rejudges a full play under the session's rules, letting held inputs and timers settle naturally after the last batch.
    /// The observer receives the unrounded time in milliseconds and each historical delta.
    /// </summary>
    public void AdvanceTo(IGameplaySession session, double? targetTime, Action<double, SessionFrame> observe,
                          CancellationToken cancellationToken = default)
    {
        if ((targetTime.HasValue && !double.IsFinite(targetTime.Value)) || (resumeTime is { } cursor && (!double.IsFinite(cursor) || cursor > targetTime)))
            throw new ArgumentOutOfRangeException(nameof(targetTime));
        if (!double.IsFinite(startTime))
            throw new ArgumentOutOfRangeException(nameof(startTime));
        if (cadence is { } timing && (!double.IsFinite(timing.StartTime) || !double.IsFinite(timing.Interval) || timing.Interval <= 0))
            throw new ArgumentOutOfRangeException(nameof(cadence));

        cancellationToken.ThrowIfCancellationRequested();
        using var iterator = frames.GetEnumerator();
        var available = iterator.MoveNext();
        var limit = targetTime ?? double.PositiveInfinity;
        var time = resumeTime ?? Math.Min(limit, cadence?.StartTime ?? startTime);
        var idle = cadence?.NextIdleTimeAfter(resumeTime ?? double.NegativeInfinity) ?? double.PositiveInfinity;
        var inputs = new List<InputEvent>();

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            inputs.Clear();
            var delivered = false;
            while (available && iterator.Current.Time == time)
            {
                inputs.AddRange(iterator.Current.Inputs.AsSpan());
                delivered = true;
                available = iterator.MoveNext();
                // A frame-based profile checks timers between two recorded batches even at equal times.
                if (cadence.HasValue)
                    break;
            }

            if (available && (!double.IsFinite(iterator.Current.Time) || iterator.Current.Time < time))
                throw new ArgumentException("Replay batches must have finite, nondecreasing times at or after the cursor.", nameof(frames));

            var tick = Time.FromMilliseconds(time);
            if (!cadence.HasValue || ReplayCadence.IsJudgementFrame(time, idle, delivered))
                observe(time, session.AdvanceFrame(tick, CollectionsMarshal.AsSpan(inputs)));

            if (cadence is { } step && time == idle)
            {
                idle = step.NextIdleTimeAfter(time);
                if (!(idle > time))
                    throw new ArgumentOutOfRangeException(nameof(cadence), "The replay interval cannot advance this clock.");
            }

            if (!available && targetTime == null)
            {
                // Keep the original cadence and its clock checks for frame-based profiles.
                if (cadence.HasValue && session.NextCompletionStep.HasValue)
                {
                    time = idle;
                    continue;
                }

                while (session.NextCompletionStep is { } pending)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    observe(Time.ToMilliseconds(pending), session.AdvanceFrame(pending));
                }

                return;
            }

            // A recording may end with an active hold, well before the end of the song.
            if (complete && delivered && !available)
                observe(time, session.EndAt(tick));

            var next = available ? iterator.Current.Time : double.PositiveInfinity;
            if (time == limit && next > time)
                return;

            time = Math.Min(Math.Min(next, idle), limit);
        }
    }
}
