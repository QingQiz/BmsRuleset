using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Practice;
using osu.Game.Rulesets.Objects;

namespace osu.Game.Rulesets.BmsRuleset.Beatmaps.Conversion;

internal static class ManiaTimingMapConverter
{
    private const double timing_epsilon = 0.001;

    public static BmsTimingMap Create(IBeatmap source)
    {
        var endTime = getEndTime(source);
        var projection = new TimingProjection(source.ControlPointInfo, endTime);
        var measures = createMeasures(projection, endTime);
        var bpms = projection.BpmEvents.ToArray();
        var timing = new BmsTimelineTimeConverter(bpms, []);
        setPracticeDivisions(source, measures, timing);
        var scrollEvents = createScrollEvents(source.ControlPointInfo, projection, endTime);
        var mostCommonBeatLength = source.GetMostCommonBeatLength();
        var mainBpm = mostCommonBeatLength > 0 && double.IsFinite(mostCommonBeatLength)
            ? 60000 / mostCommonBeatLength
            : TimingControlPoint.DEFAULT.BPM;

        return BmsTimingMap.FromSortedEvents(
            measures,
            bpms,
            [],
            scrollEvents,
            [],
            mainBpm, projection: timing);
    }

    private static void setPracticeDivisions(IBeatmap source, BmsMeasureInfo[] measures, BmsTimelineTimeConverter timing)
    {
        var times = new List<double>(source.HitObjects.Count);
        foreach (var note in source.HitObjects)
        {
            times.Add(note.StartTime);
            var end = note.GetEndTime();
            if (end != note.StartTime)
                times.Add(end);
        }
        // Holds can end several measures after subsequent heads.
        times.Sort();
        var first = 0;
        var startTime = timing.ProjectPositionToTime(measures[0].StartPosition);
        for (var i = 0; i < measures.Length && first < times.Count; i++)
        {
            var endTime = timing.ProjectPositionToTime(measures[i].EndPosition);
            while (first < times.Count && times[first] <= startTime)
                first++;
            var past = first;
            while (past < times.Count && times[past] < endTime)
                past++;

            // Each timing point starts a measure, so grid time is linear inside it.
            // A binary approximation of the source beat cannot identify a triplet's denominator.
            var divisions = 1;
            while (divisions < BmsMeasureInfo.MAX_PRACTICE_DIVISIONS && !fits(divisions))
                divisions++;
            measures[i] = measures[i] with { PracticeDivisions = divisions };

            bool fits(int candidate)
            {
                var step = (endTime - startTime) / candidate;
                for (var j = first; j < past; j++)
                {
                    var time = times[j];
                    var cell = Math.Ceiling((time - startTime) / step - 0.5);
                    var gridTime = startTime + cell * step;
                    if (time == Math.Truncate(time)
                            ? Math.Floor(gridTime + BmsPracticeSettings.BOUNDARY_EPSILON) != time
                            : Math.Abs(gridTime - time) > BmsPracticeSettings.BOUNDARY_EPSILON)
                        return false;
                }
                return true;
            }

            first = past;
            startTime = endTime;
        }
    }

    private static double getEndTime(IBeatmap source)
    {
        if (source.HitObjects.Count > 0)
            return Math.Max(0, source.HitObjects.Max(h => h.GetEndTime()));

        return Math.Max(0, source.ControlPointInfo.TimingPoints.LastOrDefault()?.Time ?? 0);
    }

    private static BmsMeasureInfo[] createMeasures(TimingProjection projection, double endTime)
    {
        var measureStarts = new SortedSet<BmsPosition> { default };

        for (var i = 0; i < projection.Segments.Count; i++)
        {
            var segment = projection.Segments[i];
            var barDuration = segment.TimingPoint.BeatLength * segment.TimingPoint.TimeSignature.Numerator;

            if (segment.Time > 0)
                measureStarts.Add(BmsPosition.FromApproximateBeats(segment.StartBeat));

            if (!double.IsFinite(barDuration) || barDuration <= 0)
                continue;

            var segmentEnd = i + 1 < projection.Segments.Count
                ? projection.Segments[i + 1].Time
                : endTime + barDuration;
            var boundary = firstMeasureBoundaryAfter(segment, barDuration);
            var boundaryPosition = BmsPosition.FromApproximateBeats(segment.BeatAt(boundary));
            var barLength = BmsPosition.FromPulse(segment.TimingPoint.TimeSignature.Numerator);

            while (boundary <= segmentEnd + timing_epsilon)
            {
                if (boundary > segment.Time + timing_epsilon)
                    measureStarts.Add(boundaryPosition);

                boundary += barDuration;
                boundaryPosition += barLength;
            }
        }

        var endPosition = projection.PositionAt(endTime);
        var lastSegment = projection.Segments[^1];
        var fallbackLength = BmsPosition.FromPulse(lastSegment.TimingPoint.TimeSignature.Numerator);

        if (measureStarts.Max <= endPosition)
            measureStarts.Add(measureStarts.Max + fallbackLength);

        var starts = measureStarts.ToArray();
        var measures = new BmsMeasureInfo[starts.Length];

        for (var i = 0; i < starts.Length; i++)
        {
            var length = i + 1 < starts.Length
                ? starts[i + 1] - starts[i]
                : i > 0
                    ? starts[i] - starts[i - 1]
                    : fallbackLength;

            measures[i] = new BmsMeasureInfo(i, starts[i], length);
        }

        return measures;
    }

    private static double firstMeasureBoundaryAfter(TimingSegment segment, double barDuration)
    {
        if (segment.Time > 0)
            return segment.Time + barDuration;

        var barsFromOrigin = Math.Ceiling((segment.Time - segment.OriginTime) / barDuration);
        var boundary = segment.OriginTime + barsFromOrigin * barDuration;

        if (boundary <= segment.Time + timing_epsilon)
            boundary += barDuration;

        return boundary;
    }

    private static BmsScrollEvent[] createScrollEvents(
        ControlPointInfo controlPoints,
        TimingProjection projection,
        double endTime)
    {
        var events = new List<BmsScrollEvent>
        {
            new(default, controlPoints.EffectPointAt(0).ScrollSpeed, 0),
        };
        var sequence = 1;

        foreach (var point in controlPoints.EffectPoints)
        {
            if (point.Time <= 0 || point.Time > endTime)
                continue;

            events.Add(new BmsScrollEvent(projection.PositionAt(point.Time), point.ScrollSpeed, sequence++));
        }

        return events.ToArray();
    }

    private sealed class TimingProjection
    {
        public IReadOnlyList<TimingSegment> Segments => segments;

        private readonly List<TimingSegment> segments = [];

        public IReadOnlyList<BmsBpmEvent> BpmEvents => bpmEvents;

        private readonly List<BmsBpmEvent> bpmEvents = [];

        public TimingProjection(ControlPointInfo controlPoints, double endTime)
        {
            var initial = controlPoints.TimingPointAt(0);
            segments.Add(new TimingSegment(0, initial.Time, default, initial));
            bpmEvents.Add(new BmsBpmEvent(default, initial.BPM, 0));

            var sequence = 1;

            foreach (var point in controlPoints.TimingPoints)
            {
                if (point.Time <= 0 || point.Time > endTime)
                    continue;

                var beat = segments[^1].BeatAt(point.Time);
                segments.Add(new TimingSegment(point.Time, point.Time, beat, point));
                bpmEvents.Add(new BmsBpmEvent(BmsPosition.FromApproximateBeats(beat), point.BPM, point.Time, sequence++));
            }
        }

        public BmsPosition PositionAt(double time)
        {
            var low = 0;
            var high = segments.Count - 1;
            var index = 0;

            while (low <= high)
            {
                var middle = low + (high - low) / 2;

                if (segments[middle].Time <= time)
                {
                    index = middle;
                    low = middle + 1;
                }
                else
                {
                    high = middle - 1;
                }
            }

            return BmsPosition.FromApproximateBeats(segments[index].BeatAt(time));
        }
    }

    /// <param name="Time">Segment start in chart milliseconds.</param>
    /// <param name="OriginTime">Original timing-point time used to align bars before zero.</param>
    /// <param name="StartBeat">Cumulative quarter-note beats at the segment start.</param>
    /// <param name="TimingPoint">Source beat length and time signature for this segment.</param>
    private readonly record struct TimingSegment(
        double Time,
        double OriginTime,
        double StartBeat,
        TimingControlPoint TimingPoint)
    {
        public double BeatAt(double time) => StartBeat + (time - Time) / TimingPoint.BeatLength;
    }
}
