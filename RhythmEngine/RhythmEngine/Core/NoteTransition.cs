using System.Collections.Immutable;

namespace RhythmEngine.Core;

/// <summary>
/// Resolved marks a part's primary decision; Active marks a sustained interaction.
/// Neither implies that the rule has retired: resolved objects can still arbitrate input.
/// Part IDs belong to the rule, not to an engine note-kind enumeration.
/// </summary>
/// <param name="Part">Rule-owned identifier for this note part.</param>
/// <param name="Resolved">Whether the part's primary decision has been made.</param>
/// <param name="Active">Whether the part is currently sustaining an interaction.</param>
/// <param name="Time">Settlement time in song-clock microseconds, or null if the rule supplies none.</param>
/// <param name="Offset">Timing error in microseconds relative to the part's expected time, or null if absent.</param>
/// <param name="Result">Result recorded for the part, or null when no grade is exposed.</param>
/// <param name="PendingTime">Song-clock time in microseconds of an input awaiting settlement, or null if none.</param>
/// <param name="Reason">Rule-owned reason for the current state, or null if no reason is exposed.</param>
public readonly record struct NotePartState(
    PartId Part,
    bool Resolved,
    bool Active = false,
    long? Time = null,
    long? Offset = null,
    ResultId? Result = null,
    long? PendingTime = null,
    ReasonId? Reason = null);

/// <param name="Id">Chart-wide identifier of the projected note.</param>
/// <param name="Lane">Zero-based lane of the projected note.</param>
/// <param name="Completed">Whether the rule has permanently retired the note for this attempt.</param>
/// <param name="Parts">Projected note parts in rule-defined order, including any unresolved parts.</param>
/// <param name="Held">Whether any physical control in the note's lane is held at the snapshot.</param>
public sealed record NoteSnapshot(int Id, int Lane, bool Completed, ImmutableArray<NotePartState> Parts, bool Held = false);

/// <summary>The authoritative accumulators immediately after this judgement, in emission order.</summary>
/// <param name="Event">Judgement delivered to the score and health reducers.</param>
/// <param name="Score">Score state after applying this event.</param>
/// <param name="Health">Health state after applying this event.</param>
public sealed record JudgementResult(JudgementEvent Event, ScoreState Score, HealthState Health);

/// <summary>
/// A physical input edge and the range of transitions it produced. Empty ranges retain unmatched
/// inputs in event order, including repeated edges with identical timestamps and values.
/// </summary>
/// <param name="Input">Physical input edge that was dispatched.</param>
/// <param name="FirstTransitionIndex">Zero-based start of the edge's transition range in the containing batch.</param>
/// <param name="TransitionCount">Number of consecutive transitions produced by the edge. Zero means the range is empty.</param>
/// <param name="KeySound">Playback command selected for this input, or null for a silent dispatch.</param>
public readonly record struct InputDispatch(InputEvent Input, int FirstTransitionIndex, int TransitionCount, KeySound? KeySound = null);

/// <summary>
/// Ordered output owned by the caller. Input dispatch ranges index this batch's transitions;
/// transition and judgement sequence numbers remain absolute within the attempt.
/// </summary>
/// <param name="Transitions">Note transitions in application order, including transitions from timers.</param>
/// <param name="Inputs">Dispatched input edges in application order, including unmatched edges.</param>
public sealed record JudgementBatch(ImmutableArray<NoteTransition> Transitions, ImmutableArray<InputDispatch> Inputs);

/// <summary>
/// One note update. Input is set when the note handles the edge directly.
/// Ordered transitions preserve release/regrab edges within a single host frame.
/// </summary>
/// <param name="Sequence">Zero-based transition index within the attempt.</param>
/// <param name="Time">Application time of the update in song-clock microseconds.</param>
/// <param name="Input">Physical edge that reached this note, or null for a passive or host-driven update.</param>
/// <param name="Before">Note snapshot immediately before the update, with the lane's previous held state.</param>
/// <param name="After">Note snapshot immediately after the update, with the lane's current held state.</param>
/// <param name="Judgements">Results produced by this update, in application order. Empty for a state-only update.</param>
/// <param name="Outcome">Session outcome after this update and its judgements have been applied.</param>
public sealed record NoteTransition(
    long Sequence,
    long Time,
    InputEvent? Input,
    NoteSnapshot Before,
    NoteSnapshot After,
    ImmutableArray<JudgementResult> Judgements,
    SessionOutcome Outcome)
{
    /// <summary>Playback commands emitted by the transition in dispatch order. Empty when the transition is silent.</summary>
    public ImmutableArray<KeySound> KeySounds { get; init; } = [];
}
