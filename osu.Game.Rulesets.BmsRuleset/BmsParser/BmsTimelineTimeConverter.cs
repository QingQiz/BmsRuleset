using System;
using System.Collections.Generic;

namespace osu.Game.Rulesets.BmsRuleset.BmsParser;

// Import and gameplay share position projection so coincident BPM and STOP events keep identical semantics.
internal readonly struct BmsTimelineTimeConverter(
    IReadOnlyList<BmsBpmEvent> bpmEvents,
    IReadOnlyList<BmsStopEvent> stopEvents,
    BmsMeasureMetric metric = default)
{
    private readonly double[] cumulativeStopDurations = buildCumulativeStops(stopEvents);
    private readonly int[] firstStopByBpm = buildFirstStops(bpmEvents, stopEvents);

    // The event lists are ordered by source position and sequence.

    public double ProjectPositionToTime(BmsPosition position, bool afterStop = false)
    {
        var bpmIndex = FindBpmIndex(bpmEvents, position);
        var bpmEvent = bpmEvents[bpmIndex];

        var stopOffset = 0d;
        if (firstStopByBpm.Length != 0)
        {
            var firstStop = firstStopByBpm[bpmIndex];
            var pastStop = findFirstStopIndex(position, afterStop);
            if (firstStop < pastStop)
                stopOffset = cumulativeStopDurations[pastStop - 1] - (firstStop == 0 ? 0 : cumulativeStopDurations[firstStop - 1]);
        }

        return bpmEvent.Time + metric.BeatsBetween(bpmEvent.Position, position) * (60000 / Math.Abs(bpmEvent.Bpm)) + stopOffset;
    }

    private static double[] buildCumulativeStops(IReadOnlyList<BmsStopEvent> stops)
    {
        var prefix = new double[stops.Count];
        double cumulative = 0;

        for (var i = 0; i < stops.Count; i++)
        {
            cumulative += stops[i].Duration;
            prefix[i] = cumulative;
        }

        return prefix;
    }

    private static int[] buildFirstStops(IReadOnlyList<BmsBpmEvent> bpms, IReadOnlyList<BmsStopEvent> stops)
    {
        if (stops.Count == 0)
            return [];

        var firstStops = new int[bpms.Count];
        var stopIndex = 0;

        for (var i = 0; i < bpms.Count; i++)
        {
            while (stopIndex < stops.Count && stops[stopIndex].Position < bpms[i].Position)
                stopIndex++;

            firstStops[i] = stopIndex;
        }

        return firstStops;
    }

    /// <summary>Last BPM at or before the position, or the initial BPM before the first event.</summary>
    internal static int FindBpmIndex(IReadOnlyList<BmsBpmEvent> events, BmsPosition position)
    {
        var lo = 0;
        var hi = events.Count - 1;

        while (lo < hi)
        {
            var mid = lo + (hi - lo + 1) / 2;
            if (events[mid].Position <= position)
                lo = mid;
            else
                hi = mid - 1;
        }

        return lo;
    }

    private int findFirstStopIndex(BmsPosition query, bool inclusive)
    {
        var lo = 0;
        var hi = stopEvents.Count;

        while (lo < hi)
        {
            var middle = lo + (hi - lo) / 2;
            var evt = stopEvents[middle];

            var comparison = query.CompareTo(evt.Position);
            if (comparison > 0 || (inclusive && comparison == 0))
                lo = middle + 1;
            else
                hi = middle;
        }

        return lo;
    }
}
