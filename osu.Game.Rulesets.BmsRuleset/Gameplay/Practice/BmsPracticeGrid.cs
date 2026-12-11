using System;
using System.Collections.Generic;
using osu.Game.Rulesets.BmsRuleset.BmsParser;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Practice;

/// <param name="Time">Playback time in milliseconds before a STOP at this line.</param>
/// <param name="Measure">Zero-based source measure index.</param>
/// <param name="IsMeasureLine">True for an opening or closing bar line.</param>
public readonly record struct BmsPracticeGridLine(double Time, int Measure, bool IsMeasureLine);

public sealed class BmsPracticeGrid
{
    /// <summary>Projection used by this chart, or null for an empty grid.</summary>
    private readonly BmsTimingMap? timing;

    /// <summary>Opening times in milliseconds and the final closing time.</summary>
    private readonly double[] barTimes;

    private BmsPracticeGrid(BmsTimingMap? timingMap)
    {
        if (timingMap == null || timingMap.Measures.Count == 0 || timingMap.BpmEvents.Count == 0)
        {
            barTimes = [];
            return;
        }

        timing = timingMap;
        barTimes = new double[timing.Measures.Count + 1];
        for (var i = 0; i < timing.Measures.Count; i++)
        {
            var measure = timing.Measures[i];
            barTimes[i] = timing.ProjectPositionToTime(measure.StartPosition);
        }
        barTimes[^1] = timing.ProjectPositionToTime(timing.Measures[^1].EndPosition);
    }

    public static BmsPracticeGrid Create(BmsTimingMap? timingMap) => new(timingMap);

    internal bool HasLines => timing != null;

    /// <summary>Expresses the distance to the next note head or this measure's end, whichever comes first.</summary>
    internal (int Numerator, int Denominator)? GetNoteInterval(double start, double end, bool millisecondPrecision)
    {
        var hasIntegerTimestamp = millisecondPrecision && (start == Math.Truncate(start) || double.IsFinite(end) && end == Math.Truncate(end));
        if (millisecondPrecision)
        {
            start = restoreGridTime(start);
            end = restoreGridTime(end);
        }

        if (start < barTimes[0] || start >= barTimes[^1])
            return null;

        var measure = measureAt(start);
        // Coincident bar lines leave only the last measure with a playable span at this time.
        while (barTimes[measure + 1] <= start)
            measure++;
        end = Math.Min(end, barTimes[measure + 1]);

        var length = timing!.BeatsBetweenTimes(start, end) / 4;
        const double fraction_epsilon = 1e-8;
        // Converted mania measures are linear between timing points. Even fitted grid cells can
        // inherit the millisecond rounding of the next timing point at the closing bar line.
        var roundingTolerance = hasIntegerTimestamp ? length / (end - start) : 0;
        (int Numerator, int Denominator)? rounded = null;
        for (var denominator = 1; denominator <= BmsMeasureInfo.MAX_PRACTICE_DIVISIONS; denominator++)
        {
            var numerator = Math.Round(length * denominator);
            if (numerator is <= 0 or > int.MaxValue)
                continue;

            var error = Math.Abs(length - numerator / denominator);
            if (error <= fraction_epsilon)
                return ((int)numerator, denominator);
            if (error <= roundingTolerance)
                rounded ??= ((int)numerator, denominator);
        }

        return rounded;
    }

    private double restoreGridTime(double time)
    {
        if (time != Math.Truncate(time))
            return time;

        // Converted mania timestamps can truncate the projected grid time to a millisecond.
        var snapped = Snap(time);
        return Math.Floor(snapped + BmsPracticeSettings.BOUNDARY_EPSILON) == time ? snapped : time;
    }

    public double Snap(double time)
    {
        if (!HasLines || !double.IsFinite(time))
            return time;

        var measureIndex = measureAt(time);
        if (measureIndex == timing!.Measures.Count || time <= barTimes[0])
            return barTimes[measureIndex];

        var measure = timing.Measures[measureIndex];
        var low = 0;
        var high = measure.PracticeDivisions;
        while (low < high)
        {
            var middle = (low + high) >> 1;
            var midpoint = positionAt(measure, 2 * middle + 1, 2 * measure.PracticeDivisions);
            if (time > timing.ProjectPositionToTime(midpoint, afterStop: true))
                low = middle + 1;
            else
                high = middle;
        }

        return timeAt(measureIndex, low);
    }

    /// <summary>Returns the first eligible grid time in the given direction, skipping coincident timestamps.</summary>
    internal bool TryStep(double time, bool later, bool inclusive, out double result)
    {
        result = time;
        if (!HasLines)
            return false;
        var (measure, local) = lowerBound(time, later ? !inclusive : inclusive);
        if (!later)
        {
            if (local > 0)
                local--;
            else if (measure > 0)
            {
                measure--;
                local = measure == timing!.Measures.Count ? 0 : timing.Measures[measure].PracticeDivisions - 1;
            }
            else
                return false;
        }
        if (measure == barTimes.Length)
            return false;
        result = timeAt(measure, local);
        return true;
    }

    internal int MeasureAt(double time)
    {
        var index = measureAt(time);
        return index == timing!.Measures.Count ? timing.Measures[^1].Index + 1 : timing.Measures[index].Index;
    }

    /// <summary>Enumerates visible lines with a minimum time separation, always retaining bar lines.</summary>
    internal IEnumerable<BmsPracticeGridLine> VisibleLines(double start, double end, double minimumSpacing)
    {
        if (!HasLines)
            yield break;
        var (measure, local) = lowerBound(start, false);
        for (; measure < timing!.Measures.Count; measure++, local = 0)
        {
            var info = timing.Measures[measure];
            while (local < info.PracticeDivisions)
            {
                var time = timeAt(measure, local);
                if (time > end)
                    yield break;
                yield return new BmsPracticeGridLine(time, info.Index, local == 0);
                local++;
                if (minimumSpacing > 0 && local < info.PracticeDivisions && timeAt(measure, local) < time + minimumSpacing)
                    local = lowerBoundInMeasure(measure, local + 1, time + minimumSpacing, false);
            }
        }
        if (measure == timing.Measures.Count && barTimes[^1] <= end)
            yield return new BmsPracticeGridLine(barTimes[^1], timing.Measures[^1].Index + 1, true);
    }

    private (int Measure, int Local) lowerBound(double time, bool strict)
    {
        var left = 0;
        var right = barTimes.Length;
        while (left < right)
        {
            var middle = left + (right - left) / 2;
            if (barTimes[middle] < time || (strict && barTimes[middle] == time))
                left = middle + 1;
            else
                right = middle;
        }
        if (left == 0 || left == barTimes.Length)
            return (left, 0);

        var measure = left - 1;
        var local = lowerBoundInMeasure(measure, 0, time, strict);
        return local == timing!.Measures[measure].PracticeDivisions ? (left, 0) : (measure, local);
    }

    private int lowerBoundInMeasure(int measure, int low, double time, bool strict)
    {
        var high = timing!.Measures[measure].PracticeDivisions;
        while (low < high)
        {
            var middle = (low + high) >> 1;
            var projected = timeAt(measure, middle);
            if (projected < time || (strict && projected == time))
                low = middle + 1;
            else
                high = middle;
        }
        return low;
    }

    private int measureAt(double time)
    {
        var index = Array.BinarySearch(barTimes, time);
        return index >= 0 ? index : Math.Max(0, ~index - 1);
    }

    private double timeAt(int measure, int local)
    {
        if (local == 0)
            return barTimes[measure];
        var info = timing!.Measures[measure];
        if (local == info.PracticeDivisions)
            return barTimes[measure + 1];
        return timing.ProjectPositionToTime(positionAt(info, local, info.PracticeDivisions));
    }

    private static BmsPosition positionAt(BmsMeasureInfo measure, int index, int divisions)
    {
        if (measure.UsesMeasureCoordinates)
            return BmsPosition.FromCell(measure.Index, index, divisions);
        return measure.StartPosition + measure.CoordinateSpan.Portion(index, divisions);
    }
}
