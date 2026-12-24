using System.Collections.Immutable;

namespace RhythmEngine.Core;

/// <param name="Result">Grade awarded when this is the first matching window.</param>
/// <param name="Early">Lower input offset in microseconds relative to the expected note or endpoint time.</param>
/// <param name="Late">Upper input offset in microseconds relative to the expected note or endpoint time.</param>
/// <param name="IncludeEarly">Whether an input exactly at <paramref name="Early"/> belongs to the window.</param>
/// <param name="IncludeLate">Whether an input exactly at <paramref name="Late"/> belongs to the window.</param>
public readonly record struct TimingWindow(ResultId Result, long Early, long Late, bool IncludeEarly = true, bool IncludeLate = true)
{
    public bool Contains(long offset) => (IncludeEarly ? offset >= Early : offset > Early)
                                         && (IncludeLate ? offset <= Late : offset < Late);
}

/// <summary>Ordered best-first; windows may overlap and need not be symmetric or nested.</summary>
public sealed class TimingWindows
{
    /// <summary>Timing windows in judgement precedence order, with the first match winning.</summary>
    public ImmutableArray<TimingWindow> Entries { get; }

    /// <summary>Smallest early boundary across all windows, in microseconds.</summary>
    internal long EarliestOffset { get; }

    public TimingWindows(IEnumerable<TimingWindow> entries)
    {
        Entries = entries.ToImmutableArray();
        if (Entries.IsEmpty || Entries.Any(w => w.Result == null || w.Early > w.Late))
            throw new ArgumentException("Nonempty, named, ordered time ranges are required.", nameof(entries));

        EarliestOffset = Entries.Min(window => window.Early);
    }

    public ResultId? ResultFor(long offset)
    {
        foreach (var window in Entries)
        {
            if (window.Contains(offset))
                return window.Result;
        }

        return null;
    }

    public int RankOf(ResultId result)
    {
        for (var i = 0; i < Entries.Length; i++)
        {
            if (Entries[i].Result == result)
                return i;
        }

        return Entries.Length;
    }
}
