using System.Collections.Frozen;
using System.Collections.Immutable;

namespace RhythmEngine.Core;

/// <param name="Id">Chart-wide note identifier used by events and snapshots.</param>
/// <param name="Lane">Zero-based lane index.</param>
/// <param name="StartTime">Head time in song-clock microseconds.</param>
/// <param name="EndTime">Tail time in song-clock microseconds. Equal to the head time for a tap.</param>
/// <param name="Rule">Judgement rule that owns the note's state, input handling and timing.</param>
public sealed record ChartNote(int Id, int Lane, long StartTime, long EndTime, INoteRule Rule)
{
    /// <summary>Projects an unplayed note before any session input or timer has been presented.</summary>
    public NoteSnapshot InitialSnapshot()
    {
        var state = Rule.CreateState(this);
        return new NoteSnapshot(Id, Lane, state.Completed, Rule.GetParts(new NoteContext(this, state, 0, default)));
    }
}

/// <param name="NoteId">Identifier of the chart note offering the scoring opportunity.</param>
/// <param name="Part">Note part whose judgement matches this opportunity.</param>
/// <param name="MaximumAccuracy">Maximum unweighted accuracy points for this part, in profile-specific units.</param>
/// <param name="Weight">Positive multiplier applied to base score and accuracy points in weighted profiles.</param>
/// <param name="ComboIncrements">Chain steps granted by a successful incrementing grade. Zero for a scored part that preserves combo.</param>
public sealed record ScoringOpportunity(int NoteId, PartId Part, double MaximumAccuracy, double Weight = 1, int ComboIncrements = 1);

/// <summary>Extra combo increments available without consuming accuracy opportunities.</summary>
/// <param name="NoteId">Chart note that produces these ticks.</param>
/// <param name="Result">Grade counted on each successful tick.</param>
/// <param name="Count">Positive number of attainable ticks.</param>
public readonly record struct ComboTicks(int NoteId, ResultId Result, int Count);

public sealed class ScorePlan
{
    /// <summary>The chart's scoring parts in the supplied order.</summary>
    public ImmutableArray<ScoringOpportunity> Opportunities { get; }

    /// <summary>Sum of opportunity weights used by per-unit scoring formulas, excluding auxiliary ticks.</summary>
    public double TotalWeight { get; }

    /// <summary>Sum of the weighted accuracy maxima for all opportunities in the chart.</summary>
    public double MaximumAccuracy { get; }

    /// <summary>Scoring opportunities keyed by the note and part IDs carried by judgement events.</summary>
    public FrozenDictionary<(int NoteId, PartId Part), ScoringOpportunity> OpportunitiesByPart { get; }

    /// <summary>Additional combo-bearing results, excluding the scored parts themselves.</summary>
    public ImmutableArray<ComboTicks> Ticks { get; }

    /// <summary>Maps the total length of an unbroken chain to the displayed combo. Applied once, not once per note.</summary>
    public Func<int, int> ComboForChain { get; }

    /// <summary>Maximum displayed combo, including ticks and the profile's counting convention.</summary>
    public int MaximumCombo { get; }

    /// <summary>Raw chain increments by host note. Apply <see cref="ComboForChain"/> once to the sum for the selected notes.</summary>
    public Dictionary<TNote, int> ChainContributions<TNote>(Func<int, TNote> noteFor) where TNote : notnull
    {
        var counts = new Dictionary<TNote, int>();
        foreach (var opportunity in Opportunities)
            add(opportunity.NoteId, opportunity.ComboIncrements);
        foreach (var tick in Ticks)
            add(tick.NoteId, tick.Count);
        return counts;

        void add(int id, int count)
        {
            var key = noteFor(id);
            counts[key] = counts.GetValueOrDefault(key) + count;
        }
    }

    internal ScorePlan(FrozenDictionary<int, int> noteIndices, ImmutableArray<ScoringOpportunity> scoringOpportunities,
                       ImmutableArray<ComboTicks> comboTicks, Func<int, int>? comboForChain)
    {
        Opportunities = scoringOpportunities;
        Ticks = comboTicks;
        ComboForChain = comboForChain ?? (static chain => chain);
        var chain = 0;
        foreach (var tick in Ticks)
        {
            if (!noteIndices.ContainsKey(tick.NoteId) || tick.Count <= 0 || tick.Result == null)
                throw new ArgumentException("Combo ticks require chart notes, grades and positive counts.", nameof(comboTicks));

            chain = checked(chain + tick.Count);
        }

        // Use the index being frozen to check uniqueness, rather than building a second chart-sized set.
        var byPart = new Dictionary<(int NoteId, PartId Part), ScoringOpportunity>(Opportunities.Length);
        foreach (var opportunity in Opportunities)
        {
            // Scoring policies cross the public chart boundary, so validate their part IDs at runtime.
            // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
            if (!noteIndices.ContainsKey(opportunity.NoteId)
                || opportunity.Part == null
                || !double.IsFinite(opportunity.MaximumAccuracy) || opportunity.MaximumAccuracy < 0
                || !double.IsFinite(opportunity.Weight) || opportunity.Weight <= 0
                || opportunity.ComboIncrements < 0
                || !byPart.TryAdd((opportunity.NoteId, opportunity.Part), opportunity))
                throw new ArgumentException("Scoring opportunities require chart notes, unique part IDs and finite nonnegative potential.", nameof(scoringOpportunities));

            TotalWeight += opportunity.Weight;
            MaximumAccuracy += opportunity.MaximumAccuracy * opportunity.Weight;
            chain = checked(chain + opportunity.ComboIncrements);
        }

        MaximumCombo = ComboForChain(chain);
        OpportunitiesByPart = byPart.ToFrozenDictionary();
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

    /// <summary>Input and sample lookup indices in lane order, including empty lanes.</summary>
    internal ImmutableArray<LaneIndex> Lanes { get; }

    /// <summary>Index into <see cref="Notes"/> for every chart-wide note ID.</summary>
    internal FrozenDictionary<int, int> NoteIndices { get; }

    internal int FirstLaneNoteAfter(int lane, long time)
    {
        var indices = Lanes[lane].ByTime;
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

    public Chart(int laneCount, IEnumerable<ChartNote> notes, IEnumerable<ScoringOpportunity> scoringOpportunities,
                 IEnumerable<ComboTicks>? comboTicks = null, Func<int, int>? comboForChain = null)
    {
        if (laneCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(laneCount));

        LaneCount = laneCount;
        // Source order is authoritative for simultaneous objects, including during replay reconstruction.
        Notes = notes.ToImmutableArray();
        var indices = new Dictionary<int, int>(Notes.Length);
        for (var i = 0; i < Notes.Length; i++)
        {
            var note = Notes[i];
            if (note.Lane < 0 || note.Lane >= laneCount || note.EndTime < note.StartTime || !indices.TryAdd(note.Id, i))
                throw new ArgumentException("Notes require unique IDs, valid lanes, rules and ordered endpoints.", nameof(notes));
        }

        NoteIndices = indices.ToFrozenDictionary();
        ScorePlan = new ScorePlan(NoteIndices, scoringOpportunities.ToImmutableArray(), comboTicks?.ToImmutableArray() ?? [], comboForChain);
        var laneNotes = Notes.Select((n, i) => (n.Lane, Index: i)).ToLookup(n => n.Lane, n => n.Index);
        Lanes = [.. Enumerable.Range(0, laneCount).Select(lane => new LaneIndex(Notes, laneNotes[lane].ToImmutableArray()))];
    }

    internal readonly struct LaneIndex
    {
        /// <summary>Indices into the chart's notes in source order, used for arbitration.</summary>
        internal ImmutableArray<int> Source { get; }

        /// <summary>Time-ordered indices, retaining source order for simultaneous starts.</summary>
        internal ImmutableArray<int> ByTime { get; }

        /// <summary>Whether a completed source prefix also bounds time-based searches.</summary>
        internal bool IsTimeOrdered => Source == ByTime;

        /// <summary>Earliest candidate offset in microseconds, capped at zero. <see cref="long.MinValue"/> means unbounded.</summary>
        internal long EarliestOffset { get; }

        internal LaneIndex(ImmutableArray<ChartNote> notes, ImmutableArray<int> indices)
        {
            Source = indices;
            var previous = long.MinValue;
            var ordered = true;
            var earliest = 0L;
            foreach (var index in indices)
            {
                var note = notes[index];
                ordered &= previous <= note.StartTime;
                previous = note.StartTime;
                if (earliest != long.MinValue)
                    earliest = Math.Min(earliest, note.Rule.EarliestCandidateOffset ?? long.MinValue);
            }

            EarliestOffset = earliest;
            ByTime = ordered ? indices : [.. indices.OrderBy(index => notes[index].StartTime)];
        }
    }
}
