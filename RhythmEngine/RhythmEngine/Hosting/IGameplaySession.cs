using System.Collections.Immutable;
using RhythmEngine.Core;

namespace RhythmEngine.Hosting;

/// <summary>
/// Live frames carry ordered deltas. Snapshot frames replace all presentation state from RestoredNotes;
/// their transitions, if any, are historical and must not trigger live effects.
/// </summary>
/// <param name="Generation">Presentation version of the attempt. Changes when the session restarts or reconstructs.</param>
/// <param name="IsSnapshot">Whether this frame replaces presentation from all note snapshots.</param>
/// <param name="Time">Processed song time in microseconds, or null before the first advance.</param>
/// <param name="Transitions">Ordered note transitions for the advance or reconstructed history.</param>
/// <param name="RestoredNotes">Complete chart-order note snapshots for a snapshot frame. Empty for a live delta.</param>
/// <param name="Score">Score state after processing the frame.</param>
/// <param name="Health">Gauge state after processing the frame.</param>
/// <param name="MaximumScore">Maximum attainable score for the chart in profile units.</param>
/// <param name="Completed">Whether the profile's completion condition is met at this frame.</param>
/// <param name="Outcome">The profile's current progress, clear or failure result.</param>
public sealed record SessionFrame(
    long Generation,
    bool IsSnapshot,
    long? Time,
    ImmutableArray<NoteTransition> Transitions,
    ImmutableArray<NoteSnapshot> RestoredNotes,
    ScoreState Score,
    HealthState Health,
    double MaximumScore,
    bool Completed,
    SessionOutcome Outcome)
{
    /// <summary>Ordered input dispatches whose transition ranges index this frame's transitions.</summary>
    public ImmutableArray<InputDispatch> Inputs { get; init; } = [];

    /// <summary>Whether the frame's outcome is a clear.</summary>
    public bool Cleared => Outcome == SessionOutcome.Cleared;

    /// <summary>Judgement events flattened from the frame's transitions in emission order.</summary>
    public ImmutableArray<JudgementEvent> Events => [.. Transitions.SelectMany(t => t.Judgements).Select(j => j.Event)];
}

/// <summary>
/// Game integration boundary. The game maps source objects and physical controls before creating
/// a session, batches all inputs at a timestamp, and owns audio/rendering and replay storage.
/// All timestamps use the core's song-clock microseconds. Returned frames are immutable.
/// </summary>
public interface IGameplaySession
{
    /// <summary>Identifier of the active ruleset profile.</summary>
    string ProfileId { get; }

    /// <summary>Processed song time in microseconds, or null before the first advance.</summary>
    long? Time { get; }

    /// <summary>Next passive completion step in microseconds, or null if complete or no further step is scheduled. Frame-based sessions still require their idle cadence.</summary>
    long? NextCompletionStep { get; }

    /// <summary>Full presentation snapshot at the current time with an empty transition list.</summary>
    SessionFrame Current { get; }

    SessionFrame AdvanceTo(long time, ReadOnlySpan<InputEvent> inputs = default);

    /// <summary>Advances a host frame, appending any leading edges at the previously closed timestamp.</summary>
    SessionFrame AdvanceFrame(long time, ReadOnlySpan<InputEvent> inputs = default);

    /// <summary>Settles pending interactions at the supplied terminal time, in microseconds.</summary>
    SessionFrame EndAt(long time);

    SessionFrame Reconstruct(long time, ReadOnlySpan<InputEvent> replayInputs);

    SessionFrame Restart();

    IGameplaySession Clone();

    NoteSnapshot GetNote(int noteId);
}
