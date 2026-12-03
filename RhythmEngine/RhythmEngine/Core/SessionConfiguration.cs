using System.Collections.Immutable;

namespace RhythmEngine.Core;

/// <param name="Sequence">Zero-based judgement index within the attempt, including auxiliary results.</param>
/// <param name="NoteId">Chart-wide ID of the note that emitted this judgement.</param>
/// <param name="Lane">Zero-based lane of the judged note.</param>
/// <param name="Part">Rule-owned part that produced the judgement.</param>
/// <param name="Result">Grade delivered to the reducers after any profile transformation.</param>
/// <param name="Time">Song-clock time in microseconds at which the rule emitted the judgement.</param>
/// <param name="ExpectedTime">Reference song-clock time in microseconds for the judged part.</param>
/// <param name="Offset">Rule-reported timing error in microseconds, negative when early, or null when absent.</param>
public sealed record JudgementEvent(
    long Sequence,
    int NoteId,
    int Lane,
    PartId Part,
    ResultId Result,
    long Time,
    long ExpectedTime,
    long? Offset)
{
    /// <summary>Grade emitted by the rule before any score-level result transformation.</summary>
    public ResultId OriginalResult { get; init; } = Result;

    /// <summary>Whether reducers should suppress the profile's penalty effects while retaining the result.</summary>
    public bool SuppressPenalty { get; init; }
}

/// <summary>Immutable score accumulators for an attempt.</summary>
public sealed record ScoreState
{
    /// <summary>Accumulated score in the profile's scoring units.</summary>
    public double Score { get; init; }

    /// <summary>Earned weighted accuracy points for the opportunities already judged.</summary>
    public double AccuracyPoints { get; init; }

    /// <summary>Maximum weighted accuracy points for the opportunities already judged.</summary>
    public double AccuracyMaximum { get; init; }

    /// <summary>Current consecutive combo as counted by the profile.</summary>
    public int Combo { get; init; }

    /// <summary>Highest combo reached in the attempt.</summary>
    public int MaximumCombo { get; init; }

    /// <summary>Number of chart scoring opportunities already judged. Auxiliary events may leave it unchanged.</summary>
    public int JudgedOpportunities { get; init; }

    /// <summary>Current bonus value in profile-specific units.</summary>
    public double Bonus { get; init; }

    /// <summary>Additional accumulators keyed by profile-owned names. Missing counters start at zero where used.</summary>
    public ImmutableDictionary<string, double> Counters { get; init; } = ImmutableDictionary<string, double>.Empty;

    /// <summary>Counts of results tracked by the profile, keyed by grade or auxiliary result ID.</summary>
    public ImmutableDictionary<ResultId, int> ResultCounts { get; init; } = ImmutableDictionary<ResultId, int>.Empty;

    /// <summary>Earned accuracy divided by judged maximum accuracy. Returns one when the denominator is zero.</summary>
    public double Accuracy => AccuracyMaximum == 0 ? 1 : AccuracyPoints / AccuracyMaximum;
}

/// <param name="Event">Judgement being applied by the score reducer.</param>
/// <param name="Opportunity">Matching scored note part, or null for an event outside the score plan.</param>
/// <param name="Plan">Full chart scoring plan.</param>
public readonly record struct ScoreContext(JudgementEvent Event, ScoringOpportunity? Opportunity, ScorePlan Plan);

/// <param name="InitialState">Score accumulators at the start of an attempt and after reset.</param>
/// <param name="Reduce">Applies one judgement to the current score state.</param>
/// <param name="MaximumScore">Computes the profile's attainable chart score in its scoring units.</param>
/// <param name="TransformResult">Optional result transformation applied before either reducer, using the score immediately before the event.</param>
public sealed record ScoreConfiguration(
    ScoreState InitialState,
    Func<ScoreState, ScoreContext, ScoreState> Reduce,
    Func<ScorePlan, double> MaximumScore,
    Func<ScoreState, JudgementEvent, JudgementEvent>? TransformResult = null);

/// <param name="Value">Current health or gauge level in the profile's units.</param>
/// <param name="HasFailed">Whether the health reducer has marked this gauge as failed.</param>
public readonly record struct HealthState(double Value, bool HasFailed)
{
    /// <summary>Component gauge states in profile-defined order. Empty for a single gauge.</summary>
    public ImmutableArray<HealthState> Layers { get; init; } = [];

    /// <summary>The zero-based index of the layer supplying the aggregate value, or null when no layer is active.</summary>
    public int? ActiveLayerIndex { get; init; }
}

/// <param name="Event">Judgement being applied by the health reducer.</param>
/// <param name="Health">Health state immediately before this event.</param>
/// <param name="Score">Score after processing this event.</param>
/// <param name="Plan">Full chart scoring plan.</param>
public readonly record struct HealthContext(JudgementEvent Event, HealthState Health, ScoreState Score, ScorePlan Plan);

/// <summary>The current play outcome, evaluated by the health configuration from completion, score and health.</summary>
/// <remarks>An outcome does not stop the session. The configuration decides whether failure is permanent; the host decides when to leave play.</remarks>
public enum SessionOutcome
{
    /// <summary>The configured clear or failure conditions have not been met; play is still in progress.</summary>
    InProgress,

    /// <summary>The configured clear conditions have been met; this does not require every note to have been hit.</summary>
    Cleared,

    /// <summary>A failure condition was triggered, or completion did not meet the clear requirement. Recovery depends on the configuration.</summary>
    Failed,
}

/// <param name="Completed">Whether the session has met its completion condition.</param>
/// <param name="Health">Gauge state at evaluation time.</param>
/// <param name="Score">Score state at evaluation time.</param>
/// <param name="Plan">Full chart scoring plan.</param>
public readonly record struct SessionOutcomeContext(bool Completed, HealthState Health, ScoreState Score, ScorePlan Plan);

/// <summary>
/// Owns the whole health transition and outcome, including bounds, recovery and failure policy.
/// Core does not latch failure, clamp health or assume that health alone determines a clear.
/// </summary>
/// <param name="InitialState">Gauge state at the start of an attempt and after reset.</param>
/// <param name="Reduce">Applies a judgement to the current gauge state.</param>
/// <param name="EvaluateOutcome">Evaluates progress, clear or failure from the current session state.</param>
public sealed record HealthConfiguration(
    HealthState InitialState,
    Func<HealthContext, HealthState> Reduce,
    Func<SessionOutcomeContext, SessionOutcome> EvaluateOutcome);

/// <param name="ProfileId">Stable identifier of the selected ruleset profile.</param>
/// <param name="Score">Initial score, score reducer and chart score calculation.</param>
/// <param name="Health">Initial health, health reducer and outcome rule.</param>
/// <param name="SelectCandidates">Chooses the notes that receive an input and the order in which they receive it.</param>
/// <param name="IsComplete">Optional profile-specific completion rule. Null completes the session when all notes have retired.</param>
public sealed record SessionConfiguration(
    string ProfileId,
    ScoreConfiguration Score,
    HealthConfiguration Health,
    Func<InputArbitrationContext, ImmutableArray<InputCandidate>> SelectCandidates,
    Func<SessionCompletionContext, bool>? IsComplete = null)
{
    /// <summary>Optional policy for gameplay sample dispatch and per-lane sample memory.</summary>
    public KeySoundPolicy? KeySounds { get; init; }

    /// <summary>Input plan for automatic play, or null when this profile supplies none.</summary>
    public AutoplayPlan? Autoplay { get; init; }

    /// <summary>Replay judgement interval in milliseconds between recorded inputs, or null for ordinary host stepping.</summary>
    public double? ReplayFrameInterval { get; init; }

    /// <summary>Optional traversal order for overdue timers evaluated together at the frame time.</summary>
    internal Comparison<ChartNote>? FrameTimerOrder { get; init; }

    /// <summary>Optional rule that returns the song-clock cutoff in microseconds for retiring preceding notes after a hit.</summary>
    internal Func<NoteUpdate, long?>? RetirementBoundaryAfterHit { get; init; }

    /// <summary>Optional update for retiring a preceding note selected by the cutoff.</summary>
    internal Func<NoteContext, NoteUpdate>? RetireNote { get; init; }
}

/// <param name="Time">Time being evaluated in song-clock microseconds, or null before the first advance.</param>
/// <param name="NotesRetired">Whether every note has completed its judgement lifecycle.</param>
/// <param name="Score">Score state at evaluation time.</param>
/// <param name="Plan">Full chart scoring plan.</param>
public readonly record struct SessionCompletionContext(long? Time, bool NotesRetired, ScoreState Score, ScorePlan Plan);
