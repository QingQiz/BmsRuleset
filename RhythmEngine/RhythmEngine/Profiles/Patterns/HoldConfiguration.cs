using System.Collections.Immutable;
using RhythmEngine.Core;

namespace RhythmEngine.Profiles.Patterns;

/// <summary>Selects normal tail settlement; interruptions are handled separately by <see cref="HoldDropMode"/>.</summary>
public enum HoldEndMode
{
    /// <summary>Judges the tail on release or a configured opposite-control input; an unresolved tail receives MissResult after its deadline.</summary>
    Release,

    /// <summary>Settles at the tail time plus AutomaticEndOffset; ordinary releases are handled by the drop policy.</summary>
    Automatic,

    /// <summary>Accepts a release within the tail window, otherwise settling automatically at the tail time plus AutomaticEndOffset.</summary>
    ReleaseOrAutomatic,
}

/// <summary>Handles releases that neither qualify for tail judgement nor enter the optional ReleaseGrace deferral.</summary>
public enum HoldDropMode
{
    /// <summary>Immediately resolves the tail with DropResult; Balance determines whether sustained body processing continues.</summary>
    Resolve,

    /// <summary>Marks the hold Broken and permits a regrab. May emit BreakResult once; later tail evaluation can cap the result using Broken.</summary>
    Recover,

    /// <summary>Allows a regrab within Grace, resolving a drop when the deadline expires. Rolls also use this deadline to require repeated presses.</summary>
    Grace,
}

/// <summary>Explains why the tail was resolved, allowing scoring and state projections to distinguish completion, timeout and interruption.</summary>
/// <remarks>This describes the tail decision only. Sustained body processing or resolved-head input windows can remain active afterwards.</remarks>
public enum HoldResolution
{
    /// <summary>A release or host end settled through the tail window, or an opposite-control press settled with the window result or a drop result. ReleaseGrace may delay a release decision.</summary>
    Release,

    /// <summary>The automatic settlement time was reached; held state or an unexpired grace period is evaluated without requiring a new release.</summary>
    Automatic,

    /// <summary>The tail remained unresolved beyond its latest judgement time and is settled with MissResult.</summary>
    Timeout,

    /// <summary>An interruption or expired grace period settled the tail with DropResult, rather than waiting for the tail window to expire.</summary>
    Drop,

    /// <summary>The head expired and the configuration permits neither continuation nor recovery, so the tail is settled with it.</summary>
    MissedHead,

    /// <summary>A head result in TerminalHeadResults immediately resolved the tail, such as a terminal head BAD.</summary>
    Head,
}

/// <summary>The component judgements and hold status passed to the tail emission policy.</summary>
/// <param name="Note">The chart note being settled.</param>
/// <param name="HeadResult">The resolved head result, or the configured miss result if the head has no result.</param>
/// <param name="HeadOffset">The signed input offset from the head time in microseconds. Null when no input judged the head.</param>
/// <param name="TailResult">The tail result selected by the hold rule before the emission policy runs.</param>
/// <param name="TailOffset">The signed input offset from the tail time in microseconds. Head-based settlement can carry the head offset. Null when no timing offset applies.</param>
/// <param name="Broken">Whether a recorded break applies at tail evaluation.</param>
/// <param name="Resolution">The trigger for tail settlement.</param>
public readonly record struct HoldEvaluation(
    ChartNote Note,
    ResultId HeadResult,
    long? HeadOffset,
    ResultId TailResult,
    long? TailOffset,
    bool Broken,
    HoldResolution Resolution);

/// <summary>Integrates held/released time with a signed accumulator, emitting on threshold crossings.</summary>
/// <param name="Threshold">The positive magnitude in microseconds that either side of the balance must exceed to emit a body result.</param>
/// <param name="GainResult">The body result emitted above the positive threshold.</param>
/// <param name="LossResult">The body result emitted below the negative threshold.</param>
/// <param name="SustainingTailResults">Emitted tail results that keep the balance accumulating held time through the chart tail.</param>
public sealed record HoldBalance(long Threshold, ResultId GainResult, ResultId LossResult, ImmutableHashSet<ResultId> SustainingTailResults);

/// <summary>The timing and settlement policy for a hold rule.</summary>
/// <param name="HeadWindows">Judgement windows for press offsets from the head time in microseconds.</param>
/// <param name="TailWindows">Judgement windows for tail offsets in microseconds.</param>
/// <param name="HeadDeadline">Late offset from the head time in microseconds used to schedule pending head expiry one microsecond later.</param>
/// <param name="TailDeadline">Late offset from the tail time in microseconds used to schedule pending tail expiry one microsecond later in release mode.</param>
/// <param name="MissResult">Result assigned when a pending head or tail expires.</param>
/// <param name="AutomaticResult">Base tail result for automatic settlement while held or within drop grace.</param>
/// <param name="DropResult">Base tail result for a resolving interruption or invalid automatic settlement.</param>
/// <param name="EndMode">The input or timer policy for normal tail settlement.</param>
/// <param name="DropMode">The policy for interruptions outside normal tail settlement.</param>
/// <param name="ResolveResult">Converts the component judgements into a scoring emission. Returning null settles the tail silently.</param>
public sealed record HoldConfiguration(
    TimingWindows HeadWindows,
    TimingWindows TailWindows,
    long HeadDeadline,
    long TailDeadline,
    ResultId MissResult,
    ResultId AutomaticResult,
    ResultId DropResult,
    HoldEndMode EndMode,
    HoldDropMode DropMode,
    Func<HoldEvaluation, NoteEmission?> ResolveResult)
{
    /// <summary>Allows a press after a missed head to resume holding and makes tail judgement available. Defaults to false.</summary>
    public bool RecoverMissedHead { get; init; }

    /// <summary>Keeps the tail pending under its own settlement rules when the head expires. Defaults to false.</summary>
    public bool ContinueAfterMissedHead { get; init; }

    /// <summary>Duration in microseconds for a grace-mode regrab or repeat press. The timer starts at the later of the input and head times. Defaults to zero.</summary>
    public long Grace { get; init; }

    /// <summary>Requires repeated presses to renew the drop deadline within <see cref="Grace"/>. Defaults to false.</summary>
    public bool RequiresRetrigger { get; init; }

    /// <summary>Marks active hold candidates as shared so they can observe an input alongside other notes. Defaults to false.</summary>
    public bool ObserveActiveInput { get; init; }

    /// <summary>When true, only release of the recorded head control triggers release handling. The default waits for the lane to become unheld.</summary>
    public bool ReleaseByOwner { get; init; }

    /// <summary>Inclusive latest active-hold press offset from the tail in microseconds. Null adds no press cutoff.</summary>
    public long? LatestRecoveryOffset { get; init; }

    /// <summary>Optional body result emitted on the first recoverable break or on tail miss before a break is recorded. Null disables that emission.</summary>
    public ResultId? BreakResult { get; init; }

    /// <summary>Lets a press from a control other than the head control judge the tail and treats a release in the tail window as a change in held state. Defaults to false.</summary>
    public bool TailOnOppositeControl { get; init; }

    /// <summary>Delay in microseconds after the chart tail before automatic settlement is due. Defaults to zero.</summary>
    public long AutomaticEndOffset { get; init; }

    /// <summary>Uses the head offset to look up the automatic tail result, falling back to a miss when there is no matching offset. Defaults to false.</summary>
    public bool AutomaticTailUsesHeadOffset { get; init; }

    /// <summary>Input ordering for head expiry, release-mode tail expiry and drop-deadline timers. Defaults to <see cref="TimerOrder.BeforeInput"/>.</summary>
    public TimerOrder PassiveOrder { get; init; } = TimerOrder.BeforeInput;

    /// <summary>Head-window results emitted as empty judgements while the head remains pending. Defaults to an empty set.</summary>
    public ImmutableHashSet<ResultId> NonResolvingHeadResults { get; init; } = ImmutableHashSet<ResultId>.Empty;

    /// <summary>Accepted head results that immediately settle the tail. Defaults to an empty set.</summary>
    public ImmutableHashSet<ResultId> TerminalHeadResults { get; init; } = ImmutableHashSet<ResultId>.Empty;

    /// <summary>The body balance policy for sustained holds. Null disables balance tracking and emissions.</summary>
    public HoldBalance? Balance { get; init; }

    /// <summary>Maps a head-window or post-settlement empty result to its input arbitration priority. Null uses priority 1.</summary>
    public Func<ResultId, int>? CandidatePriority { get; init; }

    /// <summary>Head-relative press windows in microseconds that emit an empty judgement after tail settlement. Null disables these windows.</summary>
    public TimingWindows? ResolvedHeadWindows { get; init; }

    /// <summary>Duration in microseconds to wait for a regrab after an eligible early release. Zero disables deferral.</summary>
    public long ReleaseGrace { get; init; }

    /// <summary>In-window results whose early release is eligible for deferral when <see cref="ReleaseGrace"/> is positive. Defaults to an empty set.</summary>
    public ImmutableHashSet<ResultId> DeferredReleaseResults { get; init; } = ImmutableHashSet<ResultId>.Empty;

    /// <summary>After an empty judgement on the pending head, allows only recovery results and suppresses the head expiry penalty. Defaults to false.</summary>
    public bool SuppressRepeatedMistakes { get; init; }

    /// <summary>Also suppresses the tail emission's penalty on missed-head settlement when repeated-mistake suppression applies. Defaults to false.</summary>
    public bool SuppressMissedHeadPenalty { get; init; }

    /// <summary>Head results that may still be selected after a recorded mistake when repeated-mistake suppression is active. Defaults to an empty set.</summary>
    public ImmutableHashSet<ResultId> RecoveringHeadResults { get; init; } = ImmutableHashSet<ResultId>.Empty;
}

/// <summary>The runtime state of a hold and any remaining body or empty-judgement processing.</summary>
/// <param name="Timer">The next pending timer, or null when none is scheduled.</param>
/// <param name="Done">Whether all processing for this hold has permanently finished.</param>
/// <param name="HeadResult">The head judgement, or null while the head is pending.</param>
/// <param name="HeadOffset">The signed head input offset in microseconds. Null while pending or when the head expires unjudged.</param>
/// <param name="Holding">The rule's logical held state used for active tail handling. A deferred release retains this state pending confirmation.</param>
/// <param name="Broken">Whether a break has been recorded in judgement state.</param>
/// <param name="Control">The input control that judged the head. Initially zero.</param>
/// <param name="DropDeadline">The absolute drop or retrigger deadline in session-clock microseconds, or null when none is pending.</param>
/// <param name="Balance">The signed held-time balance in microseconds since initialization or prior threshold adjustments. Initially zero.</param>
/// <param name="BalanceTime">The session-clock time through which the balance has been accounted for, in microseconds. Initially the chart head time.</param>
/// <param name="TailResolved">Whether the tail judgement has settled. Defaults to false.</param>
/// <param name="TailSustains">Whether the settled tail counts as held time for the remaining body balance. Defaults to false.</param>
/// <param name="HeadTime">The actual head settlement time in session-clock microseconds, or null while pending.</param>
/// <param name="TailTime">The actual tail settlement time in session-clock microseconds, or null while pending.</param>
/// <param name="TailOffset">The signed input offset used in tail evaluation in microseconds, or null when no offset applies.</param>
/// <param name="TailResult">The tail result before scoring aggregation, or null while pending.</param>
/// <param name="PendingRelease">The original session-clock time of a deferred early release in microseconds, or null when none is pending.</param>
/// <param name="Mistake">Whether the unresolved head has emitted an empty judgement. Defaults to false.</param>
/// <param name="Resolution">The trigger for tail settlement, or null while the tail is pending.</param>
/// <param name="Ended">Whether the host ended the hold interaction. Defaults to false.</param>
/// <param name="BodyBreakLatched">Whether the body state has recorded a missed head or an interruption, including one rescued by a regrab. Defaults to false.</param>
public sealed record HoldState(
    NoteTimer? Timer,
    bool Done,
    ResultId? HeadResult,
    long? HeadOffset,
    bool Holding,
    bool Broken,
    int Control,
    long? DropDeadline,
    long Balance,
    long BalanceTime,
    bool TailResolved = false,
    bool TailSustains = false,
    long? HeadTime = null,
    long? TailTime = null,
    long? TailOffset = null,
    ResultId? TailResult = null,
    long? PendingRelease = null,
    bool Mistake = false,
    HoldResolution? Resolution = null,
    bool Ended = false,
    bool BodyBreakLatched = false) : NoteState
{
    /// <summary>The next scheduled update for the hold, or null when none is pending.</summary>
    public override NoteTimer? NextTimer => Timer;

    /// <summary>Whether tail, body and any remaining input-window processing have finished.</summary>
    public override bool Completed => Done;
}
