using System.Collections.Immutable;

namespace RhythmEngine.Core;

/// <param name="Time">Time of the physical input edge in song-clock microseconds.</param>
/// <param name="Lane">Zero-based lane receiving the input.</param>
/// <param name="Pressed">True for a press and false for a release.</param>
/// <param name="Control">Lane-local physical control ID. The default control ID is zero.</param>
public readonly record struct InputEvent(long Time, int Lane, bool Pressed, int Control = 0);

/// <summary>Orders timers against input at the same timestamp, deciding which physical state and judgements they observe.</summary>
/// <remarks>
/// Phases apply within one advance batch; <see cref="JudgementSession.AppendInputs"/> does not rerun timers already dispatched.
/// </remarks>
public enum TimerOrder
{
    /// <summary>Runs before physical input changes, allowing a deadline to expire before a simultaneous press, release or regrab.</summary>
    BeforeInput,

    /// <summary>Runs after all physical input changes at this timestamp but before note input judgements, for hazards that sample held state.</summary>
    AfterInputState,

    /// <summary>Runs after all input judgements at this timestamp, allowing simultaneous input to change note state before passive settlement.</summary>
    AfterInput,
}

/// <param name="Time">Absolute song time in microseconds at which this timer is due.</param>
/// <param name="Order">Timer phase relative to input at the same timestamp.</param>
public readonly record struct NoteTimer(long Time, TimerOrder Order = TimerOrder.AfterInput);

/// <summary>
/// Rule state must be transitively immutable. Evolving state belongs here, never in a rule or delegate closure.
/// A rule schedules strictly after its last invocation; simultaneous work is returned in one update.
/// </summary>
public abstract record NoteState
{
    /// <summary>The next scheduled callback for this note, or null if the rule has no pending timer.</summary>
    public abstract NoteTimer? NextTimer { get; }

    /// <summary>Completion is permanent within an attempt.</summary>
    public abstract bool Completed { get; }
}

/// <param name="Held">Whether at least one control in the lane is down after the edge.</param>
/// <param name="PreviouslyHeld">Whether at least one control in the lane was down before the edge. Timer callbacks use the current state for both values.</param>
public readonly record struct LaneInput(bool Held, bool PreviouslyHeld);

/// <param name="Note">Compiled chart note being evaluated.</param>
/// <param name="State">Rule state immediately before this invocation.</param>
/// <param name="Time">Evaluation time on the song clock in microseconds.</param>
/// <param name="Input">Physical state of the note's lane for this invocation.</param>
public readonly record struct NoteContext(ChartNote Note, NoteState State, long Time, LaneInput Input);

/// <param name="Part">Rule-owned note part that produced the result.</param>
/// <param name="Result">Result emitted by the note rule before any score-level transformation.</param>
/// <param name="ExpectedTime">Reference time of the judged part in song-clock microseconds.</param>
/// <param name="Offset">Rule-reported timing error in microseconds, negative when early, or null when absent.</param>
/// <param name="SuppressPenalty">Whether the profile should suppress penalty effects while retaining the judgement.</param>
public readonly record struct NoteEmission(PartId Part, ResultId Result, long ExpectedTime, long? Offset = null, bool SuppressPenalty = false);

/// <param name="State">Replacement state after the invocation.</param>
/// <param name="Emissions">Results emitted by this update, in score and health application order. Empty for a silent update.</param>
public sealed record NoteUpdate(NoteState State, ImmutableArray<NoteEmission> Emissions)
{
    public static NoteUpdate Silent(NoteState state) => new(state, []);
}

/// <param name="NoteIndex">Index in <see cref="Chart.Notes"/>, which also identifies the note's state slot.</param>
/// <param name="StartTime">Candidate note's head time in song-clock microseconds.</param>
/// <param name="Offset">Rule-reported input offset in microseconds, used by the selection policy.</param>
/// <param name="Priority">Profile-defined priority used to order candidates for the same input.</param>
/// <param name="Shared">Whether the candidate can receive the edge alongside the main target under the profile's selection policy.</param>
public readonly record struct InputCandidate(int NoteIndex, long StartTime, long Offset, int Priority, bool Shared = false);

/// <param name="Input">Physical input edge being assigned to notes.</param>
/// <param name="Candidates">Eligible note interactions in source traversal order.</param>
/// <param name="State">Physical lane state before and after the edge.</param>
public readonly record struct InputArbitrationContext(InputEvent Input, ImmutableArray<InputCandidate> Candidates, LaneInput State = default);

/// <summary>
/// An immutable executable judgement configuration. Implementations receive no game objects or services.
/// Methods must be deterministic and side-effect free. Result names and part names are profile-owned IDs.
/// </summary>
public interface INoteRule
{
    NoteState CreateState(ChartNote note);

    /// <summary>
    /// Projects authoritative state for a host without exposing the rule's state type.
    /// Part IDs and their order are stable for a note, including after completion.
    /// Time-dependent changes must be scheduled by the rule, not inferred by this projection.
    /// </summary>
    ImmutableArray<NotePartState> GetParts(NoteContext context);

    /// <summary>
    /// Inclusive lower bound on candidate input time relative to the note start, in session-clock microseconds.
    /// Applies to every reachable state and both input edges. Null indicates no known bound.
    /// </summary>
    long? EarliestCandidateOffset => null;

    InputCandidate? GetCandidate(NoteContext context, InputEvent input, int noteIndex);

    NoteUpdate ApplyInput(NoteContext context, InputEvent input);

    NoteUpdate ApplyTimer(NoteContext context);

    /// <summary>Settles an interaction when the host ends an attempt, including an aborted replay.</summary>
    NoteUpdate ApplyEnd(NoteContext context) => NoteUpdate.Silent(context.State);
}
