using System.Collections.Immutable;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Common;

namespace RhythmEngine.Profiles.Patterns;

/// <summary>The timing and input policy for a tap judgement.</summary>
/// <param name="Windows">Judgement windows for signed input offsets from the chart time in microseconds.</param>
/// <param name="LateDeadline">Late offset from the chart time in microseconds used to schedule pending tap expiry one microsecond later.</param>
/// <param name="MissResult">Result emitted when a pending tap expires.</param>
/// <param name="OnRelease">Whether the tap judges on a release. The default judges on a press.</param>
/// <param name="EmptyInput">Optional non-consuming results, recovery and post-settlement input policy.</param>
/// <param name="ShareInput">Chooses whether a candidate shares its input using the result and signed offset in microseconds. Null leaves candidates exclusive.</param>
/// <param name="BlockResolvedUntilStart">Keeps an early-judged tap eligible to claim otherwise matching input silently until its chart time. Defaults to false.</param>
/// <param name="PassiveOrder">Ordering of the pending tap's expiry against same-time input. Defaults to <see cref="TimerOrder.BeforeInput"/>.</param>
public sealed record TapConfiguration(
    TimingWindows Windows,
    long LateDeadline,
    ResultId MissResult,
    bool OnRelease = false,
    EmptyInputPolicy? EmptyInput = null,
    Func<ResultId, long, bool>? ShareInput = null,
    bool BlockResolvedUntilStart = false,
    TimerOrder PassiveOrder = TimerOrder.BeforeInput);

/// <summary>The runtime state of one tap and its remaining input windows.</summary>
/// <param name="Timer">The pending judgement or retirement timer, or null when none is scheduled.</param>
/// <param name="Done">Whether the tap has settled and its remaining input windows have expired.</param>
/// <param name="Resolved">Whether the tap judgement has settled. The tap can still be eligible for input.</param>
/// <param name="Mistake">Whether an empty judgement has been recorded for repeated-mistake suppression. Defaults to false.</param>
public sealed record TapState(NoteTimer? Timer, bool Done, bool Resolved, bool Mistake = false) : NoteState
{
    /// <summary>The next scheduled update for the tap, or null when none is pending.</summary>
    public override NoteTimer? NextTimer => Timer;

    /// <summary>Whether the tap judgement and any remaining input-window processing have finished.</summary>
    public override bool Completed => Done;
}

public sealed class TapRule : INoteTiming
{
    /// <summary>The primary judgement windows and passive timing bounds exposed by this tap rule.</summary>
    public NoteTiming Timing { get; }

    public ImmutableArray<NotePartState> GetParts(NoteContext context)
        => [new(NoteParts.TAP, ((TapState)context.State).Resolved)];

    /// <summary>The timing, arbitration and expiry policy applied to each tap using this rule.</summary>
    public TapConfiguration Configuration { get; }

    public TapRule(TapConfiguration configuration)
    {
        if (configuration.LateDeadline < 0)
            throw new ArgumentOutOfRangeException(nameof(configuration));

        Configuration = configuration;
        Timing = new NoteTiming(configuration.Windows, configuration.LateDeadline, configuration.EmptyInput?.Results,
            ResolvedHeadDeadline: configuration.EmptyInput?.ResolvedDeadline ?? 0);
    }

    public NoteState CreateState(ChartNote note) => new TapState(new NoteTimer(checked(note.StartTime + Configuration.LateDeadline + 1), Configuration.PassiveOrder), false, false);

    /// <summary>The inclusive earliest candidate offset from the chart time in microseconds, capped at zero.</summary>
    long? INoteRule.EarliestCandidateOffset => Math.Min(0, Timing.EarliestInputOffset);

    public InputCandidate? GetCandidate(NoteContext context, InputEvent input, int noteIndex)
    {
        if (input.Pressed == Configuration.OnRelease)
            return null;

        var state = (TapState)context.State;
        var offset = context.Time - context.Note.StartTime;
        if (state.Resolved && Configuration.BlockResolvedUntilStart && offset < 0)
            return new InputCandidate(noteIndex, context.Note.StartTime, offset, 0);

        var empty = Configuration.EmptyInput;
        var result = (state.Resolved ? empty?.ResolvedWindows : Configuration.Windows)?.ResultFor(offset);
        if (result == null || empty?.Allows(result, state.Mistake) == false)
            return null;

        return new InputCandidate(noteIndex, context.Note.StartTime, offset, empty?.CandidatePriority?.Invoke(result) ?? 1,
            Configuration.ShareInput?.Invoke(result, offset) == true);
    }

    public NoteUpdate ApplyInput(NoteContext context, InputEvent input)
    {
        var state = (TapState)context.State;
        if (state.Resolved && Configuration.BlockResolvedUntilStart && context.Time < context.Note.StartTime)
            return NoteUpdate.Silent(state);

        var offset = context.Time - context.Note.StartTime;
        var result = (state.Resolved ? Configuration.EmptyInput?.ResolvedWindows : Configuration.Windows)!.ResultFor(offset)!;
        var nonResolving = state.Resolved || Configuration.EmptyInput?.Results.Contains(result) == true;
        if (!nonResolving)
            state = resolvedState(context.Note, context.Time);
        else if (Configuration.EmptyInput?.RecoveryResults != null)
            state = state with { Mistake = true };

        return new NoteUpdate(state, [new NoteEmission(nonResolving ? NoteParts.EMPTY : NoteParts.TAP, result, context.Note.StartTime, offset)]);
    }

    public NoteUpdate ApplyTimer(NoteContext context)
    {
        var state = (TapState)context.State;
        if (state.Resolved)
            return NoteUpdate.Silent(new TapState(null, true, true));

        return new NoteUpdate(resolvedState(context.Note, context.Time), [
            new NoteEmission(NoteParts.TAP, Configuration.MissResult, context.Note.StartTime,
                SuppressPenalty: state.Mistake)
        ]);
    }

    private TapState resolvedState(ChartNote note, long time)
    {
        var expiry = Configuration.EmptyInput?.ResolvedWindows == null ? time : checked(note.StartTime + Timing.ResolvedHeadDeadline + 1);
        if (Configuration.BlockResolvedUntilStart)
            expiry = Math.Max(expiry, note.StartTime);
        return expiry > time ? new TapState(new NoteTimer(expiry), false, true) : new TapState(null, true, true);
    }
}
