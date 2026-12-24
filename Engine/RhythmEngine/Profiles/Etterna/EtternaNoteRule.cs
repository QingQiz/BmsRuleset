using System.Collections.Immutable;
using RhythmEngine.Core;
using RhythmEngine.Profiles.Patterns;

namespace RhythmEngine.Profiles.Etterna;

/// <param name="inner">The underlying rule that defines the note's input, timers, and part state.</param>
/// <param name="row">The note's starting row on the Etterna search timeline.</param>
internal sealed class EtternaNoteRule(INoteTiming inner, int row) : INoteTiming
{
    /// <summary>The note's starting position at 48 rows per beat, relative to chart time zero.</summary>
    internal int Row { get; } = row;

    /// <summary>The underlying rule's static windows, before row-based candidate selection.</summary>
    public NoteTiming Timing => inner.Timing;

    public NoteState CreateState(ChartNote note) => inner.CreateState(note);

    public ImmutableArray<NotePartState> GetParts(NoteContext context) => inner.GetParts(context);

    public InputCandidate? GetCandidate(NoteContext context, InputEvent input, int noteIndex)
    {
        var unresolved = context.State is TapState { Resolved: false } or HoldState { HeadResult: null } or MineState { Done: false };
        // Player chooses the nearest row before checking note kind, input edge or the smaller mine window.
        return unresolved
            ? new InputCandidate(noteIndex, context.Note.StartTime, context.Time - context.Note.StartTime, 1)
            : inner.GetCandidate(context, input, noteIndex);
    }

    public NoteUpdate ApplyInput(NoteContext context, InputEvent input)
        => inner.GetCandidate(context, input, 0) == null
            ? NoteUpdate.Silent(context.State)
            : inner.ApplyInput(context, input);

    public NoteUpdate ApplyTimer(NoteContext context) => inner.ApplyTimer(context);
}
