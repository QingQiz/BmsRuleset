using System.Collections.Immutable;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Common;

namespace RhythmEngine.Profiles.Patterns;

/// <summary>The runtime state of one mine.</summary>
/// <param name="Timer">The pending check at the chart time or the expiry timer, or null after settlement.</param>
/// <param name="Done">Whether the mine has settled as hit or avoided.</param>
/// <param name="Active">Whether the mine has passed the check at its chart time and is waiting to expire.</param>
public sealed record MineState(NoteTimer? Timer, bool Done, bool Active) : NoteState
{
    /// <summary>The next scheduled mine check, or null after settlement.</summary>
    public override NoteTimer? NextTimer => Timer;

    /// <summary>Whether the result for this mine is final.</summary>
    public override bool Completed => Done;
}

/// <summary>A hazard that checks held state at its chart time and can also accept presses within a window.</summary>
/// <param name="earlyWindow">Nonnegative hit-window width before the mine in microseconds.</param>
/// <param name="lateWindow">Nonnegative hit-window width after the mine in microseconds. A positive width keeps an unhit mine pending beyond its chart time.</param>
/// <param name="hitResult">Result emitted when a press or the held-state check triggers the mine.</param>
/// <param name="avoidedResult">Result emitted when the mine expires unhit.</param>
/// <param name="order">Ordering of the mine's check and expiry timers against same-time input. Defaults to <see cref="TimerOrder.AfterInput"/>.</param>
/// <param name="shareInput">Whether a press candidate can share its input with other notes. Defaults to true.</param>
/// <param name="expiryWindow">Optional expiry offset in microseconds after the chart time for a mine with a positive late window. Null uses <paramref name="lateWindow"/>.</param>
/// <param name="acceptsInput">Whether presses in the hit window may trigger the mine. Defaults to true.</param>
public sealed class MineRule(
    long earlyWindow,
    long lateWindow,
    ResultId hitResult,
    ResultId avoidedResult,
    TimerOrder order = TimerOrder.AfterInput,
    bool shareInput = true,
    long? expiryWindow = null,
    bool acceptsInput = true) : INoteRule, INoteTiming
{
    /// <summary>The mine's hit window and passive expiry offset in microseconds.</summary>
    public NoteTiming Timing { get; } = new(new TimingWindows([new TimingWindow(hitResult, -earlyWindow, lateWindow)]), expiryWindow ?? lateWindow);

    public ImmutableArray<NotePartState> GetParts(NoteContext context)
        => [new(NoteParts.MINE, context.State.Completed)];

    public NoteState CreateState(ChartNote note)
    {
        if (earlyWindow < 0 || lateWindow < 0)
            throw new ArgumentOutOfRangeException(nameof(earlyWindow));

        return new MineState(new NoteTimer(note.StartTime, order), false, false);
    }

    /// <summary>The inclusive lower bound on press offsets from the chart time in microseconds.</summary>
    long? INoteRule.EarliestCandidateOffset => -earlyWindow;

    public InputCandidate? GetCandidate(NoteContext context, InputEvent input, int noteIndex)
        => acceptsInput && input.Pressed && context.Time >= context.Note.StartTime - earlyWindow && context.Time <= context.Note.StartTime + lateWindow
            ? new InputCandidate(noteIndex, context.Note.StartTime, context.Time - context.Note.StartTime, shareInput ? 0 : 1, shareInput)
            : null;

    public NoteUpdate ApplyInput(NoteContext context, InputEvent input)
        => new(new MineState(null, true, false), [new NoteEmission(NoteParts.MINE, hitResult, context.Note.StartTime, context.Time - context.Note.StartTime)]);

    public NoteUpdate ApplyTimer(NoteContext context)
    {
        var state = (MineState)context.State;
        if (!state.Active && context.Input.Held)
            return new NoteUpdate(new MineState(null, true, false), [new NoteEmission(NoteParts.MINE, hitResult, context.Note.StartTime)]);

        if (!state.Active && lateWindow > 0)
            return NoteUpdate.Silent(new MineState(new NoteTimer(checked(context.Note.StartTime + (expiryWindow ?? lateWindow) + 1), order), false, true));

        return new NoteUpdate(new MineState(null, true, false), [new NoteEmission(NoteParts.MINE, avoidedResult, context.Note.StartTime)]);
    }
}
