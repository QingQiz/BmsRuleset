using System.Collections.Frozen;
using System.Collections.Immutable;

namespace RhythmEngine.Core;

/// <param name="Id">Chart-wide note identifier used by events and snapshots.</param>
/// <param name="Lane">Zero-based lane index.</param>
/// <param name="StartTime">Head time in song-clock microseconds.</param>
/// <param name="EndTime">Tail time in song-clock microseconds. Equal to the head time for a tap.</param>
/// <param name="Rule">Judgement rule that owns the note's state, input handling and timing.</param>
public sealed record ChartNote(int Id, int Lane, long StartTime, long EndTime, INoteRule Rule);

/// <param name="NoteId">Identifier of the chart note offering the scoring opportunity.</param>
/// <param name="Part">Note part whose judgement matches this opportunity.</param>
/// <param name="MaximumAccuracy">Maximum unweighted accuracy points for this part, in profile-specific units.</param>
/// <param name="Weight">Positive multiplier applied to the part's earned and maximum accuracy points.</param>
public sealed record ScoringOpportunity(int NoteId, PartId Part, double MaximumAccuracy, double Weight = 1);

public sealed class ScorePlan
{
    /// <summary>The chart's scoring parts in the supplied order.</summary>
    public ImmutableArray<ScoringOpportunity> Opportunities { get; }

    /// <summary>Sum of the weighted accuracy maxima for all opportunities in the chart.</summary>
    public double MaximumAccuracy { get; }

    /// <summary>Scoring opportunities keyed by the note and part IDs carried by judgement events.</summary>
    public FrozenDictionary<(int NoteId, PartId Part), ScoringOpportunity> OpportunitiesByPart { get; }

    internal ScorePlan(ImmutableArray<ScoringOpportunity> opportunities)
    {
        Opportunities = opportunities;
        MaximumAccuracy = opportunities.Sum(o => o.MaximumAccuracy * o.Weight);
        OpportunitiesByPart = opportunities.ToFrozenDictionary(o => (o.NoteId, o.Part));
    }
}

public sealed class Chart
{
    /// <summary>Number of playable lanes, including lanes with no notes.</summary>
    public int LaneCount { get; }

    /// <summary>Compiled notes in source order. This order breaks ties between simultaneous notes.</summary>
    public ImmutableArray<ChartNote> Notes { get; }

    /// <summary>Scoring opportunities and maximum accuracy potential for this chart.</summary>
    public ScorePlan ScorePlan { get; }

    /// <summary>Indices into <see cref="Notes"/> for each lane, in source order.</summary>
    internal ImmutableArray<ImmutableArray<int>> LaneNotes { get; }

    /// <summary>The same lane indices sorted by start time, with ties kept in source order.</summary>
    internal ImmutableArray<ImmutableArray<int>> LaneNotesByTime { get; }

    /// <summary>Earliest candidate offset in microseconds for each lane, capped at zero. <see cref="long.MinValue"/> denotes an unknown lower bound.</summary>
    internal ImmutableArray<long> LaneCandidateOffsets { get; }

    /// <summary>Index into <see cref="Notes"/> for every chart-wide note ID.</summary>
    internal FrozenDictionary<int, int> NoteIndices { get; }

    internal int FirstLaneNoteAfter(int lane, long time)
    {
        var indices = LaneNotesByTime[lane];
        var low = 0;
        var high = indices.Length;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            var start = Notes[indices[middle]].StartTime;
            if (start <= time)
                low = middle + 1;
            else
                high = middle;
        }

        return low;
    }

    public Chart(int laneCount, IEnumerable<ChartNote> notes, IEnumerable<ScoringOpportunity> scoringOpportunities)
    {
        if (laneCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(laneCount));

        LaneCount = laneCount;
        // Source order is authoritative for simultaneous objects, including during replay reconstruction.
        Notes = [.. notes];
        if (Notes.Select(n => n.Id).Distinct().Count() != Notes.Length
            || Notes.Any(n => n.Lane < 0 || n.Lane >= laneCount || n.EndTime < n.StartTime))
            throw new ArgumentException("Notes require unique IDs, valid lanes, rules and ordered endpoints.", nameof(notes));

        NoteIndices = Notes.Select((n, i) => (n.Id, Index: i)).ToFrozenDictionary(n => n.Id, n => n.Index);
        var opportunities = scoringOpportunities.ToImmutableArray();
        // Scoring policies cross the public chart boundary, so validate their note and part IDs at runtime.
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (opportunities.Any(o => !NoteIndices.ContainsKey(o.NoteId) || o.Part == null || !double.IsFinite(o.MaximumAccuracy) || o.MaximumAccuracy < 0 || !double.IsFinite(o.Weight) || o.Weight <= 0)
            || opportunities.Select(o => (o.NoteId, o.Part)).Distinct().Count() != opportunities.Length)
            throw new ArgumentException("Scoring opportunities require chart notes, unique part IDs and finite nonnegative potential.", nameof(scoringOpportunities));

        ScorePlan = new ScorePlan(opportunities);
        var laneNotes = Notes.Select((n, i) => (n.Lane, Index: i)).ToLookup(n => n.Lane, n => n.Index);
        LaneNotes = [.. Enumerable.Range(0, laneCount).Select(lane => laneNotes[lane].ToImmutableArray())];
        LaneNotesByTime = [.. LaneNotes.Select(orderByTime)];
        LaneCandidateOffsets = [.. LaneNotes.Select(earliestCandidateOffset)];
    }

    private long earliestCandidateOffset(ImmutableArray<int> indices)
    {
        var earliest = 0L;
        foreach (var index in indices)
        {
            if (Notes[index].Rule.EarliestCandidateOffset is not { } offset)
                return long.MinValue;

            earliest = Math.Min(earliest, offset);
        }

        return earliest;
    }

    private ImmutableArray<int> orderByTime(ImmutableArray<int> indices)
    {
        // Keep the original lane indices for already sorted charts and preserve source order at ties.
        for (var i = 1; i < indices.Length; i++)
        {
            if (Notes[indices[i - 1]].StartTime > Notes[indices[i]].StartTime)
                return [.. indices.OrderBy(index => Notes[index].StartTime)];
        }

        return indices;
    }
}
