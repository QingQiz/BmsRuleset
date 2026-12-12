using System.Collections.Immutable;

namespace RhythmEngine.Core;

/// <summary>
/// Static timing exposed to hosts for presentation and resource preparation. Runtime state and
/// input arbitration can narrow these ranges; they remain authoritative for actual judgements.
/// </summary>
public interface INoteTiming : INoteRule
{
    /// <summary>Static timing metadata for the note rule.</summary>
    NoteTiming Timing { get; }
}

/// <summary>
/// Timing offsets in microseconds. Head deadlines use the note start; tail and head-retrigger deadlines use the note end.
/// </summary>
/// <param name="HeadWindows">Input windows for the note's head or sole endpoint.</param>
/// <param name="HeadDeadline">Passive head deadline relative to the head time.</param>
/// <param name="NonResolvingHeadResults">Head results that leave the head open to input. Null means all head-window results resolve it.</param>
/// <param name="TailDeadline">Passive tail deadline relative to the tail time. Zero places the deadline at the tail.</param>
/// <param name="ResolvedHeadDeadline">Latest head-relative offset for input against an already resolved head. Zero is the default when no late window is advertised.</param>
/// <param name="TailWindows">Release or tail-action windows relative to the tail time, or null if no tail windows are advertised.</param>
/// <param name="HeadRetriggerDeadline">Tail-relative deadline for retriggering the head's sound, or null if no retrigger deadline is advertised.</param>
public readonly record struct NoteTiming(
    TimingWindows HeadWindows,
    long HeadDeadline,
    ImmutableHashSet<ResultId>? NonResolvingHeadResults = null,
    long TailDeadline = 0,
    long ResolvedHeadDeadline = 0,
    TimingWindows? TailWindows = null,
    long? HeadRetriggerDeadline = null)
{
    /// <summary>Earliest head-window boundary in microseconds relative to the head, including non-resolving results.</summary>
    public long EarliestInputOffset => HeadWindows.EarliestOffset;

    /// <summary>Earliest head-window boundary in microseconds that can resolve the head.</summary>
    public long EarliestResolvingOffset
    {
        get
        {
            var nonResolving = NonResolvingHeadResults;
            return HeadWindows.Entries
                .Where(window => nonResolving?.Contains(window.Result) != true)
                .Min(window => window.Early);
        }
    }
}
