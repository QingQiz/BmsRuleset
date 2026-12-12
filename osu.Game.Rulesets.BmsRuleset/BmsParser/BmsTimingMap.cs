using System;
using System.Collections.Generic;
using System.Linq;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;

namespace osu.Game.Rulesets.BmsRuleset.BmsParser;

public sealed class BmsTimingMap
{
    /// <summary>Tolerance in milliseconds for projection noise at a grid boundary.</summary>
    internal const double GRID_EPSILON = 1e-7;

    /// <summary>Whether integral note times represent the whole millisecond cell containing a projected beat.</summary>
    internal bool UsesMillisecondCells { get; private init; }

    public IReadOnlyList<BmsMeasureInfo> Measures => measures;

    /// <summary>Positions of the visible bar lines in chart order.</summary>
    public IReadOnlyList<BmsPosition> BarLines { get; }

    /// <summary>Backed by array for zero-overhead access in hot-path binary searches.</summary>
    private readonly BmsMeasureInfo[] measures;

    public IReadOnlyList<BmsBpmEvent> BpmEvents => bpmEvents;

    private readonly BmsBpmEvent[] bpmEvents;

    public IReadOnlyList<BmsStopEvent> StopEvents => stopEvents;

    private readonly BmsStopEvent[] stopEvents;

    public IReadOnlyList<BmsScrollEvent> ScrollEvents => scrollEvents;

    private readonly BmsScrollEvent[] scrollEvents;

    public IReadOnlyList<BmsSpeedEvent> SpeedEvents => speedEvents;

    private readonly BmsSpeedEvent[] speedEvents;

    /// <summary>
    ///     BPM used to express scroll coordinates as millisecond-like values.
    ///     At the chart's initial valid BPM, native scroll matches the old time-based projection scale.
    /// </summary>
    public double ScrollReferenceBpm { get; }

    private readonly double? explicitScrollReferenceBpm;
    private readonly double mainBpm;

    // ── Precomputed timing point array (build once, query with walking cursor) ──

    private readonly struct TimingPoint(
        double time,
        double nextTime,
        double scrollBeats,
        double bpm,
        double scrollFactor,
        double speedFactor,
        int scrollDir,
        bool isStop)
    {
        public readonly double Time = time;                 // segment start (ms)
        public readonly double NextTime = nextTime;         // segment end (ms), double.PositiveInfinity for last
        public readonly double ScrollBeats = scrollBeats;     // independent of the playback reference BPM
        public readonly double Bpm = bpm;                   // active |BPM| for this segment (always positive)
        public readonly double ScrollFactor = scrollFactor; // active SCROLL factor
        public readonly double SpeedFactor = speedFactor;   // active SPEED factor
        public readonly int ScrollDir = scrollDir;          // 1 = normal, -1 = reverse (negative BPM)
        public readonly bool IsStop = isStop;               // true → scroll position frozen during this segment
    }

    private readonly TimingPoint[] points;

    // ── Position projection infrastructure ──

    private readonly BmsTimelineTimeConverter positionTimeConverter;

    /// <summary>Maps ordered chart coordinates to quarter-note distances and local grid offsets.</summary>
    private readonly BmsMeasureMetric measureMetric;
    private int cursor;

    // ── Construction ──────────────────────────────────────────────────────────

    public BmsTimingMap(IEnumerable<BmsMeasureInfo> measures,
                        IEnumerable<BmsBpmEvent> bpmEvents, IEnumerable<BmsStopEvent> stopEvents,
                        IEnumerable<BmsScrollEvent> scrollEvents, IEnumerable<BmsSpeedEvent> speedEvents,
                        double? explicitScrollReferenceBpm = null)
        : this(measures.OrderBy(m => m.Index).ToArray(),
               bpmEvents.OrderBy(e => e.Position).ThenBy(e => e.Sequence).ToArray(),
               stopEvents.OrderBy(e => e.Position).ThenBy(e => e.Sequence).ToArray(),
               scrollEvents.OrderBy(e => e.Position).ThenBy(e => e.Sequence).ToArray(),
               speedEvents.OrderBy(e => e.Position).ThenBy(e => e.Sequence).ToArray(), null, explicitScrollReferenceBpm)
    {
    }

    private BmsTimingMap(BmsMeasureInfo[] measures, BmsBpmEvent[] bpmEvents, BmsStopEvent[] stopEvents,
                         BmsScrollEvent[] scrollEvents, BmsSpeedEvent[] speedEvents, double? mainBpm, double? explicitScrollReferenceBpm,
                         IReadOnlyList<BmsPosition>? barLines = null, BmsMeasureMetric? metric = null, BmsTimelineTimeConverter? projection = null)
    {
        this.measures = measures;
        BarLines = barLines ?? measures.Select(measure => measure.StartPosition).ToArray();
        this.bpmEvents = bpmEvents;
        this.stopEvents = stopEvents;
        this.scrollEvents = scrollEvents;
        this.speedEvents = speedEvents;
        this.mainBpm = mainBpm ?? initialBpm();
        ScrollReferenceBpm = explicitScrollReferenceBpm ?? initialBpm();
        this.explicitScrollReferenceBpm = explicitScrollReferenceBpm;
        measureMetric = metric ?? new BmsMeasureMetric(this.measures);
        points = buildTimingPoints(projection);
        positionTimeConverter = projection ?? new BmsTimelineTimeConverter(this.bpmEvents, this.stopEvents, measureMetric);
    }

    // The parser transfers its completed arrays so import and playback can share the projection indexes.
    internal static BmsTimingMap FromSortedEvents(BmsMeasureInfo[] measures, BmsBpmEvent[] bpmEvents, BmsStopEvent[] stopEvents,
                                                  BmsScrollEvent[] scrollEvents, BmsSpeedEvent[] speedEvents, double mainBpm,
                                                  double? explicitScrollReferenceBpm = null, IReadOnlyList<BmsPosition>? barLines = null, BmsMeasureMetric? metric = null,
                                                  BmsTimelineTimeConverter? projection = null, bool usesMillisecondCells = false) =>
        new(measures, bpmEvents, stopEvents, scrollEvents, speedEvents, mainBpm, explicitScrollReferenceBpm, barLines, metric, projection)
        {
            UsesMillisecondCells = usesMillisecondCells,
        };

    public BmsTimingMap(IEnumerable<BmsMeasureInfo> measures,
                        IEnumerable<BmsBpmEvent> bpmEvents, IEnumerable<BmsStopEvent> stopEvents,
                        double? explicitScrollReferenceBpm = null)
        : this(measures, bpmEvents, stopEvents, [], [], explicitScrollReferenceBpm)
    {
    }

    private BmsTimingMap(BmsTimingMap source, double referenceBpm)
    {
        UsesMillisecondCells = source.UsesMillisecondCells;
        measureMetric = source.measureMetric;
        measures = source.measures;
        BarLines = source.BarLines;
        bpmEvents = source.bpmEvents;
        stopEvents = source.stopEvents;
        scrollEvents = source.scrollEvents;
        speedEvents = source.speedEvents;
        mainBpm = source.mainBpm;
        explicitScrollReferenceBpm = source.explicitScrollReferenceBpm;
        ScrollReferenceBpm = referenceBpm;
        points = source.points;
        positionTimeConverter = source.positionTimeConverter;
    }

    // Each conversion owns its query cursor; previews and other attempts share only immutable data.
    internal BmsTimingMap WithReferenceBpm(BmsReferenceBpmMode mode) => new(this, explicitScrollReferenceBpm ?? (mode switch
    {
        BmsReferenceBpmMode.MaxBpm => bpmEvents.Max(evt => Math.Abs(evt.Bpm)),
        BmsReferenceBpmMode.MinBpm => bpmEvents.Min(evt => Math.Abs(evt.Bpm)),
        BmsReferenceBpmMode.MainBpm => mainBpm,
        _ => initialBpm(),
    }));

    internal static double FindMainBpm(IReadOnlyList<BmsBpmEvent> events, IEnumerable<BmsPosition> notePositions)
    {
        if (events.Count == 1)
            return Math.Abs(events[0].Bpm);

        var counts = new Dictionary<double, (int Count, BmsPosition FirstPosition)>();
        foreach (var position in notePositions)
        {
            var bpm = Math.Abs(events[BmsTimelineTimeConverter.FindBpmIndex(events, position)].Bpm);
            counts[bpm] = counts.TryGetValue(bpm, out var count) ? (count.Count + 1, count.FirstPosition) : (1, position);
        }

        return counts.Count == 0 ? Math.Abs(events[0].Bpm)
            : counts.OrderByDescending(pair => pair.Value.Count).ThenBy(pair => pair.Value.FirstPosition).First().Key;
    }

    // ── Time-based queries ────────────────────────────────────────────────────

    /// <summary>Converts a scroll distance in quarter-note beats to the current reference BPM scale.</summary>
    public double GetScrollPositionAtBeat(double beat) => beatsToMilliseconds(beat, ScrollReferenceBpm);

    /// <summary>Projects the ordered visible bar lines through the chart's SCROLL changes.</summary>
    internal BmsBarLine[] ProjectBarLines()
    {
        var previous = default(BmsPosition);
        var distance = 0d;
        var factor = 1d;
        var scrollIndex = 0;

        var result = new BmsBarLine[BarLines.Count];
        for (var i = 0; i < result.Length; i++)
        {
            var line = BarLines[i];
            while (scrollIndex < scrollEvents.Length && scrollEvents[scrollIndex].Position < line)
            {
                var change = scrollEvents[scrollIndex++];
                distance += measureMetric.BeatsBetween(previous, change.Position) * factor;
                previous = change.Position;
                factor = change.Factor;
            }

            var scrollBeats = distance + measureMetric.BeatsBetween(previous, line) * factor;
            result[i] = new BmsBarLine(GetScrollPositionAtBeat(scrollBeats), ProjectPositionToTime(line));
        }

        return result;
    }

    /// <summary>
    ///     Returns the native BMS scroll coordinate reached at a projected osu! time,
    ///     accounting for BPM changes, STOP segments, and SCROLL factors.
    /// </summary>
    public double GetScrollPositionAtTime(double time)
    {
        var idx = findPoint(time);
        var pt = points[idx];

        if (pt.IsStop)
            return GetScrollPositionAtBeat(pt.ScrollBeats);

        // Negative BPM → reverse scroll direction.
        var effectiveBpm = pt.Bpm * pt.ScrollFactor * pt.ScrollDir;
        var beatAdvance = millisecondsToBeats(time - pt.Time, effectiveBpm);
        return GetScrollPositionAtBeat(beatAdvance) + GetScrollPositionAtBeat(pt.ScrollBeats);
    }

    /// <summary>
    ///     Returns the SCROLL factor active at the given time.
    /// </summary>
    public double GetScrollFactorAtTime(double time) => points[findPoint(time)].ScrollFactor;

    /// <summary>
    ///     Returns the SPEED factor active at the given time.
    /// </summary>
    public double GetSpeedFactorAtTime(double time) => points[findPoint(time)].SpeedFactor;

    /// <summary>Projects an exact source position to milliseconds before any STOP at that position.</summary>
    public double ProjectPositionToTime(BmsPosition position, bool afterStop = false) =>
        positionTimeConverter.ProjectPositionToTime(position, afterStop);

    /// <summary>Counts quarter-note beats between two playback times in milliseconds.</summary>
    internal double BeatsBetweenTimes(double start, double end)
    {
        var beats = 0d;
        for (var i = findPoint(start); start < end; i++)
        {
            var point = points[i];
            var segmentEnd = Math.Min(end, point.NextTime);
            // STOP advances playback time alone. Scroll changes affect distance on screen alone.
            if (!point.IsStop)
                beats += millisecondsToBeats(segmentEnd - start, point.Bpm);
            start = segmentEnd;
        }
        return beats;
    }

    // ── Build: precompute all timing points ───────────────────────────────────

    private TimingPoint[] buildTimingPoints(BmsTimelineTimeConverter? chartProjection)
    {
        var result = new List<TimingPoint>();

        var currentPosition = default(BmsPosition);
        var scrollBeats = 0.0;
        var currentTime = 0d;
        var firstBpm = bpmEvents.FirstOrDefault(e => e.Position == currentPosition && e.Bpm != 0).Bpm;
        var currentBpm = Math.Abs(firstBpm);
        var currentDir = firstBpm < 0 ? -1 : 1;
        var currentScroll = 1.0;
        var currentSpeed = 1.0;

        if (currentBpm <= 0)
            currentBpm = initialBpm();

        var bpmIndex = 0;
        var stopIndex = 0;
        var scrollIndex = 0;
        var speedIndex = 0;

        // All four event streams are ordered; consume their union directly instead of hashing
        // and sorting another copy of the positions. Coincident events retain the processing order below.
        while (bpmIndex < bpmEvents.Length || stopIndex < stopEvents.Length || scrollIndex < scrollEvents.Length || speedIndex < speedEvents.Length)
        {
            var nextPosition = nextTimingPosition(bpmIndex, stopIndex, scrollIndex, speedIndex);
            if (nextPosition > currentPosition)
            {
                var distance = measureMetric.BeatsBetween(currentPosition, nextPosition);

                // Imported notes and SCROLL boundaries share the parser's clock. Accumulating
                // time over extra SCROLL subdivisions can put a note on the wrong side of a reversal.
                // Standalone maps can supply BPM changes by position without authored timestamps.
                var nextTime = chartProjection?.ProjectPositionToTime(nextPosition)
                               ?? currentTime + beatsToMilliseconds(distance, currentBpm);

                if (nextTime > currentTime)
                {
                    result.Add(new TimingPoint(currentTime, nextTime,
                        scrollBeats, currentBpm, currentScroll, currentSpeed, currentDir, false));
                }

                currentTime = nextTime;
                scrollBeats += distance * currentScroll * currentDir;
                currentPosition = nextPosition;
            }

            // BPM changes at this position
            while (bpmIndex < bpmEvents.Length && bpmEvents[bpmIndex].Position == nextPosition)
            {
                var bpm = bpmEvents[bpmIndex++].Bpm;
                if (bpm != 0)
                {
                    currentBpm = Math.Abs(bpm);
                    currentDir = bpm < 0 ? -1 : 1;
                }
            }

            // STOP at this position
            while (stopIndex < stopEvents.Length && stopEvents[stopIndex].Position == nextPosition)
            {
                var stop = stopEvents[stopIndex++];

                if (stop.Duration > 0)
                {
                    result.Add(new TimingPoint(currentTime, currentTime + stop.Duration,
                        scrollBeats, currentBpm, currentScroll, currentSpeed, currentDir, true));
                    currentTime += stop.Duration;
                }
            }

            // SCROLL change at this position
            while (scrollIndex < scrollEvents.Length && scrollEvents[scrollIndex].Position == nextPosition)
                currentScroll = scrollEvents[scrollIndex++].Factor;

            // SPEED change at this position
            while (speedIndex < speedEvents.Length && speedEvents[speedIndex].Position == nextPosition)
                currentSpeed = speedEvents[speedIndex++].Factor;
        }

        // Final infinite segment
        result.Add(new TimingPoint(currentTime, double.PositiveInfinity,
            scrollBeats, currentBpm, currentScroll, currentSpeed, currentDir, false));

        return result.ToArray();
    }

    private BmsPosition nextTimingPosition(int bpmIndex, int stopIndex, int scrollIndex, int speedIndex)
    {
        BmsPosition? next = bpmIndex < bpmEvents.Length ? bpmEvents[bpmIndex].Position : null;
        if (stopIndex < stopEvents.Length)
            select(stopEvents[stopIndex].Position);
        if (scrollIndex < scrollEvents.Length)
            select(scrollEvents[scrollIndex].Position);
        if (speedIndex < speedEvents.Length)
            select(speedEvents[speedIndex].Position);

        return next!.Value;

        void select(BmsPosition candidate)
        {
            if (next == null || candidate < next.Value)
                next = candidate;
        }
    }

    // ── Query: find timing point for a given time ─────────────────────────────

    /// <summary>
    ///     Returns the index of the timing point whose interval contains <paramref name="time"/>.
    ///     Uses a walking cursor for nearby playback queries and binary search for distant queries.
    /// </summary>
    private int findPoint(double time)
    {
        // Before the first point: extrapolate from segment 0.
        if (time < points[0].Time)
        {
            cursor = 0;
            return 0;
        }

        // Cursor hit — same segment as last frame.
        var pt = points[cursor];
        if (time >= pt.Time && time < pt.NextTime)
            return cursor;

        // Lifetime refinement and LN endpoint queries share this cursor with playback.
        // Bound the walk so alternating distant times cannot repeatedly scan the timeline.
        for (var steps = 0; steps < 8 && cursor + 1 < points.Length && time >= points[cursor + 1].Time; steps++)
            cursor++;

        // Cursor now points at the right segment (walking succeeded).
        if (cursor > 0 && time < points[cursor].Time)
            cursor--; // overshoot correction (shouldn't happen normally)

        // Verify: if cursor is correct, return.
        var cp = points[cursor];
        if (time >= cp.Time && time < cp.NextTime)
            return cursor;

        return findPointByBinarySearch(time);
    }

    private int findPointByBinarySearch(double time)
    {
        var lo = 0;
        var hi = points.Length - 1;

        while (lo <= hi)
        {
            var mid = lo + (hi - lo) / 2;
            var p = points[mid];

            if (time < p.Time)
            {
                hi = mid - 1;
                continue;
            }

            if (time >= p.NextTime)
            {
                lo = mid + 1;
                continue;
            }

            cursor = mid;
            return mid;
        }

        // Past the end: use the last segment.
        cursor = points.Length - 1;
        return cursor;
    }

    // ── Private helpers ───────────────────────────────────────────────────────

    private double initialBpm()
    {
        var initial = bpmEvents.FirstOrDefault(e => e.Position == default && e.Sequence == 0 && e.Bpm != 0).Bpm;
        return initial != 0 ? Math.Abs(initial) : 130;
    }

    private static double beatsToMilliseconds(double beats, double bpm) =>
        beats * (60000 / bpm);

    private static double millisecondsToBeats(double milliseconds, double bpm) =>
        milliseconds * bpm / 60000;
}

/// <param name="ScrollPosition">Display coordinate in reference-BPM milliseconds, including SCROLL changes.</param>
/// <param name="Time">Playback time in milliseconds before any STOP at the bar line.</param>
internal readonly record struct BmsBarLine(double ScrollPosition, double Time);

/// <summary>A chart measure with its opening coordinate and length in quarter-note beats.</summary>
public readonly record struct BmsMeasureInfo
{
    /// <summary>Maximum number of practice grid intervals in one measure.</summary>
    internal const int MAX_PRACTICE_DIVISIONS = 128;

    /// <summary>Zero-based measure number in chart order.</summary>
    public int Index { get; init; }

    /// <summary>Opening coordinate on this chart's timeline.</summary>
    public BmsPosition StartPosition => UsesMeasureCoordinates ? BmsPosition.FromCell(Index) : startBeat;

    /// <summary>Opening beat on a timeline whose measure boundaries are supplied in beats.</summary>
    private readonly BmsPosition startBeat;

    /// <summary>Exact beat length on a timeline already expressed in beats.</summary>
    private readonly BmsPosition beatLength;

    /// <summary>Length in quarter-note beats supplied by BMS channel 02, or null on beat-coordinate timelines.</summary>
    private readonly double? nativeBeats;

    /// <summary>Distance from start to end in this chart's coordinate system.</summary>
    internal BmsPosition CoordinateSpan => UsesMeasureCoordinates ? BmsPosition.FromPulse(1) : beatLength;

    /// <summary>Beat length for projecting BMS rows to playback time.</summary>
    internal double PlaybackBeats => nativeBeats ?? beatLength.ToDouble();

    /// <summary>Whether source coordinates count measures and local cell fractions.</summary>
    internal bool UsesMeasureCoordinates => nativeBeats.HasValue;

    /// <summary>Chart coordinate of the closing boundary.</summary>
    public BmsPosition EndPosition => UsesMeasureCoordinates ? BmsPosition.FromCell(Index + 1) : startBeat + beatLength;

    public BmsMeasureInfo(int index, BmsPosition startPosition, BmsPosition length)
    {
        Index = index;
        PracticeDivisions = 1;
        startBeat = startPosition;
        beatLength = length;
    }

    internal BmsMeasureInfo(int index, double beats)
    {
        Index = index;
        PracticeDivisions = 1;
        nativeBeats = beats;
    }

    /// <summary>Practice subdivisions for playable heads and tails, from one for empty measures to 128 for fine or mixed rows.</summary>
    internal int PracticeDivisions { get; init; }

    internal static void IncludePracticePosition(List<BmsMeasureInfo> measures, BmsPosition position)
    {
        if (measures.Count == 0 || position < measures[0].StartPosition)
            return;

        int index;
        if (measures[0].UsesMeasureCoordinates)
            index = position.MeasureIndex;
        else
        {
            var low = 0;
            var high = measures.Count - 1;
            while (low < high)
            {
                var middle = low + (high - low + 1) / 2;
                if (measures[middle].StartPosition <= position)
                    low = middle;
                else
                    high = middle - 1;
            }

            index = low;
        }

        var measure = measures[index];
        var current = measure.PracticeDivisions;
        if (current == MAX_PRACTICE_DIVISIONS)
            return;

        int denominator;
        if (measure.UsesMeasureCoordinates)
            denominator = position.DenominatorUpTo(MAX_PRACTICE_DIVISIONS);
        else
        {
            if (position == measure.StartPosition || position >= measure.EndPosition)
                return;
            denominator = (position - measure.StartPosition).RelativeDenominatorUpTo(measure.beatLength, MAX_PRACTICE_DIVISIONS);
        }

        if (current % denominator == 0)
            return;

        var common = current;
        var remainder = denominator;
        while (remainder != 0)
            (common, remainder) = (remainder, common % remainder);

        var divisions = Math.Min(current / common * denominator, MAX_PRACTICE_DIVISIONS);
        measures[index] = measure with { PracticeDivisions = divisions };
    }
}

public readonly record struct BmsBpmEvent(BmsPosition Position, double Bpm, double Time, int Sequence = 0);

public readonly record struct BmsStopEvent(BmsPosition Position, double Duration, double StopValue, double Bpm, int Sequence);
